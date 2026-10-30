# Cancellable manual switching-window probe (SW-A1..A8)

From the updated repository root on Windows, with the .NET SDK and the
.NET Framework 4.7.2 targeting pack:

```powershell
dotnet run --project tools/SwitchingAsyncProbe -c Debug
```

Expected near the end: `SW-A1..A8 PASS (74 synthetic checks)` and a synthetic
only disclaimer. No board or capture file is required. The program enforces
all eight group minimums, group coverage, total count, and the filtered
`Power & machines` self-test. It does not run a full self-test.

- A1 checks the shipped Core API. A2 uses an automatically generated copy of
  the actual integration code with test-only callbacks at selected points;
  callbacks are **not** compiled into the product. Its numeric helpers are
  extracted from the actual Core and capture validation delegates to Core.
- A3..A8 exercise selected production handlers extracted by
  `tools/PowerCaptureProbe/check_window_fixture.py`, fake controls, a fake
  synchronization context and barriers. The test-only worker can deliberately
  ignore cancellation or fail to check stale-result and stale-error guards.
  These are not actual WPF, dispatcher, XAML-generated code or hardware tests.
- Inputs, captures and metadata must stay stable while a job runs. Cancellation
  is cooperative; capture ledger validation itself cannot be interrupted.

To regenerate/verify after modifying the corresponding product source:

```text
python tools/PowerCaptureProbe/check_window_fixture.py
python tools/PowerCaptureProbe/check_window_fixture.py --verify
python tools/SwitchingAsyncProbe/generate_instrumented.py
python tools/SwitchingAsyncProbe/generate_instrumented.py --verify
python tools/SwitchingAsyncProbe/check_contract.py
python tools/SwitchingAsyncProbe/test_static_guards.py
```

Optional reproducible benchmark (two 8-million-sample arrays, about 128 MB
of array payload alone; not a peak-RAM measurement):

```powershell
dotnet run --project tools/SwitchingAsyncProbe -c Debug -- --benchmark
```

It compares a direct synchronous Core call approximating the former handler's
compute part with fake-context async call-return and completion times. There
is no wall-clock pass threshold, and the result is not a WPF latency claim.
Results, limits and follow-up: `docs/POWER_SWITCHING_ASYNC_2026-10-30.md`.
