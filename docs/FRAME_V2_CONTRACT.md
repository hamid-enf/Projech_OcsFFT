# ENF2 experimental raw-frame contract and implementation status

This is an **experimental protocol**, not deployed on the current board. The
existing hardware Scope still uses ENFS/legacy UDP. The separate ENF2 scope
composes a native store, reducer, display and opt-in recorder with synthetic,
file and EN2N/TCP inputs; optional ENF2 datagram/reorder and firmware transport
helpers also exist. These are prototypes, not the production board path. There
is no deployed board EN2N/ENF2 server, production START/STOP terminal witness,
or proven physical hardware counter integration. Never send ENF2 to a legacy
peer or claim the board supports it. See [current handoff](ACQUISITION_HANDOFF_FA.md).
Real deployments must negotiate version, identity, channel/format, initial
sequence/grid position, maximum frame size and terminal-witness semantics.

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
These are synchronous components suitable for a dedicated reader thread. The
experimental EN2N handshake and TCP client are used by the separate experimental
window, not the main product Scope or the board; automatic reconnect and a
production stop witness are not provided. The isolated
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

## Experimental TCP handshake (EN2N; not deployed)

A client connects to a specifically configured IP/port and sends exactly one
40-byte request before frames. All fields are little-endian: bytes 0–3 `EN2N`,
4 version 2, 5 type 1, 6 size 40, 7 sample width, 8 mask (u32), 12 maximum
complete frame bytes (u32), 16 rate numerator (u64), 24 denominator (u64),
32–39 reserved zero. Width, mask and rates must be valid; the maximum must fit
at least one complete sample per selected plane and be within int32 range.

A server that can actually support the *exact* request and has established a
truthful source origin returns one 72-byte response: the same prefix with type
2 and size 72, identical bytes 7–31, stream ID at 32 (nonzero u64), initial
sequence at 40, initial G at 48, rate epoch at 56 and bytes 64–71 zero. An
unsupported request is rejected by closing the connection; no fallback to a
legacy protocol is allowed. There is no authenticity, encryption, authorization,
reconnect, in-band START or STOP record, clock anchor or terminal witness.
The first frame must match the negotiated rate and epoch, and each frame must
fit the negotiated maximum. A receiver MUST also validate continuity and raw
frame format. Socket EOF does not establish completeness. A byte stream has no
message boundaries: both records and frames may arrive fragmented/coalesced.

`TcpFrameSessionV2.Connect` and the portable C codec are tested only against
synthetic loopback/fixtures. Connect allocates only when explicitly invoked and
requires an explicitly supplied native store; it does not alter the application
or acquire data automatically. The caller controls the socket timeout, reader
thread and disposal. The C sender's buffers must be stable until byte ACK and
must not be freed until the transport is provably quiescent on error. TCP ACK
is not a witness of physical ADC sampling or host application processing.
Actually adopting this protocol requires a real board peer, correct staged-buffer
ownership, clock semantics and independent verification.

## Experimental opt-in raw recording (ENFRAW3)

`RawRecorderV2` is an independent cursor consumer: the caller must explicitly
provide an already-open writable stream and set the bounded queue capacity.
It never selects or creates a path. When used through a compatible detached
worker, the worker first copies the native segment into its preallocated buffer,
then exchanges that buffer with a preallocated recorder queue slot under a short
lock. Other callers use a copy fallback. On a full queue the recorder exchanges
with a dedicated spare buffer so the worker can continue and dropped samples
remain accounted. A private writer thread writes prefix/header and payload in
order and flushes on `Finish`; the on-disk format is unchanged. This is not a
zero-copy ingest, lock-free, allocation-free whole-system or measured NVMe
throughput claim. The default full-queue policy drops recording data and counts
it; acquisition and other cursors are independent. An opt-in protected-host
policy instead waits for queue space and guards each raw slot until *all*
protected sequential recorders have accepted that slot. The ordered source
pipeline retains its pending frame; the direct stream pipeline does not read
its pending body while the slot is held. These host-side guarantees apply only
to frames successfully published in the ring, do not protect a non-pausable
ADC or network upstream, and cannot guarantee durable storage. Writer failure
keeps protected slots closed. The waiting callback is woken by abort or writer
failure, but caller-owned blocked stream I/O may outlive a timeout; retain all
objects and unblock it before retrying shutdown. Recording is opt-in in the experimental
ENF2 scope, not the legacy production scope, and there is no encryption. Disk
failure is reported and prevents a valid footer; never report it as success.
The caller owns the stream and must finish/stop the recorder before disposing it.
`Finish` can block on a stalled stream and must not run on the ingest/UI thread.
A stream write/flush completing does not prove persistence on stable media.

