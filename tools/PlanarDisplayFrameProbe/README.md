# Direct planar display-frame probe

```
dotnet run --project tools/PlanarDisplayFrameProbe -c Release -- 2000000 30 0.25
dotnet run --project tools/PlanarDisplayFrameProbe -c Release -- 2000000 30 0.0005
```

A paced synthetic two-channel counter feeds the planar store while the frame
builder runs around 30 Hz. The first window normally uses pyramid envelopes;
the second uses individual points. It verifies all points in point mode and
checks one value in every 32nd envelope bucket against the reported extrema.
These are sampled checks, not a complete independent envelope oracle (the core
self-tests provide a separate scalar comparison). Times include scheduling.

The builder takes a common boundary/calibration and refuses stale retained
boundaries. Its arrays are reused and valid only until the next call. The
window is unconditioned beyond hardware calibration, and the frozen snapshot
still carries the session's estimated-index flag. Empty/out-of-retention
portions are not evidence of device loss. The store lock blocks ingestion
during the frame copy/fold. This probe does not run Scope, WPF drawing, the
legacy bridge, Ethernet, a board, recording, or front-end filter processing.
