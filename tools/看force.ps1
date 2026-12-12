param([int]$Seconds = 20, [string]$Url = "http://127.0.0.1:8124/data")

$t0 = Get-Date
while (((Get-Date) - $t0).TotalSeconds -lt $Seconds) {
    try {
        $d = Invoke-RestMethod -Uri $Url -TimeoutSec 2
        $f = [double]$d.force
        $bar = "#" * [math]::Round([math]::Min($f, 1.0) * 30)
        "force {0,5:0.00} |{1,-30}| pitch {2,6:0.0}  roll {3,6:0.0}  src={4}" -f $f, $bar, [double]$d.pitch, [double]$d.roll, $d.source
    } catch {
        "读取失败：$($_.Exception.Message)"
    }
    Start-Sleep -Milliseconds 150
}