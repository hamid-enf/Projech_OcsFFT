# Unified MSO / File Zoom / Power round

The Windows user-facing entry point from the repository root is:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\UnifiedRoundProbe\Run-Unified.ps1
```

It builds the net472 solution, runs the full Core/transport/licensing console
self-test, then three focused runners and the selected MSO, file/Zoom, pyramid,
AC/Load/Profiler and switching regressions. It also performs synthetic Zoom
lifecycle and MSO pressure measurements, writes tiny synthetic UI captures in
a new GUID-named folder under `TestResults/UnifiedRound/UiFixtures`, and logs
to `TestResults/UnifiedRound/windows-unified.log`. The expected final marker is
`WINDOWS UNIFIED TEST: PASS`; any command failure stops the runner. Windows, a
compatible .NET SDK/WPF build environment and the .NET Framework 4.7.2
developer pack are required. The script has **not** been executed on Windows
in the Linux sandbox. A green console marker is not the interactive WPF or
hardware acceptance described in `docs/MANUAL_TESTS.md`.

## Test boundaries

- `Core` uses the actual Scope Tap hub and snapshot code with synthetic feeds.
  Four extracted MSO view methods use fake controls and a deterministic clock.
  Power cancellation in a raw ledger is injected through a controlled list;
  the typed-ledger hook is a generated test-only copy.
- `Scope` uses actual Core and extracted `DrawMath`, Zoom and lifecycle methods
  with fake charts/controls. Its weak-reference tests exercise the actual
  pyramid slot and retire/lease behavior, not SciChart or OS peak memory.
- `Power` uses actual Core, independent signed-offset arithmetic and extracted
  auto/manual handlers with fake controls/dispatcher. Its deterministic
  detector cancellation hook is a generated test-only copy. The threshold
  algorithm is experimental and is not a standard DPT definition or a
  physical deskew measurement.
- `check_contract.py` and `test_static_guards.py` are static wiring checks and
  selected synthetic mutations, not substitutes for behavioral or WPF tests.

For developer audits, these generated files must match the product extracts:

```text
python tools/UnifiedRoundProbe/generate_fixtures.py --verify
python tools/UnifiedRoundProbe/check_contract.py
python tools/UnifiedRoundProbe/test_static_guards.py
```

Regenerate the fixtures with `python tools/UnifiedRoundProbe/generate_fixtures.py`
only after reviewing product changes. The prior synthetic hub/Zoom/Power
fixture generators are independently checked by the repository static suite.

Optional `dotnet run --project tools/UnifiedRoundProbe/Scope/ScopeProbe.csproj
-c Release -- --benchmark` measures 100 ledger scans for each of four ledger
sizes and six 2M-sample pyramid lifecycle cycles; the numbers are local,
synthetic and do not constitute a RAM or latency limit. The separate
`MsoSnapshotPressureProbe --benchmark` is also synthetic; its alternative gate
is never enabled in production. See
`docs/UNIFIED_MSO_ZOOM_POWER_2026-10-30.md` for measured results and caveats.
