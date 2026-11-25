@echo off
rem =====================================================================
rem ENF OcsFFT — run the core test suite.
rem Requires the .NET SDK on PATH (or edit to point at the built exe).
rem Exit code 0 = all green.
rem =====================================================================
setlocal
cd /d "%~dp0.."

where dotnet >nul 2>nul
if %errorlevel%==0 (
    dotnet run --project tests/OcsFFT.Core.Tests -c Debug
    exit /b %errorlevel%
)

rem Fallback: run a previously built exe directly.
if exist tests\OcsFFT.Core.Tests\bin\Debug\Enf.OcsFFT.Core.Tests.exe (
    tests\OcsFFT.Core.Tests\bin\Debug\Enf.OcsFFT.Core.Tests.exe
    exit /b %errorlevel%
)

echo dotnet not found and no built test exe. Install the .NET SDK or build
echo the solution in Visual Studio first, then re-run.
exit /b 1
