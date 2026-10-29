# File Zoom probe — CAP-D70..D77

Run from the updated repository on a Windows machine with a .NET SDK and the
.NET Framework 4.7.2 targeting pack:

```powershell
dotnet run --project tools/FileZoomProbe -c Debug
```

Expected final line: `CAP-D70..D77 PASS`. Report that line or the error. Each
of the eight groups has its own minimum; the Capture section must also have
zero failures. Temporary files are created in a fresh isolated directory and
cleaned up on exit.

This tests the real Core selector and source-extracted Scope handlers with
**fake** controls/chart. It is not WPF, SciChart rendering, a Windows solution
build, board validation, or the full self-test. The independent Python
`check_zoom_oracle.py` compares a compatible built `--oracle` adapter to exact
rational expected positions. `check_file_zoom_contract.py` and
`test_static_guards.py` are structural guards, not behavioral/UI substitutes.
The extraction is maintained in `tools/LazyCaptureProbe/ScopeChecks.template`;
run that folder's generator with `--verify` to verify it is current.

The selection ceiling is two million samples, **not** a bound on total RAM or
UI latency. Only declared gap boundaries are protected; an empty ledger is not
proof that physical capture was uninterrupted. See
`docs/FILE_ZOOM_CURRENT_WINDOW_SEAMS_2026-10-29.md` for the evidence and open
limits.
