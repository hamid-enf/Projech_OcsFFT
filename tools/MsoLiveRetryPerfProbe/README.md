# Synthetic live-retry load probe

`Methods.generated.cs` extracts the current production snapshot and retry
helper unchanged. The small `Live` adapter mirrors their live call sites;
synthetic producers feed the real hub. This is **not** WPF, a real board, a
clock synchronization test, a guarantee of fairness, or a peak-RAM measure.

With the .NET SDK and .NET Framework 4.7.2 targeting pack on Windows:

```powershell
dotnet run --project tools/MsoLiveRetryPerfProbe -c Release
```

Expected: `MSO-A perf parity PASS`. This only checks equal stable output and
caller ownership, not performance. For an optional disruptive load measurement:

```powershell
dotnet run --project tools/MsoLiveRetryPerfProbe -c Release -- --benchmark
```

The benchmark randomizes run order, compares no reader, single snapshot and
one retry over the same fixed wall time per scenario, and varies chunk size,
producer pacing, snapshot depth and reader cadence. The 160 ms cadence is a
simulation, **not** a DispatcherTimer test. Producer pair duration includes
both feeds, scheduling, GC and measurement overhead; it is not raw lock wait.
The hub's gate-wait maximum is separately reported, while its p99 covers only
the last 256 waits. Reader/producer timing samples are capped at the first two
million and the recorded/total counts make truncation visible. Percentiles and
maxima need sufficient samples and can vary with scheduling and machine load;
none is an acceptance threshold. See the snapshot retry report for limitations.

Regenerate and check the extracted methods after a production edit:

```text
python tools/MsoLiveRetryPerfProbe/generate_methods.py
python tools/MsoLiveRetryPerfProbe/generate_methods.py --verify
```
