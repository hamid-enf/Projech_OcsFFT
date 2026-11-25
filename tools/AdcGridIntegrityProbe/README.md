# ADC legacy multi-channel grid: fail whole, never shorten silently

The checked-in sender writes one nonempty, equal-size data chunk per selected
ADC channel in each datagram. Previously a structurally valid legacy packet
with channel lengths 2 and 1 emitted one sample per channel and silently
threw away the longer tail. A missing channel could advance dseq without any
frame. If this was the first bad packet there was no prior dseq head from
which to infer a hole, so a later first sample could appear verified at zero.
The reproducer is synthetic; this does **not** claim this happened on a board.

After START ACK, the real `EnfDevice` arms its parser with the configured SID
and channel mask. For that SID, selected-channel chunks must all occur once,
be nonempty and have equal length. Otherwise the whole packet, including
staged events and sequence progress, is rejected. A malformed live-SID packet
marks subsequent axis indices estimated, even if it was the first. The
standalone parser without a session remains permissive. An unselected extra
chunk is still ignored for emitted channels, as the prior host promised; it
cannot become the chosen grid length. A later retransmission is only an
artificial test of the transaction, **not** a promise that the board retries.

The host keeps the older signed-I8/I16 and aggregate formats, unknown events,
control-only datagrams, one-channel and sparse/three-channel masks, and the
packed opt-in parser. There is no new wire tag, START field, data recovery,
physical continuity claim, or change to 8-bit aggregate scaling. A mismatch now
rejects data rather than recovering it; `WireAxisEstimated`/frame metadata and
`MalformedDatagrams` surface uncertainty, not the exact loss count.

The probe runs actual `enf_stream.c` portable sender in normal and ASan/UBSan
builds with a **mock engine and TX**, requiring identical generated frames.
36 sessions cover six modes, 8/16-bit source, masks 3/5/7 and split/tail
packets. Real `EnfDevice` receives all frames, with an independent sample/volts
oracle. For ADC8 aggregates this compares current legacy behavior, **not**
proof that the ambiguous volts scale is physically correct. Separate fake-board
fault tests cover lengths, first missing packet, duplicate, empty, accepted extra
channel, sparse and single masks, atomic events, retry, other SID and reset.
Current **78/0**, prior code **52/26**, compiled behavioral mutations **10/10**.

Build current Core+Transport using `tools/net472_compile_probe.py`; then:

```sh
T="$HOME/.cache/ocsfft-lab-tools"; D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
CORE="$HOME/sessionwork/ACTUAL-CURRENT-CORE"; O="$(mktemp -d "$HOME/adc-grid.XXXXXX")"
python3 tools/AdcGridIntegrityProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$T/refs/v4.7.2" --core-dir "$CORE" --out "$O/valid"
python3 tools/AdcGridIntegrityProbe/run_mutations.py --dotnet "$D" --csc "$C" --refs "$T/refs/v4.7.2" --core-dir "$CORE" --out "$O/mutants"
```

Neither the C host run nor the .NET/Framework-reference model is an actual
Cube/ARM build, Windows/WPF runtime, UDP stress test, bench acceptance, or
proof that any deployed legacy firmware has the same packet contract. If an
older device really emits selected channels in different datagrams, it will now
be rejected and needs an explicitly versioned, loss-preserving design—not a
return to silent truncation. STOP, late packets, exact loss, epoch and hardware
backpressure remain open.
