# Non-finite measurement probe (R282.489)

Compiles a fresh Core from the *same* snapshot, then exercises the actual
`IeeePulseMetrics` and all `DeepMeasure` overloads using finite, NaN and
infinite inputs, gate boundaries, sine-fit subsampling, dual inputs and seam
validation.  It checks behavior, not real WPF, external signals or hardware.
The baseline before this change threw six exceptions and also fabricated
sine-fit/dual-channel results when invalid samples were skipped by stride.
For the current Welford/population tests also run `MeasurementStatsProbe`.

```bash
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export LD_LIBRARY_PATH="$HOME/.cache/ocsfft-lab-tools/openssl/lib"
R="$HOME/.cache/ocsfft-lab-tools"
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$R/refs/v4.7.2"
O="$HOME/sessionwork/pulse-new" # NEW directory, outside the checkout
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
python3 tools/PulseNonFiniteProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/pulse"
python3 tools/MeasurementStatsProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$O/core" --out "$O/stats"
```

The tools and external reference assemblies may need reconstruction; see
[`AGENT_BUILD_AND_TEST_PLAYBOOK`](../../docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md).
A finite-only summary of an incomplete gate is labeled partial and must not be
interpreted as complete timing, a full-window statistic, or an FFT of a gap.
