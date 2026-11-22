# Scope acquisition integrity — implementation contract (in progress)

Baseline checkpoint: `72804e1` on `arena/5dc8dd3f-projech-ocsfft`.
This document is a plan and an acceptance contract, **not** a declaration that
Scope currently provides lossless acquisition.

## Evidence and requirements

`report.txt`, run `22:27:01–22:37:59`, one channel, ADC 8-bit, 3 MS/s RAW:
Scope backlog reached 16.69 million samples / 5.6 s; the tap/staging account
reported 160,307,942 overflow-dropped samples, 69 first-index gaps / 1,840,102
estimated gap samples, and 2,466 UDP dseq gaps. The 15,945,929 staged samples
at Stop were undrained and the acquisition tail was explicitly unverified.
Board `dropped=0` measures a different boundary. Prior/later manual Stop/Run
sequences are separate runs and must not be merged into one total.

**New real-board evidence (two OTHER, separate Runs; 2 ch, 16-bit RAW,
requested dial 3.00 M, silicon-clamped grid ~1.79 MS/s/ch):**

| Run | Board produced/sent/dropped (one shared grid) | Wire gaps | File samples/ch | Writer refused | Interpretation |
| --- | --- | --- | --- | --- | --- |
| A | 164,808,939 / 147,683,107 / **17,125,832** | **485 dseq** | 147,517,934 | 0 | Both board-origin and downstream/link loss observed. STOP ACK and EOS arrived. The 165,173 difference between `sent` and file/ch is another boundary, not a number to add uncritically to the board drop. |
| B | 15,534,075 / 13,986,034 / **1,548,041** | 0 dseq | 13,986,034 | 0 | **Board-side loss despite zero wire gaps.** Files exactly match the board's sent u32 count, not its produced count. |

Both files per Run sealed/CRC-verified; their initial index is zero, but
internal index gaps and estimated indices remain. OS UDP receive buffer
read-back was 16,777,216 B; receive error count zero. Writer queue peak/ch
was 423,575 samples in A, 7,470 in B; neither Run had queue refusal.
The app's tap/staging overflow was zero in both reported teardown snapshots,
but their displayed view had staged undrained samples and indices reflecting
upstream gaps. At this two-channel 16-bit configuration the board sent
~6.4 MB/s and produced ~10% more grids than it sent: a larger host FIFO
cannot cure a sustained board send deficit, nor can `wire=0g` certify RAW
completeness. Do NOT merge these counters with the older 1 ch 8-bit Run or
claim the original 3 MS/s/8-bit question has been tested by this fixture.

Policy: keep *every original ADC code* for each requested RAW run, at each
supported resolution 8–16 bits. Display latency is preferable to sample loss.
Render min/max is an optional derived view, never the authoritative archive.
ADC `MINMAX`/`AVG` transport modes and software PeakDetect are not equivalent
to RAW preservation. Conversion to volts, calibration and engineering units
happens **after** the original codes have been preserved, and existing numeric
algorithms must not be silently rewritten. A relative error target of
0.00001% (= 1e-7) applies to well-conditioned *software computations* with an
explicit absolute tolerance near zero; it cannot guarantee physical accuracy
of an uncalibrated ADC or voltage reference. Raw-code roundtrip is bit-exact.

## Four coordinated workstreams

1. **Capture/retention.** On the ENF receiver path, enqueue received signed
   codes plus the actual wire sample index, channel, width/rate, and estimated
   axis flag before any engineering-unit conversion or UI work. Make the
   receive-side handoff bounded and measurable; put disk I/O on a separate
   writer thread. A full queue or failed write must **fail the integrity
   verdict loudly** rather than drop old or new samples and declare success.
   Disk and RAM have finite capacities: a continuous source cannot be
   *guaranteed* lossless indefinitely without usable device flow control or
   proven capacity/rate limits. Do not block UDP reception on a slow disk and
   call the resulting kernel packet losses "lossless".
2. **Independent presentation.** Reuse the existing pixel-budget min/max
   fold and restrict how often a CPU-only chart is refreshed; do not run a
   second full-rate min/max pass on the socket thread. The display may lag;
   the archive and all quantitative calculations continue on original data.
   Show the exact acquisition-vs-view watermark and separate loss counters.
3. **Lifecycle.** Stop production, receive/verify the physical tail, flush
   and seal the writer, validate the file and its counts, *then* retire the
   run. Prevent a later Run from taking ownership of an unverified older
   run. An intentional Stop changes where the run ends; it does not waive
   the pending-data integrity requirement.
4. **Link/host integrity.** Observe the actual OS UDP socket buffer, packet
   sequence gaps, board finals, tap overflow, writer refusal, and verified
   file counts per run. Fix the measured ingress bottleneck. Where lossless
   continuous acquisition cannot be shown over UDP, provide a recoverable
   transport/firmware credit or retransmission protocol, or refuse the rate.

