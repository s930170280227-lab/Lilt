# Lilt

把 Spotify 歌單縮到桌面一角。迷你視窗一次顯示五首歌，點一下就能換歌。要找專輯、看進度時，再從同一個位置展開。

Keep five tracks within reach in a small Windows player. Click a song to play it, or expand the window to see album names and seek through a track.

**[下載 Windows x64 · Download](https://github.com/s930170280227-lab/Lilt/releases/download/v1.7.2/Lilt-1.7.2-Windows-x64.zip)** · [首次登入圖解](docs/guide.md) · [繁體中文](#繁體中文) · [English](#english) · [版本說明](https://github.com/s930170280227-lab/Lilt/releases/latest)

> 需要 **Spotify Premium**、個人 Client ID 和 Soloist API Key。介面為繁體中文。
>
> Requires Spotify Premium and your own credentials. The app interface is in Traditional Chinese.

| 一般模式 · Full | 迷你模式 · Mini |
| :---: | :---: |
| <img src="docs/images/Player.png" width="560" alt="從我的歌單選曲、調整進度與音量"> | <img src="docs/images/MiniDark.png" width="285" alt="深色迷你視窗與五首可點選的歌曲"> |

## 繁體中文

### 第一次使用

1. 下載上方的 **Windows x64** 壓縮檔，解壓縮後開啟 `Lilt.exe`。若 Windows 提示缺少執行階段，請安裝 [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/zh-tw/download/dotnet/10.0)。
2. 按「複製 Redirect URI」，在 [Spotify 開發者後台](https://developer.spotify.com/dashboard) 建立個人應用程式，把網址加進 **Redirect URIs** 並儲存。將 **Client ID** 貼回 Lilt 第一欄。
3. 用同一個 Premium 帳號[取得 Soloist API Key](https://developer.spotify.com/dashboard/soloist)，貼到第二欄。等 Soloist 顯示「已就緒」，按「登入 Spotify」並在瀏覽器完成授權。
4. **看到歌單後，還要配對一次才能在這台電腦播放。** 保持 Lilt 開啟，在電腦版 Spotify 右下角開啟裝置清單，選取「Lilt · 你的電腦名稱」。回到 Lilt 雙擊一首歌，確認聲音從電腦播放。

[Client ID 後台截圖](docs/guide.md#1-取得第一欄的-client-id) · [Soloist API Key 取得圖解](docs/guide.md#2-取得第二欄的-soloist-api-key) · [首次配對圖解](docs/guide.md#4-在-spotify-配對這台電腦) · [常見問題](docs/guide.md#常見問題)

### 常用操作

| 想做什麼 | 怎麼操作 |
| --- | --- |
| 縮小或展開 | 按「設定」左側的小視窗圖示，兩種模式會盡量固定視窗右下角。 |
| 點歌或換歌單 | 一般模式雙擊歌曲，迷你模式單擊。兩者都能按 Enter 播放。迷你模式按 ☰ 切換歌單。 |
| 調整歌曲順序 | 按「播放歌單」旁的排序鍵，或迷你模式的 ⇅。可依標題、藝人、專輯、新增日期或時長排列，再選同一項就會反向。 |
| 切換播放裝置 | 按右下角裝置名稱或螢幕圖示，選擇可用的 Spotify Connect 裝置。 |
| 換顏色或調透明度 | 按齒輪或 Ctrl + 逗號。一般與迷你模式共用外觀與歌曲排序。 |

## English

### First sign-in

1. Extract the **Windows x64** ZIP and run `Lilt.exe`. Install the [.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0) if prompted.
2. Click **複製 Redirect URI**. In the [Spotify Developer Dashboard](https://developer.spotify.com/dashboard), click **Create app**, enter a name and description, add the copied address under **Redirect URIs** and save. Paste the app’s **Client ID** into the first field. Keep the Client Secret private.
3. Use the same Premium account to [generate a personal Soloist API key](https://developer.spotify.com/dashboard/soloist). Paste it into the second field. Wait for **已就緒**, click **登入 Spotify** and authorize in the browser on this PC.
4. **Pair the player once.** Leave Lilt running. Open Spotify on the same computer and choose **Lilt · your computer name** in the device picker. Return to Lilt and double-click a track. Soloist normally remembers this pairing.

[Setup screenshot and troubleshooting in English](docs/guide.md#english)

### Controls

Click the window icon beside **設定** to switch views. Double-click a song in full view or single-click it in mini view. Use ☰ for playlists and ⇅ for track order. Select the same field again to reverse the order. The two views share sorting, colors and opacity. Local sorting leaves your Spotify playlists unchanged.

## 隱私與使用範圍 · Privacy and use

Lilt 是供個人非商業使用的獨立專案，與 Spotify 無隸屬關係。每位使用者需自行取得金鑰。Lilt 會從 [Spotify 官方來源](https://developer.spotify.com/personal/documentation/soloist/reference/downloads-and-updates) 另行取得 Soloist。發布檔不含 Soloist、音樂或帳號資料。

Lilt is an independent, unofficial project for personal, non-commercial use. Each user supplies their own credentials. Soloist is obtained separately from Spotify. Never post your API key, authorization URL or local data folder in an issue.

[資料與解除連結 · Privacy](docs/guide.md#資料與解除連結) · [建置與測試 · Build](docs/build.md) · [Spotify Developer Policy](https://developer.spotify.com/policy) · [問題回報 · Issues](https://github.com/s930170280227-lab/Lilt/issues)

## 致謝 · Acknowledgements

感謝以下專案的作者與貢獻者分享設計與實作，讓 Lilt 在開發時有了具體的參考。

Thank you to the authors and contributors of these projects for sharing their work.

- [Spotifast](https://github.com/crmne/spotifast) — 點歌後立即更新播放列，以及切換裝置後的續播設計。<br>
  Inspired how Lilt updates the playback bar as soon as you select a track and resumes playback after a device switch.
- [spotify-player](https://github.com/aome510/spotify-player) — 將專輯封面載入與播放控制分開處理，並快取最近看過的封面。<br>
  Inspired how Lilt loads and caches album artwork while keeping playback controls responsive.
- [ICP-MS Explorer](https://github.com/s930170280227-lab/icp-ms-explorer) — Lilt 的青綠色按鈕、霧白背景與深藍文字沿用了這個專案的配色。<br>
  Inspired Lilt’s teal buttons, off-white backgrounds and navy text.

也特別感謝 **Spotify** 提供 [Web API](https://developer.spotify.com/personal/documentation/web-api)、[Soloist](https://developer.spotify.com/personal/documentation/soloist)、[Spotify Connect](https://support.spotify.com/tw/article/spotify-connect/) 與開發文件，讓 Lilt 能讀取個人歌單、在電腦上播放音樂，並在裝置間切換播放。

Special thanks to **Spotify** for the Web API, Soloist, Spotify Connect and developer documentation that make playlist access, local playback and device switching possible in Lilt.