The experimental format is versioned and is not compatible with ENFDEEP2. It
uses little-endian integers. The file starts with eight bytes `ENFRAW3\0`, then
one 72-byte EN2N response as the session descriptor. Records consist of a
56-byte prefix followed, for frame records only, by a complete ENF2 frame:

| Prefix offset | Width | Field |
|---|---:|---|
| 0 | 4 | `R3FR` for a frame, `R3EN` for footer |
| 4 | 4 | complete ENF2 frame byte length; footer = 0 |
| 8 | 8 | missing interval start, inclusive |
| 16 | 8 | missing interval end, exclusive |
| 24 | 8 | data samples dropped by this recorder |
| 32 | 8 | explicit wire-gap samples whose records the recorder dropped |
| 40 | 8 | input unavailable to the recorder cursor (cause not attributed) |
| 48 | 8 | reserved, zero |

The three counts sum exactly to the interval length. For a frame record the
interval ends at that frame's G0; for the footer it covers pending trailing
recorder loss. Gap records are stored as ENF2 gaps and do not contain raw data.
All channels use the same grid. The footer states only that this writer flushed
and closed the stream at its last observed input: it is **not** a terminal
source witness. The current recorder requires a fixed rate and epoch throughout
one file and fails rather than obscuring a rate transition that occurred in a
lost span. `RawRecordingReaderV2` uses a caller-bounded frame buffer, verifies
headers, exact loss accounting, monotonic frames, truncation and EOF after the
footer. It does not validate the bitwise correctness or authenticity of raw
payloads (there is no checksum or encryption). Without a valid footer, or on a
writer/read error, the file is incomplete; bytes already delivered are not
proof of completeness. This isolated format is not the M12 acceptance gate.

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
deployed negotiated firmware/host protocol, bounded raw segmented storage with safe
consumer ownership, producer/recorder/consumer ledgers, block reduction,
direct display and measurement/phase consumers, explicit overload handling,
actual TCP adapter and appropriate other transports. Migrate all active scope
features before removing legacy code; do not pretend direct chart alone removed
the compatibility path. Test real Windows and actual board/links after the
implementation is ready. Channel0 is reserved by the project owner; neither
this contract nor its test changes or uses MDMA/SDRAM configuration. No other
MDMA channel may be allocated without confirmed ownership. Recording remains
explicit opt-in.

### Portable negotiated sender composition

`enf_frame_v2_session.{h,c}` combines the EN2N request/response and the
bounded ENF2 transmitter on a single transport event loop. The owner validates
actual hardware capability and supplies the trusted stream/G/epoch before
accepting; response bytes are sent before frames, and ACK accounting consumes
the response prefix before releasing any frame owner. All response and plane
storage remains borrowed until ACK or cancellation after independently proven
transport **and DMA** quiescence. This is not an lwIP adapter, does not start
or stop the ADC, and does not claim a physical terminal witness. The portable
fake-transport ASan/UBSan test and C-to-C# fixture do not establish board safety.

#### Optional lwIP adapter and buffer lifetime

The optional `ENF_FrameV2Lwip` adapter is a serialized raw-lwIP API consumer,
not a listener or acquisition driver. Its hook contract is declared in
`firmware/enf/enf_frame_v2_lwip.h`. Both the frame header and raw planes are
borrowed on zero-copy writes: their lifetime extends beyond TCP ACK until the
board explicitly proves that Ethernet DMA no longer accesses them. Failed or
aborted sessions require explicit transport-and-DMA quiescence before
`Finalize`. A bounded queue can exert backpressure; it cannot guarantee that
an unstoppably sampling ADC will never overrun. Physical G0, cache coherence,
board capability, hardware tail and produced/lost conservation require
independent implementation and evidence.

## Read-only file playback in the experimental ENF2 scope

`RawRecordingPlaybackV2` wraps the ENFRAW3 reader as an ordered source and
exposes recording loss metadata separately from the wire ledger. Its consumer
must be bound before start and must be sequential. At most one frame is in
flight ahead of a successful reducer callback. The recorded G/rate controls
pacing, including initial and interior gaps; a slow reducer delays playback
instead of a catch-up burst. Stop interrupts pacing and reducer waits; a stalled
file read may still require external intervention. The caller owns the input
stream and must stop/join before disposal. The file footer and tail are reported
only after successful parsing, never as proof of physical source completeness.
An optional start G is resolved by a sequential read-only scan from the file
start, validating all traversed records. The containing frame is retained and
replayed from its first G (which may be earlier than requested); if it is an
explicit gap, that gap is replayed. A G in a recorded missing interval, before
the recording, or at/after the recorded tail is rejected. Playback's descriptor
is rebased to the selected frame and its sequence; file-loss counts before that
boundary are reported separately from the replay counts. A valid prefix does
not validate the remaining file or footer. Optional scan progress reports frames
checked and last frame end, potentially delayed, not a completion percentage.
Cancellation is checked between record reads, not during blocked I/O. This scan is
O(file prefix) and is not indexed random access. There is no checksum,
authenticated source, full-history storage or promise that every reduced frame
appears on screen.


