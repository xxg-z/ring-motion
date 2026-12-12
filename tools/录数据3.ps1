param([int]$Seconds = 240, [string]$Out = "C:\Users\desan\Desktop\健身环硬件\record3.csv")
$t0 = Get-Date
$rows = New-Object System.Collections.ArrayList
while (((Get-Date) - $t0).TotalSeconds -lt $Seconds) {
    try {
        $d = Invoke-RestMethod -Uri "http://127.0.0.1:8124/data" -TimeoutSec 2
        $p = ($d.raw -split ",")
        $legmag = if ($p.Count -ge 11) { [double]$p[10] } else { 0 }
        [void]$rows.Add(("{0:0.00},{1},{2},{3},{4},{5},{6},{7},{8}" -f ((Get-Date)-$t0).TotalSeconds, $d.force, $d.strain, $d.step, $d.btn, $legmag, $d.yaw, $d.hr, $d.flags))
    } catch { }
    Start-Sleep -Milliseconds 60
}
[System.IO.File]::WriteAllLines($Out, $rows)
Write-Output "done $($rows.Count)"