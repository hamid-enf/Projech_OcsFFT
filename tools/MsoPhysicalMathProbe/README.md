# MSO numeric calculus, display units and Arb handoff

These reproducible probes execute the actual `MsoMathEngine` and selected
window/chart methods on synthetic data and controls. They do **not** run real
WPF, SciChart, Windows, a physical board, calibrated voltages, timestamp
synchronization, or the physical acquisition chain. `test_wiring.py` is only a
source-level contract, not an execution of WPF events.

- `Program.cs` independently checks backward finite difference in seconds,
  the one-sided first sample and the singleton refusal; full trapezoidal
  integration including DC, zero initial value and invalid inputs; 128 seeded
  random waveforms against a scalar oracle; old normalized operator outputs,
  arithmetic, explicit missing/zero/non-finite refusals and unit claims. Its
  two new enum values are deliberately cast as `11` and `12` so that exactly
  the same fixture compiles on the preceding source.
- `UiFixture.cs` executes extracted chart/window methods with fake controls:
  math vs analog cursor values, labels and old overload; math/digital/analog
  midlines; editable scale round-trip and legacy suffixes; operator menu;
  Arb rate, warning/consent and cancellation. The synthetic old-source
  baseline uses explicitly requested adapters where new methods did not
  exist; its midline adapter models the old inline expression. It is a fake
  behavioral comparison, not a binary-compatibility or WPF test.
- `run_mutations.py` first requires both unmutated controls, compiles each
  isolated changed source, and requires an existing output DLL **and** a named
  behavioral assertion to fail. Compile/setup failures are not mutant kills.
  `test_wiring.py` additionally has separately named negative source controls.

The new physical-time operators preserve enum values `0..10`; old derivative
and AC integral are retained as **display-scaled** operations and do not
become calibrated calculus. `DerivativePerSecond` uses consecutive values
and the supplied rate; the first value repeats the first observed interval.
`IntegralSeconds` uses trapezoids from zero at the first sample, without
inventing pre-capture history. Output labels express dimensions **relative to
A/B**; the engine does not track calibration, chained dimensional identity,
clock provenance or cross-domain synchronization. Historical numeric API
fields with `Volts` in their names remain for compatibility, and their names
are **not** a unit guarantee. RMS/mean/span are numeric, and activity is the
fraction of values with absolute magnitude greater than `1e-4`.

Math scales/cursors/midlines show `a.u.`. Analog references keep voltage units,
including the three-argument cursor overload. Sending Math/Peeler values to
Arb requires a finite positive capture rate and explicit acknowledgement that
Arb interprets the numbers as volts; the warning does not make these values a
calibrated safe output. No gap-free capture or DAC safety is asserted.

## Linux reproduction

Prerequisites and provenance are in `docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`.
Use fresh output directories **outside** the checkout; the runners refuse to
overwrite output. For example:

```sh
R="$HOME/.cache/ocsfft-lab-tools"
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"
export LD_LIBRARY_PATH="$R/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
O="$HOME/sessionwork/mso-physical-$(date +%s)"; mkdir -p "$O"
for cmd in run_core.py run_ui.py run_mutations.py; do
  python3 "tools/MsoPhysicalMathProbe/$cmd" --dotnet "$D" --csc "$C" \
    --runtime-dir "$RT" --out "$O/${cmd%.py}"
done
python3 tools/MsoPhysicalMathProbe/test_wiring.py
```

`--core-source`, `--app-source` and `--chart-source` accept source copies in
scratch. For a prior version with the old inline UI, add `--baseline-adapters`
only to `run_ui.py`; this is not needed for the current version. Runners read
but never overwrite product sources. The shared battery includes all four
stages and stops on the first failure.
