@echo off
setlocal
REM =====================================================================
REM ENF OcsFFT - dump analyzer (the B43 evidence kit, step 5).
REM Finds cdb.exe (Windows Debugging Tools), runs the verdict command
REM set on the crash dump, and writes a SMALL text file you can send.
REM
REM Usage:   analyze-dump.bat [path-to-dump]
REM          (no argument = the NEWEST .dmp in C:\OcsFFT-Dumps)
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

REM ---- find cdb.exe ----
set "CDB="
if exist "C:\Program Files (x86)\Windows Kits\10\Debuggers\x64\cdb.exe" set "CDB=C:\Program Files (x86)\Windows Kits\10\Debuggers\x64\cdb.exe"
if not defined CDB if exist "C:\Program Files (x86)\Windows Kits\8.1\Debuggers\x64\cdb.exe" set "CDB=C:\Program Files (x86)\Windows Kits\8.1\Debuggers\x64\cdb.exe"
if not defined CDB for /f "delims=" %%P in ('where cdb.exe 2^>nul') do if not defined CDB set "CDB=%%P"
if not defined CDB (
    echo [ERROR] cdb.exe was not found - Windows Debugging Tools is missing.
    echo Fix with ONE of these, then run this file again:
    echo   1. Microsoft Store - search "WinDbg" and install it - free.
    echo   2. Windows SDK from developer.microsoft.com - install with
    echo      "Debugging Tools for Windows" checked.
    pause
    exit /b 1
)
echo === Debugger: %CDB% ===
echo.

REM ---- the verdict commands, in order ----
REM   !analyze -v  : the native crash verdict - the faulting stack, the bucket.
REM   !pe          : the managed exception object - the ExecutionEngineException.
REM   !clrstack    : the MANAGED stack of the faulting thread.
REM   !verifyheap  : the heap-corruption survey - the planted damage itself.
"%CDB%" -z "%DUMP%" -y "srv*C:\OcsFFT-Dumps\symbols*https://msdl.microsoft.com/download/symbols" -logo "%OUT%" -c ".reload; .loadby sos clr; !analyze -v; !pe; !clrstack; !verifyheap; q"

echo.
echo === DONE. Send this text file - it is small: ===
echo    %OUT%
echo If a line inside says "SOS not loaded" or similar, send it anyway -
echo the native verdict alone already answers half the question.
pause
