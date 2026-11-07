# The Bug Hunt — R252-b (up to 100 bugs, visible and hidden)

> **FIX LOG:** BUG-001 + BUG-002 **FIXED in R252-c** (the chart lifecycle round;
> static check #112). **BUG-008 FOUND+FIXED in R253-a** (DigitalLaneChart's two
> self-leaking timers + the missing frame cap; static check #113).
> **BUG-010 + BUG-011 FOUND+FIXED in R254-a** (the display-mode switch left the
> Y-T series attached — X-Y drew over stale traces and auto-ranged them into
> 150-160 ms tick ovens; the math line kept the old formula's history on
> preset change; static check #115). **BUG-012 + BUG-013 + BUG-014
> FOUND+FIXED in R255-a** (the continuity round: the rolling math channel was
> KILLED by the first transient tick and forced both channels off the slice
> law; the channel-enable toggle STOPPED the whole run; math was time-
> compressed 2x under the reshaping modes; static check #116).
> **BUG-009, BUG-015, BUG-019 and BUG-020 OPEN** (see below). **BUG-017 +
> BUG-018 FOUND+FIXED in R256** (the trigger census blindness + the
> trigger 0↔1 starvation; static check #123). **BUG-021 + BUG-022
> FOUND+FIXED in R258** (the readability round: the STFT options panel
> stacked three controls in one grid cell — a checkbox literally fell on
> the window combo; and every 250 ms live FFT refresh silently DISCARDED
> the user's spectrum edit, so Apply-mask looked like a no-op; static
> check #126). **BUG-023 FOUND+FIXED in R259** (the spectrogram's time
> marker is a fixed t while the waterfall scrolls — once the data passed
> it, the slice chart went empty FOREVER; static check #127). The rest of
> the list is OPEN.

Method: after the rival study (R252-a, docs/COMPETITOR_STUDY.md), systematic
passes over the codebase, each finding verified by reading the code before it is
recorded. NO speculative entries — every line below names a file and line and the
mechanism of failure. Severity: HIGH (data loss / wrong measurement / crash),
MED (leak / hidden failure / perf rot), LOW (hygiene with a real failure mode).

Status: **batch 1 of the hunt — 7 confirmed.** The pass queue for the next
batches is at the bottom; the hunt continues until the count is honest or 100.

## Confirmed (batch 4 — 2026-10-01, the R255-a continuity round)

### BUG-012 · HIGH · the rolling math channel was killed by the first transient tick — **FOUND+FIXED (R255-a)**
ENF: «بخش mathematical که چنل‌ها رو با هم جمع می‌کنم چیزی نمایش داده نمی‌شه — یه لحظه
چیزی میاد و می‌ره» (the CH1+CH2 sum appears for a moment and goes). Root, two halves:
(a) the rolling tick fed this tick's raw channel arrays into the STRICT MathEngine.Evaluate —
which throws the moment one channel's ring gave no slice this tick (its fair-drain turn held
no complete slice) or a different slice count than its partner — and the catch handler set
`_mathFormula = null` and cleared line 5: the formula was DEAD until re-applied. (b) While a
formula was live, BOTH channels were forced off the zero-alloc slice law onto legacy
whole-chunk pulls (the envelope/render-density law silently disabled — the "math causes
disruption" half of his report). Fix: the COMMON-PREFIX law — `MathEngine.EvaluateCommonPrefix`
(absent channels drop out, unequal channels share the shortest prefix, an empty tick appends
nothing and kills nothing), the math channel now rides the same slices everyone else drains
(MathTickAdd/Reset/Ensure/Stop), and a formula dies only after a 240-tick (~2 s) PERSISTENT
failure streak. +4 Core self-tests pin the prefix law (expected console count 2726/0).

### BUG-013 · HIGH · the channel-enable toggle stopped the whole run — **FOUND+FIXED (R255-a)**
ENF: «زمانی که چنل 1 یا 2 رو خاموش می‌کنم اسکوپ استاپ می‌کنه و باید دوباره رانش کنم» —
`OnEnableToggled → ConfigChanged() → Stop("press Run")`. His log shows the exact sequence
(the 2ch run stops the moment he unchecks; his next Run comes up 1ch). Fix: the toggle is
DISPLAY-ONLY mid-run — `SetLineVisible` hides the trace without touching its data; the
channel keeps streaming, measuring and counting (hiding it must not lie about the wire), and
the run keeps running. The device channel set is renegotiated at the next Run, unchanged.

### BUG-014 · MED · the math trace was time-compressed 2x under the reshaping modes — **FOUND+FIXED (R255-a)**
Found in review while porting math onto the slice law: in PeakDetect/HiRes/Envelope the
channels' chunks hold HALF the samples (the interval rate halves), but line 5 was appended
at the FULL rate — a math trace running 2x fast against its own inputs. One rate now serves
the evaluator and the append both.

### BUG-015 · OPEN (instrumented) · RMS and mean creep down as a run ages — **root not yet determined**
ENF: «هرچقدر زمان بیشتری بگذره RMS کاهش پیدا می‌کنه، با ضریب مثلاً یک ده‌هزارم؛ میانگین
هم به همین شکل» — while Vpp, frequency and duty stay put. The since-start accumulators are
plain `sum/count` (mathematically frozen on a stationary signal), and his own steady
frequency rules out zero-dilution (a zero in the feed would mint Schmitt crossings and
explode the frequency reading). Vpp CANNOT decay by construction (a running min/max never
forgets the extremes) — so the decay pattern is exactly what a slowly drooping SOURCE looks
like through since-start meters. But that is a hypothesis, not a verdict: this round
instruments it — `meas=` now carries mean and RMS per second, and the built-in discriminator
is the mode split (rolling's meters are since-run-start; triggered's reset per fresh
capture). If triggered's rms decays over minutes too, the source droops; if only rolling's
does, the app. The next paste decides. NOT "fixed" — honesty over closure.

**R636 — the verdict, and the hypothesis above UPHELD.** The alternative was eliminated by
measurement rather than by argument. A port of the shipped accumulator drifts **3.25e-13**
relative over a million samples — **308 million times** too small to be the reported 1e-4.
The standard bounds agree: naive `double` summation needs `N·ε ≈ 1e-4`, so **N ≈ 9e11**
(115 days at 100 kS/s), and even the absolute worst case after an **8-hour** run falls
**313×** short; stagnation (`Σ` so large a term rounds away) needs `N > 2/ε ≈ 1.8e16`. The
three neighbouring mechanisms are clean too: the exact sliding window re-anchors its sums
from the buffer at every wrap (measured 1e-14 **with and without** the anchor — the
add/subtract error does not compound either way), the segment shape accumulates each
1024-sample segment from zero and never subtracts an evicted value, the non-finite guard
advances **neither** `_sum` nor `_count` (so there is no count/sum asymmetry to walk the
mean down), and AC coupling is a 10 Hz pole — **τ = 15.9 ms**, settled in under 0.1 s, and
primed at the switch besides, so it cannot be a multi-minute creep.

So the meter's arithmetic is innocent and the hypothesis above is the verdict: **the source
droops**. The magnitude fits an ADC reference warming up almost exactly (10–50 ppm/°C over a
ten-degree warm-up is 1e-4 to 5e-4).

**One sharpening, which the mirror taught rather than assumed.** "Vpp CANNOT decay" is true,
but the frozen face needs one more condition: the droop must be **multiplicative** and the
signal must **cross zero**. Then the positive peak shrinks downward and the negative peak
shrinks upward, both landing *inside* the envelope already latched, and Vpp is bit-identical
forever. On a signal that never crosses zero — a sine riding above a rail — the same droop
walks `min` **down** and the latch *widens*, so Vpp drifts **up**. That is why the frozen
face shows on ordinary AC bench work and not on a DC-offset rail. `mirror_r636` reproduces
the full reported triple from a drooping source (Vpp identical to the last bit, mean and RMS
each −3.75e-5) and shows R275's windowed law moving all three together, −7.5e-5 each: **one
story, three meters.** The apparent contradiction that aimed this hunt at the arithmetic was
manufactured by the meter's own asymmetry — an averaging mean and RMS reported beside a
latching Vpp.

**And the rolling face was not quite shut.** R275 gave the rolling record a window, but
`StartRolling` still derived it as `_activeSampleRate > 0 ? ceil(rate × win) : 0`, and
window 0 is not "I don't know the grid" — **it is the since-run-start law**, i.e. this bug's
exact reported shape, re-armed silently. Thirty-seven lines above, the same guard substitutes
`SelectedSampleRate()` (never 0, by its own fallback); the timebase-settled requeue *skips*
instead of substituting. One question, three sites, and only this one answered it by swapping
the measurement law. It now takes the same safe rate, and a zero arriving at the rolling-only
`ApplyRecordWindow` is logged as the law change it is.

### BUG-020 · MED · the TRIGGER path bypasses the vertical channel config — **OPEN (found R257, designing the live tap)**
The scope's vertical channel engine (`ScopeChannel`: coupling AC/DC, probe attenuation, BW limit, invert)
runs in exactly TWO places: the rolling drain (ProcessAcquiredChunk) and AutoSweep. The TRIGGER path
(`TriggeredAcquisition.CaptureMulti*` → `DisplayTriggered`) pulls RAW windows from the sources and
displays/measures them untouched — no coupling, no probe scaling, no invert. Consequences: in trigger
mode with AC channel coupling the trace shows the UNCOUPLED signal (mean ≠ 0, Vpp full) while rolling
shows the coupled one; a 10x probe reads 10x in trigger mode; the mask/search/export on triggered
windows all judge raw volts. Never reported because the trigger bench rounds measured time-domain
numbers that matched either way (frequency/duty are scale-invariant). Found while designing the R257
live tap (what should the tap feed in trigger mode? — the answer: the raw windows, honestly labelled).

### BUG-021 · LOW-MED · the STFT options panel stacked THREE controls in ONE grid cell — **FIXED in R258 (found on ENF's bench: «توی قسمت آپشن‌ها یک تیک افتاده روی بقیه»)**
The R240 insert into SpectrogramWindow.xaml's Window row put the Kaiser-β/Gaussian-σ box row AND the
"Remove DC per frame" checkbox in `Grid.Column="1"` with NO `Grid.Row` — the same cell as the Window
ComboBox. WPF stacks same-cell children on top of each other: the combo's dropdown, the β/σ boxes and
the checkbox all rendered overlapped (the checkbox's box fell onto the combo). Nobody noticed for
eighteen rounds because the FFT Analyzer's panel (a plain StackPanel) never had the bug and the STFT
panel is a narrow dock that hides its bottom rows behind the scroll. FIX: proper RowDefinitions — one
element per cell, pinned by static check #126 (exactly one element per row/column in that grid). The
CLASS lesson: WPF Grid + insert-without-Row is a silent overlap; the check now guards it.

### BUG-023 · LOW-MED · the spectrogram's time marker is a FIXED t on a SCROLLING waterfall — **FIXED in R259 (found on ENF's bench: «اون کپچر زیرش … یه واری میاد بعدش میره»)**

The slice chart under the heatmap draws the spectrum at the amber TIME marker's column. The marker is a static
annotation, but a live waterfall's data window scrolls (firstTime advances every frame). The live start even placed
the marker at the ring's capacity midpoint — in the not-yet-arrived future — so the slice opened EMPTY, showed
something once the data reached it, then went empty FOREVER when the window scrolled past it ("something comes and
goes"). FIX: the marker starts at the FIRST frame (t=0) and RIDES — outside the data span it jumps to the span's
centre; drag it anywhere INSIDE and it stays exactly where you put it. Pinned by static check #127.

### BUG-022 · MED · every live FFT refresh silently DISCARDED the user's spectrum edit — **FIXED in R258 (found on ENF's bench: «aplay mask … کار ظاهری نمی‌کنه»)**
The editor law says "every analysis opens a FRESH editor (editing the previous analysis is discarded)"
— honest for a deliberate Analyze click, catastrophic for LIVE: the 250 ms tick called RunAnalysis on
every frame, so an Apply-mask (or zero-bin, or set-bin) edit was ERASED a quarter-second after it was
made. The edit worked; the next frame threw it away — on the bench that reads as "the button does
nothing". FIX (the edit-hold law): while `_editor.IsModified` the live tick WAITS (announced once in
the hint — «Live refresh is HOLDING your spectrum edit — Undo / Reset editor releases it»); the edit
stays on screen until the user releases it. Pinned by static check #126 (the tick must check the hold
BEFORE pulling the snapshot). The freeze report's sibling fix in the same round: the render path's
measure moved to the worker (the UI thread only pushes), and the live cadence follows the block size.
NOT fixed in R257: applying the channel config on the trigger path changes mask/search/export
semantics (the whole trigger UI judges raw today) — it is a round of its own. Instrumented meanwhile:
the ScopeTapHub header's Mode="triggered" says RAW, and the FFT Analyzer's live hint warns that
Remove-DC is the honest answer for triggered windows.

### BUG-017 · MED · the trigger-mode census printed NOTHING — **FOUND+FIXED (R256)**
ENF (R255-b log): «census در تریگر چاپ نمی‌شه» — every R255-a log line was rolling-only. Root: the census
writer lives INSIDE `UpdateGcRates()`, and its ONLY call site was the ROLLING status branch
(UpdateStatusInner); the TRIGGERED branch built its own status string and never called it — the
R255-a `mode=trg` census line existed but could never execute. Bonus root: the census instruments
(GC bases, `_fps`, per-channel pull meters, `_runStartTickMs`) were re-baselined in StartRolling
ONLY, so even a called census in trigger mode would have read the previous run's collections. Fix
(R256): the TRIGGERED status line carries `" | GC " + UpdateGcRates()` (the call feeds the line AND
writes the per-second census), and StartTriggered re-baselines every instrument with the run.

### BUG-018 · HIGH · trigger freq/duty flickered between 0 and a number — **FOUND+FIXED (R256)**
ENF (R255-b log): trigger mode's duty+freq «بین صفر و یک عددی مدام جابه‌جا می‌شه» while rolling read them
fine. Root (OscilloscopeWindow 2148): DisplayTriggered did `_measurements[ch].Reset(); Add(window)` PER
CAPTURE — a 20 ms window at 50 Hz holds ONE cycle; FrequencyHz needs two up-crossings and Duty a complete
up/down pair, so most captures read 0/0 and the odd phase-aligned window read a real number. SECOND root
(caught by the python twin INSIDE the fix): a per-record rebuild of the Schmitt reference parks mid ON the
opening phase's level — a window opening on the LOW phase mints a FALSE up-crossing mid-phase (the twin's
ring held an up stamped at a FALLING edge, zero downs). Fix: `RunningMeasurements.ResetRecord()` — the
record stats (Vpp/mean/RMS per capture, bench semantics) reset while the crossing rings, the Schmitt state,
the absolute sample clock and a RUN-CONTINUOUS min/max reference survive the run (the scope's frequency
counter counts edges continuously). AutoSweep rides the same law; file views keep the full Reset. Pinned:
one-cycle windows read freq 50 Hz / duty 32% after five captures; the OLD law reads 0/0 on the same input
(both are self-tests now).

### BUG-019 · OPEN (bench row written) · the AC rolling rms/Vpp riddle — **the engine exonerated by measurement**
ENF (R255-b log, four AC runs): mean=0.982/rms≈0.977 pinned while Vpp wandered 3.63-4.45 V and duty
28.7-41.3% — rms=0.977 with Vpp=4.24 is mathematically impossible for one stationary signal. R256's python
mirror (`tools/mirror_r256_ac.py`) re-implements the shipped DC-blocker + the full measurement law: it
reproduces the self-test pins exactly (step drain, 1 kHz passes 0.99925), then sweeps generator states at
the coded 10 Hz corner — NO square input reproduces the logged lines (best-fit errors 13-30%; the
pipeline's Vpp/rms ratio at 10 Hz never reaches his), and at 50 Hz the coded corner reads duty/frequency
EXACT (the Schmitt rides the edges; the «duty<50% = droop physics» story is dead) with Vpp honestly
inflated by the coupling transient (a 4.00 Vpp square reads 5.36 Vpp — the since-start min/max never
forgets the run-in; BUG-015's family). So the code is honest and the input is not a plain square. **THE LEADING THEORY, WITH TWO-TOOL
EVIDENCE — IT WAS A SINE:** the R249 scratch `tools/verify_ac_coupling_vpp.py` models the ENF board
tone as a 50 Hz SINE (0.237..3.069 V, mid 1.653, amp 1.416 — the R248 BENCH CAPTURE) through the
app's exact 10 Hz HPF + running measurements, and its output — Vpp 3.62-3.80 (transient-inflated:
the coupling pedestal's first crest lands in the since-start max forever), mean ≈ +0.015, rms
0.985 (the settled sine, 1.416/√2 = 1.00 diluted by the pedestal seconds), freq 50.00 exact, DUTY
38.9-41.0% (the pedestal skews the since-start min/max, the Schmitt mid sits off-center, and a
symmetric sine then reads a duty that is honest-but-meaningless) — MATCHES ENF's R255-b logged AC
lines (Vpp 3.63/rms 0.982/duty 40.0; the spread to 4.45 V/28.7% fits pedestal phase/length
variation). No engine defect: a since-start meter meets a sine after a coupling transient. The
remaining debts: Vpp never forgets the transient (BUG-015's family — a sliding-window min/max is a
design round), and the signal needs its NAME from the bench. The R256 card closes it: row 6 (a
KNOWN square at 200 Hz through AC — the corner is transparent there, gain 0.999) validates the
engine, row 7 (the generator's exact settings — the R255-a question never answered) names the
signal.

### BUG-016 · HIGH · the rolling math trace drew in its own TIME PHASE — **FOUND+FIXED (R255-b)**
ENF (R255-a on the bench): in ROLLING the math line «برای خودشه و چنل‌های دیگه برای
خودشون توی فاز زمانی جدا» — its own region of the time axis, next to the channels, not
on them; in TRIGGER mode math was correct. Root cause: `AppendStream(5, ...)` positioned
every math append on line 5's OWN sample counter, which (a) fell behind the channels'
absolute position every time the common-prefix evaluation dropped samples (an operand
channel one slice behind), and (b) re-zeroed on every mid-run formula re-apply (ClearLine)
— a DERIVED stream was numbering itself instead of carrying its parents' sample numbers.
Fix (R255-b): per-channel pending queues with ABSOLUTE indices (a lagging operand's data
now WAITS and pairs next tick instead of dropping its partner's samples; a 512k starvation
cap bounds a queue whose operand never arrives) + the chart's new `AppendStreamAnchored`
(x = the caller's absolute sample index / rate — the channel grid). Gaps that remain are
honest holes, never compressions. Scale-consistent with the reshaping modes (both sides
count reshaped units at the halved rate — the BUG-014 law).

## Confirmed (batch 3 — 2026-10-01, the R254-a control-surface round)

### BUG-010 · HIGH · the display-mode switch kept the old mode's series alive — **FOUND+FIXED (R254-a)**
`OscilloscopeWindow.OnDisplayModeChanged` cleared the XY/persistence RINGS on a
mode switch but never the CHART: entering X-Y left every Y-T stream series
attached with its full FIFO history (the "I must Clear manually for new data
to look right" report), and X-Y's per-frame auto-range then re-ranged over ALL
the stale series — ENF's own census caught the result: ticks exploding to
150-160 ms with the wall pinned and 930 kS/s dropping for ten seconds straight.
Fix: `if (mode != 0) ScopeChart.ClearAll()` — a mode change starts the view
clean; the new mode's renderer owns an empty chart.

### BUG-011 · MED · the math line kept the old formula's history on preset change — **FOUND+FIXED (R254-a)**
`OnMathApply` swapped `_mathFormula` mid-run while line 5 kept its stream — the
new appends continued at the live position over the old formula's history, and
the trace's tail visibly broke where the two met (ENF: "switching CH1 to CH2 —
the end breaks"). Fix: ClearLine(5) on a rolling formula change; the chart
re-anchors on the next append.

### BUG-009 · LOW-MED (edge case, documented) · a single-sample transient can swallow the Schmitt band forever — **OPEN**
Found in simulation while upgrading the duty law: the R248-3 chatter floor is
`2 x the LARGEST reversal SINCE START` — one large transient spike (reversal
≈ the spike height) permanently inflates the band past the signal's own
excursion, and crossings stop entirely (frequency reads 0, duty reads 0) until
the run restarts. ENF's clean board signal never engages it (his frequency
reads correctly every run), which is why it was never seen. Candidate fix: a
windowed or slowly-decaying reversal estimate instead of the since-start max.
Deliberately NOT changed this round — the band law is board-proven (R248-3's
50.99→50.01 tuning) and deserves its own round with its own tests.

## Confirmed (batch 1 — 2026-10-01)

### BUG-008 · MED-HIGH · DigitalLaneChart: two never-stopped timers self-leak every closed window — **FOUND+FIXED (R253-a)**
`DigitalLaneChart.xaml.cs` — the 250 ms overview timer was IsVisible-gated (R220, good) but `IsVisibleChanged` never fires false on window CLOSE (the control stays "visible" until the HWND dies — which never happens because the timer's Tick handler keeps the chart alive: a DispatcherTimer holds its target). The 120 ms band-LOD timer had no stop path outside its own schedule. Net: every DigitalScope/MixedSignal/PatternOut/SignalLab window ever closed leaked its chart at 4 Hz + 8 Hz forever — the digital-chart twin of BUG-001/002, discovered while porting the lifecycle law. Fix (R253-a): Unloaded stops BOTH timers (close AND tab switches); the frame cap (ChartingBoot.FrameCap) rides the chart now too. Pinned by static check #113.

### BUG-001 · HIGH · SimpleLineChart leaks into the static render event — every analysis window — **FIXED (R252-c)**
`OcsFFT.Charting/Views/SimpleLineChart.xaml.cs:105` —
`CompositionTarget.Rendering += OnFrameStartForDraw;` in the constructor, and
**no `-=` anywhere in the file** (the other three chart hosts —
OscilloscopeWindow:7684, DigitalScopeWindow:723, ScopeDemoWindow:212 — all
unhook; SimpleLineChart is the one that forgot). `CompositionTarget.Rendering`
is a STATIC event: every SimpleLineChart ever constructed is kept alive forever,
and WPF calls its `OnFrameStartForDraw` on EVERY frame of the whole app, forever.
SimpleLineChart is hosted by **15 windows** (FFT, correlation, filter designer,
measurement suite, audio, power, modulation, FRA, signal lab, dashboard,
impedance, mixed signal, ARB editor, pattern out, logic analyzer's zoom bar…).
Mechanism of harm: open-and-close a few analysis windows in a session → the
whole visual trees (SciChart surfaces + series with up to millions of points
each) become un-collectable garbage → RAM climbs, Gen2 pressure grows, FPS sags
as dead handlers ride every frame. This is the classic "the app gets slower the
longer you use it" — and ENF's long sessions are exactly that pattern. Fix:
unhook in Unloaded (and guard double-construct), like the other three do.

### BUG-002 · MED-HIGH · the same chart's 250 ms timer never stops — **FIXED (R252-c, same round)**
`SimpleLineChart.xaml.cs:88-90` — `_overviewTimer.Start()` in the constructor;
`_overviewTimer.Stop()` appears NOWHERE (the file's only `.Stop()` calls are on
other objects — none exist for this timer). Even with BUG-001 fixed, a closed
SimpleLineChart keeps ticking every 250 ms and redrawing its overview envelope
(`RedrawOverviewEnvelopeInner` walks every line and rebuilds the canvas).
Combined with BUG-001 the pair is self-reinforcing: the static event keeps the
control alive, the live timer keeps the control working — a permanent leak with
a permanent 4 Hz render cost per closed window. Fix: stop (and restart on
Loaded) alongside the BUG-001 unhook.

### BUG-003 · MED · 31 fully-empty catch blocks, five of them hiding TASK failures
Automated pass over `src/` found **31 `catch … { }` with neither body nor
comment**. Most are deliberate in SelfTestCases (exception-behavior tests), but
the production ones remove diagnostics exactly where they hurt:
- `OscilloscopeWindow.xaml.cs:1458` and `:3482` — `task.Wait(250/1500)` then
  `catch (Exception) { }`: if the TRIGGER TASK ever faults, the fault is
  swallowed at BOTH the cooperative-stop and the teardown sites — the scope
  would silently lose triggering for the rest of the run with no census line,
  no log, nothing. (Task exceptions MUST be observed or at least logged.)
- `OscilloscopeWindow.xaml.cs:3276/3320` — `device.Stop()/Close()` blind-catch:
  acceptable as "best effort on the way out," but the swallowed exception is the
  ONLY place the board's stop-failure (a half-closed socket keeps the board
  streaming into nobody) would ever have surfaced.
- `ConfigStore.cs:155,158`, `Logging.cs:108,114`, `App.xaml.cs:203`,
  `AboutDialog.xaml.cs:18`, `DeepRecorder.cs:151` — config/log failures vanish
  silently (a scope that "loses" its settings on one corrupt line without a word
  is a support case we cannot diagnose remotely).
Fix: one `Log.Warn` line each (the logger exists), or a justification comment
where silence is truly the policy.

### BUG-004 · LOW-MED · MHz parser falls back to culture parse and accepts garbage
`FftAnalyzerWindow.xaml.cs:1529-1534` — `TryParseMHz`: InvariantCulture first,
then `return double.TryParse(text, out mhz);` as a "fallback." On a German
locale `1,5` parses as **15** (the comma is a group separator in the fallback
culture), so a typo/mixed-locale input silently becomes a 15 MHz mask edge
instead of being rejected. On fa-IR the fallback also accepts Persian digits the
invariant path rejects — two users, two different accepted grammars, no warning.
Fix: try invariant, then CURRENT-culture with `NumberStyles.Float` ONLY (no
group separators: `AllowDecimalPoint|AllowLeadingSign|AllowLeadingWhite|AllowTrailingWhite`)
— or better, reject anything with a comma.

### BUG-005 · HIGH (measurement honesty) · live FFT frames cannot see window-edge transients — no overlap
Every rival with an analyzer states the POI rule (Anritsu white paper:
"transient signal events occurring at the edges of a windowed sample frame will
be lost"; POI = (1/Fs)·(N + W − 1 − P)). Our FFT path (FftAnalyzerWindow /
SpectrumAnalyzer) computes single-shot frames with **zero overlap**: a burst
that straddles a frame boundary is attenuated by the window (Hanning tapers both
edges to ~0) — up to INVISIBLE, and we cannot state the minimum-length glitch
we guarantee to display. VIRTINS ships 0-99.9% overlap for exactly this reason.
Fix (algorithm): 50% overlap on the live path, and print the POI number next to
RBW so the guarantee is visible. (From R252-a lesson #5/#8.)

### BUG-006 · MED (measurement honesty) · no coherence check on live spectra
ARTA's contract: DFT is exact only when the tone is PERIODIC IN THE WINDOW;
otherwise leakage — and ARTA tells the user. Our live analyzer windows the data
and never checks: at 500 kS/s with 16384-point frames, a 50 Hz tone sits at
819.2 cycles per frame (non-integer) — side lobes in every reading, THD/OBW
numbers drift with phase, and nothing in the UI says so. Fix (algorithm): detect
integer-mismatch (bin fraction) and either pick the nearest coherent frame size
or mark the reading "leakage ≈ n dB." (R252-a lesson #6.)

### BUG-007 · HIGH (performance) · one envelope level: every zoom re-walks the raw stream on the UI thread
PulseView keeps MULTI-LEVEL envelope mips (min/max per 1k, 8k, … samples) built
incrementally as data arrives, so any zoom renders from a precomputed level —
"O(log N) at all zoom levels." We keep exactly ONE envelope sized for the
current viewport; on every zoom/pan the chart re-walks the raw stream (at
3×500 kS/s rolling, millions of samples) — on the UI thread, in the same
budget that must survive the DWM stalls. This is the residual zoom hitch and a
standing stall amplifier. Fix (algorithm): second envelope level (per-8192
min/max) appended in the same pass that builds level 0; zoom-out reads it.
(R252-a lesson #1.)

## Not bugs (checked and cleared, batch 1 — so nobody re-hunts them)

- `Convert.ToDouble(VisibleRange.Min)` etc. in Charting — object unboxing, not
  culture parsing. Clean.
- `Json.Read` + `Convert.ToDouble(analysis[...])` — JavaScriptSerializer +
  NormalizeNumbers return real doubles; no string parsing happens. Clean.
- DeviceStreamSource / PumpedSampleSource cross-thread state — every property
  and mutator takes `_gate`; the pump trio is properly locked. Clean.
- The 111 NaN/Infinity guards in Charting/Signals — the guard habit is real.

## Hunt queue (next batches — where the remaining bugs will come from)

Batch 2 (UI/threading): DispatcherTimer discipline across all 15+ windows;
event `+=` on long-lived objects without `-=` (same class as BUG-001); window
close paths that stop the run but not the timers; the `_triggerTask`
cooperative-stop race (BUG-003's cousin: who wins when the user re-runs while
a stop is pending).
Batch 3 (lifecycle/IO): DeepRecorder file error paths; ConfigStore corruption
recovery; socket half-close on error; Log file rotation/size.
Batch 4 (numeric): FFT window normalizations; dB references (dBV/dBu/dBFS)
consistency; RMS/Vpp on gap-crossing slices; envelope min/max on NaN input;
cursors reading across the rolling boundary.
Batch 5 (protocol/firmware): dseq wrap at 2^32; TLV length edge cases (0, odd,
>MTU); CRC path on fragmented datagrams;enf_ctl error returns ignored by callers.
Batch 6 (render/data): the render-density law's bucket arithmetic at extreme
aspect ratios; overview envelope columns vs ActualWidth<24; XY mode's
decimation; persistence roll's accumulation window.
Batch 7 (tests that don't test): SelfTest.Check calls whose condition is
constant-true (typos like `a == a`); assertions on the wrong variable (the
R251p fix-2 lesson, generalized).
