# Optional pyramid File Zoom lifecycle — PYR-L1..L8

On Windows, from the updated repository root, with a .NET SDK and the .NET
Framework 4.7.2 targeting pack:

```powershell
dotnet run --project tools/PyramidZoomProbe -c Debug
```

Expected final line: `PYR-L1..L8 PASS`. Send that line or the error. No board
is needed. This exercises Core plus source-extracted **fake** Scope, dispatcher
and chart controls; it is not WPF, real SciChart rendering, a Windows solution
build, a physical acquisition or the full self-test. It uses isolated
self-test temporary files. The Windows result has not been reported yet.

The optional `Pyramid preview (full file only)` checkbox starts unchecked.
The slot admits one full-file snapshot per AppDomain with up to 48 MiB
additional **element payload** and at most 4,000,000 retained samples. That is
not a cap on total or peak RAM. A 2,000,000-sample Zoom ceiling still applies.
Waiting on a different scope requires another interaction after it releases its
slot; there is no cross-scope queue. An impossible chart cap may cause the
existing gap-aware direct view to refuse too. See
`docs/PYRAMID_ZOOM_LIFECYCLE_2026-10-30.md` for all limitations.

Optional synthetic timing (allocates well over 70 MB; not a UI or RAM test):

```powershell
dotnet run --project tools/PyramidZoomProbe -c Debug -- --benchmark
```
