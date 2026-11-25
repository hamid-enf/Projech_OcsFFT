# R282at-B5 — the three agent prompts (the shift's last owner + the compression verdict)

Hand ONE prompt to EACH agent (three parallel, read-only). The agents do
NOT talk to each other. Bring the three reports back whole — the triage
and the fixes land in one round on the branch.

Repo: github.com/hamid-enf/Projech_OcsFFT, branch
`arena/01a0aa09-projech-ocsfft`, HEAD `010d9c2` (or newer on the same
branch). Build: .NET Framework 4.7.2 WPF + SciChart v8 (the R282at
round: the drain runs on its own worker thread; the UI tick renders).

The live bench (ocsfft-2026-10-06.log, 213 lines, preserved at
docs/logs/bench-2026-10-06-r282at-B4-213lines.log once committed) says:
ser <= 16.4k pts/ch everywhere, dmax 8-12 ms, fps 40-71, tick 0.5-8 ms
(the B4 budget landed) — and TWO mysteries: xq min sits at -47..-50 ms
at EVERY rung (even rows with fmax=22 ms), and the user reads the
display as "compressed" around 200 ms/div while 200-500 ms/div is
"useable".

Census legend: xq= (axis right edge − live data edge) min..max per
second, ms; adv= the sub-tick advance's max; fmax= worst render gap;
dmax= worst chart draw; rwr= series rewrites; pin= viewport pins; ser=
points held per channel; pull= samples/s/ch pulled; tk= drain ticks/s.

---

## AGENT 1 — THE AXIS-PIN PIPELINE (the -47 ms floor)

You are a read-only debugger. Do not edit files. Report findings as a
numbered list; every finding MUST carry file:line and the exact quoted
line(s); every claim about cost or latency MUST carry arithmetic from
the code's own constants. If a mechanism you want to cite does not
exist at a file:line you can quote, discard it (the Phantom rule).

**The question.** The census's xq (the axis right edge minus the live
data edge, sampled per composition frame, min..max per second) floors
at -47..-50 ms at EVERY window (2 ms .. 20 s) and every rate (1 k ..
100 kS/s), even in seconds whose worst render gap (fmax) is only
21-28 ms. A render gap cannot explain a 47 ms axis deficit in a
22 ms-gap second. Name the floor's owner by arithmetic.

**The pipeline to trace (OscilloscopeWindow.xaml.cs +
SimpleLineChart.xaml.cs).**
1. The worker (RunDrainTick) pulls, then writes the anchor
   (_drainPullTimestamp) and publishes the census block at the tick
   tail (PublishDrainStats, under _drainPublishGate).
2. The UI half (OnStreamTick, a DispatcherTimer at Background
   priority, 16 ms nominal) calls RenderRollingLiveView(true) — the
   series rewrite (ScopeChart.RenderStreamWindow per channel) and the
   viewport pin (the pin guards: the quarter-sample eps, the 15.625 ms
   cadence, the label-stability floor W/10 vs 3x lookahead, the
   jump escape |right - _lastFrameRight| > followWidth*0.25, the
   spanRefresh escape) then ScopeChart.SetXRange.
3. The composition hook (CompositionTarget.Rendering ->
   RenderRollingLiveView(false)) owns the between-pulls pin and the
   xq sampler itself (TryGetLiveEdgeX vs ScopeChart.TryGetVisibleXRange).
4. RenderRollingLiveView's advance law (R282at-B2/B4):
   subTickAdvance = min(sincePull, lookahead) capped at W/8;
   right = latestX + 1/fs - offset + subTickAdvance.

