@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"
set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "FW=C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%CSC%" (
  set "CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
  set "FW=C:\Windows\Microsoft.NET\Framework\v4.0.30319"
)
dir /s /b "assets\*.png" >nul 2>&1
if errorlevel 1 ( echo [ERROR] assets empty & pause & exit /b 1 )
if not exist "assets\app.ico" ( echo [ERROR] app.ico missing & pause & exit /b 1 )
if not exist "assets\arrow.cur" ( echo [ERROR] arrow.cur missing & pause & exit /b 1 )
> "build.rsp" echo /nologo
>>"build.rsp" echo /target:winexe
>>"build.rsp" echo /codepage:65001
>>"build.rsp" echo /optimize+
>>"build.rsp" echo /platform:anycpu
>>"build.rsp" echo /out:"ZeroDepCursorCompanion.exe"
>>"build.rsp" echo /reference:"%FW%\System.dll"
>>"build.rsp" echo /reference:"%FW%\System.Core.dll"
>>"build.rsp" echo /reference:"%FW%\System.Xaml.dll"
>>"build.rsp" echo /reference:"%FW%\System.Drawing.dll"
>>"build.rsp" echo /reference:"%FW%\System.Windows.Forms.dll"
>>"build.rsp" echo /reference:"%FW%\WPF\WindowsBase.dll"
>>"build.rsp" echo /reference:"%FW%\WPF\PresentationCore.dll"
>>"build.rsp" echo /reference:"%FW%\WPF\PresentationFramework.dll"
for %%A in (idle run wave scratch click) do (
  for %%F in ("assets\%%A\*.png") do >>"build.rsp" echo /resource:"%%~F","assets.%%A.%%~nF.png"
)
>>"build.rsp" echo /win32icon:"assets\app.ico"
>>"build.rsp" echo /resource:"assets\app.ico","app.ico"
>>"build.rsp" echo /resource:"assets\arrow.cur","arrow.cur"
>>"build.rsp" echo "src\Program.cs"
>>"build.rsp" echo "src\AssemblyInfo.cs"
"%CSC%" @"build.rsp" > "build.log" 2>&1
set "ERR=%ERRORLEVEL%"
type "build.log"
del "build.rsp" >nul 2>&1
if not "%ERR%"=="0" ( echo [ERROR] Build failed & if not "%~1"=="nopause" pause & exit /b %ERR% )
echo Build OK: ZeroDepCursorCompanion.exe
if not "%~1"=="nopause" pause
exit /b 0
