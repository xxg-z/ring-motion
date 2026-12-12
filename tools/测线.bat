@echo off
chcp 936 >nul
title 测线：查 HX711 两根线通不通
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\编译烧写.ps1" -Sketch Hx711Probe -Upload
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\读串口.ps1" -Port COM3 -Seconds 12
pause