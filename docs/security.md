# 下載安全與隱私 · Security and privacy

請從[本專案的 Releases](https://github.com/s930170280227-lab/Lilt/releases/latest) 下載。Windows ZIP 只含 `Lilt.exe` 和離線使用說明。你也可以[檢閱原始碼](../Lilt/)或[自行建置](build.md)。

**為什麼 Windows 可能顯示「未知的發行者」？** Lilt 1.10.0 的執行檔沒有[程式碼簽章](https://learn.microsoft.com/windows-hardware/drivers/install/authenticode)，因此 Windows 無法透過簽章核實發行者身分。若來源可疑或安全軟體提出警告，請停止執行並先確認原因。

<details>
<summary><strong>執行前如何核對下載檔？ · Verify the ZIP before opening</strong></summary>

下載 [Windows ZIP](https://github.com/s930170280227-lab/Lilt/releases/download/v1.10.0/Lilt-1.10.0-Windows-x64.zip) 與 [SHA-256 校驗檔](https://github.com/s930170280227-lab/Lilt/releases/download/v1.10.0/Lilt-1.10.0-Windows-x64.zip.sha256)，將兩個檔案放在同一個資料夾。在該資料夾開啟 PowerShell，執行以下三行。

Save both files in the same folder. Open PowerShell there and run these three lines.

```powershell
$zip = 'Lilt-1.10.0-Windows-x64.zip'
$expected = ((Get-Content -LiteralPath "$zip.sha256" -First 1) -split '\s+')[0]
(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -eq $expected
```

`True` 表示 ZIP 與發布的校驗碼相符。若出現 `False` 或錯誤，請先不要執行，重新確認下載來源與版本。校驗碼只能核對檔案內容，無法驗證發布者身分或保證程式無害。[Microsoft 校驗教學](https://learn.microsoft.com/powershell/module/microsoft.powershell.utility/get-filehash)

`True` means the ZIP matches the published checksum. If you see `False` or an error, stop and check the source and version. A matching hash alone cannot authenticate the publisher or guarantee safety.

</details>

| 你可能想知道 | Lilt 如何處理 |
| --- | --- |
| 需要把 Spotify 密碼交給 Lilt 嗎？ | 密碼只在 Spotify 官方網站輸入。Lilt 使用 [OAuth 2.0 與 PKCE](../Lilt/Security/OAuth.cs)，不需要 Client Secret。 |
| Lilt 能做什麼？ | 讀取帳號、歌單、已按讚歌曲與裝置狀態，控制及轉移播放。沒有要求編輯歌單或修改音樂庫的權限。 |
| 音波會錄音嗎？ | Lilt 只讀取本機 Soloist 播放程序在 Windows 的音量峰值，不使用麥克風，不錄製或上傳聲音。 |
| 登入資料存在哪裡？ | 存取憑證只留在記憶體。更新憑證透過 [Windows DPAPI](../Lilt/Security/LocalStore.cs) 以目前使用者身分加密。Soloist 自行管理金鑰、配對與快取。請勿分享 `%LOCALAPPDATA%\Lilt`。 |
| 第一次開啟為什麼還要下載？ | 本機播放需要 Soloist。Lilt [直接向 Spotify 下載](../Lilt/Playback/SoloistInstaller.cs)，啟動前[驗證 Spotify AB 的數位簽章](../Lilt/Playback/Publisher.cs)。驗證失敗就不啟動該引擎。 |
| 如何解除授權？ | 在「設定 → 帳號與播放設定 → 中斷連結」清除本機授權、金鑰、配對和快取，再到 [Spotify 帳號管理](https://www.spotify.com/account/apps/) 移除 App 權限。 |

Lilt 沒有自建帳號伺服器，也沒有加入第三方分析或追蹤。Soloist 的本機控制介面只監聽 `127.0.0.1`，同一台電腦上的其他程式仍可能連線。請勿將該連接埠轉發到外部網路。

**Lilt 1.10.0 is unsigned.** You can [inspect the source](../Lilt/), [build it yourself](build.md) or verify the ZIP above. Lilt checks the Spotify AB signature on the separately downloaded Soloist engine. Sign-in happens in Spotify’s browser flow with PKCE. Lilt requests library and playlist read access plus playback control, with no playlist or library editing rights. Windows DPAPI protects the refresh token for the current user. The wave uses only local Soloist peak levels. Lilt does not record audio or access the microphone. Soloist manages its own key, pairing and cache. Its local control interface can be reached by other programs on the same PC. See [how to disconnect and revoke access](guide.md#english).

Lilt 是供個人非商業使用的獨立專案，與 Spotify 無隸屬關係。每位使用者需自行取得金鑰。Lilt 會從 [Spotify 官方來源](https://developer.spotify.com/personal/documentation/soloist/reference/downloads-and-updates) 另行取得 Soloist。發布檔不含 Soloist、音樂或帳號資料。

Lilt is an independent, unofficial project for personal, non-commercial use. Each user supplies their own credentials. Soloist is obtained separately from Spotify. Never post your API key, authorization URL or local data folder in an issue.

[資料與解除連結 · Privacy](guide.md#資料與解除連結) · [建置與測試 · Build](build.md) · [Spotify Developer Policy](https://developer.spotify.com/policy) · [問題回報 · Issues](https://github.com/s930170280227-lab/Lilt/issues)
