@echo off
chcp 936 >nul
title 健身环串口数据
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\看数据.ps1"
echo.
pause