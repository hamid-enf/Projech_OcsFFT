# Planar bridge fixed-frame allocation probe

```
dotnet run --project tools/PlanarBridgeAllocationProbe -c Release -- /path/to/new-scratch.enfdeep
```

Requires a non-existing scratch file and sufficient free disk. It is retained
for inspection; delete it after use. Fixed 390-sample, two-channel Int16 bursts
flow through the actual store, compatibility taps and asynchronous ENFDEEP2
writer. It checks every tap and recorded value and the counts, gaps and faults.
Producer-thread allocation and elapsed time exclude writer-thread allocations
and final close/read. Fixed bursts are not paced and do not model ENF/UDP, WPF,
filtering, start/stop tail or real hardware. Compare repeated runs on the same
machine, runtime and build configuration; no end-to-end rate is established.
