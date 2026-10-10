@echo off
setlocal
REM =====================================================================
REM ENF OcsFFT - dump analyzer v2 (the B43 evidence kit, step 5).
REM Finds the debugger (cdb / cdbX64), runs the verdict command set on
REM the crash dump, and writes a SMALL text file you can send.
REM
REM Usage:   analyze-dump.bat [path-to-dump]
REM          (no argument = the NEWEST .dmp in C:\OcsFFT-Dumps)
REM
REM v2: the Store/winget WinDbg puts its command-line debugger in
REM     %LOCALAPPDATA%\Microsoft\WindowsApps under the NEW per-arch
REM     name cdbX64.exe - searched first, then the classic Windows
REM     Kits locations, then PATH.
REM
REM Expect several minutes on a 1.7 GB dump. !verifyheap at the end is
REM the slow part - it walks the whole managed heap looking for the
REM planted corruption. Keep the window open until DONE.
REM =====================================================================

set "DUMPS=C:\OcsFFT-Dumps"

REM ---- resolve the dump ----
if "%~1"=="" (
    set "DUMP="
    for /f "delims=" %%F in ('dir /b /o-d "%DUMPS%\*.dmp" 2^>nul') do if not defined DUMP set "DUMP=%DUMPS%\%%F"
) else (
    set "DUMP=%~1"
)
if not defined DUMP (
    echo [ERROR] no .dmp found in %DUMPS% - pass the dump path as an argument.
    pause
    exit /b 1
)
if not exist "%DUMP%" (
    echo [ERROR] dump not found: "%DUMP%"
    pause
    exit /b 1
)
for %%F in ("%DUMP%") do set "OUT=%DUMPS%\analysis-%%~nF.txt"
echo === Dump: %DUMP% ===
echo === Output: %OUT% ===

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
"%CDB%" -z "%DUMP%" -y "srv*C:\OcsFFT-Dumps\symbols*https://msdl.microsoft.com/download/symbols" -logo "%OUT%" -c ".reload; .loadby sos clr; !analyze -v; !pe; !clrstack; !verifyheap; q"

echo.
echo === DONE. Send this text file - it is small: ===
echo    %OUT%
echo If a line inside says "SOS not loaded" or similar, send it anyway -
echo the native verdict alone already answers half the question.
pause
