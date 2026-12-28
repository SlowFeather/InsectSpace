@echo off
setlocal
where pwsh.exe >nul 2>nul
if %errorlevel%==0 (
    pwsh.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-InsectSpace.ps1" %*
) else (
    powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-InsectSpace.ps1" %*
)
set "result=%errorlevel%"
if not "%result%"=="0" if /i "%~1"=="Run" (
    powershell.exe -NoProfile -Command "if (-not [Console]::IsInputRedirected -and -not [Console]::IsOutputRedirected) { [void](Read-Host 'Press Enter to close') }"
)
exit /b %result%
