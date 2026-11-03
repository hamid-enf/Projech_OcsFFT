# Bounded host Logic push queue

Real `EnfDevice`, parser, queue and existing fake board process 16,387 ordered
synthetic events. Before the change **2/5**, after **7/0**: exactly-full remains
readable; on overflow the entire *queued prefix* is drained in order, new
arrivals remain rejected even if room opens, and then a named overflow stops
the consumer. The per-arm saturating rejected-**event** count is not a
lost-sample count. Reset admits the next run. Five named, compiling mutants
exercise prefix retention, sticky refusal, error order, saturation and reset.

This is not lossless: once overflow occurs the unknown suffix is discarded,
stream continuity is unknown, and this is not UDP retransmission. Nor does it
resolve firmware loss, per-event byte budgeting, actual performance, STOP,
older-firmware seam semantics or a board test. A consumer may still stop
before the queue drains (e.g. user Stop or a prior malformed/gapped event).

Compile the actual checkout as in the build playbook, then run in fresh paths
outside the tree (the mutation runner needs the matching response file):

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
REF="$T/refs/v4.7.2"; CORE="$HOME/sessionwork/ACTUAL-CURRENT-CORE"
O="$(mktemp -d "$HOME/logic-queue.XXXXXX")"
python3 tools/LogicPushQueueProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$CORE" --out "$O/probe"
python3 tools/LogicPushQueueProbe/run_mutations.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$CORE" --out "$O/mutations"
python3 tools/LogicPushQueueProbe/run_selftest_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$T/sdk/shared/Microsoft.NETCore.App/3.1.2" --core-dir "$CORE" --out "$O/selftest"
```

The actual Transport external self-test was updated; with the LA section and
a Linux Framework reader model it ran **631/0** with 186 other Core cases
skipped. That is not a complete self-test.

Registered in `Round464Battery`; no Windows, WPF, board or throughput implied.
