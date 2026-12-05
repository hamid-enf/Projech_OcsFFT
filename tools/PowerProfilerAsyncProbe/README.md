# Power Profiler async and bounded chart probe

On Windows, open PowerShell in the updated repository root and run:

```powershell
dotnet run --project tools/PowerProfilerAsyncProbe -c Debug
```

Expected near the end: `PROF-A1..A8 PASS` and exit code 0. The .NET SDK and
.NET Framework 4.7.2 targeting pack are required; no board or capture files
are needed. This runner makes and deletes isolated synthetic files.

- The eight groups total 153 synthetic assertions. A1 tests the actual Core
  plus checkpoint instrumentation in an explicitly generated copy. A2 projects
  1,200 synthetic prepared traces through the extracted NativeFftChart uniform
  and envelope setters, checking values and time coordinates bit for bit.
- A3–A8 run product-extracted handlers on fake controls and a synthetic
  dispatcher with deliberate barriers and reordered callbacks. They cover
  load, analysis, cancellation, retained input/baseline, errors, settings,
  close, modal reentrancy, per-window gate and bounded chart handoff.
- The filtered `Power & machines` self-test must also have at least 140 passes
  and no failures; all other self-test cases are skipped.

These checks are **not WPF/native-rendering tests, a Windows/MSBuild build, a hardware test,
calibration, physical continuity or full self-test**. An OS read, band sort,
ledger validation, and chart publication can still take time; the gate is per
window, not a total/peak RAM or latency guarantee. Input arrays and metadata
must stay unchanged while background work uses them. See
`docs/POWER_PROFILER_ASYNC_2026-10-30.md` for scope and limitations.

Structural checks, including each chart handoff rate guard, are integrated
into `tools/static_checks.py`; they do not replace runtime or real UI tests.
