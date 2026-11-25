# Paced planar acquisition soak probe

```sh
dotnet run --project tools/PlanarAcquisitionSoak -c Release -- 10000000 60 2
```

Arguments are nominal samples/second/channel, duration in seconds, and channel
count (1–4). The paced synthetic counter feeds the actual synchronous live
session and planar store with a retention request of 1,048,576 samples per
channel. A concurrent 30 Hz reader checks up to 32 freshly published
synchronized samples/channel, and folds the newest 65,536 samples into a
256-bucket envelope per channel in one synchronized, writer-blocking store
operation. It reports
achieved per-channel sample rate, aggregate raw input bytes,
nominal deficit and paced debt, gaps, rejects, faults, consistency checks,
evictions, stale-boundary retries, peak nominal deficit and the slowest reader
pass. It prints 30-second progress intervals and reuses reader buffers. The display
reader retries a stale boundary at most twice and counts every retry. A nominal rate is not evidence of
throughput. PASS requires no observed errors, gaps, snapshot evictions or
abandoned or incomplete envelope folds (once the view has enough samples);
>=99% requested
rate with no more than 0.1 seconds of nominal deficit both at the end and at
any sampled observation after the first two seconds; at
least 27 reader passes/s on average; and a longest pass no greater than 50 ms.
These are probe thresholds, not a product SLA. The exit code is nonzero when
these checks fail. Sampling 32 values per pass does not prove every sample,
and PASS is not a hard real-time or infinite-duration guarantee.

This is CPU-side synthetic generation, session, store and a display-like reader,
not a physical acquisition, network/USB/PCIe transport, actual WPF rendering,
metrology, recording, or a lossless hardware certification. Run longer tests
on the target Windows/.NET 10 machine for each channel count, encoding,
retention, view and realistic load. Record device/transport counters and use a
known physical test signal and independent clock/skew measurements as well.
