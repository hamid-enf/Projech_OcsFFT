# Gap-burst allocation probe

From the repository root, using an x64 .NET 10 SDK:

```sh
dotnet run --project tools/GapBurstProbe -c Release
```

It checks 20,000 monotonic gaps with a fixed 1,024-gap retention window,
including exact totals and an old immutable snapshot. It prints writer-thread
allocation and elapsed time; there is no timing pass threshold. This exercises
only the gap ledger with one snapshot after each record-and-prune pair. It is
not a real ENF acquisition, WPF display, network, recording or throughput test.
