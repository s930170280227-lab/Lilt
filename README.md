<h1 align="center"><img src="docs/images/Lilt.png" width="38" height="38" alt=""> Lilt</h1>

<p align="center">
  <strong>在 Windows 桌面聽 Spotify，從完整歌單縮成一條播放列。</strong><br>
  A lightweight Spotify player for Windows. Browse your library, keep five songs in view, or use a single playback bar.
</p>

<p align="center">
  <strong><a href="https://github.com/s930170280227-lab/Lilt/releases/download/v1.8.5/Lilt-1.8.5-Windows-x64.zip">下載 Windows x64 · Download v1.8.5</a></strong>
  · <a href="https://github.com/s930170280227-lab/Lilt/releases/download/v1.8.5/Lilt-1.8.5-Windows-x64.zip.sha256">SHA-256</a>
  · <a href="docs/guide.md">首次登入圖解</a>
  · <a href="docs/guide.md#english">English guide</a>
  · <a href="docs/security.md">驗證下載檔 · Verify</a>
</p>

| 一般模式 · Full | 迷你模式 · Mini |
| :---: | :---: |
| <img src="docs/images/Player.png" width="560" alt="一般模式，左側選歌單，底部可拖曳播放進度或切換裝置"> | <img src="docs/images/MiniDark.png" width="285" alt="迷你模式，顯示五首歌的歌名、歌手與播放控制"> |

### 一顆按鈕，三種視窗 · Three views, one button

按「設定」左邊的小視窗圖示，依序切換 **一般 → 迷你 → 超迷你 → 一般**。也可以在同一顆按鈕上按右鍵，直接選擇模式。三種模式都用柔焦色塊襯出毛玻璃質感。歌單、選取的歌曲與播放鍵各有一層陰影。切換時保留播放、排序和配色。下次開啟 Lilt 時，播放器會回到上次選的模式。

<p align="center"><img src="docs/images/TinyLight.png" width="488" alt="超迷你模式，左側顯示藍色公路和歌手季晴，右側可調音量和切換裝置"></p>

**超迷你模式**　按左側 ☰，在左欄挑歌單、右欄點歌。播放後面板自動收起。狀態訊息會顯示在 Lilt 旁的 ⓘ，移上滑鼠即可閱讀。[查看選歌畫面](docs/guide.md#播放與外觀)

Click the window icon beside **設定** to cycle through Full, Mini and the compact bar. Right-click it to jump to any view. All three views use a frosted glass background. Soft shadows lift the playlist, active row and playback buttons above it. Lilt remembers your last view when you reopen it. In the bar, open **☰**, choose a playlist on the left and click a track on the right. Hover over ⓘ beside Lilt to read status messages without resizing the bar.

首次配對後，關掉 Spotify 電腦版也能用 Lilt 播放。想換到手機聽，從右下角的 Spotify Connect 選擇裝置即可。

**記憶體用量**　在 1.7.2 的 Windows 11 測量中，Lilt 含 Soloist 的 RAM 中位數為 **180 MiB**，Spotify 電腦版為 **573 MiB**，相差約 69%。兩邊播放狀態未統一。[查看測量方式與數據](docs/memory.md)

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
