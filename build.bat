@echo off
rem ============================================================
rem  BL2000 BDM IDE  -  build script (no NuGet, no MSBuild needed)
rem  uses the .NET Framework 4.x compiler that ships with Windows
rem ============================================================
setlocal
cd /d "%~dp0"

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] csc.exe not found. Install .NET Framework 4.x or use: dotnet build -c Release
    exit /b 1
)

if not exist "bin\Release" mkdir "bin\Release"

echo [1/2] compiling ...
"%CSC%" /nologo /target:winexe /codepage:65001 /optimize+ /debug- ^
        /r:System.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
        /out:"bin\Release\BdmIde.exe" ^
        Program.cs Monitor\IMonitor.cs Monitor\MonitorText.cs Monitor\SerialMonitor.cs Monitor\MockMonitor.cs ^
        Build\IntelHex.cs Build\NasmBuilder.cs Build\AsmSymbols.cs Build\TextEnc.cs Build\CodeListing.cs UI\Skin.cs UI\LineGutter.cs UI\MainForm.cs
if errorlevel 1 goto :failed

echo [2/2] done.
echo.
echo   output : %~dp0bin\Release\BdmIde.exe
echo   run    : bin\Release\BdmIde.exe
echo   tests  : build-tests.bat
exit /b 0

:failed
echo.
echo [FAILED] compile error, see messages above.
exit /b 1
