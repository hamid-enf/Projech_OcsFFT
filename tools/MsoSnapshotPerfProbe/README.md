# Synthetic MSO snapshot comparison

This developer probe compares the **frozen snapshot method from commit
`ac1acdf219da9fe1dd1da4e611004c78f649eb3e`** with the current extracted method.
Both run against the actual `ScopeTapHub`, using synthetic feeds. It does not
run WPF, test a physical board, establish clock synchronization or measure
peak process RAM.

From the repository root on Windows with the .NET SDK and .NET Framework 4.7.2
targeting pack:

```powershell
dotnet run --project tools/MsoSnapshotPerfProbe -c Release
```

Expected: `MSO-S parity PASS`. It compares 2,400 deterministic cases, six
retention/ring boundaries and ten ring-seam/gap cases; each seam result is
also checked against the tail built directly from the input arrays. A failure
returns exit code 1 and an unsupported option returns 2.

Optional, more disruptive synthetic measurements (not pass/fail thresholds):

```powershell
dotnet run --project tools/MsoSnapshotPerfProbe -c Release -- --benchmark
dotnet run --project tools/MsoSnapshotPerfProbe -c Release -- --paced
```

`--benchmark` alternates baseline/current batches, records acceptance,
reader latency, process-wide Gen2 collections, recent per-channel gate holds
and producer waits, and an alternating stable-full comparison. `--paced`
compares a 160 ms simulated reader cadence with an intentionally unpaced reader,
for fixed wall-clock intervals, including producer throughput and wait. The
producer uses artificial 64-sample feeds and spin waits; samples, timings,
reader/producer scheduling and results can differ markedly between runs.
The 160 ms comparison is **not** a WPF timer or real-board measurement. A
faster reader can increase pressure on the producer when flooded; acceptance
or fairness is not guaranteed. Counts attributed to one call in alternating
runs can be affected by the other call's allocations and GC schedule.

The retained idle scratch cap is currently two physical slots times 65,536
doubles, or **1 MiB of payload**, not total/peak RAM. Successful full-size
output rows are owned by the caller and never returned to the pool; in-flight
snapshots and outputs are not capped by that idle budget.

After changing `TrySnapshotScopeTap`, regenerate and verify the current
fixture (the baseline is intentionally frozen):

```text
python tools/MsoSnapshotPerfProbe/generate_current.py
python tools/MsoSnapshotPerfProbe/generate_current.py --verify
python tools/MsoSnapshotPerfProbe/check_contract.py
python tools/MsoSnapshotPerfProbe/test_static_guards.py
```

`docs/MSO_SNAPSHOT_PERFORMANCE_2026-10-30.md` records the measured synthetic
workload, deliberately rejected alternatives and outstanding acceptance risks.
The short ownership/coherence test is in `tools/MsoFreshCaptureProbe`.
