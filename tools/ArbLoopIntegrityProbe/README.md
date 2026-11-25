# Arb loop geometry and averaging: R282.502

The Editor's default **Periodic (loop)** resamples at phase `j*n/m` with
last-to-first interpolation and smooths with a wrapped centered window. Its
explicit **Endpoints (one-shot)** choice preserves the prior endpoint-inclusive
resampler and prior partial-edge smoothing. The old `ArbTableOps.Resample` and
`Smooth` public APIs retain their old boundary contracts. Editing is destructive
but undoable; an invalid resample must not consume an undo entry.

Changing table length while holding DAC sample rate fixed changes the played
period and frequency. Neither resampler has an anti-aliasing filter; this is
linear interpolation, not band-limited rate conversion. Periodic smoothing
requires a window of 1..N; an even window is centered half a sample left. The
Scope preset tooltip identifies one-pole causal LP/HP and their bandpass
cascade, startup and phase shift; these are not zero-phase or Butterworth.

`MathEngine.MovingAverage` uses compensated rolling sums, with NaN and each
infinity counted only in their own windows. Partial edges and even-window
placement remain as before; results can differ in floating-point rounding from
legacy recomputation. To retain the legacy IEEE overflow behavior and recover
when giant finite values leave a window, exceptionally large magnitudes use a
**direct O(n*w) fallback**, not the ordinary O(n) path. Rounding/error is not
zero and an arbitrary pathological signal is not a verified DSP measurement.

## Independent evidence

- Same C# oracle: baseline **6/12** and corrected **18/0**; 1,200 periodic
  resamples, 1,200 periodic smooths and 1,500 nonperiodic smooths use a direct
  independent index/window oracle, including NaN, infinities, extreme values,
  `int.MaxValue`, even widths and rejected sizes. These counts are checks,
  not hardware captures.
- On this sandbox, n=80,000, width 3 vs 1001 measured about **0.39/41.1 ms**
  before vs **3.4/3.6 ms** after (JIT warm, minimum of two). A narrow window is
  slower after compensation; timings are illustrative, not a real-time promise.
- The **actual handler bodies** with fake controls compare baseline **1/8**
  with **9/0**; XML controls test the actual XAML and seven negative controls.
  They are not WPF execution.
- Thirteen separately compiled Core/UI mutants must yield their named failure;
  this is stronger than source-string presence but still synthetic.

## Reproduce on Linux

Build Core/Transport first and then use the paths in the build playbook:

```sh
R="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$R/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 tools/net472_compile_probe.py --dotnet "$R/sdk/dotnet" \
  --csc "$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" --refs "$R/refs/v4.7.2" \
  --out "$HOME/sessionwork/arb-build"
for script in run_linux.py run_ui.py run_mutations.py; do
  python3 "tools/ArbLoopIntegrityProbe/$script" --dotnet "$R/sdk/dotnet" \
    --csc "$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" --refs "$R/refs/v4.7.2" \
    --core-dir "$HOME/sessionwork/arb-build" --out "$HOME/sessionwork/arb-${script%.py}"
done
python3 tools/ArbLoopIntegrityProbe/test_xaml.py
```

Each output directory must be new and outside the checkout. Actual Windows/WPF,
rendering, saved/exported table workflows, physical DAC frequency/phase and
throughput remain unverified; retain SciChart and its rollback path.
