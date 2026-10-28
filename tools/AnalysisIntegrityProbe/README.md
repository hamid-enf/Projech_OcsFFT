# CAP-A1 — direct analysis integrity

On Windows, with a .NET SDK and the .NET Framework 4.7.2 targeting pack,
from the repository root run:

```powershell
dotnet run --project tools/AnalysisIntegrityProbe -c Debug
```

Expected: `CAP-A1 PASS`. The command runs the actual Core capture/session
section and requires at least 33 CAP-A1 checks; fixtures use a private
process-local temporary directory. A `FAIL`, `ERROR` or nonzero exit is not
a pass. This does **not** test the real WPF windows, Windows UI rendering,
streaming hardware, or all Core sections.

The two file-open handlers are additionally exercised with fake WPF controls
by `python tools/AnalysisIntegrityProbe/check_window_stubs.py` on a machine
with the .NET 10 SDK. This compiles the methods extracted from the actual
source, not hand-copied handler logic. It is a headless wiring check, not a
real WPF integration test. `--emit-cs <new-path>` instead writes the stub
for a separately supplied compiler.

CAP-A1 is a conservative refusal, not seam-aware analysis: both Eye and
Measurement reject v1 reported gaps, interruption/recovery or explicit
provenance, exact unowned v2/v3 gap keys, and a digital group with segment
boundaries. The whole file is checked even when an analog channel looks
unaffected. Unreported loss and sample provenance remain unknown. MSO, live
sources, seam-aware analysis and real Windows/WPF validation remain open.
