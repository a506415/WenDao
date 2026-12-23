# 由 test.ps1 呼叫：開一個隔離的測試實例，執行分到的測試，輸出每項結果。
param([string]$Filter, [int]$Port, [int]$Index, [int]$Count)
$ErrorActionPreference = 'Stop'
$game = 'C:\Program Files (x86)\Steam\steamapps\common\RimWorld'
$data = Join-Path $env:TEMP $(if ($Index) { "WenDaoTest$Index" } else { 'WenDaoTest' })
$api = "http://127.0.0.1:$Port/api/v1" # localhost 會先等 IPv6 逾時
function Api($method, $path, $body, $timeout = 60) {
    $p = @{ Method = $method; Uri = "$api$path"; TimeoutSec = $timeout; SkipHttpErrorCheck = $true }
    if ($body) { $p.Body = ($body | ConvertTo-Json); $p.ContentType = 'application/json' }
    Invoke-RestMethod @p
}
New-Item -ItemType Directory -Force "$data\Config" | Out-Null
Set-Content "$data\Config\ModsConfig.xml" "<?xml version=`"1.0`" encoding=`"utf-8`"?><ModsConfigData><version>$(Get-Content "$game\Version.txt")</version><activeMods><li>brrainz.harmony</li><li>ludeon.rimworld</li><li>redeyedev.rimapi</li><li>a506415.wendao</li></activeMods><knownExpansions /></ModsConfigData>"
Set-Content "$data\Config\Prefs.xml" '<?xml version="1.0" encoding="utf-8"?><PrefsData><volumeMaster>0</volumeMaster><screenWidth>1280</screenWidth><screenHeight>720</screenHeight><fullscreen>False</fullscreen><runInBackground>True</runInBackground><automaticPauseMode>Never</automaticPauseMode><pauseOnLoad>True</pauseOnLoad><devMode>True</devMode><adaptiveTrainingEnabled>False</adaptiveTrainingEnabled><langFolderName>ChineseTraditional (繁體中文)</langFolderName></PrefsData>'
Set-Content "$data\Config\Mod_3593423732_RIMAPI_Mod.xml" "<?xml version=`"1.0`" encoding=`"utf-8`"?><SettingsBlock><ModSettings Class=`"RIMAPI.RIMAPI_Settings`"><serverPort>$Port</serverPort></ModSettings></SettingsBlock>"

$proc = Start-Process "$game\RimWorld.exe" "-savedatafolder=$data" -WorkingDirectory $game -PassThru
try {
    $up = $false
    $wait = [Diagnostics.Stopwatch]::StartNew()
    while ($wait.Elapsed.TotalSeconds -lt 90) {
        if ($proc.HasExited) { throw "game exited with code $($proc.ExitCode)" }
        try { Api GET '/version' $null 5 | Out-Null; $up = $true; break } catch { Start-Sleep 1 }
    }
    if (-not $up) { throw 'RIMAPI did not answer within 90 s' }
    Api POST '/game/start/devquick' @{ wait_for_completion = $true } 200 | Out-Null
    Api POST '/game/speed?speed=0' | Out-Null

    # 載入階段的問題：只允許原版繁中翻譯本身的 276 個錯誤。各實例載入內容相同，由第一個回報。
    if (-not $Index) {
        foreach ($e in (Api GET '/dev/logs?level=warning,error&limit=200').data.entries) {
            if ($e.message -notmatch '^Translation data for language .* has 276 errors') { "FAIL load $($e.level): $($e.message)" }
        }
    }
    $all = (Api GET '/dev/debug-actions?filter=WenDao.Tests').data.actions | Where-Object { $_.is_runnable -and $_.name -match $Filter } | Sort-Object name
    if (-not $all) { throw "no test matches '$Filter'" }
    # 可分攤的測試輪流分給各實例。
    $free = 0
    $tests = foreach ($t in $all) {
        if ($t.name -match '^(Save|View) ') { if (-not $Index) { $t } }
        else { if ($free % $Count -eq $Index) { $t }; $free++ }
    }
    foreach ($t in $tests) {
        $mark = (Api GET '/dev/logs?limit=1').data.latest_id
        if ($t.name -like 'Save 2*') {
            Api POST '/game/save' @{ file_name = 'wdtest'; wait_for_write = $true } 130 | Out-Null
            Api POST '/game/load' @{ file_name = 'wdtest'; wait_for_completion = $true } 200 | Out-Null
        }
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $r = Api POST "/dev/debug-actions/run?id=$([uri]::EscapeDataString($t.id))" @{} 600
        $bad = @()
        if (-not $r.success) { $bad += $r.errors }
        $bad += (Api GET "/dev/logs?level=error&after_id=$mark&include_stack_trace=true").data.entries | ForEach-Object { "logged error: $($_.message)`n$((($_.stack_trace -split "`n") | Select-Object -First 8) -join "`n")" }
        # 模擬會寫出大量原版日誌，報告在最後面，要從尾端取。
        $tail = [Math]::Max($mark, (Api GET '/dev/logs?limit=1').data.latest_id - 100)
        $reports = (Api GET "/dev/logs?after_id=$tail&limit=200").data.entries | Where-Object { $_.message -like '`[WenDao report`]*' } | ForEach-Object { "     $($_.message)" }
        if ($t.name -like 'Sim*') {
            # 模擬後的殖民地必須能存檔、讀檔
            Api POST '/game/save' @{ file_name = 'wdsim'; wait_for_write = $true } 130 | Out-Null
            $loadMark = (Api GET '/dev/logs?limit=1').data.latest_id
            Api POST '/game/load' @{ file_name = 'wdsim'; wait_for_completion = $true } 200 | Out-Null
            $bad += (Api GET "/dev/logs?level=error&after_id=$loadMark").data.entries | ForEach-Object { "after reload: $($_.message)" }
        }
        $secs = $sw.Elapsed.TotalSeconds.ToString('0.0')
        if ($bad) { "FAIL $($t.name) (${secs}s)"; $bad | ForEach-Object { "     $_" } } else { "ok   $($t.name) (${secs}s)" }
        $reports
        if ($t.name -match '^View (\d+)') {
            Start-Sleep 1
            $shot = Api POST '/camera/screenshot/native' @{ file_name = "view$($Matches[1])"; hide_ui = $false }
            if (-not $shot.success) { "     screenshot failed: $($shot.errors)" }
            Start-Sleep 1
        }
    }
}
catch { "FAIL instance ${Index}: $_" }
finally {
    if (-not $proc.HasExited) {
        try { Api POST '/game/quit' @{} 5 | Out-Null } catch { }
        if (-not $proc.WaitForExit(10000)) { $proc.Kill(); $proc.WaitForExit() }
    }
}
