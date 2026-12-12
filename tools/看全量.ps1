param([int]$Seconds = 30, [string]$Url = "http://127.0.0.1:8124/data")

$t0 = Get-Date
while (((Get-Date) - $t0).TotalSeconds -lt $Seconds) {
    try {
        $d = Invoke-RestMethod -Uri $Url -TimeoutSec 2
        $f  = [double]$d.force
        $bar = "#" * [math]::Round([math]::Min([math]::Abs($f), 1.0) * 20)
        $fl = [int]$d.flags
        $sen = ""
        if ($fl -band 1) { $sen += "环" } else { $sen += "-" }
        if ($fl -band 2) { $sen += "腿" } else { $sen += "-" }
        if ($fl -band 4) { $sen += "心" } else { $sen += "-" }
        if ($fl -band 8) { $sen += "挤" } else { $sen += "-" }
        "挤压 {0,5:0.00} |{1,-20}| pitch {2,5:0.0} yaw {3,6:0.0}  步频 {4,3}  心率 {5,3}  键 {6,2}  传感器 {7}" -f `
            $f, $bar, [double]$d.pitch, [double]$d.yaw, [int]$d.step, [int]$d.hr, [int]$d.btn, $sen
    } catch {
        "读取失败：$($_.Exception.Message)"
    }
    Start-Sleep -Milliseconds 200
}