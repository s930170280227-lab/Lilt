# Lilt

Windows 上的輕量化 Spotify 播放器。迷你視窗一次顯示五首歌，點一下就能換歌。

A lightweight Spotify player for Windows with a five-track mini view and Spotify Connect.

**[下載 Windows x64 · Download](https://github.com/s930170280227-lab/Lilt/releases/download/v1.7.2/Lilt-1.7.2-Windows-x64.zip)** · [首次登入與配對](docs/guide.md) · [English guide](docs/guide.md#english) · [下載驗證與隱私 · Security](docs/security.md)

| 一般模式 · Full | 迷你模式 · Mini |
| :---: | :---: |
| <img src="docs/images/Player.png" width="560" alt="一般模式的歌單、歌曲和播放控制列"> | <img src="docs/images/MiniDark.png" width="285" alt="深色迷你模式的五首歌曲和播放按鈕"> |

兩種模式共用排序、配色和透明度。首次配對後，關掉 Spotify 電腦版也能用 Lilt 播放。

**RAM**　[Windows 11 單次實測](docs/memory.md)的中位數為 **180 MiB**（Lilt 含 Soloist）與 **573 MiB**（Spotify 電腦版）。這次相差約 69%，兩邊播放狀態未統一。

## 開始使用 · Quick start

需要 **Spotify Premium** 和 [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/10.0)。解壓縮後執行 `Lilt.exe`，依[圖解](docs/guide.md)填入自己的 Client ID 與 Soloist API Key。登入後，在 Spotify 電腦版的裝置清單選一次 **Lilt · 你的電腦名稱**。

Requires Spotify Premium and the .NET 10 Desktop Runtime x64. Extract the ZIP, run `Lilt.exe` and follow the [pairing guide](docs/guide.md#english). The interface is in Traditional Chinese.

Lilt 是非官方個人專案。此版未簽章，可[驗證下載檔](docs/security.md)或[自行建置](docs/build.md)。<br>
Unofficial, unsigned build for personal use. [Verify the ZIP](docs/security.md) · [Build from source](docs/build.md)

## 致謝 · Credits

感謝 [Spotifast](https://github.com/crmne/spotifast) 與 [spotify-player](https://github.com/aome510/spotify-player) 分享播放控制與封面快取的做法。配色靈感來自 [ICP-MS Explorer](https://github.com/s930170280227-lab/icp-ms-explorer)。也謝謝 [Spotify](https://developer.spotify.com/personal) 提供 Web API、Soloist 和 Connect。
