@echo off
REM =====================================================================
REM ENF OcsFFT -- build Enf.Ffta.dll, the FULL stage-5.6 build:
REM portable reference + CMSIS-DSP accelerated backend + stage profiler.
REM
REM Same output name as build-ffta-dll.bat (Enf.Ffta.dll) -- it is a
REM drop-in replacement. The app probes the real capabilities at
REM runtime (FftaNative.HasCmsisBackend / HasProfiling / BuildInfo), so
REM either DLL works; THIS one additionally enables:
REM   * FFTA_USE_CMSIS_DSP      -- arm_rfft_fast_f32 native-fast backend
REM     (sandbox gcc measurements, N=4096 Hann, 200-run average:
REM      FFT stage 154,822 us -> 24.8 us, whole pipeline 154.9 ms ->
REM      64.5 us -- about 2,400x end to end);
REM   * FFTA_ENABLE_STAGE_PROFILING -- per-stage timings exposed to C#
REM     (FftaCs_GetStageProfile; nanoseconds on host).
REM
REM HOW TO RUN: open the "x64 Native Tools Command Prompt for VS 2022"
REM (Start menu -> Visual Studio 2022 folder), then run this file.
REM (x86 prompt for a 32-bit app build.)
REM
REM The CMSIS-DSP source subset below is exactly the set verified with
REM gcc -Wall in the development sandbox (arm_rfft_fast needs the CFFT
REM radix-8 machinery, the common twiddle tables, and the basic kernels
REM FFTA's vector-ops path calls). arm_math_types.h compiles host-safe
REM under MSVC (its _MSC_VER branch never pulls cmsis_compiler.h).
REM =====================================================================
setlocal
cd /d "%~dp0"

where cl >nul 2>nul
if errorlevel 1 (
    echo [ERROR] cl.exe not found. Run this from a "x64 Native Tools
    echo         Command Prompt for VS 2022" ^(or x86 for 32-bit^).
    exit /b 1
)

REM ---- R672 (B6): the same architecture assertion as build-ffta-dll.bat.
REM This script produces the SAME Enf.Ffta.dll from the same prompt, so
REM a guard on only one of the two is not a guard.
if /i not "%VSCMD_ARG_TGT_ARCH%"=="x64" (
    echo [ERROR] wrong toolchain architecture: VSCMD_ARG_TGT_ARCH="%VSCMD_ARG_TGT_ARCH%"
    echo         OcsFFT.App declares ^<PlatformTarget^>x64^</PlatformTarget^>.
    echo         Use the "x64 Native Tools Command Prompt for VS 2022".
    exit /b 1
)
echo Target architecture: %VSCMD_ARG_TGT_ARCH% ^(matches PlatformTarget x64^)

echo Compiling FFTA + CMSIS-DSP backend + profiler + C# glue ...
cl /nologo /O2 /W3 /std:c11 /LD ^
   /DFFTA_USE_CMSIS_DSP /DFFTA_ENABLE_STAGE_PROFILING=1 ^
   /Iinclude /ICMSIS-DSP\Include /ICMSIS-DSP\PrivateInclude /ICMSIS-Core\Include ^
   src\*.c glue\ffta_csharp_glue.c backends\cmsis\ffta_backend_cmsis_rfft_f32.c ^
   CMSIS-DSP\Source\TransformFunctions\arm_rfft_fast_f32.c ^
   CMSIS-DSP\Source\TransformFunctions\arm_rfft_fast_init_f32.c ^
   CMSIS-DSP\Source\TransformFunctions\arm_cfft_f32.c ^
   CMSIS-DSP\Source\TransformFunctions\arm_cfft_init_f32.c ^
   CMSIS-DSP\Source\TransformFunctions\arm_cfft_radix8_f32.c ^
   CMSIS-DSP\Source\TransformFunctions\arm_bitreversal2.c ^
   CMSIS-DSP\Source\CommonTables\arm_common_tables.c ^
   CMSIS-DSP\Source\CommonTables\arm_const_structs.c ^
   CMSIS-DSP\Source\BasicMathFunctions\arm_offset_f32.c ^
   CMSIS-DSP\Source\BasicMathFunctions\arm_scale_f32.c ^
   CMSIS-DSP\Source\BasicMathFunctions\arm_mult_f32.c ^
   CMSIS-DSP\Source\ComplexMathFunctions\arm_cmplx_mag_f32.c ^
   CMSIS-DSP\Source\SupportFunctions\arm_copy_f32.c ^
   /Fe:Enf.Ffta.dll
if errorlevel 1 (
    echo [ERROR] compilation failed -- see the messages above.
    exit /b 1
)
del /q *.obj >nul 2>nul

if not exist Enf.Ffta.dll (
    echo [ERROR] compiler reported success but Enf.Ffta.dll is missing.
    exit /b 1
)
echo Built: %~dp0Enf.Ffta.dll ^(CMSIS-DSP backend + stage profiling^)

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
REM Deploy next to EVERY produced exe that runs the self-test.
for %%D in ("%ROOT%\OcsFFT_Solution\src\OcsFFT.App\bin" "%ROOT%\OcsFFT_Solution\tests\OcsFFT.Core.Tests\bin") do (
    if exist "%%~D" (
        for /d %%A in ("%%~D\*") do for /d %%B in ("%%~A\*") do (
            copy /y Enf.Ffta.dll "%%~B\" >nul
            echo Copied to: %%~B\
        )
    )
)

echo.
echo Done. The self-test "FFTA native bridge" section will now also run
echo the CMSIS backend agreement + Q15/Q31 + profiler checks.
endlocal
