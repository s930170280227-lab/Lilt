# 建置與測試 · Build and test

在 Windows x64 安裝 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，從儲存庫根目錄執行。專案使用 WPF，沒有第三方 NuGet 套件。

Run in PowerShell at the repository root on Windows x64 with the .NET 10 SDK.

```powershell
dotnet restore Tests --configfile NuGet.Config
dotnet publish Lilt -c Release --no-restore -p:DebugType=None -p:DebugSymbols=false -o ./publish
dotnet build Tests -c Release --no-restore -p:DebugType=None -p:DebugSymbols=false
dotnet run --project Tests -c Release --no-build
dotnet run --project Tests -c Release --no-build -- --palette
dotnet run --project Tests -c Release --no-build -- --window
dotnet run --project Tests -c Release --no-build -- --views
dotnet run --project Tests -c Release --no-build -- --waves
```

輸出檔為 `publish/Lilt.exe`，執行時需安裝 .NET 10 Desktop Runtime x64。上列測試以模擬資料驗證播放請求、授權回呼、配色與視窗操作，會在執行目錄產生測試截圖及報告。`--window` 會開啟測試視窗。`--views` 以獨立設定驗證模式切換、重啟還原與連線失敗時的畫面。用 `--waves` 檢查音波、音量訊號中斷與恢復。只測試播放邏輯時可用 `--playback`。請勿將真實帳號、金鑰或本機的 Soloist 檔案加入版本控制。

The output is a framework-dependent single file in `publish/Lilt.exe`. The tests above use sample data. The window suite opens test windows and captures screenshots. Run `--views` to test view persistence across restarts and recovery from a failed connection. Run `--waves` for playback animation and meter recovery. The optional `--device-check` diagnostic uses your signed-in Spotify account and is separate from these tests.

- `Lilt/UI`　完整視窗、迷你清單、精簡面板、單行播放列、佈景和控制列。`PlayerViews` 區分目前畫面和上次選擇，`PlayerNotices` 決定訊息的顯示順序。
- `Lilt/Security`　OAuth PKCE、本機回呼、DPAPI 與設定檔。`ConnectionSetup` 檢查登入和自動重連條件。
- `Lilt/Spotify`　Web API 與資料模型
- `Lilt/Playback`　Soloist 下載、數位簽章驗證及本機通訊。`PlaybackSession` 管理預覽、已確認的播放狀態與同步請求。
- `Tests`　播放、外觀與視窗測試

Spotify 名稱及標誌屬於 Spotify，介面中的署名標誌取自 [Spotify 設計規範](https://developer.spotify.com/personal/documentation/design)。Soloist 由 Spotify 另行提供，請參照[官方下載與更新說明](https://developer.spotify.com/personal/documentation/soloist/reference/downloads-and-updates)。
