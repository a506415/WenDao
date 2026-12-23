# 《邊緣問道》WenDao — RimWorld 修仙 mod

完整設計見 [docs/DESIGN.md](docs/DESIGN.md)。設計討論在 claude.ai 進行，這裡只負責實作；設計有變動時同步更新 `DESIGN.md`，實作與文件衝突時先問使用者，不要自行改設計。

## 硬性規則

- **遊戲版本**：只支援 RimWorld 1.7（本機 1.7.5041；2026-12-23 決定不保留 1.6）。所有內容放在 `1.7/` 下。
- **零 DLC**：不得依賴、不得引用任何 DLC 的 Def 或類別（Royalty 的 psycast／meditation、Biotech 的 genes、Ideology 的儀式等）。Core 中的通用類別（`AbilityDef`、`HediffDef`…）可用，但 JobDef、AbilityDef 等一律自行定義。
- **前置 mod**：只有 Harmony（`brrainz.harmony`）。
- **命名**：defName 用英文、一律加 `WD_` 前綴（例：`WD_SpiritRoot`）。C# 命名空間 `WenDao`。packageId `a506415.wendao`。
- **語言**：繁體中文為主（`Languages/ChineseTraditional/`），英文為次。Def 內的 label/description 寫英文，繁中放 `DefInjected` 與 `Keyed`。遊戲內不能出現紅字或缺翻譯的 key。
- **優先順序**：能用 XML Def 做的就不寫 C#；C# 只補原版沒有的邏輯；Harmony patch 是最後手段，且要能說明為什麼非 patch 不可。
- **不做**：LLM 整合、Combat Extended 相容（本期）。
- **美術**：先用原版貼圖或改色作佔位。

## 開發分期（依序，每期結束要能在遊戲裡完整玩一輪）

0. 骨架：About.xml、csproj、Harmony 初始化、繁中語言檔結構；遊戲可載入且無紅字。
1. MVP：靈根（含測靈盤）、靈氣格網、蒲團打坐、真元、練氣到金丹、突破與天劫、壽元折損、約 6 個法術、丹爐與 5 種丹、聚靈陣。
2. 世界：三類派系、敵方修士、raid points patch、玉簡功法與契合度、靈石經濟。
3. 深化：元嬰、化神、心魔、走火入魔、煉器與法寶、護體罡氣、悟道分支。
4. 終局：渡劫、飛升守城、傳承系統、秘境。
5. 打磨：妖獸與靈獸、自製貼圖、數值平衡、效能、Workshop 發布。

目前進度記在本檔最下方「進度」一節，每完成一個里程碑就更新。

## 目錄結構（目標）

```
About/About.xml, Preview.png
1.7/Assemblies/WenDao.dll      ← 建置輸出（不進 git）
1.7/Defs/  1.7/Patches/
Languages/ChineseTraditional/{DefInjected,Keyed}/
Languages/English/Keyed/
Textures/
Source/WenDao/WenDao.csproj    ← net10.0，Krafs.Rimworld.Ref 1.7.*、Lib.Harmony 3（ExcludeAssets=runtime）
Source/WenDao/Tests/            ← 遊戲內測試，只編進 Debug
tools/test.ps1                  ← 一鍵跑遊戲內測試
docs/DESIGN.md
```

## 本機環境

- repo：`D:\WenDao`；`C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods\WenDao` 是指向它的 junction，遊戲直接讀 repo。
- 遊戲：`C:\Program Files (x86)\Steam\steamapps\common\RimWorld\RimWorld.exe`（1.7 起不再是 Unity：自家引擎 Waylith + .NET 10，組件直接放在遊戲根目錄）
- Harmony：Workshop 2009463077（已訂閱，1.7 用 Harmony 3）。
- RIMAPI：Workshop 3593423732（已訂閱），只供自動測試，不是 mod 的依賴。原始碼與端點文件：https://github.com/IlyaChichkov/RIMAPI 。
- 日誌：`%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Logs\Player.log`（上一次為 `Player-prev.log`；指定 `-savedatafolder` 時 log 仍寫在這裡）。
- .NET SDK 11 已安裝；目標框架為 `net10.0`。
- 反編譯查原版寫法：本機未裝 ilspycmd；可在 pwsh 用 `Add-Type` 載入 VS Code C# 擴充的 `.roslyn/ICSharpCode.Decompiler.dll`，以 `CSharpDecompiler` 讀遊戲根目錄的 `Assembly-CSharp.dll`。

## 工作流程

