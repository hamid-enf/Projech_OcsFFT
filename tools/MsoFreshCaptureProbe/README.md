# Fresh MSO / observed hub probe

The short Windows command, from the repository root, is:

```powershell
dotnet run --project tools/MsoFreshCaptureProbe -c Debug
```

Expected: both `CAP-M9 PASS` and `CAP-M14..M18 PASS`. The program executes the
Capture & session Core section (including 30 returned-word planning assertions),
**14 prior hub checks** and **63 producer/ring checks** using the production
ScopeTapHub with synthetic feeds. A private temporary
directory isolates the capture fixtures. A missing test registration or a
failure causes exit 1. It needs the .NET SDK and .NET Framework 4.7.2 targeting
pack. It links the production hub and Transport type but never opens a board.

This command does **not** build or run the WPF window, the extracted handler,
the full self-test suite, a hardware board, or physical synchronization. The
MSO UI's burst guards need their own WPF/board validation.

For developers with Python and the .NET 10 SDK, optional targeted probes are:

```text
python tools/MsoFreshCaptureProbe/check_window_stubs.py
python tools/MsoFreshCaptureProbe/check_real_hub.py
python tools/MsoFreshCaptureProbe/check_scope_producer.py
python tools/MsoFreshCaptureProbe/check_returned_projection.py --cases 100000
```

The window probe extracts actual methods and surrounds them with fake
controls/board/dispatcher; the hub probe compiles the actual ring with
synthetic data and exercises concurrent transitions. The scope producer probe
extracts selected Scope methods with fake controls and the real hub; it is
separate from the short Windows command. The independent oracle
uses exact Python integer ratios. None is a Windows/WPF or board test. Their
`--emit-cs` options require a new file, for use with another compatible
compiler/runtime; `--window-source` permits old-source comparison without
switching branches. Details and remaining risks:
`docs/MSO_FRESH_EPOCH_BURSTS_2026-10-28.md` and
`docs/MSO_PRODUCER_LEASE_2026-10-28.md`.
