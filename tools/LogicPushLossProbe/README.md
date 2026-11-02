# Logic push loss accounting — synthetic transport probe

Uses the real `EnfDevice`, ENF parser and existing fake board with synthetic
UDP datagrams. The old host silently clipped a reported board drop plus a
forward sample-index gap when their sum exceeded `uint.MaxValue`. The fixture
went **4/2 before** the fix and **8/0 after** it; separate mutants that restore
clipping or reject the exact boundary are both detected (**2/2**).

Exactly `uint.MaxValue` remains representable. A larger sum now throws before
committing sequence/index, rather than pretending that a capped number is
exact. The rejected event is dequeued; the same-sequence retry in the fixture
only demonstrates host state atomicity, *not* that a physical board will retry.
If no retry arrives, the following sequence is rejected as discontinuous.
Normal board drop, network gap, loss-only event, duplicate and existing u16/u32
modular wraps are covered. Existing consumers reject any reported push loss;
older firmware may encode seam counts differently. These tests do not establish
physical throughput, firmware version, SPI correctness, timing or zero loss.

Build the actual checkout's Core and Transport with
`tools/net472_compile_probe.py` (see the agent build playbook); then use its
fresh output and a fresh directory **outside** the checkout:

```sh
T="$HOME/.cache/ocsfft-lab-tools"
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
REF="$T/refs/v4.7.2"; CORE="$HOME/sessionwork/ACTUAL-CURRENT-BUILD"
O="$(mktemp -d "$HOME/logic-loss-repro.XXXXXX")"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 tools/LogicPushLossProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$CORE" --out "$O/test"
python3 tools/LogicPushLossProbe/run_mutations.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$CORE" --out "$O/mutations"
```

Mutations need `OcsFFT.Transport.rsp` generated for the **same source root**.
This is Linux/fake testing, not a Windows/WPF build, running firmware or a board.
