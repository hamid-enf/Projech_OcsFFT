# Logic RLE integrity — synthetic/fake-board test

Exercises the actual `LogicBlock.Parse`/`Expand`, real ENF event parser and
`EnfDevice` with an in-process fake board. Before hardening the fixture had
**6 passes / 10 failures**; after adding a UDP ceiling control it has **18/0**.
Nine isolated source mutations each compile and are caught by their *specific*
regression assertion, including separate missing-RLE-bit and unknown-flag cases.

A recognized RLE block must have only the known `0x01` flag, an explicit first
value at offset 0 for nonempty spans, and strictly increasing transition offsets
inside the exclusive sample end. A zero-sample block with zero pairs remains
valid. Existing UART/UDP pair-count ceilings, legal transitions and 65535-sample
quiet runs are covered; 1000 deterministic legal blocks round-trip exactly.
Validation runs before transport commits index/sequence and again before
expansion because the public header/list are mutable. A count beyond Int32 is
refused before allocation. The fake same-sequence replacement tests host state
only: it does not promise any retransmission by a real board.

**Important unresolved resource limit:** a single legal RLE run can declare a
large count *below* `int.MaxValue` and `Expand` will try to allocate it. Current
checked-in firmware's live sender caps at 65535, but no version/capability
negotiation proves all deployed devices use that limit. A configurable/bounded
allocation policy or streaming expansion needs a separately designed
compatibility contract; this change does not silently clip or invent samples.
Unknown/future flag combinations are rejected; extensibility needs explicit
format negotiation rather than treating them as today's RLE. This suite is not
WPF, Windows, physical-board, firmware, zero-loss or throughput proof.

Compile current Core/Transport with `tools/net472_compile_probe.py`, then use
its fresh output/response file and fresh output directories outside the repo:

```sh
T="$HOME/.cache/ocsfft-lab-tools"
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
REF="$T/refs/v4.7.2"; CORE="$HOME/sessionwork/ACTUAL-CURRENT-BUILD"
O="$(mktemp -d "$HOME/logic-rle-repro.XXXXXX")"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 tools/LogicBlockIntegrityProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$CORE" --out "$O/test"
python3 tools/LogicBlockIntegrityProbe/run_mutations.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$CORE" --out "$O/mutations"
```
