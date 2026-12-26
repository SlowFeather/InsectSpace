@echo off
setlocal
where pwsh.exe >nul 2>nul
if %errorlevel%==0 (
    pwsh.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-InsectSpaceServer.ps1" %*
) else (
    powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-InsectSpaceServer.ps1" %*
)
exit /b %errorlevel%
