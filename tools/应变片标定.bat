@echo off
chcp 936 >nul
title 应变片正式标定（手离开 -> 挤压 -> 拉开）
cd /d "%~dp0"
echo ============================================
echo  应变片标定：跟着串口里的提示做
echo    1) 手离开环，别碰，2 秒
echo    2) 全力挤压环身，保持 2 秒
echo    3) 全力把环拉开，保持 2 秒
echo  成功后会自动存进 NVS，下次开机不用再标
echo ============================================
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\读串口.ps1" -Port COM3 -Seconds 35 -Send c -NoFrames
echo.
pause