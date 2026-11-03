# Fractional sweep and phase-origin probe — R282.510

This tests the actual Core `SweepGenerator`, `ListSweepGenerator`, `SignalRecipe` and `SignalFactory`, **not** a Windows/WPF build, DAC, board, sample clock or anti-aliasing guarantee. A fractional sweep period now carries its fractional overshoot around the loop. For a 2.5-sample period the positions are 0, 1, 2, 0.5, 1.5, 0, … rather than repeating 0, 1, 2. A list sweep likewise preserves the remainder across the *whole list*; it does not restart each dwell as an independent oscillator. Carrier phase is carried across boundaries and chunks. A sub-sample sweep is allowed in the discrete model, but no analog fidelity is implied.

Old constructors and recipes without `sweep_zero_phase` retain their advance-first phase origin. The explicitly selected option emits the initial zero-phase carrier before advancing it; all four factory modes carry the choice and serialization preserves it. Periods with an integral number of samples retain the legacy waveform in the tested cases; **fractional-period output changes deliberately**. Finite time, frequency and a representable sample grid are checked; duration grids above 2^53 samples are refused rather than claiming exact double increments. Logarithmic interpolation prevents an extreme finite endpoint ratio from becoming infinite/zero. This does not validate arbitrary nonfinite amplitudes elsewhere.

The independent integer-rational oracle covers 204 mode/grid cases, explicit sample sequences, legacy byte-level behavior over 40,000 points, chunk/reset, invalid grids, extreme exponential endpoints, recipe round-trips and old-recipe fallback. Named compiled mutants and XAML/source negative controls are separate. The checkbox uses a fake-name metadata type-check; no visual or physical test is claimed. For the separate unchanged tone/DAC triangle conventions, DC and naive alias warning see [shape contract](../SignalShapeContractProbe/README.md).

Rebuild from an unchanged checkout with prerequisites from the [playbook](../../docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). All outputs must be NEW outside the checkout:

```bash
R="$HOME/.cache/ocsfft-lab-tools"; O="$HOME/sessionwork/sweep-example"
export LD_LIBRARY_PATH="$R/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"; RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$R/refs/v4.7.2" --out "$O-core"
python3 tools/SignalSweepProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O-core" --out "$O-probe"
python3 tools/SignalSweepProbe/run_mutations.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O-core" --out "$O-mutants"
python3 tools/SignalSweepProbe/test_wiring.py
```
