@echo off
cd /d "%~dp0"
if exist "TuTien2D.Panel\bin\Release\net8.0-windows\TuTien2D.Panel.exe" (
    start "" "TuTien2D.Panel\bin\Release\net8.0-windows\TuTien2D.Panel.exe"
) else (
    dotnet run --project "TuTien2D.Panel\TuTien2D.Panel.csproj" -c Release
)
