@echo off
setlocal
cd /d "%~dp0"

echo Building DesktopFX (self-contained single file)...
dotnet publish src\DesktopFX\DesktopFX.csproj -c Release -r win-x64 --self-contained true -o dist
if errorlevel 1 goto fail

echo.
echo Done: dist\DesktopFX.exe
pause
exit /b 0

:fail
echo.
echo Build failed.
pause
exit /b 1
