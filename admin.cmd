@echo off
setlocal
if /i "%~1"=="stop" (
    powershell.exe -NoProfile -File "%~dp0AdminTool\Start.ps1" StopPreview
) else (
    powershell.exe -NoProfile -File "%~dp0AdminTool\Start.ps1" Open
)
exit /b %errorlevel%
