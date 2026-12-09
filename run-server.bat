@echo off
title TUTIEN2D_SERVER (C# .NET 8 + MySQL XAMPP)
cd /d "%~dp0"
tasklist /FI "IMAGENAME eq TuTien2D_Server.exe" 2>NUL | find /I "TuTien2D_Server.exe" >NUL
if "%ERRORLEVEL%"=="0" (
    echo [WARN] Phat hien TuTien2D_Server.exe dang chay ngam — dang tat ban cu de giai phong cong...
    taskkill /F /IM TuTien2D_Server.exe >NUL 2>&1
    timeout /t 1 /nobreak >NUL
)
if exist "bin\Release\net8.0\TuTien2D_Server.exe" (
    "bin\Release\net8.0\TuTien2D_Server.exe"
) else (
    dotnet run -c Release
)
pause
