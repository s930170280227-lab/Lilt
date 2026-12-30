# Lilt · 輕量化 Spotify 播放器

**在 Windows 上聽自己的 Spotify 歌單，配對一次後就能關掉 Spotify 電腦版。** Lilt 透過 Spotify Soloist 在本機播放。把迷你視窗放在桌面一角，五首歌一目了然，點一下就能換歌。

Lilt is a lightweight, unofficial Spotify player for Windows. Pair it once, then close the Spotify desktop app. Soloist handles local playback while a five-track mini view keeps your playlists within reach.

**[下載 Windows x64 · Download](https://github.com/s930170280227-lab/Lilt/releases/download/v1.7.2/Lilt-1.7.2-Windows-x64.zip)** · [首次登入圖解](docs/guide.md) · [RAM 實測](#ram-實測) · [下載安全與隱私](#下載安全與隱私--security-and-privacy) · [English](#english) · [版本說明](https://github.com/s930170280227-lab/Lilt/releases/latest)

> 需要 **Spotify Premium**、個人 Client ID 和 Soloist API Key。介面為繁體中文。Windows 可能顯示「未知的發行者」，請先[核對下載檔](#下載安全與隱私--security-and-privacy)。
>
> Requires Spotify Premium and your own credentials. Traditional Chinese interface. This build is unsigned. [Verify your download](#下載安全與隱私--security-and-privacy).

| 一般模式 · Full | 迷你模式 · Mini |
| :---: | :---: |
| <img src="docs/images/Player.png" width="560" alt="從我的歌單選曲、調整進度與音量"> | <img src="docs/images/MiniDark.png" width="285" alt="深色迷你視窗與五首可點選的歌曲"> |

## RAM 實測

這次在同一台 Windows 11 電腦上測量，**Lilt 加上 Soloist 的 RAM 用量比 Spotify 電腦版少約 392.5 MiB（68.5%）**。以下比較的是一分鐘內的私人工作集中位數。

| 播放器 · Player | 程序數 | RAM 中位數 · Median | 取樣範圍 · Range |
| --- | ---: | ---: | ---: |
| **Lilt 1.7.2 + Soloist** | 3 | **180.2 MiB** | 179.6–180.3 MiB |
| Spotify Desktop 1.3.14.3042 | 7 | 572.6 MiB | 570.5–580.2 MiB |

兩個程式同時開啟，每 2 秒取樣一次，共 31 次。比較的是各組程序獨占的實體記憶體。沒有固定相同曲目、播放狀態或視窗大小，結果僅代表這次觀察。若 Spotify 電腦版也開著，兩邊都會占用 RAM。

In this one-minute Windows 11 sample, Lilt including Soloist used **68.5% less private working-set memory** by median. Both apps were open. Track, playback state and window size were not matched. Results will vary.

[測量方式與限制 · Method](docs/memory.md) · [31 筆原始數據 · CSV](docs/ram-1.7.2.csv) · [自行測量 · PowerShell](docs/Measure-Ram.ps1)

## 繁體中文

### Lilt 怎麼保持輕量？

- **把畫面留給歌單。** 以 Windows 原生桌面框架 WPF 製作，直接顯示自己的歌單和已按讚歌曲。介面沒有內嵌瀏覽器，也不載入推薦動態牆。
- **需要時才載入封面。** 封面獨立載入，縮圖快取最多保留最近四張。換歌時可以先看歌名、操作播放鍵。
- **縮到背景後減少查詢。** 一般播放時約每 5 秒同步播放狀態，最小化後約每 13 秒一次。迷你視窗仍可直接選曲，並與一般視窗共用排序、顏色和透明度。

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

### What keeps Lilt small?

Lilt uses WPF for a playlist-focused Windows interface without an embedded browser or recommendation feed. It loads artwork separately, caches up to four recent thumbnails in memory and checks playback less often when minimized. The mini view shares your sorting, colors and opacity with the full player.

### First sign-in

1. Extract the **Windows x64** ZIP and run `Lilt.exe`. Install the [.NET 10 Desktop Runtime for Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0) if prompted.
2. Click **複製 Redirect URI**. In the [Spotify Developer Dashboard](https://developer.spotify.com/dashboard), click **Create app**, enter a name and description, add the copied address under **Redirect URIs** and save. Paste the app’s **Client ID** into the first field. Keep the Client Secret private.
3. Use the same Premium account to [generate a personal Soloist API key](https://developer.spotify.com/dashboard/soloist). Paste it into the second field. Wait for **已就緒**, click **登入 Spotify** and authorize in the browser on this PC.
4. **Pair the player once.** Leave Lilt running. Open Spotify on the same computer and choose **Lilt · your computer name** in the device picker. Return to Lilt and double-click a track. Soloist normally remembers this pairing.

[Setup screenshot and troubleshooting in English](docs/guide.md#english)

### Controls

Click the window icon beside **設定** to switch views. Double-click a song in full view or single-click it in mini view. Use ☰ for playlists and ⇅ for track order. Select the same field again to reverse the order. The two views share sorting, colors and opacity. Local sorting leaves your Spotify playlists unchanged.

## 下載安全與隱私 · Security and privacy

請從[本專案的 Releases](https://github.com/s930170280227-lab/Lilt/releases/latest) 下載。Windows ZIP 只含 `Lilt.exe` 和離線使用說明。你也可以[檢閱原始碼](Lilt/)或[自行建置](docs/build.md)。

**為什麼 Windows 可能顯示「未知的發行者」？** Lilt 1.7.2 的執行檔沒有[程式碼簽章](https://learn.microsoft.com/windows-hardware/drivers/install/authenticode)，因此 Windows 無法透過簽章核實發行者身分。若來源可疑或安全軟體提出警告，請停止執行並先確認原因。

<details>
<summary><strong>執行前如何核對下載檔？ · Verify the ZIP before opening</strong></summary>

下載 [Windows ZIP](https://github.com/s930170280227-lab/Lilt/releases/download/v1.7.2/Lilt-1.7.2-Windows-x64.zip) 與 [SHA-256 校驗檔](https://github.com/s930170280227-lab/Lilt/releases/download/v1.7.2/Lilt-1.7.2-Windows-x64.zip.sha256)，將兩個檔案放在同一個資料夾。在該資料夾開啟 PowerShell，執行以下三行。

Save both files in the same folder. Open PowerShell there and run these three lines.

```powershell
$zip = 'Lilt-1.7.2-Windows-x64.zip'
$expected = ((Get-Content -LiteralPath "$zip.sha256" -First 1) -split '\s+')[0]
(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -eq $expected
```

`True` 表示 ZIP 與發布的校驗碼相符。若出現 `False` 或錯誤，請先不要執行，重新確認下載來源與版本。校驗碼只能核對檔案內容，無法驗證發布者身分或保證程式無害。[Microsoft 校驗教學](https://learn.microsoft.com/powershell/module/microsoft.powershell.utility/get-filehash)

`True` means the ZIP matches the published checksum. If you see `False` or an error, stop and check the source and version. A matching hash alone cannot authenticate the publisher or guarantee safety.

</details>

| 你可能想知道 | Lilt 如何處理 |
| --- | --- |
| 需要把 Spotify 密碼交給 Lilt 嗎？ | 密碼只在 Spotify 官方網站輸入。Lilt 使用 [OAuth 2.0 與 PKCE](Lilt/Security/OAuth.cs)，不需要 Client Secret。 |
| Lilt 能做什麼？ | 讀取帳號、歌單、已按讚歌曲與裝置狀態，控制及轉移播放。沒有要求編輯歌單或修改音樂庫的權限。 |
| 登入資料存在哪裡？ | 存取憑證只留在記憶體。更新憑證透過 [Windows DPAPI](Lilt/Security/LocalStore.cs) 以目前使用者身分加密。Soloist 自行管理金鑰、配對與快取。請勿分享 `%LOCALAPPDATA%\Lilt`。 |
| 第一次開啟為什麼還要下載？ | 本機播放需要 Soloist。Lilt [直接向 Spotify 下載](Lilt/Playback/SoloistInstaller.cs)，啟動前[驗證 Spotify AB 的數位簽章](Lilt/Playback/Publisher.cs)。驗證失敗就不啟動該引擎。 |
| 如何解除授權？ | 在「設定 → 帳號與播放設定 → 中斷連結」清除本機授權、金鑰、配對和快取，再到 [Spotify 帳號管理](https://www.spotify.com/account/apps/) 移除 App 權限。 |

Lilt 沒有自建帳號伺服器，也沒有加入第三方分析或追蹤。Soloist 的本機控制介面只監聽 `127.0.0.1`，同一台電腦上的其他程式仍可能連線。請勿將該連接埠轉發到外部網路。

**Lilt 1.7.2 is unsigned.** You can [inspect the source](Lilt/), [build it yourself](docs/build.md) or verify the ZIP above. Lilt checks the Spotify AB signature on the separately downloaded Soloist engine. Sign-in happens in Spotify’s browser flow with PKCE. Lilt requests library and playlist read access plus playback control, with no playlist or library editing rights. Windows DPAPI protects the refresh token for the current user. Soloist manages its own key, pairing and cache. Its local control interface can be reached by other programs on the same PC. See [how to disconnect and revoke access](docs/guide.md#english).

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
