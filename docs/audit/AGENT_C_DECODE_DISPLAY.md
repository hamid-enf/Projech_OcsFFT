# AUDIT BRIEF C — FROM THE RECORD TO THE EYE: planning, decoding, drawing

## YOUR OUTPUT IS A REPORT. DO NOT MODIFY ANY FILE.
Read-only. No edits, no commits, no branches, no "small fixes". If you
find a bug, describe it with file:line and the reasoning that proves
it. A patch is not wanted; a proof is.

---

## 1. The system you are part of (so you never have to leave your lane)

An STM32H743 logic analyser pushes samples over UDP to a .NET WPF host.
By the time data reaches you it is already a `LiveRecord`: a rolling
array of 32-bit words (one word = one time sample, one bit per lane)
plus a list of **burst starts** — indices where the stream is known to
be **discontinuous** (the samples either side are not adjacent in time).

```
  ╔═══════════════════════╗   ╔════════════════════════╗
  ║ Agent A: board        ║   ║ Agent B: host ingest   ║
  ║ pins → DMA → RLE → UDP║──►║ socket → LiveRecord    ║
  ╚═══════════════════════╝   ╚═══════════╤════════════╝
                                          │  words[] + burst starts
                            ╭─────────────▼──────────────────────────╮
                            │ YOU OWN THIS                            │
                            │ DeepDecodePlanner → decoders → table    │
                            │ DigitalLaneChart → pixels → zoom        │
                            ╰─────────────────────────────────────────╯
```

**Take the record as given.** Whether the seams in it are real is Agent
B's question, not yours. Yours is: *given a record with N seams, how
much decode do we lose, and how much of that loss is avoidable?*

## 2. The complaint, in the owner's own measurements

- At **1 MS/s** decode is good. **2 MS/s** occasional garbage. **5 MS/s**
  "mostly nonsense". **10 MS/s** worse. He finds this unacceptable.
- His bus: **SPI, 3 lanes (SCLK + MOSI + CS), SCLK 250 kHz.** At 1 MS/s
  that is 4 samples per SCLK period; at 5 MS/s, 20; at 10 MS/s, 40.
  **More samples per bit cell at higher rates, never fewer** — so
  under-sampling cannot be the explanation above 1 MS/s.
- The chart's seam mark appears every **~18.33 ms, ~18.52 ms, sometimes
  8 ms** at 5 MS/s, on all three lanes at once.
- **He cannot zoom out past some limit at higher rates.** Unexplained;
  it is yours.

**The owner's sharpest question, and it is mostly yours:** when the PC
decoded everything from raw samples and the board did nothing clever,
decode was *better*. Every optimisation since has made it worse. A
strong hypothesis you must test: **we traded "silently wrong" for
"loudly nothing".** The old path spliced across gaps and decoded
through them, usually getting the right answer because the gaps were
small. The new path correctly refuses to read across a seam — and if
seams are frequent, the decoder is left with fragments too short to be
useful. Correct, but useless, is still a regression in his eyes.
Quantify it.

## 3. Your scope, precisely

| file | what it is |
|---|---|
| `OcsFFT_Solution/src/OcsFFT.Core/Signals/DeepDecodePlanner.cs` | 443 lines; splits the record into windows and never splices across a seam |
| `OcsFFT_Solution/src/OcsFFT.Core/Decode/` | the 18-decoder fleet (SPI, UART, I2C, …) |
| `OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs` | 4260 lines; the lane renderer, pooling, seam marks, zoom |
| `OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs` | the decode pass, the table rebuild, the live duty gate |
| `tools/mirrors/mirror_r605_decoder_fleet.py`, `mirror_r606_decode_transport.py` | executable models (137 and 68 laws) |

### Landmarks already established (verified; rely on these)

**Planner.** `DefaultWindowSamples = 1<<20` (:255), `DefaultGuardSamples
= 1<<16` (:267), `DefaultMaxWindows = 4096` (:272).
`stride = maxWindow − 2*guard = 917,504`. In `PlanAll` (:322) the record
is cut at `bounds` = {0, …seams…, total}; **each segment is windowed
independently and both guards are clamped to the segment**, so a short
burst correctly owns all of itself. *(I checked this; it is not a bug.
Do not spend time re-deriving it — spend it on what the decoders do
with those windows.)* `SelectFirst` keeps a contiguous **run** of
windows, never a scattered sample.

