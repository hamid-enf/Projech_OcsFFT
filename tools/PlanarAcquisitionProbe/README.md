# Planar acquisition throughput probe

From the repository root, on an x64 system with the .NET 10 SDK:

```sh
dotnet run --project tools/PlanarAcquisitionProbe -c Release -- 3
```

The optional number is the timed duration in seconds per case (0.5–60).
The probe warms the store, then measures one and two channels of prebuilt
Int8 and Int16 data (including four-channel Int16) and one and two channels
of Float64 data. It reports samples per second **per channel**, aggregate raw
input bytes per second (decimal GB/s, not total memory traffic), and whether
AVX2 is available. The frame sample-rate field is metadata, not a pacing limit. It measures CPU-side store ingestion and pyramid
maintenance only: repeated in-memory buffers, no transport, live generation,
rendering, metrology, recording, or real-time scheduling. It is not an
end-to-end device benchmark or proof of lossless continuous acquisition.
Actual throughput depends on the transport and protocol, source, host CPU,
memory, runtime, storage, display, and workload; none is assumed to be the
sole bottleneck. The current unsegmented store explicitly rejects retention
requests above 2^32 samples/channel and may exhaust memory well below that;
this is a retention implementation limit, not a sample-rate cap.
