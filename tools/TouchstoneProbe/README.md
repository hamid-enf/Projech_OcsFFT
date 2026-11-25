# Derived one-port S11 — independent probe

`TouchstoneProbe` writes two actual `.s1p` files (model/50 Ω and hardware
LCR estimate/75 Ω) and 100,000 deterministic complex-impedance vectors.
Every output uses `CreateNew`: choose a **new empty scratch directory**;
no existing file is replaced. The data are synthetic in both files; the
hardware-labelled file checks provenance formatting, not hardware.

`compare_decimal.py` checks the emitted C# S11 against an independent
100-digit `decimal` complex quotient, including near-match, near-pole and
wide-range cases. `compare_skrf.py` uses scikit-rf's Touchstone reader and
its matrix Z-to-S conversion to check both files, frequency, reference and
complex values. A successful import does not validate calibration.

Requirements: .NET 10 SDK, Python 3 and, for the second oracle, NumPy,
SciPy and scikit-rf. For example, in a Python virtual environment install
`scikit-rf==1.9.0` and its dependencies. From the repository root:

```bash
# Use a fresh, existing directory; this example creates one outside the repo.
outdir="$(mktemp -d)"
dotnet run --project tools/TouchstoneProbe -p:EnableNet10=true -- "$outdir"
python3 tools/TouchstoneProbe/compare_decimal.py "$outdir/vectors.csv"
python3 tools/TouchstoneProbe/compare_skrf.py "$outdir"
```

Windows PowerShell (with the required SDK and Python packages installed):

```powershell
$outdir = Join-Path $env:TEMP ("ocsfft-s1p-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $outdir | Out-Null
dotnet run --project tools/TouchstoneProbe -p:EnableNet10=true -- $outdir
python tools/TouchstoneProbe/compare_decimal.py (Join-Path $outdir "vectors.csv")
python tools/TouchstoneProbe/compare_skrf.py $outdir
```

A repeated run in the same directory fails without overwriting the first
file. The generator can leave newly created partial output if an I/O error
occurs. Do not use an input capture or an important file as a destination.
These probes do not execute the WPF UI, the real net472 app, a board, ARM
firmware, or port calibration. See
[`docs/TOUCHSTONE_S1P_2026-10-28.md`](../../docs/TOUCHSTONE_S1P_2026-10-28.md)
for scope and validation evidence.
