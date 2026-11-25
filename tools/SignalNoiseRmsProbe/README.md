# Signal Lab band-limited noise RMS

`NoiseBand` now has an opt-in `NoiseNormalizeOutputRms` mode. For white,
independent, zero-mean Gaussian samples with standard deviation equal to the
requested RMS, the one-pole recursion uses `a = 1-exp(-2*pi*fc/fs)` and
`y[0] = x[0]; y[n] = (1-a)*y[n-1] + sqrt(a*(2-a))*x[n]`. In the stationary
ensemble this preserves the input variance. A finite capture, especially at
very narrow cutoff, can differ significantly; no finite-window normalization,
clipping guarantee, or exact Butterworth/-3 dB response is claimed.

Saved recipes without `noise_normalize_output_rms` retain the old pre-filter
RMS and identical seeded Core stream; the key is only serialized when true.
New UI selection and the generated Noise preset default on, the checkbox
explicitly names the statistical target and legacy behavior, and loading an old
recipe unchecks it. The UI's sample-rate propagation used to silently rewrite
Nyquist/full-band noise cutoffs to `0.45*fs`: it now preserves the actual
request. **Compatibility:** old saved recipes with an explicitly full-band
cutoff can therefore produce white noise in the UI where the old UI silently
filtered them; this is a deliberate correction, not bit-identical behavior.
A saved cutoff already changed to `0.45*fs` cannot be reconstructed.

Core baseline **1/7** → **8/0**. Eight 500k-sample windows (48/480/4800/24000
Hz, seeds 1 and 42, fs=48 kHz, target 0.2) are within fixed 6%/3% tolerances;
48 Hz measured 0.203214 and 0.203926. Tests also use an independent recurrence,
legacy stream oracle, arbitrary chunk/reset, exact fullband and recipe
round-trip. Core compiled mutants **8/8**. The actual extracted App propagation
method baseline **0/3** → **3/0**, mutants **2/2**. Source/XAML wiring
**1/1** and negative controls **4/4**. All are synthetic; no actual WPF,
Windows, DAC output or board is tested.

```sh
T="$HOME/.cache/ocsfft-lab-tools"; D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"; CORE="$HOME/sessionwork/ACTUAL-CURRENT-CORE"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
O="$(mktemp -d "$HOME/noise-rms.XXXXXX")"
python3 tools/SignalNoiseRmsProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$CORE" --out "$O/core"
python3 tools/SignalNoiseRmsProbe/run_mutations.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$CORE" --out "$O/mutants"
python3 tools/SignalNoiseRmsProbe/run_app_rate.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$CORE" --out "$O/app"
python3 tools/SignalNoiseRmsProbe/test_app_mutants.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$CORE" --out "$O/app-mutants"
python3 tools/SignalNoiseRmsProbe/test_wiring.py
```
