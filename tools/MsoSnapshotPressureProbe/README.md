# Synthetic MSO concurrent-reader pressure experiment

Optional, roughly one minute, requires the net472 targeting pack and `dotnet`:

```powershell
dotnet run --project tools/MsoSnapshotPressureProbe -c Release -- --benchmark
```

It drives the actual Scope Tap hub and extracted snapshot/retry with two or
four readers at a 160 ms interval, synchronized and staggered. A synthetic
producer feeds two 64-sample channels after a 1 ms sleep. The optional CAS
gate is **only in this benchmark**. Each row reports per-reader accepted /
rejected / busy / attempts and producer pair latency percentiles. These are
process-local synthetic observations, not WPF, real acquisition timing,
physical sample synchronization, loss, or a Windows/board acceptance test.
