# CaptureSnapshotProbe

Synthetic Core reader and source-extracted fake Scope checks for CAP-D46..D53.
It does **not** run WPF, a Windows build, hardware, the complete self-test, or
prove that a mutable file or acquisition is continuous/authentic.

On Windows with the .NET Framework 4.7.2 targeting pack:

```powershell
dotnet run --project tools/CaptureSnapshotProbe -c Debug
```

The expected final line is `CAP-D46..D53 PASS`. The runner requires the
individual Core and fake-control groups as well as a zero-failure Capture
section, and uses an isolated temporary directory.

`check_reader_oracle.py` is a separate deterministic Python byte-level
oracle for an already-built compatible probe assembly; run with `--dotnet`
and `--assembly`. The default UI test does not require Python.
The separate `test_static_guards.py` exercises the textual out-parameter,
framework-type and file-sharing checks; the repository static suite runs it.

See `docs/CAPTURE_SNAPSHOT_CANCELLATION_2026-10-29.md` for boundaries and the
remaining memory, WPF, seam and capture-integrity work.
