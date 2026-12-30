# Run with both players open on Windows. No network calls or playback commands.
$ErrorActionPreference = 'Stop'
function Get-LiltPlayerProcesses {
    $filter = "Name='Spotify.exe' OR Name='Lilt.exe' OR Name='soloist.exe'"
    $apps = Get-CimInstance Win32_Process -Filter $filter -Property Name,ProcessId,ParentProcessId
    $lilt = @($apps | Where-Object Name -EQ 'Lilt.exe')
    $spotify = @($apps | Where-Object Name -EQ 'Spotify.exe')
    if ($lilt.Count -ne 1 -or !$spotify.Count) { throw 'Open one Lilt instance and Spotify desktop first.' }
    $ids = @($lilt.ProcessId)
    do {
        $children = @($apps | Where-Object {
            $_.Name -eq 'soloist.exe' -and $_.ParentProcessId -in $ids -and $_.ProcessId -notin $ids
        })
        if ($children.Count) { $ids += $children.ProcessId }
    } while ($children.Count)
    if ($ids.Count -lt 2) { throw 'No Soloist engine running under Lilt.' }
    @{ Lilt = $ids; Spotify = @($spotify.ProcessId) }
}

$timer = [Diagnostics.Stopwatch]::StartNew()
$rows = foreach ($n in 0..30) {
    $wait = 2000 * $n - $timer.ElapsedMilliseconds
    if ($wait -gt 0) { Start-Sleep -Milliseconds $wait }
    $groups = Get-LiltPlayerProcesses
    $filter = (($groups.Lilt + $groups.Spotify) | ForEach-Object { "IDProcess=$_" }) -join ' OR '
    $ram = Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter $filter -Property IDProcess,WorkingSetPrivate
    $row = [ordered]@{ Sample = $n + 1; ElapsedMs = $timer.ElapsedMilliseconds }
    foreach ($group in 'Lilt','Spotify') {
        $parts = @($ram | Where-Object { $_.IDProcess -in $groups[$group] })
        if ($parts.Count -ne $groups[$group].Count -or ($parts | Where-Object { !$_.WorkingSetPrivate })) {
            throw 'A process changed while sampling. Let the players settle and try again.'
        }
        $row["${group}Processes"] = $parts.Count
        $row["${group}Bytes"] = [long]($parts | Measure-Object WorkingSetPrivate -Sum).Sum
    }
    [pscustomobject]$row
}
$rows
