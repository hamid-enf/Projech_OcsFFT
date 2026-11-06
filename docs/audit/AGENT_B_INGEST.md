# AUDIT BRIEF B — THE HOST INGEST: from the wire to the record

## YOUR OUTPUT IS A REPORT. DO NOT MODIFY ANY FILE.
Read-only. No edits, no commits, no branches, no "small fixes". If you
find a bug, describe it with file:line and the reasoning that proves
it. A patch is not wanted; a proof is.

---

## 1. The system you are part of (so you never have to leave your lane)

An STM32H743 logic analyser pushes captured samples over UDP to a
Windows/.NET WPF host. You own the host side of the wire up to the
moment samples are committed to the in-memory record.

```
  ╔══════════════════════════╗
  ║ Agent A owns the board:  ║   UDP      ╭──────────────────────────╮
  ║ pins → DMA → RLE → push  ║ ─────────► │  YOU OWN THIS            │
  ╚══════════════════════════╝            │  socket → parse → slices │
                                          │  → LiveIngestBuffer      │
                                          │  → LiveRecord            │
                                          ╰─────────────┬────────────╯
                                                        │
                                  ╔═════════════════════▼══════════════╗
                                  ║ Agent C owns planner, decoders,    ║
                                  ║ chart, zoom.                       ║
                                  ╚════════════════════════════════════╝
```

You do **not** need to read the C firmware, and you should not spend
time there. What you need from it is stated below as a given.

## 2. The complaint, in the owner's own measurements

- At **1 MS/s** decode is good. At **2 MS/s** occasional garbage. At
  **5 MS/s** "mostly nonsense". At **10 MS/s** worse.
- The chart draws a mark wherever the record says the stream is
  **discontinuous**. At 5 MS/s these appear every **~18.33 ms, ~18.52 ms,
  sometimes 8 ms**, **simultaneously on all three lanes**.
- His bus: SPI, 3 lanes (SCLK + MOSI + CS), SCLK 250 kHz, ~750k edges/s
  total. That edge rate belongs to the signal, not to the sample rate.
- **Bandwidth is not the wall.** 3-lane SPI costs ~3 MB/s in RLE form at
  every rate here — about 30 % of a 10 MB/s link even at 10 MS/s.

**The owner's sharpest question, which is partly yours:** decode used to
be *better* when the PC did everything on raw samples. Since the
seam/discontinuity machinery was added (rounds R606, R610, R611) the
observed decode has got worse. **A seam is only a service if it is
true.** Your central job is to decide whether the seams this layer
records are REAL losses or artefacts of the host's own bookkeeping.

## 3. Your scope, precisely

| file | what it is |
|---|---|
| `OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs` | the live loop, socket receive, block parse, slice write. ~5700 lines. **UTF-8 BOM; contains a literal `·` character.** |
| `OcsFFT_Solution/src/OcsFFT.Core/Capture/LiveIngestBuffer.cs` | the triple-buffered staging between the RX thread and the UI |
| `OcsFFT_Solution/src/OcsFFT.Core/Capture/LiveRecord.cs` | the rolling record; `TrimToCapacity()` at :198 evicts oldest |
| `OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureBuffer.cs` | the one-shot analog path; **never audited for the seam law** |
| `OcsFFT_Solution/src/OcsFFT.Core/SelfTest/LiveIngestBufferTests.cs` | existing witnesses |
| `tools/mirrors/mirror_r588_live_ingest.py` | an executable model of this layer |

### Landmarks already established (verified; you may rely on these)

- `LiveLoop()` sets `bool firstSlice = true` **once per run** at :3910.
  It is re-armed to `true` only after a reported drop (:3973, :4029).
  `isSeam = firstSlice` at :3979 and `firstSlice || dropped > 0` at :4036.
  **The asymmetry between those two lines is unexplained — explain it.**
- `_livePushGapSamples` (:333) accumulates board-reported `dropped`;
  `_liveIngestRefused` accumulates host-side refusals.
- `LiveIngestBuffer` marks `_nextIsSeam` on refusal at :322 (mid-write
  partial) and :363 (`RefuseAll`). `DefaultHardBudgetBytes` = 512 MB.
