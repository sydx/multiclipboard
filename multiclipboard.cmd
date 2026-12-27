@echo off
setlocal
cd /d "%~dp0"
if not exist "bin\MultiClipboard.exe" (
    call build.cmd
    if errorlevel 1 exit /b 1
)
start "" "%~dp0bin\MultiClipboard.exe"
