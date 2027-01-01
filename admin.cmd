@echo off
setlocal
set "action="
if not "%2"=="" goto usage
if "%1"=="" set "action=Manage"
if /i "%~1"=="preview" set "action=Open"
if /i "%~1"=="stop" set "action=StopPreview"
if not defined action goto usage
powershell.exe -NoProfile -File "%~dp0AdminTool\Start.ps1" %action%
set "result=%errorlevel%"
if not "%result%"=="0" pause
exit /b %result%

:usage
echo Usage: admin.cmd [preview^|stop]
exit /b 2
