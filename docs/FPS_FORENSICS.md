# FPS Forensics — R253-c (why the pipeline loses cadence, one layer deeper)

Mandate (ENF, 2026-10-01): stop proposing optimizations; explain **why the
pipeline cannot deliver frames at a stable cadence with multiple channels**,
from the viewpoint of a real-time visualization pipeline. Do not re-run closed
tests. Do not explain anything with "CPU/GPU/WPF/SciChart" unless it was
MEASURED. Deliver: what is ruled out, what is open, what was under-examined,
which new tests carry information, and the strongest hypothesis with evidence
for, against, missing, and the decisive experiment.

Two instruments shipped WITH this document (see §14): the per-second
**frame-gap distribution** (g50/g95/g99/gN) and the **update:render ratio**
(upd=/rnd=). Every open question below is now measurable on the next board run.

---

## 1. The pipeline as built (every stage, with what we measure there)

```
STM32 ADC (TIM-triggered, DMA)                       [board — measured: produced=sent finals]
  → ENF wire: UDP TLV volts frames, dseq             [measured: dseq gaps, garbage, unaccounted]
  → EnfDevice reader thread → DeviceStreamSource     [measured: taps' overflow-drop, duplicates]
  → StreamPump (own thread) → staging rings 1024k/ch [measured: pump moved/staged/overflow]
  → OnStreamTick: DispatcherTimer, DispatcherPriority.Background,
    interval = performance profile frame interval (16/33/50 ms by tier)   [measured: tmax 11-16 ms]
      → drain: slice law, fair share, lockstep ledger [measured: pull=, lock=, box=]
      → ProcessAcquiredChunk chain → AppendStream PER SLICE PER CHANNEL   [NOW measured: upd=]
      → rolling window: SetXRange EVERY tick (unlocked view)              [NOW measured: via rnd=]
  → SciChart: XyDataSeries FIFO (capacity = 4x display budget, sorted X by
    construction — R251h), render-on-demand, MaxFrameRate = config (0 = uncapped)
    → resample → draw                                                 [measured: dmax; NOW: rnd=]
  → WPF composition → DWM → display                                  [measured: fmax — and NOW g50/g95/g99]
```

There is no C++/C# boundary in this instrument's path (that was the console
scope's history; the ENF path is C# end-to-end) — §5 answers the mandate
question for the boundary that DOES exist (the OS socket).

## 2. What we have already CONVICTED or CLEARED with measurements

CLEARED (do not re-test — every row cites its test):
- **Our per-tick CPU phases** — census tmax 11-16 ms, rmax/smax/ovmax ≤ 10 ms
  at 3x500k (R251g onward, every run).
- **The chart draw itself in the healthy phase** — dmax 6-13 ms (R251-k A/B);
  F9 hidden-chart test: dmax 8-11 ms with fps 48-60 (R251-j) — the draw is not
  the see-saw.
- **The render backend** — D3D9 A/B: spikes unchanged, +50 ms constant cost
  (R251-k). D3D11/Auto stays.
- **Antialiasing / point count** — both zero-effect A/Bs (R251-n: 21-39 fps
  either way; R251-o: 500 vs 20k points identical).
- **The data pipeline's integrity** — drop=0 through 16 s stall clusters at
  3x100k (R251-m wall); 2x100k ran 55 s with drop=0, 0 gaps (R251-s).
- **Alignment** — lockstep ledger passed at 0.05% long-term spread (R251-s).
- **GC as the primary stall source** — census gen0 3-9/s, gen1 0-2/s,
  gen2 ~0; the LOH churn class was killed at R251c and the gen1 dips are
  single-digit ms against 300-900 ms gaps.

CONVICTED (the stall class is environmental, not per-frame cost):
- **Rate independence** — 3x100k stalled 490-968 ms with a tiny data load
  (R251-r): the gap size does not scale with the work.
- **Load sensitivity** — both GPU-load runs: first phase bled, then fps 83
  (R251-r); the machine's own 1M runs drew 8-11 ms clean (R251-p).
- **The commercial confirmation** — Labcenter's own docs: "integrated Intel
  graphics not recommended (may force GDI rendering mode)" — the entire
  industry hits this wall on iGPU + Windows composition.

## 3. SciChart — OUR configuration, not the brochure (mandate §1)