- `DrainTo` at :4428 forwards `(words, count, isSeam)` into
  `record.Append(...)`.
- **THE LAW this layer is meant to obey:** *every path that discards a
  sample must mark the next accepted sample as a seam. Counting a loss
  is not the same as declaring one.* It has been violated three times
  already (frame encoder R606, board push gap R610, ingest buffer R611).

## 4. The questions you must answer

1. **Is there a fourth violation?** Walk every path that can drop,
   refuse, truncate, or skip a sample on the host and prove, for each,
   that the next accepted sample is marked. Include error paths,
   early `return`/`continue`/`break`, exception unwinds, lane-mask
   changes, rate changes, and run restart.

2. **Is there a FALSE seam?** The opposite failure, and the one most
   likely to explain the regression. Prove, for every site that sets a
   seam, that a real discontinuity exists. Pay attention to: run start,
   the first block after re-arm, lane-mask change, a zero-length or
   header-only block, a block whose `samples` field disagrees with its
   payload, a duplicated or reordered UDP datagram, and the boundary
   between two slices of the **same** block.

3. **UDP is unreliable and unordered — is that handled?** Does anything
   check the 16-bit `seq` in the block header for gaps, duplicates or
   reordering? If a datagram is lost by the OS or a switch, the board's
   `dropped` field will **not** report it. Does the host notice? If not,
   those samples vanish silently and are spliced across — which is
   exactly the silent corruption the seam machinery exists to prevent.
   **This is the highest-value question in this brief.**

4. **Is the socket itself losing datagrams?** Find the receive buffer
   size (`SO_RCVBUF`), whether it is set explicitly or left at the OS
   default (often 64 KB), the receive loop's cadence, any allocation or
   lock on the hot path, and whether anything on that thread can block
   for milliseconds. At 5 MS/s with ~3 MB/s of payload in ~1.4 KB
   datagrams, that is ~2100 datagrams/s — compute how many milliseconds
   of stall it takes to overflow the buffer you find, and compare that
   number with **18.3 ms**.

5. **Where is the 18.3 ms?** Same brief as Agent A, from your side. Find
   anything on the host with a period near 18.3 ms or a capacity near
   91,650 samples / 183 KB at 5 MS/s. Candidates: the socket buffer, the
   staging block size × staging count in `LiveIngestBuffer`, a timer, a
   GC pause (check allocation on the RX path — note R609 disclosed two
   32 MB LOH allocations per decode pass, which is a gen-2 GC engine),
   or the UI thread stalling the drain.
   **Decisive test:** a fixed capacity overflowing scales inversely with
   rate (≈46 ms at 2 MS/s, ≈9 ms at 10 MS/s); a timer or scheduler event
   does not. Say which your reading predicts.

6. **Ring eviction versus loss.** `LiveRecord.TrimToCapacity()` evicts
   the oldest samples when the rolling window moves. That is **not** a
   loss and must **not** produce a seam in the middle of the record.
   Prove it does not, and that eviction cannot renumber or corrupt the
   burst-start indices that the planner later relies on.

7. **The counters.** `_livePushGapSamples`, `_liveIngestRefused`,
   `DroppedSamples`, `BudgetRefusals`, `TotalAppendedSamples` — for each:
   what exactly does it count, is it reset per run, can it double-count,
   and is it readable without tearing from the UI thread? The live status
   line now computes `integrity = received / (received + pushGap +
   refused)`; verify that formula cannot exceed 100 %, go negative, or
   silently omit a loss category.

8. **Reproduce it without hardware.** `tools/mirrors/mirror_r588_live_ingest.py`
   is an executable model of this layer. Extend your *reasoning* (not the
   file) to a scenario that would reproduce an 18 ms seam period, and say
   what input it would take. If you can specify that scenario precisely,
   we can turn it into a permanent witness.

## 5. How to report

A single markdown document. Lead with a one-paragraph verdict answering
**"are the seams at 5 MS/s real losses, or is the host inventing them?"**
Then the data-flow diagram with every buffer and its size, then the
numbered answers, then a ranked list of defects with file:line and a
confidence level. Mark clearly anything that needs bench instrumentation
and say exactly what you would instrument.
