# PixelGrab 維護指引

修改建置、打包、更新、下載連結或發版流程前，先讀 [RELEASING.md](RELEASING.md)。變更會影響已安裝的舊版，請一併檢查 src/Updates.cs、build.ps1、prepare-download.ps1、release.ps1 及 .github/workflows/release.yml。

## 必須維持的更新相容性

- 三語首頁的主下載網址固定為 https://github.com/mp678922/PixelGrab/releases/latest/download/PixelGrab-win-x64.zip ，歷史版本連到 https://github.com/mp678922/PixelGrab/releases 。不要把首頁綁定特定版本。
- 每個正式版都要有 PixelGrab-X.Y.Z-win-x64.zip、PixelGrab-win-x64.zip、update.json、update.sig。固定檔名是版本 ZIP 的逐位元組副本。只打包一次，不要改 ZIP 根目錄或直接替換既有發行檔。
- 已安裝的更新器先驗證簽章，再依版本下載指定 ZIP。不得以固定下載網址取代版本網址，也不得跳過簽章、大小、SHA-256、路徑檢查、啟動驗證或失敗回復。若要改格式、金鑰或 ZIP 內容，先設計舊版能安裝的過渡版本，並用舊版實測。
- 私鑰只交給簽署步驟。不要把私鑰、使用者設定、截圖、建置產物或本機備份放進 Git、日誌或公開附件。

## 建置與交付

- 用 PowerShell 7。桌面測試使用隔離資料、模擬快捷鍵與測試捷徑，不改真實開機啟動、Print Screen 或截圖歷史。保留 Git 忽略的 publish/latest/PixelGrab.exe 固定路徑。
- 程式變更先跑 ./build.ps1 -VerifyFocus。發版流程或首頁變更至少跑 ./build.ps1 -CI 和 ./prepare-download.ps1。已有本機快取時可加 -Offline 到 build.ps1。
- 只有獲授權發版才推版本標籤。不要只為改說明或下載入口重發同一版。正式發版前確認 main 的對應提交通過 Actions，使用 ./publish-release.ps1。不要移動舊標籤或覆寫歷史版本。
- 發布後執行 tests/bin/Release/net48/PixelGrab.Checks.exe --live-update，核對兩個公開 ZIP 及已簽署更新。回報時區分本機測試、雲端建置、正式發布與實際下載驗證。未實測項目請明示。
