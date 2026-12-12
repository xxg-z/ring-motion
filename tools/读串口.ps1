param([string]$Port = "COM3", [int]$Seconds = 8, [int]$Baud = 115200, [string]$Send = "", [switch]$NoFrames)

$sp = New-Object System.IO.Ports.SerialPort
$sp.PortName = $Port
$sp.BaudRate = $Baud
$sp.Parity = [System.IO.Ports.Parity]::None
$sp.DataBits = 8
$sp.StopBits = [System.IO.Ports.StopBits]::One
$sp.ReadTimeout = 500
$sp.Encoding = [System.Text.Encoding]::UTF8
$sp.DtrEnable = $true
$sp.Open()
Start-Sleep -Milliseconds 400
if ($Send -ne "") {
    $sp.Write("$Send" + "`n")
    Write-Output "已发送命令：$Send"
}
$t0 = Get-Date
while (((Get-Date) - $t0).TotalSeconds -lt $Seconds) {
    try {
        $line = $sp.ReadLine()
        if ($NoFrames -and $line.Trim().StartsWith("$([char]36)")) { continue }
        if ($line.Trim().Length -gt 0) {
            "{0,5:0.0}s  {1}" -f ((Get-Date) - $t0).TotalSeconds, $line.Trim()
        }
    } catch { }
}
$sp.Close()
