@echo off
title CAI MOI TRUONG VPS — .NET 8 + WebView2 (Win 2012 / 2016 / 2019 / 2022)
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0Tools\SetupVpsEnv.ps1"
if errorlevel 1 pause
