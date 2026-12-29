# PixelGrab 維護指引

修改建置、打包、更新、下載連結或發版流程前，先讀 [RELEASING.md](RELEASING.md)。變更會影響已安裝的舊版，請一併檢查 src/Updates.cs、build.ps1、prepare-download.ps1、release.ps1 及 .github/workflows/release.yml。

## 必須維持的更新相容性

- 三語首頁的主下載網址固定為 https://github.com/mp678922/PixelGrab/releases/latest/download/PixelGrab-win-x64.zip ，歷史版本連到 https://github.com/mp678922/PixelGrab/releases 。不要把首頁綁定特定版本。
- 每個正式版都要有 PixelGrab-X.Y.Z-win-x64.zip、PixelGrab-win-x64.zip、update.json、update.sig。固定檔名是版本 ZIP 的逐位元組副本。只打包一次，不要改 ZIP 根目錄或直接替換既有發行檔。
- 已安裝的更新器先驗證簽章，再依版本下載指定 ZIP。不得以固定下載網址取代版本網址，也不得跳過簽章、大小、SHA-256、路徑檢查、啟動驗證或失敗回復。若要改格式、金鑰或 ZIP 內容，先設計舊版能安裝的過渡版本，並用舊版實測。
- 私鑰只交給簽署步驟。不要把私鑰、使用者設定、截圖、建置產物或本機備份放進 Git、日誌或公開附件。

## 建置與交付

- **每次交付本機程式都必須同步並驗證 `publish/latest/PixelGrab.exe`，同版號修正也一樣。** 一般建置會自動執行 `./sync-latest.ps1`。若最後一次建置使用 `-CI`，本機交付前需另跑同步。確認當版目錄與 latest 的完整檔案清單及每個 SHA-256 一致、啟動驗證成功，原有常駐程式已恢復。不要只比版號或只更新 ZIP。
- 使用中由內建維護機制安全交接。遇到忙碌、拒絕交接或驗證失敗，保留工作與回復副本，排除後重跑同步。禁止強制結束、留下背景等待程序或將未同步的版本回報為交付完成。

- 本機只保留最新版。建置成功後由 build.ps1 自動清理本次暫存及清單與雜湊吻合的舊版。保留 publish/latest、當版發布包與測試工具。歷史正式版從 GitHub Releases 取回，不得刪改線上版本。
- 切勿清空 publish、artifacts 或 .tools。遇到使用中、開機捷徑指向、已修改、來源不明或連結目錄時先保留。失敗時保留診斷資料與可回復副本。沒有遠端備份的歷史檔先封存並驗證。詳見 [本機保存規則](RELEASING.md#本機保存規則)。

- 用 PowerShell 7。桌面測試使用隔離資料、模擬快捷鍵與測試捷徑，不改真實開機啟動、Print Screen 或截圖歷史。保留 Git 忽略的 publish/latest/PixelGrab.exe 固定路徑。
- 程式變更先跑 ./build.ps1 -VerifyFocus。發版流程或首頁變更至少跑 ./build.ps1 -CI 和 ./prepare-download.ps1。已有本機快取時可加 -Offline 到 build.ps1。
- 只有獲授權發版才推版本標籤。不要只為改說明或下載入口重發同一版。正式發版前確認 main 的對應提交通過 Actions，使用 ./publish-release.ps1。不要移動舊標籤或覆寫歷史版本。
- 發布後執行 tests/bin/Release/net48/PixelGrab.Checks.exe --live-update，核對兩個公開 ZIP 及已簽署更新。回報時區分本機測試、雲端建置、正式發布與實際下載驗證。未實測項目請明示。
