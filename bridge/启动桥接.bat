@echo off
chcp 936 >nul
title 健身环传感器桥接
cd /d "%~dp0"
echo 提示：先关掉 Arduino 串口监视器，否则串口被占用。
echo.
if not exist "RingPulseBridge.exe" (
    echo 找不到 RingPulseBridge.exe，请确认它和本 bat 在同一目录。
    pause
    exit /b 1
)
taskkill /IM RingPulseBridge.exe /F >nul 2>&1
RingPulseBridge.exe AUTO 8124
pause