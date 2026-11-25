# Cancellable AC power analysis probe (AC-A1..A8)

From the updated repository root on Windows, with the .NET SDK and the
.NET Framework 4.7.2 targeting pack installed:

```powershell
dotnet run --project tools/AcPowerAsyncProbe -c Debug
```

Expected near the end: `AC-A1..A8 PASS (98 synthetic checks)` and a synthetic
only disclaimer. No board or capture file is required. The runner enforces each
of the eight group minimums, complete group coverage, the total, and the filtered
`Power & machines` self-test (132 passed, 189 other cases skipped in the local
run). This is **not** a full self-test.

- A1 uses the shipped Core APIs. A2 uses a generated copy of the actual Core
  implementation with test-only callbacks at selected checkpoints. These
  callbacks are not in the product assembly; the test forces cancellation at
  deterministic positions, not during real WPF execution.
- A3..A8 exercise selected production window handlers extracted by
  `tools/PowerCaptureProbe/check_window_fixture.py` with fake controls, fake
  synchronization context and barriers. The worker deliberately can ignore
  cancellation or fail so stale success/error, disposal, load/close, and the
  AC/switching gate can be challenged. One gate is per window; separate
  windows can compute simultaneously. This is not WPF, a real dispatcher,
  XAML-generated code, or hardware.
- Input arrays and capture metadata must remain stable until each job finishes.
  Cancellation is cooperative. Capture-ledger validation and
  `SpectrumAnalyzer.Analyze` do not have internal cancellation checkpoints;
  no response-time or peak-memory limit is guaranteed. File loading remains
  synchronous.

To regenerate or verify the test fixtures after changing their product sources:

```text
python tools/PowerCaptureProbe/check_window_fixture.py
python tools/PowerCaptureProbe/check_window_fixture.py --verify
python tools/AcPowerAsyncProbe/generate_instrumented.py
python tools/AcPowerAsyncProbe/generate_instrumented.py --verify
python tools/AcPowerAsyncProbe/check_contract.py
python tools/AcPowerAsyncProbe/test_static_guards.py
```

Optional, independent time-domain numeric oracle, after building the probe and
with Python 3 installed (the executable must print no extra lines in oracle
mode):

```powershell
dotnet build tools/AcPowerAsyncProbe/AcPowerAsyncProbe.csproj -c Debug
python tools/AcPowerAsyncProbe/oracle.py -- .\tools\AcPowerAsyncProbe\bin\Debug\net472\AcPowerAsyncProbe.exe
```

It checks synthetic RMS, active/apparent power and true power factor against
exact rational arithmetic; it does not independently check harmonics,
calibration or physical alignment. Details and evidence:
`docs/POWER_AC_ASYNC_2026-10-30.md`.
