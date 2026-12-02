# Planar advanced trigger scan probe

```sh
dotnet run --project tools/PlanarTriggerProbe -c Release
```

Requires an x64 .NET 10 SDK. Uses the actual Core session, store and advanced
runner. It fills a 3-plane Int16 store with 1,200,128 constant samples/channel,
then separately scans it ten times with a non-firing rising-edge trigger.
Two warmups are followed by eight alternating runs with and without the
optional per-attempt runner diagnostics. The scanner's small internal read
counters exist in both paths, so this is not an original-uninstrumented versus
instrumented comparison. Each sample is fed; the cursor and result are checked. The nominal 3 MS/s is only timestamp metadata, not a paced source.

This deliberately excludes concurrent producer writes, UDP/network/board,
front-end work, UI, trigger firing and capture copy, scheduling pressure,
gaps, other trigger families and sustained behavior. It is a microbenchmark,
not a lossless real-time claim or an explanation of a device log. Repeat on the
actual Windows machine in Release and report the runtime, host and competing
workloads; the numbers from different hosts/runtimes are not interchangeable.
