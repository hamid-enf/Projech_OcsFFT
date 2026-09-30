@echo off
rem =====================================================================
rem ENF OcsFFT — tools\enf-allow-udp.bat
rem ---------------------------------------------------------------------------
rem R248-3: the ONE-TIME firewall rule for the ENF board's UDP stream
rem (the board 192.168.137.2 sends to this PC's UDP 50000 and the app must
rem be allowed to receive it). Run as ADMINISTRATOR, from anywhere.
rem
rem Why a script: two chat-pasted netsh commands went wrong on the bench —
rem a wrapped line executed only half the rule, and an auto-linkified path
rem baked "[OcsFFT.App](http://...)" into the program= argument (netsh
rem accepts it silently — the rule points at a file that does not exist).
rem This script derives the exe path from ITS OWN location, so no paste
rem can ever mangle it.
rem =====================================================================
setlocal
net session >nul 2>&1
if errorlevel 1 (
    echo Right-click this file and "Run as administrator".
    exit /b 1
)

rem the app exe, relative to this script (repo root is two levels up)
set "EXE=%~dp0..\..\OcsFFT_Solution\src\OcsFFT.App\bin\Debug\net472\Enf.OcsFFT.App.exe"
if not exist "%EXE%" (
    echo The app exe was not found at:
    echo   %EXE%
    echo Build the solution first, then re-run this script.
    exit /b 1
)

rem drop EVERY earlier attempt at these rules — the broad all-UDP one from
rem the wrapped line, both mangled-path program rules, and any Block rule
rem the cancelled first-run prompt created (a Block beats every Allow).
netsh advfirewall firewall delete rule name="ENF OcsFFT UDP" >nul 2>&1
netsh advfirewall firewall delete rule name="ENF OcsFFT App (UDP in)" >nul 2>&1
netsh advfirewall firewall delete rule name="Enf.OcsFFT.App.exe" >nul 2>&1

rem the correct, program-scoped rule
netsh advfirewall firewall add rule name="ENF OcsFFT App (UDP in)" dir=in action=allow program="%EXE%" enable=yes profile=any
if errorlevel 1 (
    echo The rule could not be created — paste the error above.
    exit /b 1
)

rem never leave the firewall off behind us
netsh advfirewall set allprofiles state on >nul 2>&1

echo.
echo Done. The firewall is ON and the app may now receive the board's UDP:
echo   rule "ENF OcsFFT App (UDP in)" -> %EXE%
echo Start the app, CH1 = "ENF board (live)", Rate = 200 kS/s, Run.
endlocal