## Optional sampled shadow verification

`RawShadowVerifierV2` is an opt-in observer of an existing raw store and
reduced store; it owns a separate bounded raw window and query outputs. At a
configurable interval it samples only the newest reduced frame (at most once per
sequence), independently folds signed raw codes, and compares synchronized
fine buckets plus one wide aggregate. Gaps, missing/evicted raw and incomplete
reduced coverage are reported as unavailable rather than silently passed.
Mismatches retain the first channel/bucket; `-2` denotes the wide aggregate.
Its counters describe sampled windows only. A statistics match does not prove
byte identity, absence of upstream loss or a complete run. It briefly pins raw
for copies and takes a reduced-slot lock; it is not a hard-deadline worker and
may contend with the reducer. The owner must stop and join it before disposing
either store, and retain both on a stop timeout.

## Independent streaming edge monitor (experimental)

`RawStreamingTriggerV2` is an optional synchronous callback for a detached
sequential consumer, not the stateless view-trigger search. One negotiated
channel is decoded as signed planar codes. It carries arming and pending
crossing across consecutive, contiguous, same-epoch frames; the crossing G is
reported only when hysteresis confirms it. An unconfirmed crossing is discarded
on re-arming. Zero hysteresis uses a strict arming side. Explicit gaps,
unavailable grid samples, skipped sequences, epoch changes and an unexamined
frame suffix all reset the edge state, so they cannot manufacture a crossing.
Holdoff is an integer G difference between accepted crossing positions; it
continues across gaps and suppresses events, not sample processing.

The monitor inspects at most its configured number of samples from each data
frame's prefix, counting the remaining suffix as budget-skipped. A detached
consumer has its own preallocated full-frame buffer and may lose retained frames
when it falls behind; unavailable is not attributed exclusively to eviction or
source loss. Explicit gap count, unavailable count, inspected count and budget
skipped count are disjoint for delivered frames. A fixed-size circular history
retains the newest accepted crossing positions, with an overwrite counter; it
is a snapshot history, not a reliable delivery queue. UI snapshot acquisition is
nonblocking and may report busy. Event counts and coverage do not include an
unobserved tail. Scanning, frame copying and store contention have no hard
wall-clock time guarantee. The detector does not pin pre/post-trigger samples,
initiate capture or control hardware; event history does not imply those samples
remain retained. Worker faults can prevent a successful session drain, and
cancellation/abort follows the existing session lifecycle.

## Independent sampled live FFT (experimental)

`RawStreamingFftV2` is a detached sequential-consumer callback with private,
preallocated byte buffers and one `RawFftAnalyzerV2`. It selects one negotiated
raw channel, maintains a rolling N-sample contiguous suffix across frames, and
per data frame copies at most its last N codes. Earlier codes in a larger frame
are counted as intentionally skipped prefixes. Its worker retains no borrowed
payload. Gaps, unavailable grid, sequence discontinuity or rate/epoch change
clear the rolling window and invalidate the previous result; no FFT bridges
these boundaries. Throttling may leave a complete new window without a result,
including at EOF, if no later frame arrives after the period expires. Prefix
skipping clears the rolling buffer but not a previously completed result: the
result is a historical snapshot, not necessarily the current stream end.

At most one transform is computed per delivered frame and no sooner than the
configured monotonic minimum interval since the preceding transform. This is
not a hard CPU-time limit, regular sampling schedule, full-stream FFT coverage,
or a source-terminal witness. Rectangular-window magnitudes use the existing
peak-amplitude normalization; frequency uses the result's rate, not timestamps
or calibration. A caller-owned destination receives a nonblocking coherent
snapshot and bins on success. `Ready=false` has no spectrum, and a busy read
must not use old output as new. Snapshot `First`/`End` and `LastEnd` expose
analysis age; copied sample counters plus unavailable and explicit gaps conserve the
observed grid from the session origin, not any unseen source tail.

The detached worker may fall behind and skip evicted frames. It still copies a
full frame into its own preallocated buffer before the bounded FFT callback;
its processing competes for CPU and memory bandwidth and is not zero-copy. A
slow or failed worker can prevent a successful session drain. Stop/abort must
join the worker before disposing the store; this does not change source or
recorder loss and durability guarantees.
