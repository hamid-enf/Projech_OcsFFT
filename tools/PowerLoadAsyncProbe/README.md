# Power capture load async probe

Run from the repository root on a Windows machine with the .NET SDK and the
.NET Framework 4.7.2 targeting pack installed:

```powershell
dotnet run --project tools/PowerLoadAsyncProbe -c Debug
```

Expected near the end: `LOAD-A1..A8 PASS (118 synthetic checks)` and exit 0.
The filtered Power section is also required (at least 132 passes, no failures;
other self-test sections are skipped). No board or pre-existing capture is
required; the probe creates and removes its own scratch files.

- A1 uses the actual Core full-rate loader, including checksum, reported gap
  refusal, bounds and cancellation after a controlled stream read.
- A2–A8 exercise product-extracted window handlers, a synthetic dispatcher and
  fake controls. Barriers exercise load/cancel/close, competing jobs,
  callback ordering, current-job cleanup, modal reentrancy, shared per-window
  work and separate windows. Real Core file I/O is used in selected cases.

The test is **not WPF**, an MSBuild solution rebuild, a real UI or device test,
a timing/RAM guarantee, an authenticated-file check, or physical alignment and
calibration verification. OS reads and ledger validation are not instantly
interruptible. Real Windows/WPF and board acceptance remain separate.
The detailed record is `docs/POWER_LOAD_ASYNC_2026-10-30.md`.
