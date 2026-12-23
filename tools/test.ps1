# 遊戲內自動測試：建置 Debug（含 Tests/）→ 開隔離的測試實例 → 透過 RIMAPI 逐項執行 → 還原 Release 建置。
# 用法：pwsh tools/test.ps1 [-Filter 'Array|View']（正規表示式）[-Instances 3]；View 開頭的項目會截圖到 %TEMP%\WenDaoTest\Screenshots
# 測試分給數個同時執行的實例（埠從 $Port 起遞增）；Save 與 View 開頭的都在第一個實例依序執行。
# Sim 開頭的長時間模擬預設不跑，要用 -Filter Sim 指定。
# 需要 Workshop 的 Harmony 與 RIMAPI。使用獨立存檔資料夾與埠，不碰玩家的存檔和設定；遊戲開著時 DLL 會被鎖住。
param([string]$Filter = '^(?!Sim)', [int]$Port = 8766, [int]$Instances = 3)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_UI_LANGUAGE = 'en'
$proj = "$(Split-Path $PSScriptRoot)\Source\WenDao\WenDao.csproj"

function Build($config) {
    $out = dotnet build $proj -c $config --nologo -v q 2>&1
    if ($LASTEXITCODE) { $out | Select-String 'error' | Select-Object -Unique -First 30 | Out-Host; throw "$config build failed" }
}

Build Debug
try {
    $jobs = 0..($Instances - 1) | ForEach-Object {
        Start-ThreadJob -FilePath "$PSScriptRoot\test-worker.ps1" -ArgumentList $Filter, ($Port + $_), $_, $Instances -ThrottleLimit $Instances
    }
    $lines = $jobs | ForEach-Object { Receive-Job $_ -Wait }
    $lines
}
finally { Build Release } # 發行用 DLL 不含測試
$failed = @($lines | Where-Object { $_ -like 'FAIL*' }).Count
"$(@($lines | Where-Object { $_ -like 'ok *' }).Count) ok, $failed problem(s)"
exit [Math]::Min($failed, 1)
