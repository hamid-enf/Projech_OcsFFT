# Stream pump retirement and Scope accounting (R530)

The fixture runs the actual `StreamPump`, `PumpedSampleSource`,
`DeviceStreamSource` and `TeardownChain` with a synchronous fake device. It
also extracts Scope's real retirement and accounting methods. The test thread
holds the real tap lock; `_pumpSlice` is observed before a timed stop so the
pump's in-flight pull is witnessed, not inferred from a delay. It checks the
stop verdict, retained ownership and stages, forbidden restart/add, eight
concurrent joiners, a deliberate cleared-registration state, self-join,
park/resume order, preserved samples/index and saturating accounting. Clearing
`_thread` by reflection models the tiny registration/exit interval; it is a
state injection, not an observed production race.

`--legacy-adapter` targets an old Core without `StopAndWait`: it invokes its
actual `Dispose` and derives the old exposed verdict from `IsRunning`. It is a
negative control for that public behavior, not an old implementation of the
new API. The source-wiring test pins Scope's handoff, order, failure park,
no UI-side pump/tap accounting, and stale-hint guard with 15 broken controls.
The mutation runner recompiles changed Core or extracted Scope and requires a
specific failing assertion; compile errors and timeouts do **not** count.

```sh
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export LD_LIBRARY_PATH="$HOME/.cache/ocsfft-lab-tools/openssl/lib"
T="$HOME/.cache/ocsfft-lab-tools"; D="$T/sdk/dotnet"
C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$T/refs/v4.7.2"
O="$HOME/sessionwork/new-pump-retirement" # unused path outside checkout
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
COMMON="--dotnet $D --csc $C --runtime-dir $RT --core-dir $O/core"
python3 tools/StreamPumpRetirementProbe/run_linux.py $COMMON --out "$O/current"
python3 tools/StreamPumpRetirementProbe/run_mutations.py $COMMON --out "$O/mutants"
python3 tools/StreamPumpRetirementProbe/check_scope_wiring.py
python3 tools/StreamRateIntegrityProbe/check_wiring.py
python3 tools/StreamRateIntegrityProbe/check_index_wiring.py
```

The Scope snapshot is taken **before** device STOP and is not a final physical
tail or a zero-loss verdict. A blocked ScopeTapHub statistics lock remains a
separate UI-stop concern. This test is not WPF/Windows, a real board, DMA,
ADC conversion, late UDP delivery, or proof of end-to-end STOP. Test-created
samples and the state-injection witnesses are deliberately synthetic.
