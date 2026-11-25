# Planar compatibility frame copy microbenchmark

```
dotnet run --project tools/PlanarHardwareCopyBenchmark -c Release
```

Measures repeated successful two-channel Int16 store-to-calibrated-buffer
copies for 356 samples per channel. Throughput counts both channels together;
the same input and output buffers are reused. The benchmark checks the copied
values, but does not exercise ingestion, allocation, network, pump, recording,
filtering, contention or rendering. It is not an end-to-end throughput test.
Compare the same build configuration, machine and runtime across revisions;
repeat and alternate their order to reduce scheduling bias.
