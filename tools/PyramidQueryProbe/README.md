# Pyramid query cancellation and lifetime — PYR-Q1..Q8

On Windows, in PowerShell at the updated repository root, with a .NET SDK and
the .NET Framework 4.7.2 targeting pack:

```powershell
dotnet run --project tools/PyramidQueryProbe -c Debug
```

Expected final line: `PYR-Q1..Q8 PASS`. Send that line or the error. No board
is needed. The Core tests inject deterministic cancellations after real bucket
and projection boundaries; the oracle independently scans raw synthetic
samples and declared seams. It also runs the existing bounded slot stress.
This is not WPF, SciChart, a Windows solution build, a physical acquisition,
peak-RAM validation or the full self-test.

Cancellation remains cooperative: one already-started bucket operation is
allowed to finish, and caller buffers may contain partial data after failure;
they must not be published. Counts are committed only on success. The dense
seam skip operates inside the owned index; File Zoom still validates the
original ledger separately and can do work linear in the ledger length. The
optional product preview remains default-off and its 48 MiB extra element
payload reservation is not a total or peak RAM cap.
