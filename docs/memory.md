# Lilt 1.7.2 · Windows 記憶體測量

[原始記錄](ram-1.7.2.csv) · [PowerShell 取樣程式](Measure-Ram.ps1) · [English](#english)

在一台 Windows 11 家用版電腦上，同時開啟 Lilt 1.7.2.0 和 Spotify 電腦版 1.3.14.3042。開始測量時，Lilt 已開啟約 156 秒，Spotify 約 53 秒。每隔 2 秒讀取一次，共 31 組。取樣程式只讀取本機程序及效能計數器，沒有登入、讀取歌名或下達播放指令。

| 每次取樣加總的範圍 | 最小值 | 中位數 | 最大值 |
| --- | ---: | ---: | ---: |
| 1 個 Lilt.exe 和 2 個由它啟動的 soloist.exe | 179.6 MiB | 180.2 MiB | 180.3 MiB |
| 7 個 Spotify.exe | 570.5 MiB | 572.6 MiB | 580.2 MiB |

### 這個數字代表什麼？

[Windows 工作集](https://learn.microsoft.com/windows/win32/memory/working-set)指目前位於實體記憶體中的可分頁記憶體。這裡使用 `Win32_PerfFormattedData_PerfProc_Process.WorkingSetPrivate`，只加總各程序獨占的部分，排除共用頁面及獨立的 SpotifyLauncher。資料不含 GPU 記憶體、磁碟快取大小或其他系統服務。

每列先加總各組位元組數，再對兩組各自取中位數。1 MiB 等於 1,048,576 位元組。以未四捨五入的中位數計算，差距為 392.47 MiB，相對於 Spotify 約少 68.54%。

**這是一次同機觀察。** 兩邊的啟動時間、曲目、播放狀態、視窗大小與快取狀態沒有統一。它無法預測每台電腦的播放尖峰，也不代表關掉某個程式一定能釋放同等容量。若想比較自己的使用情境，例如兩邊都暫停並顯示相同歌單，可以按照下方步驟重測。

### 在自己的電腦上測量

先開啟兩個播放器，確認 Lilt 的 Soloist 已啟動，待畫面載入穩定後，從原始碼根目錄執行。取樣約一分鐘。

```powershell
$rows = .\docs\Measure-Ram.ps1
$lilt = ($rows.LiltBytes | Sort-Object)[15] / 1MB
$spotify = ($rows.SpotifyBytes | Sort-Object)[15] / 1MB
[pscustomobject]@{
    LiltMiB = [math]::Round($lilt, 1)
    SpotifyMiB = [math]::Round($spotify, 1)
    DifferenceMiB = [math]::Round($spotify - $lilt, 1)
    PercentLower = [math]::Round(100 * (1 - $lilt / $spotify), 1)
}
```

若從 CSV 重算，請先將兩個 Bytes 欄位轉為數值再排序。負的百分比代表該次 Lilt 的用量較高。

## English

Both players were open on the same Windows 11 Home PC. Lilt had been running for about 156 seconds and Spotify for about 53 seconds. The script sampled private working sets every two seconds for one minute. Each sample sums Lilt and its Soloist descendants separately from all Spotify.exe processes, excluding the standalone launcher. The CSV contains elapsed time, process counts and totals in bytes.

The difference is the Spotify median minus the Lilt median, divided by the Spotify median for the percentage. Statistics use unrounded values. This snapshot does not control for track, playback state, window size, warm-up time or cache contents. It does not establish a guaranteed saving or a peak during playback. To repeat it, open both players, let them settle and run the PowerShell example above from the repository root.
