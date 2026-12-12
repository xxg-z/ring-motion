# ============================================================
#  看数据.ps1 —— 直接读串口，把健身环的 $ 帧翻译成人话
# ------------------------------------------------------------
#  用法：
#    .\tools\看数据.ps1                     # COM3，持续看
#    .\tools\看数据.ps1 -Port COM5
#    .\tools\看数据.ps1 -Command "c"        # 发一条命令（标定应变片）后继续看
#    .\tools\看数据.ps1 -Seconds 10         # 看 10 秒自动退出
#
#  注意：这个脚本和桥接程序抢同一个串口，不能同时开。
# ============================================================
param(
    [string]$Port = "COM3",
    [string]$Command = "",
    [int]$Seconds = 0,
    [int]$Baud = 115200
)

$ErrorActionPreference = "Stop"

Write-Host "打开 $Port @ $Baud ..." -ForegroundColor Cyan
$sp = New-Object System.IO.Ports.SerialPort
$sp.PortName = $Port
$sp.BaudRate = $Baud
$sp.Parity = [System.IO.Ports.Parity]::None
$sp.DataBits = 8
$sp.StopBits = [System.IO.Ports.StopBits]::One
$sp.ReadTimeout = 500
$sp.NewLine = "`n"
$sp.Encoding = [System.Text.Encoding]::UTF8   # 固件输出是 UTF-8，不设会中文乱码
$sp.DtrEnable = $true
$sp.Open()
Start-Sleep -Milliseconds 300

if ($Command -ne "") {
    $sp.Write("$Command`n")
    Write-Host "已发送命令：$Command" -ForegroundColor Yellow
}

$t0 = Get-Date
$frames = 0
$lastSeq = -1
$lost = 0

try {
    while ($true) {
        if ($Seconds -gt 0 -and ((Get-Date) - $t0).TotalSeconds -ge $Seconds) { break }
        try {
            $line = $sp.ReadLine().Trim()
        } catch {
            continue
        }
        if ($line.Length -eq 0) { continue }

        if ($line.StartsWith("`$")) {
            $p = $line.Substring(1).Split(",")
            $frames++
            $seq = [int]$p[0]
            if ($lastSeq -ge 0 -and $seq -ne ($lastSeq + 1)) { $lost += [Math]::Max(0, $seq - $lastSeq - 1) }
            $lastSeq = $seq

            $deform = [double]$p[1]
            $pitch  = [double]$p[2]
            $yaw    = [double]$p[4]
            $strain = if ($p.Length -gt 5) { $p[5] } else { "-" }
            $step   = if ($p.Length -gt 6) { [int]$p[6] } else { 0 }
            $hr     = if ($p.Length -gt 7) { [int]$p[7] } else { 0 }
            $btn    = if ($p.Length -gt 8) { [int]$p[8] } else { 0 }
            $flags  = if ($p.Length -gt 9) { [int]$p[9] } else { 0 }

            $bar = "#" * [Math]::Min(20, [int]([Math]::Abs($deform) * 20))
            $btnText = ""
            if ($btn -band 1) { $btnText += "A" }
            if ($btn -band 2) { $btnText += "B" }
            $hrColor = "Gray"
            if ($flags -band 0x40) { $hrColor = "Red" }
            elseif ($flags -band 0x20) { $hrColor = "Yellow" }
            elseif ($flags -band 0x10) { $hrColor = "Green" }

            Write-Host ("[{0}] deform {1,6:0.000} {2,-20} pitch {3,7:0.0} yaw {4,7:0.0} strain {5,9} step {6,3} btn {7,-3}" -f `
                $seq, $deform, $bar, $pitch, $yaw, $strain, $step, $btnText) -NoNewline
            Write-Host (" hr {0,3}" -f $hr) -ForegroundColor $hrColor
        } else {
            Write-Host $line -ForegroundColor DarkGray
        }
    }
}
finally {
    $sp.Close()
    $sp.Dispose()
    Write-Host ""
    Write-Host "共 $frames 帧，丢 $lost 帧" -ForegroundColor Cyan
}
