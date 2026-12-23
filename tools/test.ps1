# 遊戲內自動測試：建置 Debug（含 Tests/）→ 開隔離的測試實例 → 透過 RIMAPI 逐項執行 → 還原 Release 建置。
# 用法：pwsh tools/test.ps1 [-Filter 'Array|View']（正規表示式）；View 開頭的項目會截圖到 %TEMP%\WenDaoTest\Screenshots
# 需要 Workshop 的 Harmony 與 RIMAPI。使用獨立存檔資料夾與埠，不碰玩家的存檔和設定；遊戲開著時 DLL 會被鎖住。
param([string]$Filter = '', [int]$Port = 8766)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$game = 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld'
$data = Join-Path $env:TEMP 'WenDaoTest'
$proj = "$repo\Source\WenDao\WenDao.csproj"
$api = "http://127.0.0.1:$Port/api/v1" # localhost 會先等 IPv6 逾時

function Build($config) {
    $out = dotnet build $proj -c $config --nologo -v q 2>&1
    if ($LASTEXITCODE) { $out | Select-String 'error' | Select-Object -Unique -First 30 | Out-Host; throw "$config build failed" }
}
function Api($method, $path, $body, $timeout = 60) {
    $p = @{ Method = $method; Uri = "$api$path"; TimeoutSec = $timeout; SkipHttpErrorCheck = $true }
    if ($body) { $p.Body = ($body | ConvertTo-Json); $p.ContentType = 'application/json' }
    Invoke-RestMethod @p
}

Build Debug
New-Item -ItemType Directory -Force "$data\Config" | Out-Null
Set-Content "$data\Config\ModsConfig.xml" "<?xml version=`"1.0`" encoding=`"utf-8`"?><ModsConfigData><version>$(Get-Content "$game\Version.txt")</version><activeMods><li>brrainz.harmony</li><li>ludeon.rimworld</li><li>redeyedev.rimapi</li><li>a506415.wendao</li></activeMods><knownExpansions /></ModsConfigData>"
Set-Content "$data\Config\Prefs.xml" '<?xml version="1.0" encoding="utf-8"?><PrefsData><volumeMaster>0</volumeMaster><screenWidth>1280</screenWidth><screenHeight>720</screenHeight><fullscreen>False</fullscreen><runInBackground>True</runInBackground><automaticPauseMode>Never</automaticPauseMode><pauseOnLoad>True</pauseOnLoad><devMode>True</devMode><adaptiveTrainingEnabled>False</adaptiveTrainingEnabled><langFolderName>ChineseTraditional (繁體中文)</langFolderName></PrefsData>'
Set-Content "$data\Config\Mod_3593423732_RIMAPI_Mod.xml" "<?xml version=`"1.0`" encoding=`"utf-8`"?><SettingsBlock><ModSettings Class=`"RIMAPI.RIMAPI_Settings`"><serverPort>$Port</serverPort></ModSettings></SettingsBlock>"

$failed = 0
$proc = Start-Process "$game\RimWorld.exe" "-savedatafolder=$data" -WorkingDirectory $game -PassThru
try {
    $up = $false
    $wait = [Diagnostics.Stopwatch]::StartNew()
    while ($wait.Elapsed.TotalSeconds -lt 60) {
        if ($proc.HasExited) { throw "game exited with code $($proc.ExitCode)" }
        try { Api GET '/version' $null 5 | Out-Null; $up = $true; break } catch { Start-Sleep 1 }
    }
    if (-not $up) { throw 'RIMAPI did not answer within 60 s' }
    Api POST '/game/start/devquick' @{ wait_for_completion = $true } 200 | Out-Null
    Api POST '/game/speed?speed=0' | Out-Null

    # 載入階段的問題：只允許原版繁中翻譯本身的 276 個錯誤。
    foreach ($e in (Api GET '/dev/logs?level=warning,error&limit=200').data.entries) {
        if ($e.message -notmatch '^Translation data for language .* has 276 errors') { "LOAD $($e.level): $($e.message)"; $failed++ }
    }
    $tests = (Api GET '/dev/debug-actions?filter=WenDao.Tests').data.actions | Where-Object { $_.is_runnable -and $_.name -match $Filter } | Sort-Object name
    if (-not $tests) { throw "no test matches '$Filter'" }
    foreach ($t in $tests) {
        $mark = (Api GET '/dev/logs?limit=1').data.latest_id
        if ($t.name -like 'Save 2*') {
            Api POST '/game/save' @{ file_name = 'wdtest'; wait_for_write = $true } 130 | Out-Null
            Api POST '/game/load' @{ file_name = 'wdtest'; wait_for_completion = $true } 200 | Out-Null
        }
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $r = Api POST "/dev/debug-actions/run?id=$([uri]::EscapeDataString($t.id))" @{} 300
        $bad = @()
        if (-not $r.success) { $bad += $r.errors }
        else { $bad += (Api GET "/dev/logs?level=error&after_id=$mark&include_stack_trace=true").data.entries | ForEach-Object { "logged error: $($_.message)`n$((($_.stack_trace -split "`n") | Select-Object -First 8) -join "`n")" } }
        $secs = $sw.Elapsed.TotalSeconds.ToString('0.0')
        if ($bad) { "FAIL $($t.name) (${secs}s)"; $bad | ForEach-Object { "     $_" }; $failed++ } else { "ok   $($t.name) (${secs}s)" }
        if ($t.name -match '^View (\d+)') {
            Start-Sleep 1
            $shot = Api POST '/camera/screenshot/native' @{ file_name = "view$($Matches[1])"; hide_ui = $false }
            if (-not $shot.success) { "     screenshot failed: $($shot.errors)" }
            Start-Sleep 1
        }
    }
}
finally {
    if (-not $proc.HasExited) {
        try { Api POST '/game/quit' @{} 5 | Out-Null } catch { }
        if (-not $proc.WaitForExit(15000)) { $proc.Kill(); $proc.WaitForExit() }
    }
    Build Release # 發行用 DLL 不含測試
}
"$failed problem(s)"
exit [Math]::Min($failed, 1)
