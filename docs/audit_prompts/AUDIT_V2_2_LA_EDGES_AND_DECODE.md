# Audit master-prompt 2 of 6 — Logic Analyzer: edges, windows and the 28 decoders

**Target:** packed samples → edges → decode windows → rows.
**Question you own:** *given correct samples and a correct sample rate,
do the decoders produce the right answer?*
**Depth:** 0 → 100. **Deliverable:** one report. **No code changes.**

---

## ABSOLUTE RULE — READ THIS BEFORE ANYTHING ELSE

**You may not modify a single line of code in this repository.**

Not a fix, not a typo, not a comment, not a formatting change, not a
"while I was there". Not even an obviously correct one-character
correction. This applies to every file tracked by git.

Your sole output is **one report**. `git status --porcelain` must show
only your new report file when you finish.

You may freely: read anything; compile and run code **in `/tmp`**,
including harnesses; copy sources into `/tmp` and modify *those copies*;
install tooling.

Fixes go **in the report**, as diffs or prose. Someone else applies them.

---

## 0. The bug you are hunting

> At 2 Msample decoding is good. At 5 or 10 Msample — above 2 Msample
> generally — it is a disaster: everything is "uncertain clock/data",
> over and over. It has not improved even 1 %.

He tested on SPI and says the protocol is irrelevant.

Here is the part that is **yours** and nobody else's. The phrase he
quotes is a real string in this repository:

```
SpiDecoder.cs:257
"SPI has no reliable observed clock-period estimate: too few complete
 periods. Phase-coherent sampling can hide transitions; unobserved edges
 and capture quality cannot be verified..."
```

His own paste shows it firing on window after window, alongside
`SPI 0 rows`.

**"Too few complete periods" is a statement about EDGE DENSITY, not
about sample rate.** Raising the sample rate gives you *more* samples
per SCK period, not fewer. So either:

1. the decoder is not seeing the edges that are there — a windowing,
   plan, or edge-extraction defect; or
2. the edges genuinely are not there — in which case the samples are
   wrong and it belongs to prompt 1; or
3. the decoder is counting periods over the wrong span — e.g. a window
   that shrank when the rate rose, so each window holds fewer *periods*
   even though it holds the same number of *samples*.

**Hypothesis 3 is the one nobody has tested and it is cheap to test.**
At a fixed window size in SAMPLES, raising the sample rate 5× divides
the number of signal periods per window by 5. If the "too few complete
periods" gate is a count of periods inside one decode window, and the
window is bounded in samples, then the gate fires *because* the rate
went up — exactly at some threshold, for every protocol equally, with
perfectly good data. Find the gate, find the window bound, and compute
where they cross. Then compare that crossing to 2 MS/s.

## 1. Your primary slice

```
OcsFFT.Core/Capture/LogicEdgeStore.cs      — the edge store
OcsFFT.Core/Capture/LogicEdgePyramid.cs    — the LOD pyramid
OcsFFT.Core/Capture/CaptureSegments.cs     — seams
OcsFFT.Core/Signals/DeepDecodePlanner.cs   — the decode windows
OcsFFT.Core/Signals/Decoders/*.cs          — 28 decoders, incl. SpiDecoder
OcsFFT.Core/Signals/LaneMeasurements.cs
OcsFFT.Core/SelfTest/SelfTestCases.cs, DeepDecodeTests.cs
```

## 2. The decode window is the first thing to measure

`DeepDecodePlanner` builds a *sweep*: a pass decodes some windows and
records where the next pass resumes. His paste reads
`R603 2 decode windows` and `sweep: 2 of 2 windows this pass (100.0% of
the record)` — so the plan believed it covered everything.

Establish, with numbers:

- How is window size chosen? Samples, seconds, or edges?
- Does it depend on the sample rate? **If it is bounded in samples and
  not in time, write that sentence down in bold in your summary** — it
  is hypothesis 3 above.
- `LiveDecodeMaxRowsPerInstance` is 8192, and the per-instance guide
  budget is `8192 / instances`. His capture shows 4 rows, so he is
  nowhere near those. Rule them out explicitly rather than silently.
- What happens to a transaction that straddles a window boundary? The
  UI text claims "a transaction split across decode windows is still ONE
  transaction". Verify that claim against the code; a claim in a status
  string is not a proof.

## 3. The boundary law you must not break while reasoning

This product has a standing rule (report §4), and it constrains what a
correct fix may look like:

> Cursor/readout, measurement, export and FFT **must read source
> samples**. Only line-drawing may use the LOD pyramid.

So if you find a decoder reading the pyramid, that is a **critical**
finding on its own, independent of the 2 MS/s question. And if you
propose a performance fix that routes decode through the pyramid, it
will be rejected — do not spend your round on it.

Relevant ladder (verify, do not trust):

| Constant | Value |
|---|---:|
| `LogicEdgePyramid.BaseBucketSamples` | 256 |
| `CapturePyramidSlot.MaxSamples` | 4 000 000 |
| `MaxHoverWalk` | 500 000 |
| `BandBoxBudget` | 240 |
| `LiveDecodeMaxRowsPerInstance` | 8192 |

## 4. SpiDecoder specifically, then the general case

Start with SPI because he tested it and because its message is the one
he quotes. But **finish by generalising**: he says the protocol does not
matter, so a root cause that is SPI-only has not explained his report.

For SPI:

- Where does the clock-period estimate come from, how many periods does
  it require, and over what span?
