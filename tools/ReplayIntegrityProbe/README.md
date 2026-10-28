# CAP-R1 — focused replay-integrity check

From a **Windows** repository checkout with the .NET SDK and .NET Framework
4.7.2 targeting pack, run from the repository root:

```powershell
dotnet run --project tools/ReplayIntegrityProbe -c Debug
```

The last line should begin **`CAP-R1 PASS`**, and the process should exit 0.
If it says `FAIL` or `ERROR`, keep the output and report it. The command runs
the actual Core `Capture & session` self-test section, including the CAP-R1
replay assertions. Other self-test sections are skipped; this is not the full
Windows self-test or a WPF/build/hardware test.

The tests write small synthetic captures only in a fresh private temporary
directory. They verify that clean recordings replay their real sample words,
while the currently unrepresentable integrity cases fail before frames are
emitted. No existing user capture is overwritten. This conservative whole-file
refusal is temporary: it is not seam-aware playback, and a recording with no
reported gap is not proof that a physical capture was lossless.
