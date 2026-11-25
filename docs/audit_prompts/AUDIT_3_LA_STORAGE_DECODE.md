# Audit master-prompt 3 of 4 — Logic Analyzer: storage, LOD and decoders

**Your slice:** from a correct `LogicBlock` in memory to decoded
protocol events and the multi-resolution structures the renderer
consumes. Edge storage, the LOD pyramid, the decode scheduler, all 28
protocol decoders, capture files and export.
**Deliverable:** one report. No code changes.

---

## ABSOLUTE RULE — READ THIS BEFORE ANYTHING ELSE

**You may not modify a single line of code in this repository.**

Not a fix, not a typo, not a comment, not a formatting change. Your
sole output is **one comprehensive report** documenting bugs and
proposed solutions. The repository must be unmodified when you finish.

You may read anything, compile and run experiments **in `/tmp`**
(including copies of source files you modify there to test a
hypothesis), install tooling, and write your report. A fix you are
certain about goes in the report as a diff, not into the tree.

---

## 0. The bug you are hunting

**The digital section is severely buggy, and the logic analyzer input
falls apart above roughly 2 million samples.** Visual, software,
hardware, or a mix — unknown. Three agents are auditing in parallel;
you have the middle slice.

**Your slice is where a scaling bug is most likely to live.** The
layer above you (acquisition) moves bytes; the layer below you
(rendering) draws pixels. You own the data structures that must
*summarise* millions of samples into something drawable — and
summarisation is where a subtle error stops being visible at small
sizes and becomes catastrophic at large ones.

A specific hypothesis worth testing early: **the LOD pyramid is
correct at small captures and wrong at large ones.** If the pyramid
loses or mis-buckets edges above a certain depth, the renderer draws
a flat line from perfectly good data, and the symptom looks exactly
like a display bug.

## 1. Your primary slice

| Layer | File | Lines |
|---|---|---:|
| Edge storage | `OcsFFT.Core/Signals/LogicEdgeStore.cs` | 390 |
| LOD pyramid | `OcsFFT.Core/Signals/LogicEdgePyramid.cs` | 410 |
| Decode scheduling | `OcsFFT.Core/Signals/LogicDecodeScheduler.cs` | 342 |
| Analyzer core | `OcsFFT.Core/Signals/LogicAnalyzer.cs` | 435 |
| Rules | `OcsFFT.Core/Signals/LogicLaws.cs` | 602 |
| Capture file | `OcsFFT.Core/Capture/CaptureFile.cs` | 1392 |
| Session file | `OcsFFT.Core/Capture/LaSessionFile.cs` | — |
| Pyramid slots | `OcsFFT.Core/Capture/CapturePyramidSlot.cs` | — |
| Deep recording | `OcsFFT.Core/Capture/DeepRecorder.cs` | — |
| Export | `OcsFFT.Core/Signals/VcdExport.cs` | — |
| **Decoders** | `OcsFFT.Core/Signals/Decoders/` | **28 files** |

## 2. The LOD pyramid — start here

`LogicEdgePyramid.cs` makes two strong claims:

1. the merge across levels is an **exact OR**, losing no edge
2. lookup is **O(pixels + bucketsInWindow)**

There is already an oracle for it:

```sh
/tmp/venv/bin/python tools/mirrors/mirror_r681_edge_pyramid.py
```

**Re-run that oracle at depths above 2 Msample.** If it only ever
tested small captures, it proves nothing about the reported failure,
and extending it (in `/tmp`, as a copy) is probably the single
highest-value experiment available to you.

Things to establish:

- At what depth does a level index, bucket index or shift overflow?
  How many levels does the pyramid build for 5 M samples, and is the
  level count bounded by a constant that was chosen for 256 Ki?
- `CapturePyramidSlot.MaxSamples = 4 000 000`. What happens at
  4 000 001? Truncation, exception, wraparound, or silent discard of
  the tail?
- Is the OR-merge still exact when a bucket spans more samples than
  fit in the accumulator type?
- Does the pyramid assume the sample count fits in `int`? At 5 M it
  does; at 20 MS/s × a few seconds it does not.

## 3. The limit conflict you are downstream of

| Constant | Value |
|---|---:|
| `LogicLaws.MaxDepth` | 262 144 |
| `AutoResumeMaxSamples` | 2 000 000 |
| `CapturePyramidSlot.MaxSamples` | 4 000 000 |
| `FitMax` / `FreezeMax` | 5 000 000 |

Above 262 144 samples the acquisition path switches to continuous
streaming and the data arrives in stitched chunks. **Your structures
must handle an append-as-you-go capture, not one contiguous array.**
Check every place that assumes the whole capture is present and
final: incremental pyramid construction, the decode scheduler's
windowing, and the edge store's growth strategy.

If the edge store reallocates by copying, what is the cost curve at
5 M edges, and does it ever run while the UI thread waits?

## 4. Integer narrowing in the file layer

`LaSessionFile.cs` narrows repeatedly:

