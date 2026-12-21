@echo off
taskkill /IM "QuadrantWidget.exe" /F >nul 2>&1
taskkill /IM "四象限桌面看板.exe" /F >nul 2>&1
set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "WPF=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /utf8output /out:"%~dp0QuadrantWidget.exe" /r:"%WPF%\PresentationCore.dll" /r:"%WPF%\PresentationFramework.dll" /r:"%WPF%\WindowsBase.dll" /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll "%~dp0src\QuadrantWidget.cs"
if errorlevel 1 (
  echo.
  echo [FAILED] 编译失败，请把上面的报错截图发给 WorkBuddy
  pause
  exit /b 1
)
copy /Y "%~dp0QuadrantWidget.exe" "%~dp0四象限桌面看板.exe" >nul
echo.
echo Build OK
pause
