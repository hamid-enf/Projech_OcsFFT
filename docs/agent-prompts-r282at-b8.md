# R282at-B8 — the three agent prompts (the rewrite storm + the big-rung tick + the acceptance audit)

Hand ONE prompt to EACH agent (three parallel, read-only). The agents do
NOT talk to each other. Bring the three reports back whole — the triage
and the fixes land in one round on the branch.

Repo: github.com/hamid-enf/Projech_OcsFFT, branch
`arena/01a0aa09-projech-ocsfft`, HEAD `5059109` (or newer on the same
branch). Build: .NET Framework 4.7.2 WPF + SciChart v8 (the R282at
rounds: the drain runs on its own worker thread; the composition hook
owns the rewrite and the viewport pin; the UI tick rides Normal).

The lean bench (463 lines, preserved at
docs/logs/bench-2026-10-06-r282at-B7-463lines.log) is the round's
verdict: a clean exit, a FULL ladder sweep at 1 M (5 µs/div .. 5 s/div,
through the 6th-death corridor at the 1 s rung) with zero deaths, the
100 kHz ARB reading proper traces, ser 16.1-16.4 k/ch at the big rungs
(the 8192-bucket law), rwr tracking the pull rate where W/10 < L and
coalescing above, srs bounded, tf alive everywhere. The user saw no
problem. THREE mysteries remain — the prompts below.

Census legend: upd= chart append operations per second (one per series
per rewrite — 2 channels ≈ 2x rewrites); rwr= series rewrites; tf= the
UI tick's fires (survival); utk= the UI tick's own worst ms; pmax= the
composition pin path's worst ms (includes the rewrite when due);
dmax= worst chart draw; fmax= worst render gap; g50/g99/gN= render-gap
percentiles and the count > 100 ms; ser= points held per channel (k);
vis= the visible window's points (k); xq= (axis right edge − live data
edge) min..max per second, ms; srs= the series' staleness behind the
mirror; adv= the sub-tick advance's max; mir= the mirror's fill %;
etk= the drain tick's interval; lag= the drain's seconds behind.

---

## AGENT 1 — THE SELF-FEEDING REWRITE STORM (the two spontaneous freezes)

You are a read-only debugger. Do not edit files. Report findings as a
numbered list; every finding MUST carry file:line and the exact quoted
line(s); every claim about cost or latency MUST carry arithmetic from
the code's own constants. If a mechanism you want to cite does not
exist at a file:line you can quote, discard it (the Phantom rule).

