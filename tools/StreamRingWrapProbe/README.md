# ADC host tap/staging ring limits — R282.518

This probe runs **actual Core** using synchronous synthetic frames. It injects private state near `Int64.MaxValue` through reflection to exercise boundaries that would otherwise take an impractical time to reach; no real ADC, firmware, WPF or Windows is exercised.

The staging ring now subtracts a whole number of its current capacity rotations **before pulling the tap**, then after each append prepares the next pull without adding a per-slice lock. It shifts local gap-boundary and read-cursor coordinates together, but does not change the absolute wire index or samples. Tests include capacities 1/3/7/31/33/256, nonzero local cursor, partial-segment reads, a buffered gap, growth, and an independent two-channel synthetic oracle over 200 variable-size frames with random gaps and read chunks. This is not proof of physical time alignment.

Both `DeviceStreamSource` and `PumpedSampleSource` refuse a read **before touching the caller buffer or moving the ring cursor** if the actual returned count would overflow `SamplesEmitted`. The exact maximum is legal; `Generate`, `GenerateInto` and `GenerateIntoSegments` all obey the rule. The remaining samples stay buffered at refusal, but later incoming data can still overflow a bounded ring, and `Reset()` discards pending samples: this is fail-stop, not guaranteed recovery.

The staging lifetime moved/drop diagnostics saturate with a sticky `AccountingSaturated` flag, instead of wrapping negative; Scope aggregates with saturated addition and labels at least one affected total as a lower bound. A single long `PumpOnce` return is capped at `Int32.MaxValue`. These diagnostics and structural label tests do not prove acquisition delivery. Other tap/transport counters, teardown ordering, post-ACK packets, ADC/NDTR, STOP and physical loss remain separate open work.

* Baseline R517: **2/9**, final **11/0** assertions. The two baseline passes are growth reseating and the normal two-channel oracle. Counts are test assertions, not physical failures.
* **12/12 compiled mutations** caught: rebase, boundary/cursor, six read APIs and total/flag. The first cursor mutation survived the original fixture; a partial-segment check was added before this rerun. Compile/setup failure never counts as a caught mutant.
* Scope output wiring **1/1**, negative controls **10/10**; original R282g numerical mirror **49/49** with updated implementation anchors; independent Stream Rate **12/0** and tap index **13/0**. Scope self-test section is selected and skips unrelated cases; App metadata uses third-party reference assemblies, not a real WPF build.

Reproduce with the pinned SDK/refs in [the playbook](../../docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md). Output directories must be new and outside the checkout:

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 LD_LIBRARY_PATH="$T/openssl/lib"
python3 tools/net472_compile_probe.py --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" --refs "$T/refs/v4.7.2" --out "$HOME/sessionwork/ring-core"
COMMON="--dotnet $T/sdk/dotnet --csc $T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll --runtime-dir $T/sdk/shared/Microsoft.NETCore.App/3.1.2 --core-dir $HOME/sessionwork/ring-core"
python3 tools/StreamRingWrapProbe/run_linux.py $COMMON --out "$HOME/sessionwork/ring-probe"
python3 tools/StreamRingWrapProbe/run_mutations.py $COMMON --out "$HOME/sessionwork/ring-mutants"
python3 tools/StreamRingWrapProbe/test_wiring.py
```

The battery registers the behavioral and mutation probes; static registers wiring. Full-suite outcomes always refer to their named immutable snapshot, not automatically to this change.