- 建置：`dotnet build Source/WenDao/WenDao.csproj -c Release`，輸出到 `1.7/Assemblies/`。
- 自動測試：`pwsh tools/test.ps1`（`-Filter Array` 只跑名稱符合該正規表示式的項目；同時開 3 個測試實例分攤，埠 8766 起）；長時間模擬以 `-Filter '^Sim'` 另跑（六種環境、渡劫存活率、宗門對海盜戰力），用 `Log.Message("[WenDao report] …")` 輸出量測結果；測試進行中不要改 `Source/`、`1.7/Defs/`；View 開頭的項目會截圖到 `%TEMP%\WenDaoTest\Screenshots`。約一分鐘：建 Debug → 用獨立存檔資料夾與埠 8766 開測試實例 → 逐項執行 `Tests/` 裡的 debug action → 存讀檔驗證 → 還原 Release 建置。載入時任何非原版的 warning／error 也算失敗。新功能要同時加測試，全數通過才 commit。
- 寫測試：在 `Tests.cs` 加一個無參數、`[DebugAction("WenDao Tests", …)]` 的靜態方法，失敗就丟例外；推進時間用 `TestKit.Tick`。
- 使用者負責：設計決定、手感與平衡，以及每個里程碑的實際遊玩確認。回報後讀 `Player.log` 搜尋 `WenDao`、`WD_`、`Exception`、`Could not`、`XML error`。Def 錯誤與缺翻譯都算 bug。
- 原版繁中翻譯本身就有約 276 個 translation errors（只開 Core 也一樣），不是本 mod 造成；判斷是否為我們的問題要看錯誤內容是否涉及 `WD_` 或本 mod 的檔案。
- 遊戲預設失焦就暫停（`runInBackground` 為 False），RIMAPI 會跟著不回應；測試實例的 Prefs 已開啟背景執行。連線用 `127.0.0.1`，`localhost` 會先等 IPv6 逾時。
- API 注意：hediff 帶出 Need 用 `HediffStage.enablesNeeds`（沒有 `causesNeed`）；`List<string>` 欄位要整份 `<li>` 翻譯需加 `[TranslationCanChangeCount]`；DebugAction 的 `allowedGameStates` 旗標須全部同時成立。
- 遊戲執行中 DLL 被鎖住，建置失敗時先請使用者關遊戲。
- git：每個可運作的步驟一個 commit，訊息用英文祈使句。`push` 前先確認建置通過。不要 commit `bin/`、`obj/`、`1.7/Assemblies/`。
- 數值（突破成功率、天劫強度等）集中放在 Def 或 `ModSettings`，方便 Phase 1 實測後調整。

## 進度

- [x] repo 建立、設計文件匯入、本機 junction（2026-11-24）
- [x] Phase 0 骨架：遊戲內驗證通過，log 出現繁中載入訊息、無紅字（2026-11-24）
- [x] 升級到 RimWorld 1.7、建立自動測試（2026-12-23）
- [ ] Phase 1 MVP
  - [x] 靈根：品階/屬性 Def、生成時擲骰、舊存檔補發、測靈盤與測靈工作、除錯指令（遊戲內驗證通過 2026-11-24）
  - [x] 靈氣格網與 overlay、蒲團與「修煉」工作、修為／境界（練氣→金丹，小階自動推進、瓶頸）、真元 Need、修煉速度 stat（遊戲內驗證通過 2026-11-24）
  - [x] 突破與天劫、壽元折損：瓶頸累積感悟、蒲團閉關（可強行）、護法、成功率判定、反噬代價、金丹天劫、壽元與坐化——首輪測試後修正護法顯示與輪班、閉關需求、天劫雷傷與硬撐、壽元警告（2026-11-25），遊戲內驗證通過
  - [x] 老化疾病延後至壽元將盡（築基以上）、避雷陣（與聚靈陣共用 `CompFormation`）——自動測試通過（2026-12-23）
  - [x] 約 6 個法術（消耗真元）：火球術、金光罩、疾風步、治癒術、御劍、燃血秘術；已改由功法傳授（Phase 2）——遊戲內驗證通過（2026-11-25）
  - [x] 丹爐與 5 種丹（聚氣、回元、療傷、築基、延壽）、靈草與靈芝、丹毒、炸爐、靈根突破係數（五靈根 ×0.1、四靈根 ×0.2）——遊戲內與自動測試通過（2026-12-23）
  - [x] 聚靈陣、靈石與靈石礦脈、修士布陣——自動測試通過（2026-12-23）；礦脈生成與手感待使用者遊玩確認
  - [x] 時間表「修煉」時段——自動測試通過（2026-12-23）
  - [ ] 使用者完整遊玩一輪，確認手感與平衡
- [ ] Phase 2 世界
  - [x] 功法：7 部（黃階 4、玄階 3）、層數、主修與輔修、靈根契合、玉簡研讀與口傳、法術改由功法傳授、異域商人販售玉簡——自動測試與舊存檔載入通過（2026-12-23），待使用者遊玩確認
  - [x] 派系與靈石經濟：青木宗、天劍宗、散修盟、血煞教，宗門商隊與據點貨單，蒲團靈石加速，舊存檔自動補上派系——自動測試與舊存檔載入通過（2026-12-23），待使用者遊玩確認
  - [x] 敵方修士（AI 施法、敵修掉落玉簡）、raid points patch——自動測試通過（2026-12-23）
  - [x] 宗門收徒、大比、求援、逃難弟子、靈氣潮汐與靈脈變動——自動測試通過（2026-12-23）；魔道採補未做
- [x] Phase 3 深化：元嬰與化神、心魔與走火入魔、殘魂奪舍、護體罡氣、悟道分支、地階與天階功法、煉器與法寶——自動測試通過（2026-12-23），待使用者遊玩確認；境界壓制只影響傷害、不影響命中
- [x] Phase 4 終局：渡劫期與九重天劫、飛升、仙府遺澤、傳功玉簡、仙緣、天降異寶、秘境——自動測試通過（2026-12-23），待使用者遊玩確認
- [ ] Phase 5 打磨
  - [x] 妖獸、獸潮、妖丹、靈獸、洗髓丹；傳道、師徒、道侶雙修、開局劇本「落魄宗門」——自動測試通過（2026-12-23），待使用者遊玩確認
  - [ ] 使用者手感測試後的數值平衡
  - [ ] 自製貼圖、Workshop 發布（由使用者決定時機）
- 測試備忘：存檔欄位新增後，要在 `Save 1/2` 加「舊存檔沒有該節點」的情況；`Hediff.CurStage` 等會在 PostLoadInit 之前被讀取，集合欄位須在 `Scribe_Collections.Look` 後立即補上。
- 測試備忘：測試產生的派系小人要用 `TestKit.Dismiss` 送走（可能是派系領袖）；原版事件需要至少一名殖民者在場。
