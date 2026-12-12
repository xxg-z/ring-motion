# ============================================================
#  编译烧写.ps1 —— 一键编译 / 烧写 RingFitPro
# ------------------------------------------------------------
#  用法（在 PowerShell 里 cd 到本文件夹所在目录）：
#    .\tools\编译烧写.ps1                  # 只编译，不烧
#    .\tools\编译烧写.ps1 -Upload          # 编译并烧到自动找到的串口
#    .\tools\编译烧写.ps1 -Upload -Port COM3
#    .\tools\编译烧写.ps1 -Sketch SelfTest -Upload   # 烧自检固件
# ============================================================
param(
    [switch]$Upload,
    [string]$Port = "",
    [string]$Sketch = "RingFitPro"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$cli  = "D:\ruanjian\ArduinoIDE\resources\app\lib\backend\resources\arduino-cli.exe"
$fqbn = "esp32:esp32:esp32s3"

if (-not (Test-Path $cli)) {
    Write-Host "找不到 arduino-cli：$cli" -ForegroundColor Red
    Write-Host "请确认 Arduino IDE 装在 D:\ruanjian\ArduinoIDE"
    exit 1
}

$sketchDir = Join-Path $root "firmware\$Sketch"
if (-not (Test-Path $sketchDir)) {
    Write-Host "找不到工程：$sketchDir" -ForegroundColor Red
    exit 1
}

# 编译输出必须放在纯英文路径（中文路径会让链接器报 No such file）
$buildDir = Join-Path $env:TEMP "ringfit_build_$Sketch"

Write-Host "==== 编译 $Sketch ====" -ForegroundColor Cyan
& $cli compile --fqbn $fqbn --build-path $buildDir $sketchDir
if ($LASTEXITCODE -ne 0) { Write-Host "编译失败" -ForegroundColor Red; exit 1 }
Write-Host "编译成功" -ForegroundColor Green

if (-not $Upload) {
    Write-Host "（加 -Upload 就会烧写）"
    exit 0
}

# 找串口
if ([string]::IsNullOrEmpty($Port)) {
    $ports = [System.IO.Ports.SerialPort]::GetPortNames()
    if ($ports.Count -eq 0) { Write-Host "没有找到串口，插好 USB 再试" -ForegroundColor Red; exit 1 }
    Write-Host "可用串口：$($ports -join ', ')"
    $Port = $ports | Where-Object { $_ -eq "COM3" } | Select-Object -First 1
    if (-not $Port) { $Port = $ports[0] }
    Write-Host "使用 $Port（如果不是你要的那个，用 -Port COMx 指定）" -ForegroundColor Yellow
}

# 烧写前先把可能占用串口的程序关掉
$busy = Get-Process -ErrorAction SilentlyContinue | Where-Object {
    $_.ProcessName -match "RingPulseBridge|arduino|python|putty"
}
if ($busy) {
    Write-Host "检测到可能占用串口的进程，请先关闭：" -ForegroundColor Yellow
    $busy | Select-Object ProcessName, Id | Format-Table -AutoSize | Out-String | Write-Host
}

Write-Host "==== 烧写到 $Port ====" -ForegroundColor Cyan
& $cli upload -p $Port --fqbn $fqbn --input-dir $buildDir
if ($LASTEXITCODE -ne 0) {
    Write-Host "烧写失败：按住板上 BOOT 键再运行一次" -ForegroundColor Red
    exit 1
}
Write-Host "烧写完成：$Sketch" -ForegroundColor Green
Write-Host "想看输出就运行： .\tools\看数据.ps1 -Port $Port"
