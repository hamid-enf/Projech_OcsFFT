# =====================================================================
# ENF OcsFFT — enable local crash dumps (run ONCE, as Administrator)
# ---------------------------------------------------------------------
# Why: an intermittent close with no message (the Single-button report)
# can be a NATIVE fault — a driver/DirectX access violation or a stack
# overflow. In that case no managed code runs, so the app cannot log
# anything. Windows can, if you turn on local dumps first.
#
# After running this, the next crash leaves a file here:
#     %LOCALAPPDATA%\CrashDumps\OcsFFT.exe.<pid>.dmp
# Send that .dmp (and the newest logs folder file) and the fault is
# named exactly.
#
# Undo:  Remove-Item "HKCU:\Software\Microsoft\Windows\Windows Error Reporting\LocalDumps\OcsFFT.App.exe" -Recurse
# =====================================================================
param(
    [string]$ExeName = "OcsFFT.App.exe",
    [ValidateSet("mini", "full")]
    [string]$Kind = "mini"
)
$ErrorActionPreference = "Stop"
$dumpFolder = Join-Path $env:LOCALAPPDATA "CrashDumps"
New-Item -ItemType Directory -Force -Path $dumpFolder | Out-Null
$key = "HKCU:\Software\Microsoft\Windows\Windows Error Reporting\LocalDumps\$ExeName"
New-Item -ItemType Directory -Force -Path $key | Out-Null
New-ItemProperty -Path $key -Name "DumpFolder" -PropertyType ExpandString -Value $dumpFolder -Force | Out-Null
# 1 = mini (fast, small), 2 = full (big, complete)
$dumpType = if ($Kind -eq "full") { 2 } else { 1 }
New-ItemProperty -Path $key -Name "DumpType" -PropertyType DWord -Value $dumpType -Force | Out-Null
New-ItemProperty -Path $key -Name "DumpCount" -PropertyType DWord -Value 5 -Force | Out-Null
Write-Host ""
Write-Host "Crash dumps are ON for $ExeName ($Kind)."
Write-Host "They will land in: $dumpFolder"
Write-Host ""
Write-Host "Now: reproduce the Single crash, then send the newest .dmp plus"
Write-Host "the newest ocsfft-*.log and any crash-*.txt from the logs folder."
Write-Host ""
Write-Host "Logs folder:"
Write-Host "  $env:APPDATA\ENF\OcsFFT\logs"
Write-Host "  (or the app folder\logs when portable.marker exists beside the exe)"
