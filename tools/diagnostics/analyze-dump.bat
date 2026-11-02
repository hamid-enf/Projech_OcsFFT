@echo off
setlocal DisableDelayedExpansion
REM =====================================================================
REM ENF OcsFFT - dump analyzer v3 (the B43 evidence kit, step 5).
REM Finds the debugger (cdb / cdbX64), runs the verdict command set on
REM the crash dump, and writes a SMALL text file you can send.
REM
REM Usage:   analyze-dump.bat [path-to-dump] [net10 or net472]
REM          No path = newest Enf.OcsFFT.App.exe.*.dmp in C:\OcsFFT-Dumps.
REM          The default is net10; for Framework use e.g. "" net472.
REM          Verify PID and time against the event: newest is NOT a match.
REM          net10 uses .loadby sos coreclr; net472 uses .loadby sos clr.
REM
REM v2: the Store/winget WinDbg puts its command-line debugger in
REM     %LOCALAPPDATA%\Microsoft\WindowsApps under the NEW per-arch
REM     name cdbX64.exe - searched first, then the classic Windows
REM     Kits locations, then PATH.
REM
REM The native analysis precedes SOS. !verifyheap can take minutes and
REM can fail (for example mid-GC); it does not identify a corruptor by itself.
REM Full dumps AND analysis may contain private data. Review before sharing.
REM =====================================================================

set "DUMPS=C:\OcsFFT-Dumps"
set "SOSCOMMAND=.loadby sos coreclr"
if /I "%~2"=="net472" set "SOSCOMMAND=.loadby sos clr"
if not "%~2"=="" if /I not "%~2"=="net10" if /I not "%~2"=="net472" (
    echo [ERROR] runtime must be net10 or net472.
    pause
    exit /b 2
)

REM ---- resolve the dump ----
if "%~1"=="" (
    set "DUMP="
    for /f "delims=" %%F in ('dir /b /a:-d /o-d "%DUMPS%\Enf.OcsFFT.App.exe.*.dmp" 2^>nul') do if not defined DUMP set "DUMP=%DUMPS%\%%F"
) else (
    set "DUMP=%~1"
)
if not defined DUMP (
    echo [ERROR] no matching Enf.OcsFFT.App.exe dump found in %DUMPS% - pass the dump path.
    pause
    exit /b 1
)
if not exist "%DUMP%" (
    echo [ERROR] dump not found: "%DUMP%"
    pause
    exit /b 1
)
if not exist "%DUMPS%\" mkdir "%DUMPS%" 2>nul
if not exist "%DUMPS%\" (
    echo [ERROR] cannot create the output folder %DUMPS%.
    pause
    exit /b 1
)
for %%F in ("%DUMP%") do set "OUT=%DUMPS%\analysis-%%~nF.txt"
echo === Dump: "%DUMP%" ===
echo === Output: "%OUT%" ===
echo === SOS command: %SOSCOMMAND% ===
echo Check the dump PID and time against the event before interpreting it.

REM ---- find the debugger ----
set "CDB="
if exist "%LOCALAPPDATA%\Microsoft\WindowsApps\cdb.exe" set "CDB=%LOCALAPPDATA%\Microsoft\WindowsApps\cdb.exe"
if not defined CDB if exist "%LOCALAPPDATA%\Microsoft\WindowsApps\cdbX64.exe" set "CDB=%LOCALAPPDATA%\Microsoft\WindowsApps\cdbX64.exe"
if not defined CDB if exist "C:\Program Files (x86)\Windows Kits\10\Debuggers\x64\cdb.exe" set "CDB=C:\Program Files (x86)\Windows Kits\10\Debuggers\x64\cdb.exe"
if not defined CDB if exist "C:\Program Files\Windows Kits\10\Debuggers\x64\cdb.exe" set "CDB=C:\Program Files\Windows Kits\10\Debuggers\x64\cdb.exe"
if not defined CDB if exist "C:\Program Files (x86)\Windows Kits\8.1\Debuggers\x64\cdb.exe" set "CDB=C:\Program Files (x86)\Windows Kits\8.1\Debuggers\x64\cdb.exe"
if not defined CDB for /f "delims=" %%P in ('where cdb.exe 2^>nul') do if not defined CDB set "CDB=%%P"
if not defined CDB for /f "delims=" %%P in ('where cdbX64.exe 2^>nul') do if not defined CDB set "CDB=%%P"
if not defined CDB (
    echo [ERROR] no debugger found - install WinDbg first, then run this file again.
    echo.
    echo EASIEST - open PowerShell and run this ONE line:
    echo   winget install --id Microsoft.WinDbg -e --accept-source-agreements --accept-package-agreements
    echo.
    echo If winget is missing on your machine: open Microsoft Store,
    echo search "WinDbg", install the one by Microsoft - free, about 100 MB.
    echo Then check Settings - Apps - App execution aliases:
    echo cdbX64.exe must be ON.
    echo.
    echo ALTERNATIVE - Windows SDK from developer.microsoft.com, install
    echo with "Debugging Tools for Windows" checked - bigger download.
    pause
    exit /b 1
)
echo === Debugger: %CDB% ===
echo.

REM ---- the verdict commands, in order ----
"%CDB%" -z "%DUMP%" -y "srv*C:\OcsFFT-Dumps\symbols*https://msdl.microsoft.com/download/symbols" -logo "%OUT%" -c ".reload; !analyze -v; .ecxr; kv; %SOSCOMMAND%; !pe; !clrstack; !verifyheap; q"
set "CDB_RC=%ERRORLEVEL%"
if not "%CDB_RC%"=="0" (
    echo [ERROR] cdb exited with code %CDB_RC%. Inspect any partial output: "%OUT%"
    pause
    exit /b %CDB_RC%
)
if not exist "%OUT%" (
    echo [ERROR] cdb returned without producing "%OUT%".
    pause
    exit /b 1
)
echo.
echo === cdb exited; output: "%OUT%" ===
echo Exit code zero does NOT prove symbol, SOS or heap analysis succeeded.
echo Review for errors and private data before sharing. The dump is sensitive.
pause
exit /b 0
