# R449–R457 isolated mutants — anchor preflight (R539)

Each of the 21 mutants must compile and fail its own named synthetic assertion;
a compiler error or a missing assertion is never a kill. The battery registers
this probe as the `r457-mutations` stage.

**R539 repair.** On the R535 snapshot the battery stopped at stage 134 with
`SPI event adapter loses CS identity: mutation anchor count 0`: R533 replaced
`DecodeEvents`' boolean `FrameGroup` with a string identity (observed CS
assertion + owning instance) and added the invalid-frame guard, so the R457-era
anchor `FrameGroup = row.TransactionStartSeconds.HasValue` no longer existed.
The mutant now removes the current identity (`FrameGroup = null`), keeping the
same meaning — no CS identity — and must still trip
`SpiByteEligibilityProbe`'s `byte matcher must not join adjacent`.

**Fast anchor preflight.** Building 21 Core mutants just to discover a vanished
string is minutes of work; this is milliseconds and names the dead anchor:

```sh
python3 tools/Round457MutationProbe/run_linux.py --anchors-only
# R449-R457 ANCHORS: 21/21 unique; nothing compiled or executed
```

The preflight is a text check only. It does **not** prove the mutants compile,
that the probes catch them, or anything about Windows/WPF/the board; the full
run with `--dotnet --csc --runtime-dir --core-dir --out` remains the evidence.