**Your mandate.** Measure, with the code's own constants, the
end-to-end latency from "the worker's pull landed" to "the axis shows
it": the DispatcherTimer's Background-priority dispatch delay, the
series rewrite's position in the same pass, when SciChart APPLIES a
SetXRange (same frame? next frame? readback semantics of
TryGetVisibleXRange — does it return the requested range or the
rendered one?), and when the xq sampler reads it (before or after the
pin in the same pass). The working hypothesis to CONFIRM OR KILL by
arithmetic: floor ~= 3 frames (tick dispatch ~16 + SciChart apply ~16
+ sampler-vs-pin ordering ~16 = ~48 ms). Then answer: what is the
cheapest law that pins the axis within ONE frame of the pull (a
Render-priority BeginInvoke from the worker's landing? the composition
hook's jump escape widened? pinning before the rewrite?) WITHOUT
re-creating the R282ah render storm (the pin-storm history is
documented in the file's own comments — read them).

**Output.** F-1..F-n findings (each: file:line, quote, the arithmetic,
the verdict), then ONE paragraph: the floor's owner, the numbers, and
your recommended fix shaped as a law (not a diff — you do not write
code).

---

## AGENT 2 — THE TIMEBASE SCALE LAW (the "compressed at 200 ms/div" verdict)

You are a read-only auditor. Do not edit files. Findings as a numbered
list; every finding carries file:line + quoted lines; every scale
claim carries arithmetic. The Phantom rule applies.

**The question.** The user reads the display around 200 ms/div (window
2 s) as "خیلی فشرده" — very compressed — while 200-500 ms/div is
"useable"; at lower rungs the signal shifts back. A 50 Hz tone at
200 ms/div is inherently 10 cycles/div (correct scope physics) — so
either the user is seeing correct physics as dense, or THE DRAWN TIME
BASE IS NOT THE DIAL'S OWN. Verify the whole chain, at 100 kS/s (D=1),
10 kS/s (D=1), and 1 kS/s (D=4 — the decimator's
_decimFactor = ceil(3700/fs)):

1. The dial -> _activeSampleRate -> the window W = 10 x s/div
   (OnTimebaseChanged / TimebaseSeconds).
2. The acquired stream's rate per mode (AcquiredRateHz: HighRes halves
   RAW; PeakDetect/Envelope keep it) and per decimation (the decimator
   emits fs/D — R282as's "one clock" law).
3. FeedStreamMirror(ch, view, rate, xOffset, wireStart): WHICH rate is
   passed on the decimated path (fs or fs/D?), and the wireStart
   normalization (wireStart /= _decimFactor, /= 2 for HighRes) —
   ProcessAcquiredChunk in OscilloscopeWindow.xaml.cs.
4. SimpleLineChart's mirror epoch grid: _gridDx from the fed rate;
   RenderStreamWindow's fold: xv = ep.X0 + (g - ep.Start) * ep.Dx;
   the axis span (SetXRange(right - followWidth, right)).
5. The census's own xw= (the drawn window) vs the dial's W at every
   rung in the bench log — every mismatch is a finding.

**The specific arithmetic to run.** For cfg 2ch/1k with D=4: the raw
pull is 4k/ch/s (the bench says pull=4k) — verify the mirror receives
1 kS/s (dx = 1 ms) and the axis spans 10 x s/div of TRUE time. For
2ch/10k and 2ch/100k (D=1): dx = 100 us / 10 us. Then the visual
question: at 200 ms/div, 2 s window, budget 8192 buckets -> 244 us per
bucket at 100 kS/s — a 50 Hz tone's half-cycle (10 ms) spans ~41
buckets — the min/max pairs cannot compress it; state what the user
MUST be seeing (band density vs a scale error) BY NUMBER.

**Output.** F-1..F-n (file:line, quote, arithmetic, verdict), then ONE
paragraph: is the drawn time base the dial's own at every rate and
mode — and if not, where exactly it breaks; if it is, say so plainly
(the "compression" is then physics + the blank law, and Agent 1's
floor is the whole story).

---

## AGENT 3 — THE RENDER COMPOSITION + the artifact family

You are a read-only debugger. Do not edit files. Findings as a numbered
list with file:line + quotes + arithmetic. The Phantom rule applies.

**The questions.**
1. The one-frame xq ARTIFACTS: +9.9 s, +34.1 s, +14.2 s maxima appear
   at rate/window switches (rows with otherwise sane xq). The working
   theory: the axis pins against a momentarily-empty or half-rebuilt
   drawn window (RebuildStreamFromMirror / EnsureStreamSeries'
   retarget / BeginStream's fresh series) while TryGetLiveEdgeX still
   returns the OTHER channel's older edge. Trace the exact interleaving
   (which channel's TryGetDrawnWindow returns what, in which pass) and
   confirm or kill it.
2. The remaining gap spikes: fmax 182 ms inside a 2ch/100k/10ms run
   (row t=20s) and the freeze family (2-15 s, several BEFORE any run
   in earlier benches). The R282at-B3/B4 rounds removed the readout
   and draw costs; what remains on the UI thread that can block for
   180 ms+? (The knob-turn rebuild family? GC? The native draw?
   dmax is 9-20 ms in those same seconds — the gap is NOT the draw.)
   Enumerate the UI thread's remaining work by cost class with the
   code's own numbers.
3. The census's rwr/pin/upd sanity at the swept rungs (rwr up to 58/s
   at 2 s windows — the rewrite runs per pull + per state change;
   verify no rewrite storms (rwr >> pull rate) and no pin starvation
   (pin << fps) in the log's rows.

**Output.** F-1..F-n (file:line, quote, arithmetic, verdict), then ONE
paragraph: the artifact class named, the gap owner by elimination with
numbers, and what — if anything — is worth a fix round vs the
native-render hunt (the FEEE anatomy in docs/DESIGN_R282AT.md owns the
crash class; you do not).

---

*The discipline, all three: READ-ONLY. No diffs, no edits, no builds
required. Numbers or it did not happen. Quote every line you cite.
Your report is the deliverable.*