### Delivery gates

- For each resolution 8, 9, ..., 16: edge-value and randomized signed code
  sequences survive archive->readback *exactly*, preserving order, width,
  index and channel. Truncated/corrupt headers and blocks are rejected; a
  file ending without a seal is incomplete. Min/max display and analyzer
  settings do not change archive bytes.
- Long-run tests at each advertised channel count/rate on the target CPU-only
  machine, under screen redraws and controlled GC/disk stalls: board loss,
  UDP gaps, tap/staging loss, writer refusal all zero; no hidden unverified
  tail; recorded counts match the independently confirmed source grid.
- If any premise fails, return an explicit **INCOMPLETE/LOSS OBSERVED**
  verdict and never advertise a zero-loss run. A clean file seal alone is
  not proof of physical delivery. Deliberately stop/restart during backlog.
- With/without graphics acceleration, compare capture counters independently
  of frame rate. GPU effects on UI are empirical; GPU presence does not
  provide UDP recovery or accelerate existing CPU min/max automatically.

## Current implementation status

The first, isolated foundation is `RawAdcJournal` in Core: a versioned
one-channel-per-file, little-endian signed-code journal, metadata and per-block
CRC32, bounded 8192-sample blocks, signed I8 (1 byte) / I16 (2 bytes)
payloads, exact index/estimated-axis flags, end seal and streaming verifier. It tests all integer widths 8–16, corruption,
truncation, discontinuities and block boundaries. In an 8-bit wire run, signed
I8 codes are stored as their **unscaled integer**, not preconverted to volts
or multiplied by 256. For 9–16-bit runs, the decoder's signed 16-bit
representation is stored exactly, including left alignment where applicable.
A second isolated milestone adds `RawAdcCapturePump` (a bounded FIFO with a
dedicated writer, an in-flight-inclusive RAM budget and sticky refusal/fault
counters) and the opt-in `EnfDevice.RawAdcAvailable` callback, which exposes
signed codes **before** volts conversion only for actual RAW transfer. A fake
board tests RAW 8/10/12/14/16 via event->pump->archive; an aggregate SKIP
session must not publish the RAW event. No callback is installed by default.
Scope now has an **explicit opt-in experimental RAW archive** in the Logger
tab: check the archive box and enter an existing directory before Run.
The archive subscribes before START, creates a unique subfolder per Run and
one `.enfraw` per channel, and keeps its subscriber alive through the STOP
attempt. The background teardown waits for the writer and verifies the file
CRC/count/index ledger, then logs `INCOMPLETE / INTEGRITY NOT VERIFIED` or
`file prefix + EOS/STOP counts agree; PHYSICAL TAIL STILL UNPROVEN`. A queue
refusal requests a controlled
Scope stop; it is never counted as a successful lossless run. No archive is
started unless requested. For 3 MS/s, budget at least ~1.8 GB/10 min for I8
or ~3.6 GB/10 min for I16, *per channel* (plus overhead and free-space
margin). This is an additional native code archive, not a replacement for
`.enflog` replay or a transparent fix for the old Scope renderer.

The opt-in archive STOP now keeps the session SID and RAW callback live for
up to 1.5 seconds **after STOP ACK** while waiting for the firmware's
same-SID `END_OF_SESSION` UDP marker. The marker is signalled only after
receiver callbacks finish. File readback checks CRC, count, first index,
estimated-index flag and per-channel alignment; the verdict compares the
per-channel count with the STOP/EOS u64 counters on new firmware (generic
non-archive clients still parse legacy u32 STOP/EOS). The opt-in RAW archive
requires replay setup version 1 before START; older firmware refuses that
archive Run rather than silently reverting to best-effort UDP. STOP retains its
old 12-byte prefix and appends `W64`, version 1 and four LE u64 counters;
EOS retains its eight-byte prefix and shares its UDP datagram with a
versioned 34-byte event containing the same four counters. A partial or
contradictory wide extension invalidates the corresponding terminal evidence.
The per-Run verdict also exposes produced/sent/dropped u32 and u64 where
available, the actual OS
UDP receive-buffer size, receive errors since arming and each writer's peak
queued samples for a hardware-only diagnosis (all-channel accepted/written
sums are labelled separately from per-channel samples). Missing EOS, a
mismatch, estimated axis or any writer fault yields
`INCOMPLETE / INTEGRITY NOT VERIFIED`. For opt-in RAW Runs, the first
nonzero dropped-grid STATS still requests a controlled Stop. Session dseq
holes now wait in a bounded 4096-datagram reorder buffer while a separate
command worker requests the original datagram by SID+dseq; successful replay
commits the missing packet *before* its two-channel successors, so it does
not fabricate a gap or relabel sample indices. Failure/eviction triggers
an explicit incomplete verdict and drains only the actually received suffix.
The ordinary non-archive `Stop()` and Runs remain unchanged.

