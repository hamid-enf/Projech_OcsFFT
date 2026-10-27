# Welch PSD — independent numerical probe

This probe is for Phase 3.3's **file-independent numerical core**, not a
Windows/WPF, hardware or full-phase acceptance test. It writes deterministic
input samples and nine C# PSD results to a new JSONL file; the Python script
recomputes the curves using NumPy/SciPy's `signal.welch` per continuous run,
weighting each run by its number of complete frames. The vectors are scratch
output and should not be committed.

Requirements: .NET 10 SDK, Python 3, NumPy and SciPy. From the repository root:

```bash
# Choose a NEW scratch path: the probe refuses to overwrite a file.
dotnet run --project tools/WelchPsdProbe -p:EnableNet10=true -- /tmp/welch-vectors.jsonl
python3 tools/WelchPsdProbe/compare_scipy.py /tmp/welch-vectors.jsonl
```

On Windows use a new path in the user's temporary directory instead of `/tmp`.
For Windows PowerShell, for example:

```powershell
$outfile = Join-Path $env:TEMP ("welch-" + [guid]::NewGuid().ToString("N") + ".jsonl")
dotnet run --project tools/WelchPsdProbe -p:EnableNet10=true -- $outfile
python tools/WelchPsdProbe/compare_scipy.py $outfile
```

The eight existing windows are checked, including periodic cosine-family
windows and the repository's symmetric Kaiser/Gaussian definitions. Kaiser's
existing `I0` approximation uses a slightly looser tolerance than the other
windows. Cases include gated inputs, 0/50/75% overlap, per-frame mean removal,
reported seams and the two-point DC/Nyquist case. The script independently
checks all bins, ENBW, frame counts, used/short runs and discarded tails.

The PSD is in **input-unit²/Hz**. It is V²/Hz only when the input is volts;
converting to dBm/Hz requires an explicit resistance. The C# in-app self-test
also uses a direct DFT, verifies file/provenance guards and checks CSV zero
values. Absence of a reported seam never proves physical continuity.
