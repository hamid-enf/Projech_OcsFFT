# Paired-sample integrity — R282.511

Tests the actual `DualChannelSource` and `SignalLabDacPlanner.ComputeMath` with deliberately fragmented, dry, faulting and reused-array sources. A pair returns only real ordered A/B samples, retains unmatched values for later calls and counts pairs rather than requests. A source that advances behind the pair, lies about its count, returns `null`/too much, or fails leaves the pair faulted; inspect the pending snapshots before a successful `Reset` deliberately discards them. The UI reports that its Stop discards pending values after a fault; unknown unseen data cannot be recovered.

A pair requires a **single consumer** and equal initial counters. Equal counters are not evidence of a common physical time origin: the caller must establish the provenance of the two sources. A custom source must not overwrite the other channel's array during the same GeneratePair call. Playback is still UI-timed and is not a measured audio/DAC clock. No multi-threading, WPF or physical hardware proof is claimed.

`run_ui.py` executes the three actual extracted UI handlers with fake controls/dispatcher-style callbacks; `test_wiring.py` checks source/XML with negative controls. The planner injection compiles a *modified factory only* that supplies a known three-sample finite source; the actual planner must refuse both single and dual short tables, with and without the seam option. `--planner-baseline` provides the old planner for a red control. Never ship the injected test assembly.

Recreate a private build outside the checkout using the [build playbook](../../docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md):

```bash
R="$HOME/.cache/ocsfft-lab-tools"; O="$HOME/sessionwork/pair-example"
export LD_LIBRARY_PATH="$R/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"; RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$R/refs/v4.7.2" --out "$O-core"
for t in run_linux.py run_mutations.py run_ui.py run_planner_injection.py; do
  python3 "tools/SignalPairIntegrityProbe/$t" --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O-core" --out "$O-${t%.py}"
done
python3 tools/SignalPairIntegrityProbe/test_wiring.py
```

Same-assertion controls on the preceding R510 Core were **3 pass / 20 fail**, then **23/0** on R511, with 10,000 random ticks, two reset failures and IQ twin views; 17/17 named mutants were caught. Extracted fake UI: **3/5 → 8/0**. Injected short-table planner: **0/4 → 4/0**. These are synthetic results, not Windows, WPF, streaming hardware or live-clock acceptance.
