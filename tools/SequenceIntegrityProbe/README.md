# Sequence repeat, hold and source failures — R282.517 / SL-20

The historical software contract is now explicit in the Signal Lab tooltip: repeats **within one waveform step** continue the source phase; entering any waveform step again, whether by ordinary looping or jump, resets that step's source. Trigger-held values repeat the last output and count in `SamplesEmitted`. A short waveform result ends the step early rather than padding it. This is not a new trigger mode or a claim about real DAC timing.

An Auto playlist that visits a complete pass without emitting a sample now raises `InvalidOperationException` rather than spinning. Requests that could overflow the output counter refuse before asking a child for data. A null/oversized block or a child exception faults the sequence: output from the failed call is not returned and later positive requests are refused until the sequence reset and first-step entry succeed. Other waveform sources reset lazily on entry; a failure there faults the sequence again. This is a fail-stop policy, not rollback of child consumption and not evidence about a physical output tail. The single-channel Signal Lab playback handler stops, suppresses that failed block and reports the tail as unknown; non-null short and empty blocks retain existing behavior. Inspection after an Auto dry-pass fault keeps the last visited step addressable. The fixture exercises dry-source progress in **Auto**, not all Trigger-mode combinations or thread safety.

Legacy recipe/burst duration conversion still truncates; replacing that with rounding changes existing saved recipes and does not solve cumulative fractional drift. SL-09 remains open, as do Windows/WPF, real DAC timing, concurrent access, and hardware behavior.

* Before (R516 Core), the final synthetic fixture reported **9 passed / 7 failed**; the dry-source case was isolated on a background thread with a 700 ms timeout. Other failures were missing guards/fault policy, not seven independent user-observed defects.
* R517 actual Core reports **16/0** (repeat/re-entry/jump, random chunk splits over 1000 samples with seed 517, trigger hold/reset, short/dry, null/oversize, error after partial consumption, failure during reset, and counter boundary).
* **10/10** separately compiled Core mutants caught; the null/oversize cases also pin the intended diagnostic and exception type.
* Actual single-source UI handler extracted and run against fake controls/source: **6/0**, **5/5** compiled behavioral mutants; source/XML wiring **2/2**, negative controls **7/7**. No WPF render, speaker or DAC is run.
* Signal Lab selected self-test **589/0**, **186 cases skipped**; paired stream **23/0**, IQ **15/0** on prior unchanged Core behavior, App synthetic metadata PASS. The Framework reader is a model, App metadata uses third-party reference assemblies; neither is a Windows build.

Reproduce on Linux with the pinned SDK/reference setup in [the playbook](../../docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). Use fresh output directories **outside** the checkout:

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 LD_LIBRARY_PATH="$T/openssl/lib"
python3 tools/net472_compile_probe.py --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" --refs "$T/refs/v4.7.2" --out "$HOME/sessionwork/seq-core"
COMMON="--dotnet $T/sdk/dotnet --csc $T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll --runtime-dir $T/sdk/shared/Microsoft.NETCore.App/3.1.2 --core-dir $HOME/sessionwork/seq-core"
python3 tools/SequenceIntegrityProbe/run_linux.py $COMMON --out "$HOME/sessionwork/seq-fixture"
python3 tools/SequenceIntegrityProbe/run_mutations.py $COMMON --out "$HOME/sessionwork/seq-mutants"
python3 tools/SequenceIntegrityProbe/run_ui.py $COMMON --out "$HOME/sessionwork/seq-ui"
python3 tools/SequenceIntegrityProbe/run_ui_mutations.py $COMMON --out "$HOME/sessionwork/seq-ui-mutants"
python3 tools/SequenceIntegrityProbe/test_wiring.py
```

The mutation runners demand the named behavioral assertion and treat compilation/setup errors as failures, not caught mutations. The battery registers all five probes, static suite registers the source/XML wiring; full-suite execution is reported separately for its exact snapshot.
