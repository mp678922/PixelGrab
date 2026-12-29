# PixelGrab 發版

main 收到提交時會在 GitHub Windows 執行器進行建置、非互動測試及 ZIP 啟動檢查。只有推送符合專案版本的 vX.Y.Z 標籤才會簽署及發布。手動執行 main 工作流程可重跑測試。

## 發行步驟

1. 在 src/PixelGrab.csproj、系統匣版本、NOTICE.txt、README.md 和 ACCEPTANCE.md 對齊新版本。先用 PowerShell 7 在本機跑 ./build.ps1 -VerifyFocus，驗證 OCR 和互動桌面。
2. 以面向使用者的句子寫提交標題。release.ps1 自動讀取上一個版本標籤到目前提交的標題，分組寫入 GitHub Release 和已簽署的 update.json。新增、改善、修正可以用中文或 feat、perf、fix 前綴。其他標題歸入其他。ci、test、docs、chore、build、release 前綴及合併提交略過。
3. 推送 main，確認 GitHub Actions 通過後，從專案根目錄執行下列指令。腳本不會修改原始碼或變更版本。

    ./publish-release.ps1

4. 查看 [Actions](https://github.com/mp678922/PixelGrab/actions) 以及 [Releases](https://github.com/mp678922/PixelGrab/releases)。正式發行只上傳完整免安裝 ZIP、update.json、update.sig。工作流程會先驗證版本與 main 歷史，然後簽署、發布。已發布的版本請勿覆寫，請提高版本號。
5. 發布後在本機執行 tests/bin/Release/net48/PixelGrab.Checks.exe --live-update，會從公開網址下載、驗證並在隔離目錄試啟動新版。

## 金鑰與權限

公開金鑰在 src/ReleasePublicKey.xml。PIXELGRAB_RELEASE_KEY 僅供簽署步驟使用。私鑰不可提交到版本庫、放進 ZIP 或輸出到日誌。只授予可信任維護者寫入與修改工作流程的權限。更換簽章金鑰之前，應先用原金鑰發行可識別新金鑰的過渡版本。這是 PixelGrab 自行驗證的更新簽章，Windows 執行檔未使用 Authenticode 憑證簽署。
