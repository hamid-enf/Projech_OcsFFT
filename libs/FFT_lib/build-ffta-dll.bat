@echo off
REM =====================================================================
REM ENF OcsFFT -- build Enf.Ffta.dll (the FFTA portable-reference DLL for
REM the C# P/Invoke bridge, stage 5.3).
REM
REM LOCATION NOTE: this script deliberately lives at libs\FFT_lib\ root --
REM NOT inside a "build" folder (the repo .gitignore excludes [Bb]uild/
REM directories, which silently kept an earlier copy out of git).
REM
REM HOW TO RUN: open the "x64 Native Tools Command Prompt for VS 2022"
REM (Start menu -> Visual Studio 2022 folder), then run this file.
REM For a 32-bit app build use the "x86 Native Tools Command Prompt".
REM
REM Output: Enf.Ffta.dll next to this script, copied into every
REM OcsFFT.App output directory found. When the DLL is absent the app
REM simply reports the FFTA-native self-test section as SKIPPED.
REM =====================================================================
setlocal
cd /d "%~dp0"

where cl >nul 2>nul
if errorlevel 1 (
    echo [ERROR] cl.exe not found. Run this from a "x64 Native Tools
    echo         Command Prompt for VS 2022" ^(or x86 for 32-bit^).
    exit /b 1
)

echo Compiling FFTA portable reference + C# glue ...
cl /nologo /O2 /W3 /std:c11 /LD /Iinclude src\*.c glue\ffta_csharp_glue.c /Fe:Enf.Ffta.dll
if errorlevel 1 (
    echo [ERROR] compilation failed -- see the messages above.
    exit /b 1
)
del /q *.obj >nul 2>nul

if not exist Enf.Ffta.dll (
    echo [ERROR] compiler reported success but Enf.Ffta.dll is missing.
    exit /b 1
)
echo Built: %~dp0Enf.Ffta.dll

REM ---- Stage 5.6 fix (R58c): verify the DLL really exports the glue.
REM cl /LD does NOT auto-export symbols - before the __declspec(dllexport)
REM markers this produced a "clean" DLL with an EMPTY export table and
REM every P/Invoke died with EntryPointNotFoundException.
echo Verifying exports ...
dumpbin /exports Enf.Ffta.dll | findstr /C:"FftaCs_Probe" >nul
if errorlevel 1 (
    echo [ERROR] FftaCs_Probe is not exported - the DLL is unusable.
    echo         This must never happen with the current glue; do not ship.
    exit /b 1
)
echo Export check OK - FftaCs_Probe present.

set "ROOT=%~dp0..\.."
REM Deploy next to EVERY produced exe that runs the self-test: the app
REM (in-app Test button) AND the console test runner -- a .NET app loads
REM Enf.Ffta.dll from ITS OWN output directory, so one copy is not enough.
for %%D in ("%ROOT%\OcsFFT_Solution\src\OcsFFT.App\bin" "%ROOT%\OcsFFT_Solution\tests\OcsFFT.Core.Tests\bin") do (
    if exist "%%~D" (
        for /d %%A in ("%%~D\*") do for /d %%B in ("%%~A\*") do (
            copy /y Enf.Ffta.dll "%%~B\" >nul
            echo Copied to: %%~B\
        )
    )
)
if not exist "%ROOT%\OcsFFT_Solution\src\OcsFFT.App\bin" (
    echo Note: the app output directory does not exist yet -- build the
    echo solution first, then re-run this script.
)

echo.
echo Done. The self-test will now run the "FFTA native bridge" section.
endlocal