**Chart.** `SeamTickOvershoot = 0.14` (:163). At each seam the renderer
breaks the trace at `x−0.80`, draws a vertical tick from `−0.14` to
`+1.14` of the lane amplitude at `x−0.45`, breaks again, and resumes at
`x`. Deliberately outside the legal 0/1 range so it cannot be mistaken
for a level. Pooled-envelope path: `budget = PixelPayloadFactor *
widthPx`; when samples exceed the budget the renderer pools into blocks
and sets `hasSeam` **per block** (:1786).
**Therefore the visible seam period is a LOWER BOUND on the true seam
rate** — every seam inside one pixel column collapses to one mark. His
"every 18 ms" may be "every 18 ms there is at least one". Quantify the
collapse factor at his settings and tell us the true rate.

**Live decode span** (R609): `LiveDecodeSpanSamples()` = 0→250 k,
1→1 M, **2 (default)→8 M**, 3→64 M, 4→unbounded.
`LiveDecodeDutyDivisor = 5` forbids the next pass until `(N−1)×cost`.

**Decode work-unit budget:** `wu = lanes + 1 + timed`, budget
480 MHz / 6 = 80 M wu/s. Full SPI = 5 wu → 16.0 MS/s ceiling.

## 4. The questions you must answer

1. **Price the seam policy.** For a record at 5 MS/s with a seam every
   18.33 ms (91,650 samples), compute: windows produced, how many fall
   under `DefaultMaxWindows`, total samples decoded versus total samples
   held, and **how many SPI words are lost purely because a frame
   straddles a seam**. Then do it for a seam every 1 ms and every 0.1 ms,
   because of the pooling collapse above. Give a table.

2. **What does a decoder do at the start of a segment?** Does the SPI
   decoder re-acquire from CS, or can it emit a misaligned first word?
   How many samples of a fresh segment are wasted before it is locked?
   If that cost is significant relative to a 91,650-sample segment, the
   seam policy is quietly eating the stream.

3. **Is the old behaviour recoverable where it is safe?** A seam means
   "unknown elapsed time". But if the board reports **how many samples**
   were dropped, a decoder could sometimes continue — e.g. a gap that is
   an exact multiple of a bit cell, or a gap shorter than the idle time
   that would end a frame anyway. Is that information available at the
   record level today? If not, what would have to be carried? Argue
   whether this is sound or dangerous; we would rather be right than
   fast, but we would like to be both.

4. **The 5 MS/s cliff.** At 16.0 MS/s theoretical SPI ceiling, 5 MS/s
   should be comfortable. Find what actually degrades between 2 and 5.
   Profile the decode pass: allocations per pass (R609 disclosed two
   32 MB LOH allocations — are they still there, and do they trigger
   gen-2 GC?), time in `LogicFilter.Apply`, time in the planner, time in
   the table rebuild, and whether the duty gate causes passes to be
   **skipped** such that the user sees stale or partial results.

5. **Is the decode table itself lossy?** A 692-row rebuild was mentioned
   in R609. Is there a row cap? If decode produces more frames than the
   table shows, the user sees "nonsense" that is really "truncated".
   Check every cap between a decoded frame and a visible row.

6. **THE ZOOM LIMIT.** He cannot zoom out past some point at higher
   rates. Find the clamp. Candidates: `ApplyLaneRange` (:3284/:3290,
   clamps to rail), `PushXRange` (:4041), the R80 `[min,max]` decode-table
   sync zoom (:2655), `LiveChartMaxTailSamples` (the live status line
   already warns "CHART CAP: drawing the newest N of the M samples this
   zoom covers"), or a planner/budget interaction. Say exactly which
   clamp binds first at 5 and 10 MS/s, what the resulting maximum
   visible span is in seconds, and whether the user is told.

7. **Is the chart honest about what it is not drawing?** In the pooled
   path, a pixel column shows min/max envelope plus a seam flag. At
   5 MS/s over a 1-second view with ~1600 px, each column covers ~3125
   samples. What can hide in there? Can a 1-sample glitch be invisible?
   Can a column containing both a seam *and* real transitions mislead?

8. **The decode-versus-display disagreement.** Does the decoder see
   exactly the samples the chart draws? Different caps on the two paths
   (the status line implies the chart is capped and decode is not) mean
   the user can be looking at one thing while the table describes
   another. Prove they agree, or show where they diverge.

## 5. How to report

A single markdown document. Lead with a one-paragraph verdict answering
**"given the record we are handed, how much of the decode loss at
5 MS/s is caused by this layer, and how much is unavoidable?"** Then the
seam-cost table from question 1, then the numbered answers, then a
ranked list of defects with file:line and a confidence level. Finish
with the zoom-limit answer stated plainly in seconds and samples.
Mark clearly anything needing bench instrumentation.
