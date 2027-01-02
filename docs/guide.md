# Lilt 1.10.0 使用說明

[首次登入](#首次登入) · [播放與外觀](#播放與外觀) · [常見問題](#常見問題) · [資料與解除連結](#資料與解除連結) · [English](#english)

## 首次登入

準備一台 Windows x64 電腦、電腦版 Spotify 和自己的 **Spotify Premium** 帳號。請在同一台電腦操作，開發者後台、瀏覽器授權、Soloist 金鑰和 Spotify 桌面程式都用同一個帳號。

解壓縮下載的 ZIP，雙擊 `Lilt.exe`（綠底圖示上有黑色 L 和三道弧線）。如果提示缺少 .NET，請在 [Microsoft 下載頁](https://dotnet.microsoft.com/zh-tw/download/dotnet/10.0) 找到 **.NET Desktop Runtime 10**，安裝 Windows **x64** 版本，再重開 Lilt。

![Lilt 連結畫面。第一欄填 Client ID，第二欄填 Soloist API Key。左邊唱盤下方是配對時要找的裝置名稱。](images/Setup.png)

圖中的電腦叫做 Studio，所以稍後要在 Spotify 選的裝置是 **Lilt · Studio**。請以自己畫面中唱盤下方的名稱為準。

### 1. 取得第一欄的 Client ID

以下三張截圖取自 [Spotify 官方開發者文件](https://developer.spotify.com/personal/documentation/web-api/concepts/apps)。後台版面可能稍有不同。**圖中的網址和 Client ID 都是範例，請勿照抄。**

#### A. 建立個人應用程式

在 Lilt 按 **複製 Redirect URI**，看到「已複製 Redirect URI」後，按旁邊的 **開發者後台 ↗**。登入 [Spotify Developer Dashboard](https://developer.spotify.com/dashboard)，按 **Create app**。若已經為 Lilt 建立過 App，直接打開該 App，從下方 B 開始。

| 後台欄位 | 填寫範例 |
| --- | --- |
| App name | My Lilt Player |
| App description | A desktop player for my personal playlists. |
| Website | 可留空。 |
| Redirect URI | 貼上剛才從 Lilt 複製的完整網址。若旁邊有 **Add**，按一下將網址加入清單。 |
| Which API/SDKs are you planning to use? | 若有這一欄，勾選 **Web API**。 |

**請用這一行取代圖中的範例網址**，保留結尾的 `/callback`。

```text
http://127.0.0.1:43829/callback
```

![Spotify 建立 App 表單。Redirect URI 在 Website 下方，Web API 在選項左上角，Save 在左下角。](images/SpotifyCreateApp.png)

確認網址正確後，閱讀條款與設計規範。若同意，勾選最下方的核取方塊，再按左下角 **Save**。

#### B. 打開應用程式設定

儲存後，如果總覽直接顯示 **Client ID**，就可以複製。若看到下圖的 **Home** 頁面，按右上角的 **Settings**。畫面中央顯示「No data」也可以繼續。

![Spotify App 總覽。Settings 按鈕在右上角。](images/SpotifyAppHome.png)

#### C. 複製自己的 Client ID

在 **Basic Information** 第一個區塊找到 **Client ID**，按字串右側的複製圖示，貼回 Lilt 的第一欄。**不用按 View client secret**。第二欄需要的是下一步另外取得的 Soloist API Key。

![Spotify 設定頁。最上方的 Client ID 旁有複製圖示，下方 Redirect URIs 可核對網址，左下角有 Edit。](images/SpotifyAppSettings.png)

**已經有 App 的人**，請檢查 **Redirect URIs** 是否列出 `http://127.0.0.1:43829/callback`。若沒有，按左下角 **Edit**，或新版介面 **App details** 旁的 **Edit**，新增上述網址並儲存。圖中的 `localhost` 範例不適用於 Lilt。

### 2. 取得第二欄的 Soloist API Key

在 Lilt 第二欄旁按 **取得金鑰 ↗**，或直接開啟 [Spotify Soloist API Key](https://developer.spotify.com/dashboard/soloist)。使用剛才建立 App 的同一個 Premium 帳號登入。以下為手機版畫面，在電腦上找相同的按鈕即可。

| ① 閱讀 Spotify 條款 | ② 建立個人金鑰 |
| :---: | :---: |
| <img src="images/SoloistTerms.png" width="275" alt="Spotify Terms 視窗中有條款核取方塊，下方是紫色 Accept 按鈕"> | <img src="images/SoloistGenerate.png" width="275" alt="Spotify Soloist API Key 頁面，Your API key 區塊中的紫色 Generate API Key 按鈕"> |
| 若出現條款，閱讀並同意後，勾選方框再按 **Accept**。 | 在 **Your API key** 區塊按 **Generate API Key**。 |

**③ 複製並貼回 Lilt**　金鑰出現後，按金鑰下方的 **Copy**，回到 Lilt，點第二欄 **Soloist API Key**，按 Ctrl + V。若進入頁面時已看到自己的金鑰，直接按 **Copy** 即可。**Rotate API Key** 會更換金鑰，只要複製時請勿點選。

金鑰只供本人使用，請勿貼到 GitHub、聊天室或截圖中。確認 Lilt 兩個欄位下方的 **Soloist** 顯示「已就緒」，就能進行下一步。首次開啟時，Lilt 會從 Spotify 下載本機播放程式並驗證簽章。

截圖出處為 [Zabriskije 在 Volumio 社群分享的 Spotify 操作畫面](https://community.volumio.com/t/spotify-on-volumio-soloist-is-now-the-recommended-plugin/78369)。使用 Lilt 無須安裝 Volumio。另可參閱 [Spotify 官方 Soloist 入門指南](https://developer.spotify.com/personal/documentation/soloist/tutorials/getting-started)。

如果下載失敗，展開 **Soloist**，按 **重試**。也可以從 [Spotify 官方下載頁](https://developer.spotify.com/personal/documentation/soloist/reference/downloads-and-updates) 選 **x86_64 Windows**，解壓縮後按 **手動選取**，指定 `soloist.exe`。若要自行管理版本，可取消勾選「自動下載與更新」。

### 3. 在瀏覽器授權

按 **登入 Spotify**。Lilt 會先啟動 Soloist，接著開啟瀏覽器。只在 Spotify 官方登入頁輸入 Spotify 密碼。確認帳號和應用程式名稱，閱讀歌單、音樂庫和播放控制等權限後，再選擇是否同意。

當瀏覽器顯示「已收到授權回應，請回到 Lilt 確認登入結果」，回到 Lilt。看到「我的歌單」代表帳號已連結。**如果此時能看歌單卻無法在本機播放，請接著做第 4 步。**

### 4. 在 Spotify 配對這台電腦

看到歌單後，保持 Lilt 開啟，切到 **Spotify 電腦版**。請在 Spotify 裡完成以下兩步。

**① 開啟裝置清單**　按右下角播放列中、音量喇叭左側的裝置圖示。畫面會展開 **Connect** 面板。

**② 選取 Lilt**　點選名稱以 **Lilt ·** 開頭的那一列。圖中的電腦名叫 Studio，所以要選 **Lilt · Studio**。請對照你在 Lilt 登入畫面唱盤下方看到的名稱。選「這部電腦」會讓 Spotify 桌面程式播放，無法完成 Lilt 配對。

<p align="center">
  <img src="images/SpotifyConnect.png" width="420" alt="Spotify 電腦版配對示意圖。① 點音量左側的裝置按鈕，② 在 Connect 選擇 Lilt · Studio。">
</p>

*配對示意圖取材自 [Sidify 的 Spotify 電腦版截圖](https://www.sidify.de/guide/spotify-jam-starten-beitreten-fehlerbehebung.html)，經 AI 改為繁體中文、加入範例裝置名稱與操作標記。實際版面可能因版本而異。*

**確認配對**　回到 Lilt，打開「已按讚的歌曲」或自己的歌單，雙擊一首可播放的歌曲。確認右下角顯示 Lilt，聲音從這台電腦播出。若清單裡找不到 Lilt，請看[常見問題](#常見問題)。

配對成功後，Soloist 通常會記住這台電腦。下次直接開 Lilt 即可，不必一直開著 Spotify 桌面程式。

## 播放與外觀

按「設定」旁的視窗圖示，依序切換 **完整視窗 → 迷你清單 → 精簡面板 → 單行播放列**。再按單行播放列最左邊的展開鍵，就會回到完整視窗。想直接切換時，在同一顆按鈕上按右鍵。

<p align="center"><img src="images/Modes.png" width="158" alt="右鍵選擇四種視窗，勾號代表目前的視窗"></p>

**位置與重開**　切換大小時，視窗會盡量固定在原本的右下角。正常關閉後，Lilt 會記住最後選擇的視窗和位置。第一次升級請先把視窗拖到想要的地方，再關閉一次。若原本的螢幕已拔除，視窗會移回可見範圍。需要登入時會先顯示完整設定畫面，連線成功後再回到原本的視窗。

### 單行播放列怎麼移動？

<p align="center"><img src="images/MicroBar.png" width="280" alt="最左邊為展開鍵，右側依序為上一首、播放或暫停、下一首"></p>

- 按住歌名、音波或按鈕拖曳就能移動整列。按一下右側的按鈕可切換歌曲、播放或暫停。
- 要換歌單、調音量或切換裝置，先按最左邊的展開鍵，或在上面按右鍵選「精簡面板」。調整外觀可直接按 Ctrl + 逗號。
- 本機播放時，歌手旁的音波跟著 Soloist 輸出的音量起伏。其他視窗的音波在左上角。遠端播放或音量表持續沒有變化時會改用循環動畫，訊號恢復後再跟隨音量。暫停時音波會靜止。提示出現時，將滑鼠移到 ⓘ 即可閱讀。

### 迷你清單怎麼換歌單？

| 迷你清單 | 按 ☰ 切換歌單 |
| :---: | :---: |
| <img src="images/MiniDark.png" width="365" alt="五首歌、播放鍵、音量與播放裝置"> | <img src="images/MiniLibrary.png" width="365" alt="已按讚的歌曲與我的歌單選單"> |

### 精簡面板怎麼選歌？

<p align="center"><img src="images/TinyLight.png" width="488" alt="精簡面板，歌名左側是三條線按鈕"><br><img src="images/TinyLibrary.png" width="488" alt="左欄選歌單，右欄點歌，音波標出正在播放的歌曲"></p>

1. 按歌名左側的 **☰**，展開歌單和歌曲。若視窗靠近螢幕底部，面板會優先利用上方空間。
2. 在左欄選「已按讚的歌曲」或你的歌單。右欄可以用滾輪往下找，停在歌名上可查看全名。音波代表正在播放，滑鼠移到其他可播放歌曲時會看到 ▶。
3. 點一下右欄的歌曲開始播放，面板會自動收起。只想瀏覽時，按 Esc 或點面板外即可關閉。

**查看狀態訊息**　播放、連線或更新有提示時，標題列的 Lilt 旁會出現 ⓘ。將滑鼠移到圖示上即可閱讀完整訊息。訊息出現或消失時，播放列和已展開的歌單都會留在原位。

<p align="center"><img src="images/TinyNotice.png" width="488" alt="深色精簡面板，Lilt 旁出現資訊圖示，播放列維持原位"></p>

### 播放和排序

- **播放**　完整視窗雙擊歌曲。迷你清單預設顯示五首，按 ☰ 換歌單。迷你清單和精簡面板都能單擊歌曲播放，也可以選取後按 Enter。底部可切換順序、歌單循環和隨機播放。
- **[歌曲排序](images/MiniTrackOrder.png)**　完整視窗按「播放歌單」旁的排序鍵，迷你清單按 ☰ 旁的 ⇅，精簡面板按右欄上方的 ⇅。預設按新增日期由新到舊，再選同一欄可反向。重新點歌後，接下來的歌曲會依新順序播放。Spotify 上的歌單順序不會改變。
- **音量與裝置**　在完整視窗、迷你清單或精簡面板，按右下角的喇叭可調整音量，旁邊的裝置選單可以切換手機與電腦。部分手機需用實體音量鍵。
- **離開帳號設定**　按「返回播放器」或 Esc 即可返回，不會重啟播放器。

### 配色與透明度

按 **Ctrl + 逗號** 或點齒輪開啟「外觀」。四種視窗共用外觀設定，深色和淺色各自記住配色。

| 配色組合 | 進階調色 |
| :---: | :---: |
| <img src="images/DarkColors.png" width="302" alt="左圈是背景，右圈是強調色，勾號表示目前選擇"> | <img src="images/AdvancedColors.png" width="302" alt="分開調整背景顏色和主題強調色，按鉛筆可輸入色碼"> |

1. **選配色**　每種模式都有六組。左圈是背景，右圈是強調色。點一下就能預覽，勾號會移到目前選擇。深色預設為炭灰底配薄荷綠，強調色用於播放鍵、音波和正在播放的歌曲。
2. **自己調色**　點「進階調色」，分別調整背景和強調色。按「＋」開啟 Windows 選色器，或按鉛筆輸入六位十六進位色碼。「返回組合」會保留修改，按「完成」儲存並關閉。
3. **調透明度**　預設 0% 時毛玻璃效果最明顯。拉到 100% 時，面板之間會透出桌面，標題列仍維持不透明。按「還原預設」會重設目前模式的配色和色票，並將共用透明度設回 0%。

## 常見問題

| 遇到的情況 | 建議處理方式 |
| --- | --- |
| Invalid redirect URI | 回到建立 Client ID 的同一個 App，把上面的網址加進 Redirect URIs 並儲存。保留 `http`、`127.0.0.1`、`43829` 和 `/callback`，結尾不要加斜線。 |
| 瀏覽器沒回到 Lilt，或顯示連線失敗 | 保持 Lilt 開啟，在同一台電腦的瀏覽器操作。授權等候時間為 4 分鐘。若逾時，請重新按「登入 Spotify」，不要重新整理舊的回呼頁面。 |
| Spotify 找不到 Lilt | 確認 Soloist 已啟動，Spotify 登入相同帳號。若跨裝置配對，請接上同一個區域網路，確認允許私人網路的裝置探索。先在 Spotify 的裝置清單找 Lilt。 |
| 看得到歌單，顯示「Soloist 尚未配對」 | 完成上方第 4 步。重新做瀏覽器授權無法代替裝置配對。 |
| 手機顯示「無法使用」或無法切換 | 先在手機開啟 Spotify，確認兩端帳號及網路。在官方 App 也無法切換時，參考 [Spotify Connect 疑難排解](https://support.spotify.com/tw/article/spotify-connect/)。實際能否轉移由 Spotify 和目標裝置決定。 |
| 曾經登入，現在提示授權失效 | 開啟「設定 → 帳號與播放設定 → 重新授權」。已儲存的 Soloist 金鑰可留空沿用。若已更換金鑰，請填入新金鑰並儲存重啟。 |
| 想換帳號 | 先中斷連結，再用新帳號重新設定兩個欄位、授權和配對。 |

## 資料與解除連結

Lilt 向 Spotify 讀取帳號、個人歌單、已按讚歌曲、封面、播放狀態及可用裝置，並將播放操作送到 Spotify。專案沒有自建帳號伺服器、分析或追蹤服務。Spotify 與 Soloist 依其服務規範運作。

設定存放在 `%LOCALAPPDATA%\Lilt`。更新憑證使用 Windows DPAPI 保護，金鑰、配對及音訊快取由 Soloist 管理。裝置名稱預設包含 Windows 電腦名稱，可能出現在同網路的裝置清單。請勿公開資料夾內容、金鑰或瀏覽器授權網址。

在 **設定 → 帳號與播放設定 → 中斷連結** 確認後，Lilt 會停止本機引擎，移除本機授權、金鑰、配對與快取，保留外觀設定。如需撤銷 Spotify 端的授權，請到 [Spotify 應用程式管理](https://www.spotify.com/account/apps/) 移除你建立的 App。若金鑰外洩，請在後台更換。

## English

![Sign-in screen with empty Client ID and Soloist API Key fields](images/Setup.png)

1. Extract the Windows ZIP and run `Lilt.exe` (green icon with a black L and three curved lines). Install the [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/10.0) if prompted. Use the same Premium account throughout.
2. Click **複製 Redirect URI**. In the [Developer Dashboard](https://developer.spotify.com/dashboard), choose **Create app**, add a name and description, and register `http://127.0.0.1:43829/callback` under **Redirect URIs**. Choose Web API if asked. Review the terms and save. If the overview does not show your **Client ID**, open **Settings → Basic Information**. Copy your own ID into the first field. Lilt does not use your Client Secret.
3. Click **取得金鑰** to open [Spotify Soloist API Key](https://developer.spotify.com/dashboard/soloist). If prompted, [review the terms](images/SoloistTerms.png) and click **Accept** if you agree. Under **Your API key**, click [Generate API Key](images/SoloistGenerate.png). If a key is already present, simply click **Copy** below it. Paste the key into Lilt’s second field and wait for **已就緒**. If the download fails, expand Soloist and click **重試** to retry or **手動選取** to select `soloist.exe` from the extracted [official Windows x64 archive](https://developer.spotify.com/personal/documentation/soloist/reference/downloads-and-updates).
4. Click **登入 Spotify**. Review and approve the permissions in your browser on this PC within four minutes. If Spotify rejects the redirect URI, check the port and path above, including the absence of a trailing slash.
5. Once playlists appear, keep Lilt open and switch to the Spotify desktop app. Follow the [illustrated pairing steps](images/SpotifyConnect.png). Click **①** the devices icon just left of the volume control, then **②** the name shown under the turntable on the Lilt login screen, such as **Lilt · Studio**. “This computer” selects Spotify’s desktop player. If Lilt is missing, check the account and local network. Double-click a track in Lilt to test playback.

### Switching views and playing a track

Click the window icon next to **設定** to cycle through the views. Right-click the same button to choose directly. In the single-row player, use the expand button on the far left.

- **完整視窗 · Full window** — Double-click a track, or select one and press Enter.
- **迷你清單 · Mini list** — Scroll the five-track list and click once to play. Use ☰ to change playlists.
- **精簡面板 · Compact panel** — Open ☰, choose a playlist on the left and click a track on the right. Use ⇅ to sort. Press Esc or click outside to dismiss the panel. Hover over ⓘ to read a message.
- **單行播放列 · Single-row player** — Drag anywhere, including the controls, to move the player. A click operates the button. Click the leftmost button to return to the full window. Switch to a larger view to change volume, device or playlist.

Lilt reopens in the last view and position. After upgrading, move the window and close it once to save the position. If a screen is disconnected, Lilt moves the window back into view. Signing in temporarily opens the full setup window.

The wave beside Lilt or the artist follows local Soloist output levels. Remote playback or an unchanging meter uses a looping animation until the signal returns. Pausing stops the wave. Lilt reads levels only and does not record audio or use the microphone.

Press **Ctrl + comma** in any view to open [Appearance](#配色與透明度). Light and dark modes each remember a separate color pair. Select one of six pairs to preview it. The left circle shows the background and the right shows the accent used for the play button, wave and playing track.

Choose **進階調色** to edit the colors separately. Use **＋** for the Windows color picker or the pencil to enter a six-digit hex code. Select **完成** to save. Transparency is shared across themes. At 100% the desktop shows through the gaps between panels. **還原預設** resets the current theme’s colors and swatches and returns transparency to 0%.

**Dashboard screenshots** · [Create app](images/SpotifyCreateApp.png) → [Open Settings](images/SpotifyAppHome.png) → [Copy Client ID](images/SpotifyAppSettings.png). Spotify’s screenshots show sample values. Use the Lilt redirect URI above and your own Client ID.

Lilt reads your profile, playlists, liked tracks, artwork, devices and playback state to display your library and control playback. It has no project-operated backend or analytics. Windows protects the refresh token with DPAPI. Soloist manages the key, pairing and cache. Keep the local data folder private. Choose **設定 → 帳號與播放設定 → 中斷連結** to disconnect and clear the local session and Soloist data. You can also [revoke access on Spotify](https://www.spotify.com/account/apps/).

[Spotify App setup](https://developer.spotify.com/personal/documentation/web-api/concepts/apps) · [Soloist authentication](https://developer.spotify.com/personal/documentation/soloist/concepts/authentication) · [Spotify Developer Terms](https://developer.spotify.com/terms)
