# =====================================================================
# ENF OcsFFT - opt in to Windows Error Reporting LocalDumps.
# Run from an elevated 64-bit PowerShell on a 64-bit Windows installation.
# This changes ONLY the named executable's machine-wide WER settings.
# It cannot recover a crash that occurred before it was enabled.
#
# A full dump can be several GB and can contain private process memory.
# Five dumps are retained; WER can replace the oldest at that limit.
# Review any dump or analysis before sharing it. WER may not collect a
# dump with an automatic debugger attached or with custom crash reporting.
# Microsoft: https://learn.microsoft.com/en-us/windows/win32/wer/collecting-user-mode-dumps
# =====================================================================
param(
    [ValidatePattern('^[^\\/:*?"<>|]+\.exe$')]
    [string]$ExeName = 'Enf.OcsFFT.App.exe',
    [ValidateSet('mini', 'full')]
    [string]$Kind = 'full',
    [ValidateNotNullOrEmpty()]
    [string]$DumpFolder = 'C:\OcsFFT-Dumps'
)
$ErrorActionPreference = 'Stop'

if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
    throw 'WER LocalDumps can be configured only on Windows.'
}
if ([Environment]::Is64BitOperatingSystem -and -not [Environment]::Is64BitProcess) {
    throw 'Run the 64-bit PowerShell as Administrator so the intended registry view is used.'
}
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal -ArgumentList $identity
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from PowerShell as Administrator; nothing was configured.'
}
if ($DumpFolder -notmatch '^(?:[A-Za-z]:[\\/]|\\\\[^\\/]+[\\/][^\\/]+)') {
    throw 'DumpFolder must be an absolute Windows drive or UNC path.'
}

$key = "HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\$ExeName"
$dumpType = if ($Kind -eq 'full') { 2 } else { 1 }
# Do not change folder ACLs: the user must verify the crashing account can
# write there. Preserve other values under an existing per-app WER key.
New-Item -ItemType Directory -Force -Path $DumpFolder | Out-Null
New-Item -Force -Path $key | Out-Null
New-ItemProperty -Path $key -Name 'DumpFolder' -PropertyType ExpandString -Value $DumpFolder -Force | Out-Null
New-ItemProperty -Path $key -Name 'DumpType' -PropertyType DWord -Value $dumpType -Force | Out-Null
New-ItemProperty -Path $key -Name 'DumpCount' -PropertyType DWord -Value 5 -Force | Out-Null

Write-Host "WER LocalDumps configured for $ExeName ($Kind) at: $DumpFolder"
Write-Host 'Verify the application user can write to that folder; this script does not change ACLs.'
Write-Host 'The setting is for future crashes; it does not guarantee a dump in every situation.'
Write-Host 'Up to five dumps are retained. Full dumps can be large and contain private data.'
Write-Host 'Review dumps and debugger output before sharing them.'
Write-Host "Per-app registry key: $key"
