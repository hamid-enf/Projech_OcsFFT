# Bounded capture pyramid probe — PYR-C1..C8

From the updated repository on Windows, with a .NET SDK and the .NET Framework
4.7.2 targeting pack:

```powershell
dotnet run --project tools/PyramidCaptureProbe -c Debug
```

Expected final line: `PYR-C1..C8 PASS`. Report that line or the error. The
runner requires every Core group's minimum, zero failures in the Capture
section, the direct-source oracle and the source-extracted **fake** chart
handoff. It creates and deletes isolated temporary test files; no board is
needed.

This is not WPF, real SciChart rendering, a Windows solution build, a physical
acquisition, or the full self-test. The Core `CapturePyramidView` has no WPF or acquisition dependency. A later
change connects an optional, default-off, fully loaded File Zoom preview; see
`docs/PYRAMID_ZOOM_LIFECYCLE_2026-10-30.md`. Declared seams and observed
non-finites are handled conservatively; empty/legacy ledgers and checksums do
not prove physical continuity or header authenticity.

Optional deeper local checks (not part of the simple card):

```powershell
dotnet run --project tools/PyramidCaptureProbe -c Debug -- --exhaustive
dotnet run --project tools/PyramidCaptureProbe -c Debug -- --benchmark
```

The exhaustive oracle checks 1,603,712 small viewports. The benchmark creates
5 million samples and an owned index; it needs well over 90 MB in addition to
runtime, query, chart and other application memory. It reports point counts,
latency and two observed memory deltas, not peak RAM, end-to-end rendering,
hard deadlines or a target-machine acceptance. Its two projections use
different bucket partitions. Results and limits are recorded in
`docs/PYRAMID_CAPTURE_BUDGET_SEAMS_2026-10-29.md`.
