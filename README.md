<h1 align="center"><img src="docs/images/Lilt.png" width="38" height="38" alt=""> Lilt</h1>

<p align="center">
  <strong>在 Windows 桌面聽 Spotify，從完整歌單縮成一條播放列。</strong><br>
  A lightweight Spotify player for Windows with four views, from your full library to a single row.
</p>

<p align="center">
  <strong><a href="https://github.com/s930170280227-lab/Lilt/releases/download/v1.10.0/Lilt-1.10.0-Windows-x64.zip">下載 Windows x64 · Download v1.10.0</a></strong>
  · <a href="https://github.com/s930170280227-lab/Lilt/releases/download/v1.10.0/Lilt-1.10.0-Windows-x64.zip.sha256">SHA-256</a>
  · <a href="docs/guide.md">首次登入圖解</a>
  · <a href="docs/guide.md#english">English guide</a>
  · <a href="docs/security.md">驗證下載檔 · Verify</a>
</p>

## 四種視窗 · Four views

按「設定」旁的視窗圖示，依序切換 **完整視窗 → 迷你清單 → 精簡面板 → 單行播放列**。在單行播放列按最左邊的展開鍵就能回到完整視窗。在切換鍵上按右鍵，可直接選擇任一種視窗。

Click the window icon beside **設定** to cycle through the four views. On the single-row player, use the expand button at the far left to return to the full window. Right-click either switch to choose a view directly.

| 完整視窗 · Full window | 迷你清單 · Mini list |
| :---: | :---: |
| <img src="docs/images/Player.png" width="530" alt="完整視窗，左側選歌單，底部可拖曳進度或切換裝置"> | <img src="docs/images/MiniDark.png" width="295" alt="迷你清單，顯示五首歌曲與播放控制"> |
| 瀏覽音樂庫，雙擊歌曲播放<br>Browse your library and double-click to play | 一次看五首，按一下播放<br>See five tracks and click once to play |
| **精簡面板 · Compact panel** | **單行播放列 · Single-row player** |
| <img src="docs/images/TinyLight.png" width="488" alt="精簡面板，歌名左側可展開歌單，右側有音量及裝置按鈕"> | <img src="docs/images/MicroBar.png" width="280" alt="單行播放列，左側展開，中間顯示曲名和歌手，右側控制播放"> |
| 按 ☰ 展開歌單與歌曲<br>Open ☰ to pick a playlist and a track | 拖曳整列移動，按一下控制播放<br>Drag anywhere to move or click to control playback |

**位置與音波**　Lilt 會記住上次關閉時的視窗與位置。本機播放時，標題列或歌手旁的音波跟著音量起伏。遠端播放或讀不到音量變化時，改用播放動畫。[查看操作圖解](docs/guide.md#播放與外觀)

Lilt restores the last view and position on startup. The wave follows local playback levels and switches to a looping animation for remote playback or a stalled meter. [View controls and setup](docs/guide.md#english)

首次配對後，關掉 Spotify 電腦版也能用 Lilt 播放。想換到手機聽，在完整視窗右下角的 Spotify Connect 選擇裝置即可。

**記憶體用量**　在 1.7.2 的 Windows 11 測量中，Lilt 含 Soloist 的 RAM 中位數為 **180 MiB**，Spotify 電腦版為 **573 MiB**，相差約 69%。兩邊播放狀態未統一。[查看測量方式與數據](docs/memory.md)

## 配色與外觀 · Appearance

按 **Ctrl + 逗號** 開啟外觀。深色與淺色各有六組配色，左圈是背景，右圈是強調色。點一下就能預覽。選「進階調色」可分開調整兩種顏色，按「完成」儲存。[查看配色圖解](docs/guide.md#配色與透明度)

Press **Ctrl + comma** to preview six color pairs per theme. The left circle shows the background and the right shows the accent. Choose **進階調色** to edit either color, then **完成** to save. Light and dark modes remember their colors separately.

## 開始使用 · Quick start

需要 **Spotify Premium** 和 [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/10.0)。介面為繁體中文。

1. 解壓縮後開啟 `Lilt.exe`（綠底圖示上有黑色 L 和三道弧線），依[圖解](docs/guide.md)填入自己的 Client ID 和 Soloist API Key。
2. 按「登入 Spotify」，在瀏覽器完成授權。
3. 保持 Lilt 開啟，在 Spotify 電腦版的[裝置清單](docs/guide.md#4-在-spotify-配對這台電腦)選一次 **Lilt · 你的電腦名稱**。回到 Lilt，雙擊歌曲開始播放。

Requires Spotify Premium and the .NET 10 Desktop Runtime x64. Look for the green icon with a black L and three curved lines. The interface is in Traditional Chinese. [Sign in and pair Lilt once](docs/guide.md#english), then you can close Spotify Desktop.

> [!NOTE]
> Lilt 是非官方個人專案，此版未簽章。可[核對 SHA-256](docs/security.md)或[自行建置](docs/build.md)。<br>
> Unofficial, unsigned build. [Security and privacy](docs/security.md) · [Build from source](docs/build.md)

## 致謝 · Credits

感謝 [Spotifast](https://github.com/crmne/spotifast) 與 [spotify-player](https://github.com/aome510/spotify-player) 分享播放控制與封面快取的做法。配色靈感來自 [ICP-MS Explorer](https://github.com/s930170280227-lab/icp-ms-explorer)。也謝謝 [Spotify](https://developer.spotify.com/personal) 提供 Web API、Soloist 和 Connect。
