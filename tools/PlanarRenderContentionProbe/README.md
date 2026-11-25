# Planar render-fold contention probe

```
dotnet run --project tools/PlanarRenderContentionProbe -c Release -- 2000000 15 0.25 2048
```

A paced synthetic two-channel Int16 source feeds a planar session. At about
30 Hz the foreground thread snapshots the store and folds both channels under
its writer lock. It reports actual observed source throughput, source debt,
fold attempts, average and maximum wall time. Measurements include scheduling;
the maximum is from these attempts, not a worst-case latency bound. A stale
snapshot can be rejected. Window size is limited to one second by the tool;
actual retained coverage is also constrained by the store capacity.

This exercises the core folding primitive in parallel with synthetic ingest,
not Scope, the compatibility drain, actual drawing, cursor, conditioning,
recording, Ethernet or hardware. It has no waveform oracle: the dedicated core
self-tests compare the fold against a scalar oracle. A successful exit only
means folds completed and the session reported no fault/rejection, not that a
specific rate, latency, or physical losslessness is certified.
