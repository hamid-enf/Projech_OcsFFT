# Measurement Suite ENOB reference

The Measurement Suite's spectral and sine-fit `Enob` values use
`max(0, (SINAD - 10 log10(1.5)) / (20 log10(2)))` at the *observed input
amplitude*. They do not know ADC full scale and do not apply a full-scale
correction. Core field comments, both onscreen displays, stats/log selectors and
CSV/log metric label now state this; the log label has changed from the old
exact text, so consumers matching that string need to update. No raw metric or
CSV column layout was changed. Negative computed bits are clamped to zero.

A coherent synthetic 0.1 V carrier plus 0.001 V second harmonic gives 40 dB
and the expected input-referred ENOB in both methods; an assumed 1 V full-scale
would differ by 3.322 bits but is *not* applied. Numeric **3/0**, source/XAML
labels **6/0**, negative controls **6/6**. These do not prove ADC performance,
standards conformance, unrelated FftMetrics, WPF display layout or Windows.

Compile Core per the playbook, then:

```sh
T="$HOME/.cache/ocsfft-lab-tools"; D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"; CORE="$HOME/sessionwork/ACTUAL-CURRENT-CORE"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
O="$(mktemp -d "$HOME/enob-probe.XXXXXX")"
python3 tools/MeasurementEnobProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$CORE" --out "$O/numeric"
python3 tools/MeasurementEnobProbe/check_labels.py
python3 tools/MeasurementEnobProbe/test_guards.py
```