Facts of our setup: `XyDataSeries<double,double>` with `FifoCapacity` = 4x the
display budget (R251f — the render series is BOUNDED: ~9.4k visible points per
channel at 500k/20ms, series capped at ~4x that); X is sorted BY CONSTRUCTION
(R251h — SciChart's slow path for unsorted data cannot engage); appends happen
on the UI thread per slice per channel; NO SuspendUpdates batching wraps the
tick's appends; the rolling window calls SetXRange every unlocked tick (R67);
MaxFrameRate comes from config (default 0 = SciChart's own ~60 fps render
throttle); no AutoRange on the live path (the window is set manually); no
annotations on the live scope view; series AA off (R251n arm, default on).

What this means concretely — and what was NOT measured until now:
- **Each AppendStream is its own series-change notification.** At 500k/2ch the
  drain moves ~2x500k samples/s in 4096-sample slices ≈ **~244 appends/s**,
  each invalidating its series. SciChart coalesces RENDERING (render-on-demand,
  ≤60/s) but each append still costs series-level work. The **upd= counter now
  measures the true append rate; rnd= measures the true render rate.** If
  rnd≈fps and upd>>rnd, coalescing works and appends are cheap. If rnd scales
  with upd, the renderer repeats work — a real, fixable finding (the fix would
  be one SuspendUpdates around the tick's appends — NOT done this round; this
  round only MEASURES).
- **SetXRange per tick** is a second invalidation source on the same surface —
  a VisibleRange change can trigger axis recalculation. Its cost rides inside
  dmax/rnd= and was never isolated. An A/B (view locked vs unlocked) is cheap
  now that rnd= exists. Listed in §6.
- **Resampling amount**: the series is bounded at ~4x the display budget, so
  the resampler walks ≤ ~4x the visible points per render — by design since
  R251f. NOT a "millions of samples into the renderer" case (that class died
  at R251e/R251f — the FPS floor that tracked the old flat-131072 FIFO).

## 4. Frame scheduling (mandate §2) — the honest gap in our history

Every FPS number we ever printed was a per-second AVERAGE plus ONE worst gap
(fmax). **The distribution between those two was never measured.** The
16→17→16→80→17→120 pattern ENF describes is exactly what fmax+average cannot
distinguish from a uniformly slow second. This is now closed structurally:
g50 (median), g95, g99, gN (count of gaps > 50 ms) print every second. The
two candidate signatures:
- **Bimodal**: g50 ≈ frame period, gN small, g99 huge → steady cadence broken
  by rare mega-gaps = the environmental class. Prediction: correlates with
  nothing we control; identical at 1ch and 2ch in the same session.
- **Wide jitter**: g50 > frame period and g95/g99 stepwise → the pipeline
  itself cannot hold cadence = a per-frame cost or a coalescing failure.
  Prediction: scales with channel count; rnd= will name the stage.

## 5. Producer/consumer + the "C++→C#" boundary (mandate §4, §5)

The producer (reader thread → pump → staging rings) is measured healthy:
buf stays 3-8k in clean 2ch seconds; the rings absorb the stalls (drop=0
through 16 s clusters). The consumer is the UI-thread tick at 16/33/50 ms —
producer rate (1500k/s at 3x500k) is far above the tick's pull need, and the
rings are the elasticity. NI's law ("a consumer that stays behind forever
must be refused") is enforced at the rung level (R251r sender ceiling).
The interop question translates to: **transaction counts on the OS socket** —
the board frames arrive as UDP datagrams (~1KB TLV frames, hundreds/s at
500k/ch). Each datagram is one socket receive on the reader thread (NOT the UI
thread) — so interop cost sits off the render path; the census's wire-gap and
unaccounted counters audit the transport. No pinning, no marshaling, no
temporary objects cross a native boundary in this path.

## 6. What is genuinely still OPEN (the honest list)

1. **The exact component of the environmental stall** (DWM composition vs
   driver power transition vs display link) — the CLASS is convicted, the
   COMPONENT is not. Needs a Windows ETW/gpuview capture or the driver-fix
   A/B (the pending IGCC experiment).
2. **The frame-gap distribution** (§4) — instrument ships this round; the
   next run decides bimodal vs jitter.
3. **The update:render ratio** (§3) — instrument ships this round.
4. **SetXRange-per-tick cost** — isolated A/B now cheap (lock the view, read
   rnd=/fps for one minute). Not yet run.
5. **Controlled 1→2 channel scaling under the SAME environment** — our
   historical 1ch/2ch/3ch numbers came from DIFFERENT sessions (different
   environment states); the nonlinearity was never measured cleanly. The
   g-distribution makes a back-to-back A/B meaningful now.

## 7. What was UNDER-EXAMINED (mandate §12 — the self-audit)

- **fps average as the metric itself** — we optimized against a number that
  hides the thing we care about (cadence). fmax was the right instinct (R251g)
  but still insufficient.
- **Cross-session comparisons** — several "X improved FPS" conclusions rest
  on different-session baselines; the environment varies more than the code
  did. (The clean refutations stand — they were same-session A/Bs.)
- **The tick-vs-render beat** — a 33 ms tick against a ~16 ms render throttle
  is a 2:1 cadence; against 50 ms it is 3:2 — beat-pattern bursts are possible
  and were never looked for. g95/g99 will show them (periodic structure).
- **The instrumentation's own cost** — audited this round (mandate §11): the
  census builds ONE string per second (R232-throttled); FpsMeter.Frame now
  writes two doubles per frame into a preallocated ring (no allocation); the
  new counters are plain ints; dmax/fmax themselves have been measured inside
  tmax since R251g. The one real disturbance vector in our history was the
  per-tick StringBuilder (fixed at R232).

## 8. Nonlinear channel scaling (mandate §8) — what the data actually supports

Measured (different sessions): 1ch 54-62 fps; 2ch 38-46 fps (clean env, 55 s,
drop=0); 3ch 9-26 fps (worst env) / 43-56 (good env). The 2→3 step being
"severe" is CONTAMINATED by environment: the same 3ch config hit both 9-26 and
43-56 depending on the session. The sender ceiling (2.0M samples/s) also makes
3x500k a 75%-wire regime — the staging rings ride near their knee by design.
**Conclusion: the claimed nonlinearity is not established; the g-distribution
A/B (§6.5) is the test that would establish it.** The two-channel law (R253-a)
makes this partly academic — but the forensic answer stands.

## 9-13. The "harmless costs" audit, reduced to what is REAL in our config

Active per-frame costs in our scope view: 2 line series (bounded FIFO), 1
overview canvas (4 Hz, throttled), cursor readouts (15 Hz, R232), stats
overlays (15 Hz), the census (1 Hz). Inactive by design: AutoRange (never on
the live path), annotations (none live), markers (none), effects (none),
transparency layers (none beyond DWM's own). Every one of the active ones is
bounded by a measured phase (tmax/rmax/smax/ovmax ≤ 16 ms combined worst) —
none of them can produce a 300 ms gap ALONE; a 300 ms gap must come from
outside our phases (fmax >> tmax+dmax proves it every run).

## 14. The decisive experiment (ships with this document)

One session, machine otherwise idle, back-to-back, 60 s each, census copied:
1. **1ch / 500 kS/s**, then **2ch / 500 kS/s** (the instrument's identity).
2. Read per second: `g50/g95/g99 gN upd= rnd=` alongside fps/fmax.

Readings and what they decide:
- g50 ≈ 16-33 ms with gN ≤ 2 and g99 huge → **bimodal/environmental** — the
  cadence law holds; the enemy is the stall class; the driver A/B is the road.
- g95/g99 scaling with channel count → **cadence failure inside the pipeline**
  — rnd= tells whether renders repeat (renderer-side) or stay flat while gaps
  grow (scheduler-side).
- upd >> rnd with rnd ≈ fps → coalescing works; append cost is not the issue.
- upd ≈ rnd or rnd >> fps → redundant render work — the SuspendUpdates batch
  becomes the next LAW round (design ready, deliberately not applied blind).

## 15. The required summary

**Strongest hypothesis:** the 10-40 fps oscillation is a **bimodal frame-gap
distribution** — a fundamentally steady pipeline (evidence: all phases
measured small; 2ch holds 38-46 fps for 55 s; alignment survives the worst
storms) interrupted by rare, huge, environment-originating composition gaps
(evidence: rate-independent 490-968 ms stalls; WebGL-load rescue to 83 fps;
F9/D3D9 exonerations; the industry's own iGPU warning).

**Evidence for:** every CLEARED row in §2; the load-rescue experiments.
**Evidence against:** the distribution itself was never measured (avg+fmax
cannot confirm bimodality); the controlled same-session 1→2 A/B was never run;
upd:render was never counted — a hidden per-append redundancy would also fit
most of the same facts.
**Missing evidence:** exactly the three instruments that ship in this round.
**Next decisive experiment:** §14 — the first board run that reads
`g50/g95/g99 gN upd= rnd=` for 1ch and 2ch back-to-back.

**If the hypothesis survives §14:** the root cause line is the DWM/driver
composition wake-up on an idle-clocked iGPU, invisible to our per-phase meters
because it happens BETWEEN our phases, non-linear with channels only through
the wall/box mechanics (more channels → longer ticks → more composition work
per wake), and unshown by previous tests because avg-FPS hid the distribution.
**If it falls:** rnd=/upd= already localizes the failing stage, and the fix
list is short (the SuspendUpdates batch; the SetXRange throttle).

Root cause is NOT yet claimed as certain — the ambiguity is now exactly three
numbers wide, and the next run removes all three.
