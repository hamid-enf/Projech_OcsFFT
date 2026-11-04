# Modulation parameter boundaries — R536

Tests actual `ModulatedSignal` and `SignalRecipe` with synthetic sources. The
same executable can be run against a previously compiled Core for a historical
comparison; R535 had **11 pass / 36 fail** while the R536 parameter guards have
**47/0**; **16/16** compiled mutants tripped their named assertions. Named tests cover NaN and both infinities for carrier amplitude,
AM/FM/PM/ASK controls, FSK mark and later Multi-FSK tones, recipe validation,
empty and single-element tone tables, and valid chunk/reset behavior in all
nine modes. Finite signed amplitude/deviation is deliberately preserved.

This fixture covers *parameter validation only*. The separate
[stream probe](../SignalModulationStreamProbe/README.md) covers observed
nonfinite child samples and instantaneous FM/PM steps from R537 onward. The
actual output amplitude range, modulation sidebands, anti-aliasing, physical
DAC rails and Windows UI remain open. The source table is copied, not claimed
atomic with concurrent edits; the child `ISampleSource` remains shared.

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$T/refs/v4.7.2"
O="$HOME/sessionwork/modulation-fresh" # new scratch paths outside checkout
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
python3 tools/SignalModulationProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/test"
python3 tools/SignalModulationProbe/run_mutations.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/mutants"
```

Mutation builds must compile and trigger the named assertion; build failures
are not counted as catches. This does not execute Windows, WPF, a DAC or an
STM32 board. The wider source generator can carry other unvalidated values and
is not covered by this parameter-specific change.

## R541 — the AM/DSB upper sideband at Nyquist (unverified build)

`SignalRecipe.Validate()` now refuses AM/DSB-SC when `carrier + fm` reaches or
passes Nyquist, because that sideband folds back into the band on a DAC with no
anti-alias filter. Only a plain single-tone modulator has a known fm; two tones,
tables, noise, layers and channel B stay unchecked rather than guessed.

Two checks were added: the rule (inside accepted, at/over Nyquist refused, exact
Nyquist refused, DSB too, two-tone silent) and the physics (Goertzel on a
directly built AM wave: carrier 2.000 at 3 kHz, lower 0.500 at 500 Hz, the folded
image 0.500 at 4500 Hz, nothing at 5500 Hz). Three mutations target the rule.

**These were written where no C# compiler exists, so they have NOT been compiled
or executed.** Text-only checks passed (BOM 516/0, brace balance clean). Treat the
round as pending until the owner's build runs the commands in
docs/THREE_SESSION_PROGRESS_R541_2026-11-03.md.
