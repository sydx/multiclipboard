@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo Microsoft .NET Framework 4.x C# compiler was not found.
    exit /b 1
)
if not exist "bin" mkdir "bin"
"%CSC%" /nologo /target:exe /codepage:65001 /out:"bin\HistoryTests.exe" "src\History.cs" "tests\HistoryTests.cs"
if errorlevel 1 exit /b 1
"bin\HistoryTests.exe"
exit /b %ERRORLEVEL%