```
209:  CaptureSegments.RequiredCount(root, (int)wordsCount)
227:  Buffer.BlockCopy(all, headerOffset + headerLength, payload, 0, (int)payloadLength)
252:  Buffer.BlockCopy(payload, 0, words, 0, (int)wordsCount * 4)
262:  int segmentOffset = (int)wordsCount * 4;
```

Line 252 and 262 compute `(int)wordsCount * 4` — **the multiply
happens after the narrowing cast, in `int`.** At `wordsCount >
536 870 911` that overflows to a negative number. Establish whether
`wordsCount` can reach that in practice; if it cannot, say so and
move on, but document the bound that protects it.

`CaptureFile.Unified.cs:288` does the same with `(int)payloadLength`
inside a hash call.

Same discipline as always: "could overflow in theory" is not a
finding. "Overflows at N = X, here is the file that does it" is.

## 5. The 28 decoders

You cannot audit 28 decoders to the same depth as the pyramid. Triage:

**Pass 1 — structural, all 28.** For each: how does it handle an edge
at index 0, an edge at the final index, a window boundary falling
mid-frame, a glitch shorter than one sample period, and a capture
that ends mid-transmission? Does it allocate per-edge? Does its cost
grow worse than linearly with edge count? A decoder that is O(n²) in
edges is invisible at 100 k and fatal at 2 M.

**Pass 2 — deep, on the few that matter most.** Choose by usage and
by risk: the clocked ones (SPI, I²C) where a sample-rate error
distorts timing, and the self-timed ones (UART, 1-Wire, NEC IR) where
bit boundaries are inferred from durations and a small rate error
compounds across a frame.

`NecIrDecoder.cs:128` narrows `(int)burstSamples` into a string
conversion — low severity but indicative; check whether the same
pattern appears in siblings.

**Cross-check with prompt 2:** if the real sample rate differs from
the nominal rate (the TIM4 divisor question), every self-timed
decoder is wrong by a constant factor and *all of them* will look
buggy. Before reporting 15 decoder timing bugs, check whether one
rate bug explains them all. Coordinate — that question is in the
acquisition agent's slice, but you are the one who would see the
symptom.

## 6. Decode scheduling under load

`LogicDecodeScheduler.cs` is 342 lines deciding what to decode and
when. At 2 M+ samples:

- Is decode incremental or does every view change re-decode
  everything?
- Is it cancellable? If the user pans during a 5 M decode, does the
  old job die or do two jobs race?
- Does it run on the UI thread? Anything over ~50 ms there is a
  visible freeze, and a freeze is reported by users as "fell apart".
- Is there a result cache, and is it invalidated correctly when the
  capture grows by a streamed chunk?

**A performance cliff presents exactly like a correctness bug.** If
the app becomes unresponsive above 2 M, that is your answer, and it
is as much a bug as wrong data.

## 7. You may cross the boundary — and should

Your slice is where you start, not a fence. **If the root cause of a
symptom lies outside it, follow it.** You must not be the agent who
sees a flat line and stops because the renderer belongs to someone
else.

Reasonable:
- reading `NativeLogicSlice.cs` / `NativeDecodeRibbon.cs` to see how
  your structures are consumed — a contract mismatch is a real bug
  and lives *between* two slices
- reading the transport to confirm what your layer receives
- opening the UI file to find how a decode is triggered

Not reasonable: auditing the wire protocol or XAML layout in depth.

When you cross, say so and hand the finding over under a clear
heading.

## 8. Practical notes on this environment

- **There is no .NET toolchain in the sandbox.** You cannot build or
  run the C#. If you can install .NET, that is a major win — try, and
  report the result either way.
- Read `.cs` as `utf-8-sig`; several files have BOMs.
- You *can* reimplement a suspect algorithm in Python or C in `/tmp`
  and test it at scale. For the pyramid this is highly effective:
  port the bucketing arithmetic, feed it 5 M synthetic edges, and
  compare against a brute-force reference. That experiment needs no
  .NET at all.
- `/tmp/venv/bin/python` has NumPy. The system `python3` does not.
- Existing mirrors live in `tools/mirrors/`, not `tools/`.

## 9. Standards of evidence

Separate **confirmed** (reproduced, exact input and output) from
**suspected** from **cannot verify here**. Never present a reading of
the code as an observation of behaviour.

If your reimplementation disagrees with the C#, consider first that
your port is wrong. On the FFT side, six such disagreements were all
harness errors, never library bugs.

## 10. Report format

Write to `docs/reports/AUDIT_LA_STORAGE_DECODE_<date>.md`.

```
1. Summary                 — 10 lines, lead with the 2 Msample verdict
2. The 2 Msample question  — what your layer does at scale, precisely
3. LOD pyramid             — it gets its own section; it is the prime suspect
4. Critical
5. Major
6. Decoder survey          — a table of all 28, risk-rated
7. Minor
8. Verified correct        — what you ruled OUT
9. Could not verify        — and why
10. Handoffs               — findings belonging to prompts 2 or 4
11. Proposed solutions     — diffs or prose. NOT APPLIED.
12. Method
```

Per bug: `file:line`, severity, reproduction, root cause, proposed
fix, confidence.

## 11. Final check

```sh
git status --porcelain
```

Only your new report under `docs/reports/` may appear.
