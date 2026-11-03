# Native digital cursor: coverage-aware snapping — R528

The experimental Native chart may snap a cursor only to an **observed** 0/1
edge in the same known sample run. A break marker or a non-finite endpoint
makes the intervening interval unknown; the cursor remains free there and does
not jump across it. The viewport and radius remain inclusive, ties prefer the
earlier real edge, and the original distance-only overload stays available for
existing callers. X coordinates are actual supplied sample timestamps; this
is not interpolation of protocol bit boundaries or proof of acquisition
continuity. The trace is immutable and capped at 8192 display samples.

On the same 24 assertions the old distance-only adapter gives **14/10**, the
new helper **24/0**, including an independent brute-force interval oracle on
**6000 seeded nonuniform scenarios** and a full-size trace. All **8/8**
compilable code mutants must fail their named assertion. The current fake-WPF
suite runs **1166/0** versus **1163/3** for the same three cursor scenarios on
R526 source; the additional surface-wiring mutant is **1/1**. The pure chart
suite runs **662/0**. These are synthetic models, not real Windows/WPF, GPU,
SciChart, acquisition, high-speed SPI, hardware timing, or measurements.
SciChart and rollback are untouched.

## Reproduce in Linux (fresh output folders)

Use the pinned SDK/runtime described in [the playbook](../../docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md):

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
COMMON="--dotnet $T/sdk/dotnet --csc $T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll --runtime-dir $T/sdk/shared/Microsoft.NETCore.App/3.1.2"
python3 tools/NativeEdgeCoverageProbe/run_linux.py $COMMON --out "$HOME/sessionwork/native-edge-coverage-fresh"
python3 tools/NativeChartProbe/run_linux.py $COMMON --out "$HOME/sessionwork/native-chart-pure-fresh"
python3 tools/NativeChartProbe/run_linux.py $COMMON --wpf-stubs --out "$HOME/sessionwork/native-chart-ui-fresh"
python3 tools/NativeChartProbe/mutation_probe.py $COMMON --contains 'edge coverage 528' --out "$HOME/sessionwork/native-chart-wiring-fresh"
```

The edge runner creates its distance-only adapter using the same old overload
and fixture, not a modified legacy method. Its compilation must succeed and the
expected seam assertion must actually fail before it is treated as a baseline.
Each mutant must compile and fail a named case; setup errors are not kills.
Source hashes are saved before/after. Output paths must not exist beforehand
and must be outside the checkout. The independent R526 full-surface baseline
was assembled from `git archive ee12b34` with this exact updated fake-WPF
fixture; its three failures are behavior assertions, not compile failures.