- What is a "complete period" — two edges, or an edge pair with a
  minimum width? What rejects a period?
- `Bit cells: MEASURED — each cell is bounded by the observed SCK edges
  around the sampling edge.` Find the fallback. When measurement fails,
  does it fall back to a nominal cell derived from the sample rate, and
  is that fallback correct? A wrong fallback is how "uncertain" becomes
  "wrong" instead of "absent".
- CS framing: his paste shows `1 CS-framed transaction(s)` in some
  windows and `0 rows` in others, from the same capture. Explain the
  difference.

Then check whether UART, I²C, parallel bus and the others share a single
timing helper. If they do, that helper is the common cause he predicts.
If they do not, and they all still fail, the cause is below you — say so
and hand it to prompt 1.

## 5. Edge extraction at high density

`LogicEdgeStore` is where samples become edges. Audit:

- the packed-word → lane-bit decomposition, at every supported width
  (7-lane Port H in his capture; `GroupLanes` is 13);
- what happens at a **seam** (a known gap). Nothing may be stitched
  across one: a row spanning a seam is a claim about two instants that
  were never adjacent on the wire. `SeamSafeRows.EnforceAndReport` is
  the enforcement point — verify it is actually reached from every
  decoder, not just the ones somebody remembered;
- glitch filtering. A filter width in **µs** becomes a width in
  **samples** by multiplying by the rate. At 10 MS/s that is 5× the
  samples it was at 2 MS/s. **If a glitch filter is specified in time
  and applied in samples — or worse, specified in samples and believed
  to be time — it will eat real edges as the rate rises.** This is a
  second complete explanation of his report and it is cheap to check.
  `HintText` has a "Glitch filter width must be >= 0 µs" message, so the
  UI specifies it in µs; follow it to where it is used.

## 6. What you can actually execute

There is no .NET in the sandbox, so you cannot run the decoders. You
can do better than reading them:

**Transliterate the suspect arithmetic into Python or C in `/tmp` and
run it at scale.** That is the established technique in this project and
it has found real defects. Build a synthetic SPI waveform at 1 MHz SCK,
sample it at 2, 5 and 10 MS/s, run your transliteration of the
period-estimation gate over each, and report the counts. If the gate
fires at 5 and 10 but not at 2 on *identical signal content*, you have
reproduced his bug without hardware.

When you transliterate, **copy the shipped constants rather than
retyping them from the prose**, and re-read them from the source file in
your harness if you can. Two transliterations can share one misreading.

## 7. What is already closed — do not re-report

`ReportLaFFT_v1.txt` at the repository root: 65 findings, all resolved
or declined with a recorded reason. `docs/OPTIMIZATION_LEDGER.md` §13
records what was done. Closed in your slice, among others:

- R696 — the pyramid builds counts only (47.45 → 18.87 ms);
- R682d/R682e — the edge-store census and the navigator profile;
- R705m — the census left the publish path entirely;
- R81 — the decoded row carries its OWN lane (full-duplex SPI used to
  collapse MISO onto the first lane);
- R646/A-PC-06 — every result is seam-filtered, not just seven
  hand-listed decoders;
- R603/R621/R626/R627 — decode coverage, counted warnings, retractable
  findings, measured warnings.

**Rejected, with reasons on record. Do not propose these again:**

- deleting `MeasureEdgeList`;
- removing `MaxHoverWalk`;
- re-adding the refusal of overrun payloads;
- removing the monotonic fill in `BuildWindowIndex`;
- "DC = bin 0 alone" in THD+N;
- a block-envelope projection inside a labelling fix;
- routing measurement or export through the pyramid (the §4 boundary).

## 8. You may cross the boundary — and should

Upstream of you is prompt 1 (samples and their clock). Downstream is
prompt 3 (display and the limit ladder). **Follow a root cause across
either line** and say where it went, but do not audit those slices.

The most valuable thing you can produce, if you find nothing, is a
*proof that the data was still correct when it left you*: "edges
extracted at 10 MS/s from a known waveform are exactly the edges that
waveform has". That localises the bug for the other two even if you
never find it.

## 9. Standards of evidence

Separate **confirmed** (reproduced, exact input and output) from
**suspected** from **cannot verify here**. Never present a reading of
the code as an observation of behaviour.

If your harness disagrees with the shipped code, **suspect your harness
first.** Six such disagreements on this project were all harness errors.

A warning string is not a proof, in either direction. This codebase has
a standing finding class: *a label that claims more than it tests*. If a
message says "MEASURED", confirm something was measured.

## 10. Report format

Write to `docs/reports/AUDIT_V2_LA_EDGES_AND_DECODE_<date>.md`.

```
1.  Summary                   — 10 lines, lead with the 2 MS/s verdict
2.  Window size vs sample rate— the computation, with numbers
3.  The period-estimate gate  — where it fires and why
4.  The glitch-filter units   — time or samples, proven
5.  Critical
6.  Major
7.  Minor
8.  Verified correct          — what you ruled OUT, explicitly
9.  Could not verify          — and the exact test that would settle it
10. Handoffs                  — findings belonging to prompts 1 or 3
11. Proposed solutions        — diffs or prose. NOT APPLIED.
12. Method                    — including every harness you wrote
```

Per finding: `file:line`, severity, reproduction, root cause, proposed
fix, **confidence**.

## 11. Final check

```sh
git status --porcelain
```

Only your new report under `docs/reports/` may appear.
