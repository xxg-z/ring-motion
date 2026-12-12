param([int]$Seconds = 300, [string]$Out = "C:\Users\desan\Desktop\健身环硬件\record.csv")
$t0 = Get-Date
$rows = New-Object System.Collections.ArrayList
$line = "t,force,strain,step,btn,hr,yaw,pitch"
[void]$rows.Add($line)
while (((Get-Date) - $t0).TotalSeconds -lt $Seconds) {
    try {
        $d = Invoke-RestMethod -Uri "http://127.0.0.1:8124/data" -TimeoutSec 2
        [void]$rows.Add(("{0:0.00},{1},{2},{3},{4},{5},{6},{7}" -f ((Get-Date)-$t0).TotalSeconds, $d.force, $d.strain, $d.step, $d.btn, $d.hr, $d.yaw, $d.pitch))
    } catch { }
    Start-Sleep -Milliseconds 50
}
[System.IO.File]::WriteAllLines($Out, $rows)
Write-Output ("录完 {0} 行 -> {1}" -f $rows.Count, $Out)