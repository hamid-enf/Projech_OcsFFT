# LCR voltage-divider conversion — independent probe

The tool emits 100,000 deterministic finite gain/phase/reference-resistor
vectors and the C# Core's complex impedance estimate. The Python oracle uses
its own `complex` division to compare `Z = Rref * H / (1-H)` for each vector.
The numerical refusal around `H=1`, zero transfer, bad values and extreme
gains are covered separately by the registered Core self-test. A second mode
emits 100,000 wide-range complex components and the C# impedance magnitude;
the Python oracle checks it against `math.hypot`. The output files are scratch
data, not hardware measurements or Touchstone/S-parameter files.

Requirements: .NET 10 SDK and Python 3. From the repository root:

```bash
# Pick a new path: the generator will not overwrite an existing file.
dotnet run --project tools/ImpedanceDividerProbe -p:EnableNet10=true -- /tmp/lcr-divider-vectors.csv
python3 tools/ImpedanceDividerProbe/compare_complex.py /tmp/lcr-divider-vectors.csv
dotnet run --project tools/ImpedanceDividerProbe -p:EnableNet10=true -- --magnitude /tmp/lcr-magnitude-vectors.csv
python3 tools/ImpedanceDividerProbe/compare_magnitude.py /tmp/lcr-magnitude-vectors.csv
```

Windows PowerShell:

```powershell
$outfile = Join-Path $env:TEMP ("lcr-divider-" + [guid]::NewGuid().ToString("N") + ".csv")
dotnet run --project tools/ImpedanceDividerProbe -p:EnableNet10=true -- $outfile
python tools/ImpedanceDividerProbe/compare_complex.py $outfile
$magfile = Join-Path $env:TEMP ("lcr-magnitude-" + [guid]::NewGuid().ToString("N") + ".csv")
dotnet run --project tools/ImpedanceDividerProbe -p:EnableNet10=true -- --magnitude $magfile
python tools/ImpedanceDividerProbe/compare_magnitude.py $magfile
```

`Rref` is the physical series resistor used for the LCR divider, not the `Z0`
of an RF port. A voltage transfer `H` is not automatically an S21 parameter.
The current numerical cutoff for `|1-H|²` is conservative and inherited from
the existing UI, not a characterized accuracy or calibration limit.
