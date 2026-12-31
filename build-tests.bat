@echo off
rem ============================================================
rem  build and run the two self-tests
rem    selftest.exe : protocol parser + HEX + source map (35 asserts)
rem    uismoke.exe  : real WinForms window, demo mode end-to-end
rem ============================================================
setlocal
cd /d "%~dp0"

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"

echo [1/3] selftest ...
"%CSC%" /nologo /target:exe /codepage:65001 /debug- ^
        /r:System.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
        /out:"tests\selftest.exe" ^
        tests\SelfTest.cs Monitor\IMonitor.cs Monitor\MonitorText.cs Monitor\MockMonitor.cs Monitor\SerialMonitor.cs ^
        Build\IntelHex.cs Build\NasmBuilder.cs Build\AsmSymbols.cs Build\TextEnc.cs Build\CodeListing.cs
if errorlevel 1 goto :failed

echo [2/3] uismoke ...
"%CSC%" /nologo /target:exe /codepage:65001 /debug- ^
        /r:System.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
        /out:"tests\uismoke.exe" ^
        tests\UiSmoke.cs Monitor\IMonitor.cs Monitor\MonitorText.cs Monitor\MockMonitor.cs Monitor\SerialMonitor.cs ^
        Build\IntelHex.cs Build\NasmBuilder.cs Build\AsmSymbols.cs Build\TextEnc.cs Build\CodeListing.cs UI\Skin.cs UI\LineGutter.cs UI\MainForm.cs
if errorlevel 1 goto :failed

echo.
echo [3/3] running ...
echo ---------------- selftest ----------------
tests\selftest.exe
set "R1=%ERRORLEVEL%"
echo ---------------- uismoke ----------------
tests\uismoke.exe
set "R2=%ERRORLEVEL%"

echo.
if "%R1%%R2%"=="00" (echo ALL TESTS PASSED) else (echo SOME TESTS FAILED ^(%R1% / %R2%^))
exit /b %R1%

:failed
echo [FAILED] compile error.
exit /b 1
