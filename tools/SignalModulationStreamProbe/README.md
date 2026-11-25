# Modulation stream integrity — R537

Uses the actual `ModulatedSignal` and controllable synthetic children. With the
same fixture the R536 Core had **4 pass / 32 fail**; R537 has **36/0** and
**20/20** compiled, named behavioral mutants caught. The
fixture includes NaN/±Infinity in all keying modes, null/oversized/throwing
children, failed reset, in-band signed/zero FM, exact ±Nyquist and out-of-band
FM and PM, PM across chunk boundaries including a zero-length chunk, numeric
intermediate overflow, and saturated QPSK/Multi-FSK buckets. A simulated
`SamplesEmitted=Int64.MaxValue` checks counter overflow, not physical duration.
Existing valid-mode chunk/reset regressions are in `SignalModulationProbe`.

A bad child sample, nonfinite output or out-of-band FM/PM step rejects the
**whole current returned chunk**, does not commit parent phase/count, and
faults the parent until `Reset()` successfully resets the child. The child may
already have advanced: neither the failed chunk nor its valid prefix can be
recovered by this API. An exception propagated by a child also latches a fault.
The child remains shared, not thread-safe. PM does not invent an interval before
its first observed sample; its phase-step check uses adjacent observed samples
including across chunks. In-band instantaneous frequency does not prove that
all modulation sidebands are band-limited. This is not an anti-alias filter,
DAC rail validation, clipping policy, WPF/Windows test or physical board test.

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$T/refs/v4.7.2"
O="$HOME/sessionwork/modulation-stream-fresh" # new scratch paths outside checkout
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
python3 tools/SignalModulationStreamProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/test"
python3 tools/SignalModulationStreamProbe/run_mutations.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/mutants"
```

Mutants must compile and trigger their named behavioral assertion. Failed
compilation, crash or timeout is never treated as a catch.
