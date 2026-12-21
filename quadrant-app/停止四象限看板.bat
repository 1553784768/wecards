@echo off
taskkill /IM "QuadrantWidget.exe" /F >nul 2>&1
taskkill /IM "四象限桌面看板.exe" /F >nul 2>&1
if exist "%~dp0.server.pid" (
  set /p SPID=<"%~dp0.server.pid"
  taskkill /PID %SPID% /F >nul 2>&1
  del /Q "%~dp0.server.pid" >nul 2>&1
)
