@echo off
setlocal
where pwsh.exe >nul 2>nul
if %errorlevel%==0 (
    pwsh.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-InsectSpaceServer.ps1" %*
) else (
    powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-InsectSpaceServer.ps1" %*
)
set "result=%errorlevel%"
if not "%result%"=="0" if "%~1"=="" (
    powershell.exe -NoProfile -Command "if (-not [Console]::IsInputRedirected) { [void](Read-Host 'Press Enter to close') }"
)
exit /b %result%
