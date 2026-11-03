# Scope hub stop and restart handoff (R531)

Runs the checked-in `ScopeTapHub` and Core/Transport with a synthetic producer,
actual locks and a real logger gate. Scope's `HasDetachedRunBundle` and
`CombineStopAccountingHint` are extracted from the app source. The historical
adapter stands in for R530's inline device-only gate and hint replacement; it is
not an old implementation of those new helpers.

One test holds a channel gate, another holds the global logging gate. Stop must
mark the header stopped and return without waiting for either. Busy or
superseded channel statistics are labeled unavailable; the stopped ring remains
readable. The delayed report is captured before queuing and carries its run id,
so a later run cannot be relabeled as the old one. A deliberately held logger
checks the 8-batch limit and diagnostic-skip counter; skipping a *diagnostic*
is not a lost-sample counter. A forced channel clear is state injection, not a
claim about a race observed on Windows. The no-op chain remains exempt from
restart gating, while device-less pump/stages/taps gate a successor. A late
account supplements an existing stop reason, and its caller still uses the
run-generation check.

```sh
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export LD_LIBRARY_PATH="$HOME/.cache/ocsfft-lab-tools/openssl/lib"
T="$HOME/.cache/ocsfft-lab-tools"; D="$T/sdk/dotnet"
C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$T/refs/v4.7.2"
O="$HOME/sessionwork/new-hub-stop" # unused scratch outside checkout
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
COMMON="--dotnet $D --csc $C --runtime-dir $RT --core-dir $O/core"
python3 tools/ScopeHubStopProbe/run_linux.py $COMMON --out "$O/current"
python3 tools/ScopeHubStopProbe/run_mutations.py $COMMON --out "$O/mutants"
python3 tools/ScopeHubStopProbe/check_wiring.py
python3 tools/ScopeHubStopProbe/check_gptf15_guard.py
```

Mutants must compile and produce the named assertion failure; a compiler error,
exception or timeout is not a kill. The structural checks include intentionally
broken controls; they do not establish arbitrary C# semantics. RunStarted's
channel clearing and other UI locks can still wait; the work does not prove
real-time responsiveness, full STOP, Windows/WPF, hardware timing or lossless
acquisition. The diagnostic skip counter is lifetime, saturating at Int32.MaxValue,
and is independent of captured samples.
