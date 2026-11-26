# ENF2 experimental raw-frame contract and implementation status

This is a **new, isolated foundation**, not a deployed protocol. Existing Scope,
ENFS firmware and UDP traffic are unchanged. Never send ENF2 to a legacy peer
or claim it is negotiated. There is no production START/STOP handshake, UDP
adapter, TCP connection manager, production-integrated store/reducer, display,
recorder, or hardware counter integration here yet. The isolated native raw
segment ring, frame-local block reducer and cursor are prototypes, not Scope's
live path. Real deployments must negotiate the
version, stream identity, channel/format, first sequence/grid position,
maximum frame size and terminal-witness semantics before accepting frames.

## Fixed header (72 bytes, little-endian)

| Offset | Width | Field |
|---|---:|---|
| 0 | 4 | ASCII `ENF2` |
| 4 | 1 | version `2` |
| 5 | 1 | flags: 0 data, 1 exact gap; all other values rejected |
| 6 | 1 | bytes per signed raw sample: 1 or 2 |
| 7 | 1 | header size, exactly 72 |
| 8 | 8 | nonzero stream ID |
| 16 | 8 | monotonically increasing frame sequence |
| 24 | 8 | G0, first grid position (not a microsecond timestamp) |
| 32 | 4 | count of common grid positions, nonzero |
| 36 | 4 | nonzero channel bitmask |
| 40 | 8 | rate numerator, nonzero |
| 48 | 8 | rate denominator, nonzero |
| 56 | 8 | rate epoch ID |
| 64 | 4 | payload byte count |
| 68 | 4 | reserved; zero |

The sample payload is planar in ascending mask-bit order, with `count` signed
8-bit or little-endian signed 16-bit values per plane. Each plane has the same
G0 and count. A gap frame has no payload and describes `[G0, G0 + count)`
missing grid positions for **all** channels. Partial-channel validity and
independent clocks need a different contract: do not present them as a shared
grid. Packed 10/12/14-bit and aggregate values, triggers, CRC, encryption,
compression and negotiated extensions are not implemented and are rejected,
not silently guessed. G0 + count must not overflow `u64`, and the complete frame
must fit both the caller's configured byte limit and a C# `int`-sized buffer.
The C writer enforces that same size bound. No CRC is currently checked, so
valid header and continuity do **not** prove payload correctness or authenticity.

## Continuity and failure semantics

`FrameContinuityV2` is a single-owner wire ledger. Its stream ID, mask, sample
width, initial G and initial sequence must be obtained from a trustworthy
negotiated session, **not** from the first packet observed. Sequence and G
are monotonic; duplicates, overlaps, unknown stream/configuration, invalid
rate changes and sequence wrap fail without changing the ledger. At a rate
change this first version requires exactly the next epoch ID and a changed
numerator/denominator; a lost epoch transition is rejected instead of guessed.
A G jump produces an exact implicit grid-gap range if and only if the producer
provides truthful exact G. An explicit gap is separately counted. A frame
sequence hole does not by itself imply a particular number of samples, since
not all frames must have equal lengths. An epoch transition inside a lost range
cannot be timed accurately from this contract alone. Rate-epoch anchoring and
provenance across transitions are not yet implemented.

`DataSamples + ImplicitGapSamples + ExplicitGapSamples = NextSample - initial G`
for accepted frames, in grid units rather than sum over channels. Ledger totals
are wire-observed, **not** a promise that a later store, display or recorder
accepted the data. A source could report a false G; physical completeness
requires a tested board counter, correct DMA-lap accounting and terminal witness.
A socket EOF, even at a frame boundary, is never a STOP/EOS witness.
`TryFinish` accepts a *trusted out-of-band* exclusive terminal sequence and G,
reports the tail interval and closes the ledger; the witness protocol is not
yet implemented, so current transport cannot use it as proof.

`FrameStreamReaderV2` uses a caller-owned fixed buffer, reads fragmented or
coalesced ordered streams, rejects oversized/malformed frames and becomes
permanently faulted on a read error or truncation. The returned memory aliases
that buffer and becomes invalid after the next read. `OrderedFrameIngressV2`
combines such a source with the ledger and fails closed on continuity errors.
These are synchronous components suitable for a dedicated reader thread; no
transport negotiation, cancellation or reconnect is provided. The isolated
`RawFramePipelineV2` can hold a single borrowed frame and return backpressure
while its destination slot is pinned; it cannot stop an ADC, make upstream
buffers infinite or prove lossless reception. `RawSegmentStoreV2` copies one
frame into a preallocated native segment, permits one publisher, pins it while
synchronous visitors read, and explicitly reports pinned/oversize refusals.
A published slot may be evicted only when unpinned. All operations must finish
before disposal; a visitor must not dispose the store. Consumer cursors and
recorders need independent retention/loss accounting. The frame-local SIMD
reducer does not yet build a persistent multilevel pyramid across frame
boundaries or schedule work. An adapter for UDP must reorder/repair before this ordered boundary,
or explicitly record loss; it must not send duplicates into this ledger.

## Testing

`tools/FrameV2Probe` exercises malformed framing, sparse planes, overflow,
transactional rejection, initial and tail gaps, rate epochs, 10,000 random
frames, poisoned reads, fragmented reads, and a synthetic TCP loopback. The
portable C header encoder test also emits a fixture read by the C# parser.
The probe's `100000` warmed in-memory header parses and segment publishes
check managed allocation only on that thread and runtime; they do not prove an
allocation-free or lock-free end-to-end pipeline. The .NET Core 3.1 portability
probe uses a test-only shim for NativeMemory and real SIMD pyramid source with
small type shims; the .NET 10 build must exercise the actual BCL allocator. No throughput, GC2, multi-hour, .NET 10/WPF,
board, physical ADC, NIC or lossless claim follows from these tests.

Windows/.NET 10, from repository root:

```
dotnet run --project tools/FrameV2Probe -c Release
```

Portable C, Linux host (output path optional):

```
cc -std=c99 -Wall -Wextra -Werror -fsanitize=address,undefined -fno-omit-frame-pointer -no-pie firmware/enf/enf_frame_v2.c firmware/enf/tests/test_frame_v2.c -o /tmp/frame-v2-c-probe
/tmp/frame-v2-c-probe /tmp/frame-v2-firmware.bin
```

On .NET 10 the fixture path may be passed after `--` to the C# probe. The
optional `run_linux.py` can compile the same isolated product source with an
explicitly supplied older CoreCLR; this is a portability smoke test, not a
substitute for the product .NET 10 build.

## Subsequent work required

Implement and validate exact hardware source counters and terminal witness,
negotiated firmware/host protocol, bounded raw segmented storage with safe
consumer ownership, producer/recorder/consumer ledgers, block reduction,
direct display and measurement/phase consumers, explicit overload handling,
actual TCP adapter and appropriate other transports. Migrate all active scope
features before removing legacy code; do not pretend direct chart alone removed
the compatibility path. Test real Windows and actual board/links after the
implementation is ready. Channel0 is reserved by the project owner; neither
this contract nor its test changes or uses MDMA/SDRAM configuration. No other
MDMA channel may be allocated without confirmed ownership. Recording remains
explicit opt-in.
