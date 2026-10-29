# Verified sparse-file display probe — CAP-D78..D85

From the updated repository on Windows, with a .NET SDK and the .NET Framework
4.7.2 targeting pack:

```powershell
dotnet run --project tools/FileSparseProbe -c Debug
```

Expected last line: `CAP-D78..D85 PASS`. Report that line or the error. The
runner requires every group's minimum and zero failures in the Capture
section. It creates and deletes temporary synthetic files, including one just
over 32 MB. It does not require the board.

This is a Core check plus source-extracted chart/Scope handlers with **fake**
controls, dispatcher and series. It is not WPF, actual SciChart rendering, a
Windows solution build, a board test or the full self-test. The individual
rounds and limits are in `docs/FILE_SPARSE_SEAMS_2026-10-29.md`.

The optional `--oracle` emits 3,000 reproducible synthetic cases. Pipe those
records into `check_sparse_oracle.py`, and separately check the producer's
exit code, to compare with a Python implementation. `check_file_sparse_contract.py`
and `test_static_guards.py` are structural probes, not behavioral substitutes.
The source-extracted fixtures are maintained by the generators under
`tools/LazyCaptureProbe` and `tools/FileSeamRenderProbe`.

A sparse result is display-only: at most 4,096 buckets and 8,192 points, not a
full RAM or latency guarantee. Complete declared gap ledgers and observed
non-finite samples are handled conservatively; unknown/unreported loss,
authenticity, immutable files and physical continuity are not established.
The immediate strided preview remains unverified and may bridge gaps.
