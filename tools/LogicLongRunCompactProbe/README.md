# Long quiet runs and the u16 RLE-offset boundary

The actual C firmware helper and C# `LogicBlock` previously cast every
transition index to `ushort`. At relative index 131073 the wire offset silently
became 1 — a plausible increasing pair that can pass structural validation but
puts the transition in the wrong place. The present checked-in command paths
scan **at most 8192 words**, so this is a demonstrated helper/API defect, not a
claim that those paths or the user's board actually produced long blocks.

The C helper now cuts *before* the first unrepresentable transition or pair
capacity and returns the exact prefix in `out_count`; continue from that sample.
If a cut is needed with `out_count == NULL`, it returns zero and any partial
output arrays must be discarded. Invalid/null input reports zero coverage.
Long quiet spans may remain longer than 65536: they require only offset zero.
The C# whole-block API throws for an unrepresentable transition instead of
wrapping, and the new `CompactMaskedPrefix` provides exact covered length with
slice/budget validation. This is an intentional behavioral change for callers
that formerly relied on an unreportable C cut or corrupt C# result.

C firmware helper + wire + PC parser: original **3/8** in each host build;
afterwards **11/0** in normal and ASan/UBSan. C# original **2/8**, afterwards
**10/0**. Includes exact 65535/65536/131073 transitions, masked disabled-lane
toggles, cap 1+, 200000 actual samples framed and parsed, null/bounds, and 160
seeded long-stream oracles in each language. **13/13** compiled, named mutants
caught. `first` u32 wrapping, physical STOP/DMA, deployed firmware, arbitrary
large allocation, network reordering, and lossless hardware capture are not
proven or solved here. No protocol field or numeric tag changed.

Compile Core with `tools/net472_compile_probe.py`, then:

```sh
T="$HOME/.cache/ocsfft-lab-tools"; D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"; CORE="$HOME/sessionwork/ACTUAL-CURRENT-CORE"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
O="$(mktemp -d "$HOME/logic-long-run.XXXXXX")"
python3 tools/LogicLongRunCompactProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$CORE" --out "$O/probe"
python3 tools/LogicLongRunCompactProbe/run_mutations.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$CORE" --out "$O/mutants"
```
