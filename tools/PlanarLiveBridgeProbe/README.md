# Planar live compatibility-pipeline probe

Run on an x64 .NET 10 SDK:

```
dotnet run --project tools/PlanarLiveBridgeProbe -c Release -- 2000000 30
```

Pass an optional final `8` or `16` to choose Int8 or Int16 input (default 16):

```
dotnet run --project tools/PlanarLiveBridgeProbe -c Release -- 2000000 30 8
```

Two paced synthetic channels flow through the planar session, its
calibrated-copy compatibility taps, a real `StreamPump`, and a checking
consumer. Every drained value and wire index is compared with the synthetic
counter. The fake ingress recording sink only counts samples; it does not write
a file. It checks for drops, faults and paced debt using strict local thresholds.
This is not a WPF/chart, ENF transport, physical board, disk, UI, filtering,
losslessness, throughput ceiling or release-certification test.
