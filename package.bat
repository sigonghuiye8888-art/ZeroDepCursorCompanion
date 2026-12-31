@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"
set "OUTDIR=dist"
set "ZIP=%OUTDIR%\ZeroDepCursorCompanion-v1.0.zip"
call "%~dp0build.bat" nopause
if not "%ERRORLEVEL%"=="0" ( echo [ERROR] Build failed & pause & exit /b 1 )
if not exist "%OUTDIR%" mkdir "%OUTDIR%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$t=(Get-ChildItem -Filter 'README_USER.txt' | Select-Object -First 1).FullName; if (-not $t) { Write-Host '[ERROR] README_USER.txt missing'; exit 1 }; Compress-Archive -LiteralPath 'ZeroDepCursorCompanion.exe',$t -DestinationPath '%ZIP%' -Force"
if not "%ERRORLEVEL%"=="0" ( echo [ERROR] Compress-Archive failed & pause & exit /b 1 )
echo Package OK: "%ZIP%"
pause
exit /b 0