**Bounded, not unconditional lossless:** wide counters rule out a hidden u32
wrap when STOP/EOS agree, but the hardware's observed DMA write cursor is not
an independent count of every physical conversion. The firmware caches the
last 4096 successfully submitted *whole* session datagrams in SDRAM; control
commands `0x14` (versioned setup) and `0x2A` (fetch SID+dseq) replay original
bytes, never new sample values. The receiver buffers later packets while a
command worker retrieves holes. The final EOS can also be requested
proactively after STOP ACK when no later dseq exists. Expired slots, three
failed attempts, a 4096-packet reorder overrun or a missing EOS fail the Run
rather than filling holes with synthetic codes. A kernel/network pause longer
than the finite cache's time coverage is not recoverable.

A received EOS is stronger tail evidence than STOP ACK alone, but not an
independent proof of every physical ADC conversion. A full writer queue is
an *incomplete run*, not permission to block the UDP receiver. Do not call
`RawAdcJournal.Append` from the receiver; it only enqueues.

### Bounded board catch-up and shared-grid Scope alignment (current branch)

For hardware ADC, `ENF_Poll` still first services the UART and sends at most
2048 grid samples in its ordinary batch. If at least 512 more grids
remain after the first TX advances the cursor, and under 1.5 ms has
elapsed in this poll, it may send **one** bounded partial/full batch; the
coalescer still holds sub-threshold tails. The hardware staging ring is
now 1,048,576 samples per channel (6 MiB across three channels), giving
~350 ms of burst headroom at 3 MS/s, not indefinite storage. The separate
5.78 MiB replay cache is opt-in; both together use <12 MiB of 32 MiB SDRAM.
A failed live TX leaves the cursor for retry. On physically frozen hardware
a TX refusal at STOP retains the tail and returns typed `BUSY/DRN`; the host
retries fresh STOP command sequences for up to 3 s before declaring an
unconfirmed STOP. EOS also retries on transient TX failure and prevents a
later START from overtaking an unsent marker. If the opt-in RAW grid backlog
reaches 75% of physical staging capacity, firmware **freezes acquisition
before overwrite**, drains the finite frozen prefix and emits an explicit
capacity-stop event with EOS. The archive flags this as an incomplete
*requested duration*: it has preserved the captured prefix, not continued
sampling past an unsustainable rate. The non-ADC pattern source and the unit
of board `produced/sent/dropped` are unchanged. None of this increases
100BASE-TX capacity or proves two-channel 16-bit throughput sustainable.
Firmware host/port tests
include backpressure, timer expiry, ring overrun and accounting; only the
real board can establish the new sustainable rate.

The live Scope drain now bounds ENF sibling turns against the existing
**wire-grid** cursor, not delivered-count totals. When one channel's index
jumps or its processing falls behind, its older sibling is given priority
without discarding or relabelling a sample. The native rolling renderer
snapshots both board-channel heads in one brief gate and uses the **same
absolute right edge** for their windows. A channel with unavailable recent
samples shows an honest blank tail rather than a privately shifted waveform.
Synthetic sources and the math line keep independent anchors; user channel
X-position offsets remain intentional and separate. The UDP receive thread
runs `AboveNormal` (not real-time) so a CPU-only chart fold has less chance
of letting the finite kernel socket buffer overflow. Bounded replay can
recover a retained UDP packet but cannot make an oversubscribed link
sustainable. Existing render min/max
and full-precision calculation paths are unchanged. This addresses a
presentation/alignment mechanism; it cannot reconstruct codes that the board
or UDP never delivered. A 2-second host UI freeze or a sustained ingress
shortfall still requires measured improvement, not a claim of verified
losslessness.

Remaining for a verified end-to-end guarantee: real-board measurement of
*sustained* capacity at every offered configuration and independent physical
conversion/tail evidence. Bounded replay repairs packet loss only while the
original bytes are retained; finite SDRAM cannot cover an arbitrarily long
receiver stall. At an actual sustained deficit the opt-in firmware stops the
acquisition early, rather than claiming a continuous lossless stream or
silently overwriting the stage. No software can preserve arbitrary-duration,
unpausable ADC acquisition on a link slower than the offered source without
additional nonvolatile storage or a physically pausable trigger. A second
channel cannot be assigned fabricated missing codes or shifted against its
sibling to hide such a loss.

The existing `.enflog` and `.enfcap` paths are after processing/Scope drain or
have bounded queues; neither can be used as evidence that the original ADC
codes survived tap or UDP losses. Do not silently replace their calibrated
file formats with `.enfraw` or treat the new file as a drop-in viewer format.
