# =====================================================================
# Verify-Checkout.ps1 — R168, the Windows one-liner
# ---------------------------------------------------------------------
# Run it from the folder you are about to build:
#
#   powershell -ExecutionPolicy Bypass -File tools\Verify-Checkout.ps1
#
# or, from anywhere, point it at the folder:
#
#   powershell -ExecutionPolicy Bypass -File tools\Verify-Checkout.ps1 -Root D:\Projech_OcsFFT\git4
#
# It prints the branch, the commit, the app version and one marker per recent
# round, then says CURRENT or STALE CHECKOUT. A stale folder is the one thing
# a build log cannot tell you: the same error can be "not fixed" or "fixed
# somewhere you are not building".
# =====================================================================
param(
    [string]$Root = (Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path))
)

$script = Join-Path $Root "tools\verify_checkout.py"
if (-not (Test-Path $script)) {
    Write-Host "verify_checkout.py not found under $Root\tools" -ForegroundColor Red
    Write-Host "Pass the repository root explicitly:  -Root D:\Projech_OcsFFT\git4"
    exit 2
}

$python = $null
foreach ($candidate in @("python", "python3", "py")) {
    $cmd = Get-Command $candidate -ErrorAction SilentlyContinue
    if ($cmd) { $python = $cmd.Source; break }
}
if (-not $python) {
    Write-Host "Python 3 is required (any 3.8+). Install it, or run the markers by hand:" -ForegroundColor Yellow
    Write-Host "  git rev-parse --short HEAD"
    Write-Host "  findstr /C:\"block.Header.Samples\" OcsFFT_Solution\src\OcsFFT.Transport\EnfDevice.Logic.cs"
    exit 2
}

& $python $script --root $Root
exit $LASTEXITCODE
