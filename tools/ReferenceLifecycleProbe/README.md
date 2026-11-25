# ReferenceLifecycleProbe

Synthetic Core and source-extracted fake Scope checks for CAP-D54..D61.
It is **not** a WPF or Windows build, board test, full self-test, or proof of
file authenticity or acquisition continuity. It uses temporary files,
including a synthetic reference of about 32 MB, and cleans them up afterward.

On Windows with the .NET Framework 4.7.2 targeting pack:

```powershell
dotnet run --project tools/ReferenceLifecycleProbe -c Debug
```

The expected final line is `CAP-D54..D61 PASS`. Each round has an independent
minimum count, and any failure in the Capture section or fake controls fails
the runner. Header/length checks detect observable changes, not every possible
in-place change; verified payload reads also check the declared checksum.
Cancellation is cooperative and cannot interrupt an already blocked OS read.
