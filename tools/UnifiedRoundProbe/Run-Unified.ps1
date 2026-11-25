# One Windows validation command for this MSO / File Zoom / Power round.
# Requires Windows, a .NET SDK and the .NET Framework 4.7.2 developer pack.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$logDirectory = Join-Path $root 'TestResults\UnifiedRound'
$log = Join-Path $logDirectory 'windows-unified.log'
$exitCode = 1
$recording = $false

function Invoke-DotnetStep([string] $Label, [string[]] $Arguments) {
    Write-Host "`n===== $Label ====="
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Label failed with exit code $LASTEXITCODE."
    }
}

Push-Location $root
try {
    New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
    Start-Transcript -Path $log -Force | Out-Null
    $recording = $true
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw 'dotnet was not found. Install a .NET SDK and the .NET Framework 4.7.2 developer pack.'
    }
    Invoke-DotnetStep 'Full Windows solution build (including WPF)' @('build', 'OcsFFT_Solution\OcsFFT.sln', '-c', 'Release', '--nologo')
    Invoke-DotnetStep 'Full Core / transport / licensing self-test' @('run', '--project', 'OcsFFT_Solution\tests\OcsFFT.Core.Tests\OcsFFT.Core.Tests.csproj', '-c', 'Release', '--no-build')

    $projects = @(
        'tools\UnifiedRoundProbe\Core\CoreProbe.csproj',
        'tools\UnifiedRoundProbe\Scope\ScopeProbe.csproj',
        'tools\UnifiedRoundProbe\Power\PowerProbe.csproj',
        'tools\MsoFreshCaptureProbe\MsoFreshCaptureProbe.csproj',
        'tools\MsoSnapshotPerfProbe\MsoSnapshotPerfProbe.csproj',
        'tools\SwitchingPowerProbe\SwitchingPowerProbe.csproj',
        'tools\SwitchingAsyncProbe\SwitchingAsyncProbe.csproj',
        'tools\AcPowerAsyncProbe\AcPowerAsyncProbe.csproj',
        'tools\PowerLoadAsyncProbe\PowerLoadAsyncProbe.csproj',
        'tools\PowerProfilerAsyncProbe\PowerProfilerAsyncProbe.csproj',
        'tools\FileZoomProbe\FileZoomProbe.csproj',
        'tools\FileTriggerProbe\FileTriggerProbe.csproj',
        'tools\PyramidIntegrityProbe\PyramidIntegrityProbe.csproj',
        'tools\PyramidZoomProbe\PyramidZoomProbe.csproj'
    )
    foreach ($project in $projects) {
        Invoke-DotnetStep $project @('run', '--project', $project, '-c', 'Release')
    }
    Invoke-DotnetStep 'Prepare synthetic files for a later interactive UI check' @('run', '--project', 'tools\UnifiedRoundProbe\Scope\ScopeProbe.csproj', '-c', 'Release', '--no-build', '--', '--emit-ui-fixtures', 'TestResults\UnifiedRound\UiFixtures')
    Invoke-DotnetStep 'Synthetic Zoom ledger and lifecycle measurements' @('run', '--project', 'tools\UnifiedRoundProbe\Scope\ScopeProbe.csproj', '-c', 'Release', '--no-build', '--', '--benchmark')
    Invoke-DotnetStep 'Synthetic MSO pressure measurements (about one minute)' @('run', '--project', 'tools\MsoSnapshotPressureProbe\MsoSnapshotPressureProbe.csproj', '-c', 'Release', '--', '--benchmark')
    Write-Host "`nWINDOWS UNIFIED TEST: PASS"
    Write-Host 'This validates the build and synthetic probes. It does not replace an interactive WPF or hardware bench test.'
    $exitCode = 0
}
catch {
    Write-Host "`nWINDOWS UNIFIED TEST: FAIL -- $($_.Exception.Message)" -ForegroundColor Red
}
finally {
    if ($recording) { Stop-Transcript | Out-Null }
    Pop-Location
    Write-Host "Log: $log"
}
exit $exitCode
