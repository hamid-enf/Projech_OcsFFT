@echo off
REM Build optional Enf.AcqKernel.dll from x64 Native Tools Command Prompt for VS 2022
setlocal
cd /d "%~dp0"
cl /O2 /arch:AVX2 /LD acq_kernel.c /Fe:Enf.AcqKernel.dll
if errorlevel 1 exit /b 1
if exist "..\..\OcsFFT_Solution\src\OcsFFT.App\bin\Debug\net10.0-windows" (
    copy /Y Enf.AcqKernel.dll "..\..\OcsFFT_Solution\src\OcsFFT.App\bin\Debug\net10.0-windows\"
)
echo Built Enf.AcqKernel.dll successfully.
