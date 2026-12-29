# PixelGrab 發版

main 收到提交時會在 GitHub Windows 執行器進行建置、非互動測試及 ZIP 啟動檢查。只有推送符合專案版本的 vX.Y.Z 標籤才會簽署及發布。手動執行 main 工作流程可重跑測試。

## 固定下載與自動更新

三語首頁提供[直接下載最新版](https://github.com/mp678922/PixelGrab/releases/latest/download/PixelGrab-win-x64.zip)及[歷史版本](https://github.com/mp678922/PixelGrab/releases)。固定連結從 v0.87.3 開始提供。過去的版本不需要逐一補檔。

| 每版公開附件 | 用途 |
|---|---|
| PixelGrab-X.Y.Z-win-x64.zip | 舊版更新器及指定版本下載，內部根目錄為 PixelGrab-X.Y.Z-win-x64/ |
| PixelGrab-win-x64.zip | 最新版直接下載，完整複製上方 ZIP，兩者大小及 SHA-256 一致 |
| update.json | 已簽署的版本、大小、SHA-256 及更新日誌 |
| update.sig | 原始 JSON 位元組的獨立 RSA 簽章 |

更新器從 releases/latest/download/ 取得 update.json 和 update.sig，驗證後依版本從 releases/download/vX.Y.Z/ 下載帶版號的 ZIP。這樣即使下載期間出現下一版，檔案仍對應已驗證的版本。不要手動修改簽署後的 JSON，也不要拿另一台機器重建的 ZIP 補檔。

新增檔案或改目錄前，先確認上一版的 Updates.Unpack 允許該路徑。舊版若無法解開新包，須先發布相容的過渡版本。固定名稱只存在於 Release 附件，不放進 ZIP。

## 發行步驟

1. 在 src/PixelGrab.csproj、NOTICE.txt、ACCEPTANCE.md 和指南內的版本範例對齊新版本。系統匣自動讀取程式版本。先用 PowerShell 7 在本機跑 ./build.ps1 -VerifyFocus，驗證 OCR 和互動桌面。再跑 ./prepare-download.ps1，確認三語首頁的下載和歷史連結，並產生相同內容的固定檔名 ZIP。
2. 以面向使用者的句子寫提交標題。release.ps1 自動讀取上一個版本標籤到目前提交的標題，分組寫入 GitHub Release 和已簽署的 update.json。新增、改善、修正可以用中文或 feat、perf、fix 前綴。其他標題歸入其他。ci、test、docs、chore、build、release 前綴及合併提交略過。
3. 推送 main，確認 GitHub Actions 通過後，從專案根目錄執行下列指令。腳本不會修改原始碼或變更版本。

    ./publish-release.ps1

4. 查看 [Actions](https://github.com/mp678922/PixelGrab/actions) 以及 [Releases](https://github.com/mp678922/PixelGrab/releases)。工作流程先驗證兩份 ZIP、版本與 main 歷史，簽署前再次比對雜湊，然後同時發布四個附件。不要覆寫既有版本或移動標籤。修正已發布的程式須提高版本號。
5. 發布後在對應版本的建置目錄執行 tests/bin/Release/net48/PixelGrab.Checks.exe --live-update。它會驗證公開更新簽章、下載帶版號的 ZIP、在隔離目錄解壓試啟動，再透過固定網址下載並逐位元組比對。變更更新器時另用前一版的隔離副本驗證升級與失敗回復。

## 本機保存規則

日常啟動使用 publish/latest/PixelGrab.exe。每次本機交付都要同步，包含版號不變的小修正。一般建置最後會執行 `./sync-latest.ps1`。-CI 不動常駐程式，若要把本機 CI 產物交付驗收，請再執行同步腳本。GitHub 執行器只負責建置與發版，無需同步桌面。

同步會比對完整清單與每個檔案的 SHA-256。內容相同時驗證啟動即可。內容不同時先驗證候選副本，再交由執行中的 PixelGrab 判斷能否退出。換檔後重新核對內容與啟動，並恢復原本的常駐狀態。若忙碌、版本較新或含額外檔案，先保留原狀並回報未完成。排除原因後重跑 `./sync-latest.ps1` 即可，不必重新打包。

publish 另保留當版的資料夾、測試工具與 ZIP，供驗收、簽章和發版使用。若已有固定名稱 ZIP，建置時會同步更新。

build.ps1 成功後移除本次測試與打包暫存，並把當版檔名與 SHA-256 寫進 artifacts/build-X.Y.Z.txt。升版時只清除清單完全吻合、未執行且開機捷徑未指向的舊包。修改過、無清單或較新的版本保留。失敗的建置目錄留作排錯，確認不再需要備份後再個別處理。手動測試產物、原始碼備份、設計稿與私鑰不納入批次清理。

需要回測時從 GitHub Releases 下載指定版本，隔離解壓後再測試。製作差異包時用 -Previous 指向該副本。早於 v0.86.0 的本機版本另存於受 Git 忽略的 artifacts/PixelGrab-legacy-0.15.1-0.85.0.zip，勿上傳或刪除。

## 金鑰與權限

標籤工作流程也會在發布後自動跑 --live-update。若最後一步失敗，Release 可能已上線，先檢查公開資產與最新版本指向，勿直接重跑發布或覆蓋附件。

公開金鑰在 src/ReleasePublicKey.xml。PIXELGRAB_RELEASE_KEY 僅供簽署步驟使用。私鑰不可提交到版本庫、放進 ZIP 或輸出到日誌。只授予可信任維護者寫入與修改工作流程的權限。更換簽章金鑰之前，應先用原金鑰發行可識別新金鑰的過渡版本。這是 PixelGrab 自行驗證的更新簽章，Windows 執行檔未使用 Authenticode 憑證簽署。
