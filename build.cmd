@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo Microsoft .NET Framework 4.x C# compiler was not found.
    echo Enable or install .NET Framework 4.8 for Windows and retry.
    exit /b 1
)
if not exist "bin" mkdir "bin"
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /out:"bin\MultiClipboard.exe" /win32icon:"src\multiclipboard.ico" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "src\History.cs" "src\Native.cs" "src\ClipboardEntry.cs" "src\Settings.cs" "src\Picker.cs" "src\Program.cs"
if errorlevel 1 exit /b 1
echo Built bin\MultiClipboard.exe
exit /b 0
