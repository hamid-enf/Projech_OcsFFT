# Planar compatibility and ENFDEEP2 paced probe

```
dotnet run --project tools/PlanarApproximateRecordProbe -c Release -- 3000000 6 /path/to/new-scratch.enfdeep
```

The path must not exist. The probe writes a real file, reads it back, and
leaves it for inspection. Delete it afterward. It sends synthetic Int16 data
through a planar store, compatibility taps, stream pump and ENFDEEP2 recorder.
Only the pumped data are checked value-by-value; the file is checked by count,
not by its values. This is not an ENF board, UDP, WPF, Windows scheduling, or
end-to-end completeness measurement. The observer itself changes the workload.

The frame statistics are recorded by a synchronous subscriber after the
session, on the synthetic device's single producer thread. A rejected frame
larger than `MaxSynchronizedDisplayPoints` triggers the size guard. A rejection
at or below that size has a different reason; this probe does not isolate it.
Only the first eight rejection positions are retained, although counts and the
maximum frame size cover the complete run. Timing is elapsed time at the
observer, not a hardware arrival timestamp. A rejected last frame need not
produce a later visible tap gap; the session rejection counter is still checked.

To reproduce an oversized catch-up frame, optionally inject one producer
stall after its first frame:

```
dotnet run --project tools/PlanarApproximateRecordProbe -c Release -- 3000000 4 /path/to/other-scratch.enfdeep 60
```

The optional integer is the requested sleep in milliseconds (0–1000). Actual
scheduling varies. A run with a rejection intentionally returns exit code 1,
not success. The injected delay is not a model of real board or network loss.
