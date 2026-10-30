# Pyramid snapshot and File Zoom integrity — PYR-I1..I8

On Windows, from the updated repository root, with a .NET SDK and the .NET
Framework 4.7.2 targeting pack:

```powershell
dotnet run --project tools/PyramidIntegrityProbe -c Debug
```

Expected final line: `PYR-I1..I8 PASS`. Send that line or the error. No board
is needed. This runs selected Core self-tests, a source-extracted **fake**
Scope/chart/dispatcher, a boolean-grid seam oracle and controlled worker
stress. Controlled fake hooks also check replacements between ledger validation
and preview, and just before publication. They intentionally violate the input
stability contract; they do not prove ordinary use mutates input or that every
race is detected. It is not WPF, real SciChart, a Windows solution build,
physical capture, peak-RAM verification or the full self-test.

The producer must keep samples, typed ledger and metadata stable for the
whole cache lifetime. Array-reference checks are defensive; in-place edits,
change-then-restore races and simultaneous mutation are not reliably detected.
Only the current window's already-validated declared seam positions are
compared; absent or unchanged declared gaps do not prove physical continuity.
The default-off preview's 48 MiB element-payload reservation is not a total
or peak RAM cap. Details: `docs/PYRAMID_SNAPSHOT_INTEGRITY_2026-10-30.md`.