**The evidence (run 1: 2 ch, dial 100 k, window 50 ms — the dwell, no
knob turns, no input events in the log between t=24 and t=36).**
```
16:40:10.076 UI freeze detected — no heartbeat for 1801 ms
16:40:10.401 census t=27s fps=46 fmax=51 gN=1 upd=254 rwr=254 tf=25 utk=1 pmax=1.0 srs=0 dmax~11 gen2=0
16:40:10.577 UI freeze ended — unresponsive for 2129 ms
16:40:13.081 UI freeze detected — no heartbeat for 1569 ms
16:40:17.257 census t=33s fps=48 fmax=38 gN=0 upd=544 rwr=544 tf=1  utk=1 pmax=0.8 srs=0 dmax~11 gen2=1
16:40:17.590 UI freeze ended — unresponsive for 6017 ms
16:40:19-20  census t=36s fps=31 fmax=109 gN=3 upd=?   | t=37s fps=19 fmax=148 gN=7   (the decay tail)
```
Readings that kill the easy theories: utk=1 ms and tf=1 (the tick is
CHEAP and fired once — not the tick's cost); pmax ≤ 1.5 ms at t=27/33
(the pin path INCLUDING any due rewrite was cheap in the sampled
seconds — the storm's peak second shows upd=544 but pmax=0.8: the
census's pmax rotates on the tick's second, the storm's own passes are
NOT inside a measured pmax window — or the storm ran between the
meter's rotations); dmax ≈ 11 ms (the draw is cheap); gen2 ≤ 1/s (not
GC); lag=0.0 (the drain was healthy); fps=46-48 is the chart's EMA —
stale through the storm (real frames stopped: the heartbeat starved).
A THIRD clue, caught by the triage tool: one quiet second at the 1 ms
rung (line 371, t=84: upd=42 rwr=42 tf=24 utk=5 pmax=1.7) read
srs=123 ms — the drawn edge 4.5 rewrite-quanta behind the mirror
while the cadence itself looked lawful (the quantum at W=1 ms is
~27 ms; the bound ~49 ms). The span identity's breakable field or the
cadence gate skipping due windows — the same family this prompt hunts.

**The question.** `upd`/`rwr` = 544 in the freeze's own second means
~272 RenderRollingLiveView passes with spanRefresh=true executed on
the UI thread in ONE second (544 appends / 2 channels), while the
Normal-priority tick (tf=1) and the Normal-priority heartbeat (the
freeze warning) starved. Name the loop's FEED EDGE by file:line: what
makes spanRefresh true on EVERY pass (the five-field span identity at
~7524-7530 — which field can change between the identity write at the
rewrite's tail and the next pass's read?), or what re-fires
CompositionTarget.Rendering without a frame (the rewrite-append +
SetXRange inside the Rendering callback — does the SciChart append or
the range apply invalidate synchronously, and does the log's "chart
frame cap — unlimited" line (OcsFFT startup) remove the only dam?),
and why the dispatcher served the render-tier loop but not its
Normal-priority items (WPF's MediaContext render loop vs the
dispatcher queue — quote the mechanism from the code's own wiring:
the hook at OnCompositionFrame, the retired tick call, the pin
guards' eps/cadence/floor/jump escapes — which guard SHOULD have
broken this loop and why it did not).

**The pipeline to trace (OscilloscopeWindow.xaml.cs +
SimpleLineChart.xaml.cs).**
1. OnCompositionFrame -> `if (_running) RenderRollingLiveView(false)`
   + the pmax meter (line ~7760).
2. RenderRollingLiveView's span law (RollingSlideSeconds ~7702), the
   span identity (~7524-7530), the B7 consume (`newPull`,
   `rewriteDue`, the quantum `Math.Max(lookahead, redrawWidth/10)`),
   the rewrite loop (RenderStreamWindow per visible channel + math,
   ~7560-7595), the identity write at the rewrite's tail
   (~7600-7610), the pin guard (~7586-7625), SetXRange.
3. SimpleLineChart.RenderStreamWindow (~540): the fold, the append,
   the FIFO, the epochs — and what each append does to SciChart's
   invalidation (the ImmediateScheduler / VisualXccelerator wiring —
   the startup lines name the renderer and the frame cap).
4. The heartbeat (App.xaml.cs, DispatcherPriority.Normal) and the
   tick (OnStreamTick, Normal) — the dispatcher's service order under
   a saturated render tier.

**Deliverable.** The feed edge's file:line + the arithmetic of the
272 passes (why spanFresh could not hold OR why rewriteDue fired per
pass OR why Rendering re-fired per append), the guard that should
have broken it, and the minimal law that kills the class (a
re-entry dam, an identity fix, a frame cap) — with the loop's own
numbers (544 appends, 2 ch, the second's 1000 ms budget).

---

## AGENT 2 — THE BIG-RUNG TICK + THE ser TRANSIENTS

You are a read-only debugger. Do not edit files. The Phantom rule
applies (file:line + arithmetic or discard).

**The evidence (run 2: 2 ch, dial 1 M, the ladder sweep upward).**
```
t=102 cfg=2ch/1000k/5000ms fps=48 tf=23 upd=58 rwr=58 utk=257 pmax=106.6 srs=33
t=103 cfg=2ch/1000k/20ms    fps=28 tf=23 upd=38 rwr=38 utk=257 pmax=106.6 srs=33  (the same second spans the knob turn)
t=104 cfg=2ch/1000k/1000ms  fps=7  tf=6  upd=24 rwr=24 utk=258 pmax=98.2  srs=0
t=105 cfg=2ch/1000k/1000ms  fps=9  tf=8  upd=14 rwr=14 utk=270 pmax=86.0  srs=66
t=106 cfg=2ch/1000k/200ms   fps=12 tf=8  upd=24 rwr=24 utk=50  pmax=86.0  srs=29
and the one-second ser transients during the sweep churn:
cfg=2ch/1000k/0.2ms  ser=456 k/ch (n=54 rows, the MAX; typical rows fold lawfully)
cfg=2ch/1000k/0.05ms ser=118 k/ch (n=1)
cfg=2ch/100k/2ms     ser=454 k/ch (n=1, run 1's t=1)
```

**Question 1 — the tick's 270 ms at the big rungs.** utk measures
OnStreamTick's OWN body (PublishDrainInputs + the single's perform +
XY/persistence + SlideRollingCursors + the throttled readout:
UpdateCursorReadout + UpdateAnalysisOverlays, B3's adaptive due
max(66, 3x read) capped 2000). At the 1 s/5 s rungs the mirror holds
only 131.1 kS/ch (mir=100% but the window asks 1-5 s at 1 M) — the
meter window is mirror-clamped. Name the 270 ms by arithmetic: the
MeterWindowCached window's size at that rung (the mirror clamp —
quote the clamp's file:line), DmmAnalysis.Analyze's cost per point,
UpdateAnalysisOverlays' passes (stats/trend/RefA/zoom — the trend's
own window), and the readout throttle's due at the big rungs (the
adaptive 3x law — does a 270 ms read set due=810 ms, and does the
SECOND row confirm it?). The B3 round memoized the COPIES; the ANALYZE
passes on 131 k pts are the suspects. Also: why t=102/103 share
utk=257 (the 5 s rung's read) while t=104/105 (the 1 s rung, 270 ms)
read WORSE — the window is 5x smaller but the cost grew?

**Question 2 — the ser dwell at 200 µs/div + the true transients.** The
B4 law caps the live fold at 8192 buckets = 16.4 k pts/ch; the dwell
rows at every rung from 10 ms up obey it (16.1-16.4 k; the triage
tool's stride check reproduces the expected ser to within 1%:
11.3 vs 11.2 k, 4.5 vs 4.5, 2.3 vs 2.2, 1.1 vs 1.1). But the 0.2 ms
rung held ser=454-456 k/ch for its ENTIRE 54-row dwell (t=11..65,
lines 278-343) — 28x the cap, the whole time, not a churn transient
(the first bench message misread it as one; the tool corrected the
record). Which path appends ~456 k points at a 200-sample window and
WHY is it the DWELL law at that rung? Trace RenderStreamWindow's every
append path (the fold, the sinc reconstruction path `_sincFactor` —
SincReconstruct.Resample's output size (denseCount = n x factor?), the
HighRes half-rate path, the epoch rebuild, the heal
RebuildStreamFromMirror) and the rung-change sequence (the span
identity's first build at the new width, the FIFO retarget, the
mirror grow) — name the owner by file:line and its arithmetic
(456 k pts = which buffer at which width and factor?). The genuine
one-second transients ride along: 2 ms t=1 ser=454 k (a single row),
0.05 ms ser=118 k (a single row) — same family or not?

**Deliverable.** The 270 ms's owner with the per-pass arithmetic on
the mirror-clamped window; the ser transient's owner with the buffer
arithmetic; whether either feeds AGENT 1's storm (the 5 s rung's
utk=257 s the tick's read — could the readout's 270 ms at the big
rungs + the storm class be the same freeze family the user felt in
earlier benches?).

---

## AGENT 3 — THE ACCEPTANCE AUDIT + THE WIRE

You are a read-only auditor. Do not edit files. The Phantom rule
applies (file:line + arithmetic or discard; for log claims quote the
line).

**The B7 acceptance, per rung, from the bench's own rows (the dwell
rows, not the churn transients).** For EACH rung the user dwelled on
(100k: 50 ms x180 s, 20 ms, 10 ms, 5 ms, 2 ms; 1 M: 5 ms, 1 ms, 0.5
ms, 0.2 ms, 0.05 ms, 10 ms, 50 ms, 200 ms, 1000 ms, 5000 ms) verify
by number:
1. THE TRIANGLE: ser vs the window's own samples (the fold's stride —
   ser*k vs vis*k vs W*fs/1e3); no rung where the window's bucket
   share falls below ~4 pairs/px.
2. THE CADENCE: rwr vs the expected quantum = max(etk, W/10) — the
   B7 law says rwr ≈ min(fps, 1/quantum) x channels at the dwell.
3. THE ADVANCE: adv ≤ min(W/8, max(etk, W/10)) at every rung; the xq
   band's positive side ≤ the same ceiling; the negative floor vs srs
   (the drawn-edge basis's honest lag — floor ≈ -srs to -srs-quantum).
4. THE 1 s RUNG'S fps: the acceptance said ≥ 25; the sweep read 7-9
   (2 rows, t=104-105, utk=270). Steady-state or transient? The rows
   before/after (t=102: fps=48 at the 5 s rung!) say the ladder was
   passable — reconcile: was the 7-9 the big-rung tick (AGENT 2's
   270 ms) eating the frames, and would a DWELL at 1 s recover once
   the readout throttle backs off (the adaptive due)? State which
   number the NEXT bench must read at a 10 s dwell.
5. THE SWEEP SURVIVAL: count the Timebase knob lines in run 2; the
   prior bench died at 2 rapid turns out of the drowned 1 s rung —
   this one lived the WHOLE ladder. What changed by arithmetic (B7's
   walk cut at each rung vs B6's: the span law's slide at 1 s/200
   ms/20 ms vs the 48 ms fossil) — and what part of the survival is
   NOT ours to claim (the native death's dice).

**The wire (run 2's finals, the first non-zero unaccounted in the
preserved benches' history).**
```
16:45:46.664 ENF board finals — produced 125155031, sent 125155031, dropped 0 (finals valid);
wire: 28 dseq gap(s), 1 garbage datagram(s), 0 overflow event(s), 337259 sample(s) unaccounted,
124817772 sample(s) emitted
```
The prior finals (all preserved benches) read 0 dseq gaps / 0
unaccounted. Correlate: when did the 28 gaps land (is there a per-gap
log line? the wire accounting's file:line — the poison-tail/#157
law's own counters), do they cluster in the storm/freeze seconds
(AGENT 1's t=27/33 class) or the 1 M churn, and is 337,259 unaccounted
(0.27% of 125 M) the device's wire, the host's USB stack, or our
ring's accounting? Quote the accounting's arithmetic (produced vs
emitted vs unaccounted — where the 337,259 could hide).

**Deliverable.** The acceptance table per rung (verdict column: PASS /
FAIL / TRANSIENT with the row numbers), the survival's honest
attribution, and the wire's three numbers (gaps' timestamps,
unaccounted's home, the next bench's wire acceptance).

---

*The three reports come back whole; the triage and the fixes land in
one round on the branch. The standing laws: no theory without a
number; the Phantom rule; read-only.*
