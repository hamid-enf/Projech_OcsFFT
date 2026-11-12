# SCOPE OPTION AUDIT — the complete oscilloscope-panel option inventory (R255-a, 2026-10-01)

> **ENF's ruling (2026-10-01):** «یک لیست کاملی از اپشن‌های بخش اوسیلوسکوپ رو برای خودت
> بچینی، هر اپشنی که موجوده، و اونو کامل بررسی و دیباگش بکنی» — build the complete option
> list and debug every one of them, especially MATH. «تنظیمات باید کاملاً پیوسته باشه در هر
> بخشی» — settings must apply LIVE, in every section. This document is that list: every option
> in the panel, its continuity status (does changing it stop the run?), its correctness status,
> and its owner round. It drives the panel-wide debug program — one round closes a group of
> rows, and the card in `MANUAL_TESTS.md` tests what only the bench can test.

**Status legend:** ✅ verified on ENF's bench (by a pasted log or his report) · 🟢 verified in
code this round · 🔧 **FIXED this round** · ⚠ open bug or suspect · 🔲 untested — needs a bench
test · ⏸ restart-by-design (changing it renegotiates the device; the run restarts).

---

## 1. The top acquisition bar

| Option | Control | Live? (mid-run change) | Status | Notes |
|---|---|---|---|---|
| Run / Stop | `RunButton` | — | ✅ | 500 kS/s 2ch rolling runs 48-101 fps, drop=0, wire=0g (his R254-a log) |
| Single (one-shot) | `SingleButton` | — | 🔧 🟢 | **His report: "Single is still not right."** Needs a one-sentence repro (what he did, what it did). The code path (StartTriggered(single=true) → one capture → run ends) is sound; the misbehavior is unconfirmed — its own round **R653 — CLOSED IN CODE.** The decision table was lifted out of `OnSingleCore` and every path walked: ROLLING+running = a FREEZE (not a trigger arm that may never cross — his «سینگل رو که می‌زنم دیتا نمایش داده نمی‌شه»); ROLLING+stopped = exactly one window, then self-stop; TRIGGERED = Stop → wait for the board OFF the UI thread → one-shot (R282l killed the zero-gap race that produced «هیچ اتفاقی نمیافته»); a queued single yields to any newer run (the ticket law); an armed single that has not fired NAMES the trigger it is waiting on after 5 s; a fired one names the capture it holds; `_singleShot` is volatile and the drain loop breaks on it before the re-arm sleep. 8 laws + 5 controls: `tools/mirrors/mirror_r653_single_and_stats.py`. The bench card stays available, but the row no longer carries an unexplained defect. |
| Mode: Rolling / Triggered / AUTO | `ModeCombo` | ⏸ (re-runs) | 🔧→🔲 | **His discovery: Triggered mode "performs much better, even at 100k, and everything looks right."** Rolling vs Triggered is THE open investigation — see §9. The census now covers BOTH modes (`mode=roll/trg`, `trg=`) so the next paste settles it with numbers |
| Acquisition (Sample/Peak/HiRes/Average/Envelope) | `DetectCombo` | 🟢 live | 🟢 | Applies per tick in ProcessAcquiredChunk; rate halving per branch pinned by static check R232 |
| Average count | `AvgCountBox` | 🟢 live | 🔧 **CLOSED — R664.** | **The noise half of the promise was exact; the signal half was false.** `ScopeAcquisition.StreamAverager` is an EMA *along the stream* (`α = 2/(N+1)`), not an average of N captures: its steady-state noise variance is **exactly 1/N** (`α/(2−α) = 1/N` to the last digit, re-derived), so σ really does fall by √N. But an EMA is a **one-pole low-pass**, and the tooltip promised «N captures are averaged, the signal reinforces». Measured at 100 kS/s on a 1 kHz tone: **N=16 → 0.8939** of amplitude (−10.6 %, 69.2 µs late), **N=64 → 0.4454** (−55.5 %, 171.6 µs, 61.8° of lag, corner `fs/(π(N−1))` = **505.3 Hz**), **N=256 → 0.1234** (−87.7 %, 225.3 µs). So the promised **8.00× SNR gain at N=64 delivers 3.56×** — 55 % of it — and the measurement panel then reads the *shrunken* trace. Second defect: `TextChanged` reads the box on **every keystroke**, so typing `128` into an empty box walked N through **2 → 12 → 128** (three averager rebuilds, two at a depth nobody asked for) and an empty or unparsable box silently became 16 while still showing the refused text. **Cured:** the parse is named (`_avgCountRefused` reaches the hint), the meters restart only when N or the acquisition geometry actually **moves**, and `DescribeAverageCorner()` prints the corner **as a number in Hz** for the N and rate in force. Mirror: `tools/mirrors/mirror_r664_average_and_autoscale.py` (A1–A13) |
| Sample rate | `RateCombo` | ⏸ (device renegotiation) | ✅ | The ladder is the law (1M ceiling, R251-o) |
| Memory depth | `MemoryCombo` | 🟢 live | 🟢 | Rebuilds the deep ring, keeps the tail — no stop |
| Timebase s/div | `SdivSlider` | 🟢 live | ✅ | The rolling window re-pins per tick |
| Auto-scale Y | `AutoScaleCheck` | 🟢 live | 🔧 **CLOSED — R664.** | **It writes no knob at all — it retires the ruler.** The box does exactly one thing: `SetAxisAutoRange(DisplayMode == 1, AutoScaleY)`, handing the Y axis to the chart. The trace is drawn in **divisions** against a graticule pinned at `±GraticuleHalfDivisions = 4`; with the axis following the data that pin is gone, so **one screen division is no longer the channel's V/div**. Measured: a 1.000 V tone draws ±2.00 div at 500 mV/div and ±0.50 div at 2 V/div, the auto axis closes to ±2.24 and ±0.56 (the chart's 12 % margin), and **both fill 0.893 of the plot height** — the V/div knob is visually inert and its label describes a division that is not on the glass. A trace that *looks* 8 divisions tall on a ±2.24 axis is really 4.48 div = **2.24 V**, so an operator counting squares at 500 mV/div reads **4.00 V** (×1.79). The old tooltip made it worse by claiming it would «fit V/div + position» — that is the Auto-set button. The handler was also dead where it matters: it applied only while running or with a file open, so ticking the box over a stopped live trace did nothing until the next Run. **Cured:** `ApplyGraticule()` runs in every state, and the suspended-graticule fact is published beside the trace (`_autoScaleTraceNote` through the existing `UpdateTraceNotices()` family) for as long as the box is on, pointing at Auto-set for the knobs. The readouts always converted correctly — the defect was the ruler, never the arithmetic. Mirror: same file (B1–B9) |
| AUTOSET | `AutoSetButton` | — | 🔧 **CLOSED — R664.** | **A ±4.5 test on a ±4 screen, and a no-op counted as a fix.** (a) Visibility was judged against **±4.5 divisions** while the axis is pinned to ±4, so everything parked in the half-division just *outside* the glass was declared “already on screen and readable”: a DC at **2.100 / 2.200 / 2.250 V** at the shipped 500 mV/div draws at **4.20 / 4.40 / 4.50 div** — entirely off screen — and Auto-set answered *“every trace is already on screen and readable — nothing touched.”* (b) The readability branch picks `want = max(span/6, max(|min|,|max|)/4)`; the `|midline|/4` floor keeps the position inside the ±5 div slider, so the **achieved span can never exceed `4 × ripple/|offset|`**. Measured: **10 mVpp on a +1.500 V rail** at 500 mV/div, position 3.0 div → `want = 0.37625` → the ladder re-picks the **same 0.5 V/div** and the **same 3.000 div** position. *Nothing changes* — and the branch still set `any = true; rescaled++` and the hint still said **“1 rescaled into readability”** at a span of **0.0200 div** (≈1.75 px). Closed form: **any ripple under 12.5 % of its own DC offset is mathematically unable to reach the 0.5 div readable bar** (1 %→0.03 div, 5 %→0.15, 12.5 %→0.375, 20 %→0.6, 50 %→1.5 — the ladder rounds the rung up, so the real span is at or under the `4r/|offset|` bound). (c) It scanned only the **last 4096 samples** of the window — 4.1 % of a 100 000-sample capture, 8.2 ms at 500 kS/s, 0.41 of one 50 Hz cycle — while **Full auto-set beside it scanned the whole window**: two buttons, one capture, two answers. (d) Curing (a) exposed the **same wrong arithmetic one branch below**: the position rescue verified its landing against **±4.5** too, so a 4.6…6.6 V span at 500 mV/div — whose midline clamps at the +5 div slider end and lands the trace at **4.20…8.20 div**, still entirely off the glass — was reported as *“rescued into view”*, and the cured gate would have judged that same trace invisible on the very next press, rescuing it again forever. **Cured:** the real half-height with an **inward** `AutoSetEdgeToleranceDiv` **in the gate and in the rescue's landing test alike** (that case now falls through to the scale fallback, which lands it at −0.50…+0.50 div), `rescaled++` only when the rung or the position actually moved, a span under 0.5 div **named** with the offset that held the scale (and AC-coupling as the fix), and the whole window scanned. R282y's never-touch law is untouched. Mirror: `tools/mirrors/mirror_r664_autoset_and_dock.py` (C1–C12) |
| Sync (sinc ×2/×4/×8) | `SincCombo` | 🟢 live (display-only) | 🟢 | Answered in the R254-a card: display-only sin(x)/x reconstruction; measurements stay raw. Off at high rates |
| Display mode Y-T / X-Y / Persist | `DisplayCombo` | 🟢 live | ✅ | **His confirmation this round: "بخش display درست شد"** — the R254-a clean-slate law held (his log's X-Y segment: tick 6-9 ms, fps 49-71 — the 150 ms oven is dead) |
| Dock L/R/T/B + panels | dock buttons | 🟢 live | 🔧 **CLOSED — R664.** | **One number served a width and a height, and none of the layout rode the session.** A single `_optionsPanelSize` `GridLength` was written by whichever dock was last dragged and read by all four: a 330 px-**wide** right dock became a 330 px-**tall** top panel (**30.6 %** of the chart on a 1080p window), and dragging the bottom dock to a comfortable 180 px then handed the side dock a 180 px **column**, too narrow for the controls it has to hold. The XAML default `Width="330"` meant the first Top dock an operator ever opened was 330 px tall, and there was no `MinWidth`/`MinHeight` on any dock column or row. Separately, while `ch1.ypos`, `autoscale` and `filter.preset` all round-tripped through the session, **the dock side, the panel size and the open state did not** — every restore snapped the workbench back to Right / 330 px / open, silently. **Cured:** `_optionsPanelWidth` (330) and `_optionsPanelHeight` (190) are remembered separately, each drag recorded into the axis it actually moved, every value through one `ClampOptionsPanelPx` (120–1200 px, non-finite → 330) so no drag and no corrupt session can restore a workbench with no chart in it; and five keys now persist — `panel.dock`, `panel.width`, `panel.height`, `panel.open`, `panel.tab` — with the live splitter drag captured **before** the save and both indices range-checked on restore. R75's drag-to-redock law is untouched. Mirror: same file (D1–D10) |

## 2. The Channels tab

| Option | Control | Live? | Status | Notes |
|---|---|---|---|---|
| CH1/CH2 enable | `Ch1Enable`/`Ch2Enable` | 🔧 **LIVE NOW (was: STOPPED THE RUN — BUG-013)** | 🔧→🔲 | **His report: "turning a channel off stops the scope, I must Run again."** Root: `OnEnableToggled → ConfigChanged() → Stop()`. Fixed: the toggle is display-only mid-run (the trace hides via SetLineVisible; the channel still streams, measures and counts — the census keeps its numbers). The device channel set is renegotiated at the next Run |
| V/div per channel | `Ch1Vdiv`/`Ch2Vdiv` | 🟢 live | ✅ | Read 4.46 V / 4.48 V on his bench signals |
| Vertical position | `Ch1Position`/`Ch2Position` | 🟢 live | 🔧 **CLOSED — R664.** | **The transform was exact; the liveness was not.** `PositionOf(ch) = _position[ch].Value × VdivOf(ch)` and `Transform = (raw − position)/vdiv` are correct, and R268's division law holds. But both sliders' `ValueChanged` went to `RefreshVerticalIfIdle()`, which **returned at `if (_running)`** and otherwise redrew only a **loaded file**. So in a **triggered run** — and on a **stopped triggered window**, the state an operator sits in to study a capture, and **forever after a Single** — moving V/div or Pos Y moved the *readout* («2.00 div (1 V)») and the drawn trace never budged until the next capture landed. After a Single, no next capture ever lands. The proof that this was an oversight and not a policy sits three declarations below in the same constructor block: `MathVdiv`/`MathPosition.ValueChanged → if (!_running \|\| _triggerMode) DrawMath();` — **the math trace moved while its own source channel stayed put**, two traces on one screen disagreeing about the scale they were drawn at. **Cured:** the rolling exemption stays (the next tick re-transforms — R68's law), every other state redraws: a loaded file through `DisplayLoadedCapture()`, a triggered window through the new `RedrawTriggeredVertical()`, which re-applies the transform to the samples already on screen at `DisplayTriggered`'s own origin (`−pre/fs + XPosSeconds(ch) + TriggeredGroupCentreSeconds()`) and brings the reference, the math line, the analysis overlays, the trigger-level marker and the cursor readout with it. Nothing is re-acquired and nothing is re-measured: a knob is not a new acquisition. Mirror: `tools/mirrors/mirror_r664_position_and_filters.py` (E1–E7) |
| Coupling DC/AC/GND | `CouplingCombo` | 🟢 live | 🟢 | Applies live via cfg.Configure (no stop) |
| BW limit 20M | `BwLimitCheck` | 🟢 live | 🟢 | |
| Invert | `InvertCheck` | 🟢 live | 🟢 | |
| Probe 1X/10X/100X/1000X | `ProbeCombo` | 🟢 live | 🟢 | |
| Deskew (ns) | `SkewBox` | 🟢 live | 🟢 | Rides every append |

## 3. MATH (his named broken section)

| Option | Control | Live? | Status | Notes |
|---|---|---|---|---|
| Formula box + Apply | `MathFormulaBox`/`MathApplyButton` | 🔧 rolling fixed | 🔧→🔲 | **His report: "CH1+CH2 shows nothing — it appears for a moment and goes; math even causes disruption."** Root (BUG-012): the rolling path fed this tick's raw arrays into the STRICT evaluator — the first tick where one channel's ring gave no slice (or a different slice count) threw, and the catch KILLED the formula + cleared line 5. Fixed: the common-prefix law (EvaluateCommonPrefix — absent channels drop, unequal channels share the shortest prefix, empty tick = skipped append) + a formula dies only after a 2-second persistent failure streak. The "disruption" half (BUG-012b): a live formula forced BOTH channels off the zero-alloc slice law onto legacy whole-chunk pulls (the envelope/render-density law silently disabled) — math now rides the slices like everyone else |
| Math off | `MathOffButton` | 🟢 | 🔧 | The per-slice accumulation now stops with the formula (MathTickStop) |
| Filter presets (movavg/lp/hp/bandpass/envmax/envmin) | `FilterPresetCombo` etc. | 🟢 | 🔧 **CLOSED — R664.** | Composes an editable formula; rides the same engine — **and that engine was restarted 125 times a second.** Every filter in the language is **stateless between calls**: `LowPass` opens each call at `result[0] = samples[0]`, `movavg`/`envmax`/`envmin` open with partial edge windows, `fir` opens with a zero delay line. Over a whole capture that is the filter's honest beginning — which is why math in **Triggered** mode was always right (`DrawMath` evaluates the whole window at once). The **rolling** path evaluates the formula **once per drain tick**. Measured: `lp(CH1, 16)` at 500 kS/s gives `α = 2.0104e-4`, a pole of **τ = 4974.1 samples = 9.948 ms**, against a tick of 4000 samples = 8.0 ms = **0.804 τ** — the filter is slower than the thing that restarts it. The lawful steady state of a 1.000 V, 1 kHz sine through it is **16.0 mV**; the restart instead opens each tick at `x[0]` (up to **1.000 V**) and has decayed only to **0.4475 V** by the chunk's end: a **125 Hz sawtooth at 63× the lawful amplitude** that is not a component of the signal at all. A second trap sits beside it: `FilterParamBox`'s default `16` means *16 samples* under Moving avg but *16 Hz* under Low-pass — at 500 kS/s a 9.95 ms time constant about **5 000 samples** wide, 311× the boxcar. **Cured** with history, not a new kernel: `MathEngine.FilterWarmupSamples(formula, fs)` sizes the settled tail a formula's filters need (**five time constants** = 99.33 % settled for a one-pole stage, `N−1` for the windowed families, `taps−1` for a FIR — exact), sharing **one** walk over the formula with R632's delay scanner (`ParseFilterCalls`); `EvaluateMathAligned` prepends that history to every operand (the *shortest* any channel can supply, so a two-channel formula cannot skew), discards the prefix's output, and remembers each tick's **input** tail for the next one. Sized once per `(formula, rate)` pair and capped twice (`MaxFilterWarmupSamples = 2^20`, the scope's own 262 144 — `lp(CH1, 0.001)` at 1 MS/s would otherwise ask for **7.96×10⁸** samples per tick). Mirror: same file (F1–F17); `mirror_r632_filter_delay.py` re-run green after the refactor |
| **Math scale** | `MathVdiv` + `MathPosition` (+ `MathXPos`) | 🟢 live | 🔧 **CLOSED — R652 (the row was stale).** **R261 shipped the knob and this row never moved.** The math trace has its OWN V/div off the same `VdivValues` ladder the channels use, its own Y position in DIVISIONS OF THAT SCALE (R268) and its own X position; `math.pos.div` persists it unit-free (R74, the C19 fix). Verified wired, not decorative: `(mathRaw[i] - mpos) / vdiv` appears in **both** draw paths (rolling and static/file), and the drain snapshot carries `MathVdiv`/`MathPosition` so the scale that draws is the scale that was captured (R282at law 2). The draw site's own comment reads «the math trace's OWN scale + position (was CH1's V/div, no position)» — this row was quoting the BEFORE. Witness: `tools/mirrors/mirror_r652_option_audit_stale.py` |
| Math in Triggered mode | (same controls) | — | ✅ | **His confirmation: math "comes and displays completely" in trigger mode** — the static path (DrawMath: clear + full-window SetLineData per capture) was always sound; rolling is now the same law |
| Latent: math + reshaping modes | — | — | 🔧 FIXED (BUG-014) | In peak/hi-res/envelope the math result holds half the samples but was appended at the FULL rate — a 2× time-compressed math trace. Found in review; one rate now serves both uses |

## 4. The Trigger tab

| Option | Control | Live? | Status | Notes |
|---|---|---|---|---|
| Trigger type (edge/pulse/band/window/runt/glitch/timeout/nth/rise-fall/combo/video/holdoff) | `TrigTypeCombo` + panels  | 🟢 live (R259) | 🔧 **CLOSED — R652 (the row was stale).** **R259 cured it** and the row never moved. No trigger-tab setting reaches `ConfigChanged` any more: the handlers return early while running — a **Triggered** run re-reads the panel through `ApplyTriggerOptionsLive` (the capture loop rebuilds the trigger from the fields every window, so the trigger FAMILY switch applies live too) and a **Rolling** run returns untouched, because the trigger panel never fed it. Counted: 5 remaining `ConfigChanged()` callers — the rate dial, the ADC sample time and the run MODE, the three that genuinely renegotiate the device and which this very document calls «by design». Witness: `tools/mirrors/mirror_r652_option_audit_stale.py` |
| Source channel / edge / level | `TrigChannelCombo` etc. | 🟢 live (R259 — next arm) | 🔧 **CLOSED — R664.** | Level/edge verified working in his trigger session (captures fire). *(Live? corrected this round: R259 made every trigger-tab setting apply live through `ApplyTriggerOptionsLive`; the old ⏸ predated it.)* **Two defects, both about what the screen does not say.** (a) **The free-run sweep drew a window it never published.** `AutoSweep()` feeds `_measurements[ch]`, the deep ring and the tap, then lets the chunk go: it sets **none** of `_deepWindow`, `_frozenRecord`, `_frozenPre`, `_deepWindowFullRate`, `_lastWindowT0`, `_captureCount`, and never calls `InvalidateSearchForNewWindow()` — all of which `DisplayTriggered` does. So in **Triggered (auto)** free-run, DeepMeasure, Ref A, Zoom A–B, Auto-set, Full auto-set, Mark all and the cursor gate each described the **last real trigger window** (or refused outright) while a perfectly good free-run trace was in front of the operator. (b) **No trigger-level marker existed anywhere** — a grep over the whole App found none. The single most important number in a triggered acquisition lived in a text box in **volts** while the trace was drawn in **divisions**: a 2.5 V level on a channel at 500 mV/div sits at **5 divisions**, off a ±4 division screen, and the scope simply never fired with nothing on the glass to say why. **Cured:** the sweep publishes a **clone** of its chunk (`Process`/`PeakDetect`/`Average` hand back a reused internal buffer — storing the reference would alias it under every consumer) with `_frozenPre = 0`, the window facts and the search invalidation; and `UpdateTriggerLevelMarker()` draws the level as a dashed guide in the trace's own coordinate (`(level − position)/vdiv`, labelled in volts) on every redraw path, **or names it off-screen beside the trace** when it falls outside the graticule. Edge-family only, and it stands down when Auto-scale Y unpins the graticule. The level arithmetic (`RawLevel`/`OrientedLevel`/`OrientTrigger`, R269/R282a) and R236's AUTO law are untouched. Mirror: `tools/mirrors/mirror_r664_autosweep_and_coupling.py` (G1–G13) |
| Coupling / reject | `TrigCouplingCombo`/`TrigRejectBox` | 🟢 live (R259 — next arm) | 🔧 **CLOSED — R664.** | *(Live? corrected this round, as above.)* **Inert for eleven of twelve families, and one box carrying two incompatible units.** Every read of `_trigCoupling` is gated on `type == 0`; `BuildAdvancedTrigger` (cases 1–11) never looks at it; `next_trigBand` and `next_trigStable` are parsed only under `type == 0`. So on Pulse, Window, Runt, Glitch, Timeout, Nth-edge, Rise/Fall, the two Combo families and Setup&Hold the combo was **fully visible, fully enabled and completely inert** — an operator setting “Noise rej” to clean up a dirty edge got nothing, with no refusal to read. Worse, `TrigRejectBox` is a hysteresis band in **volts** under Noise reject and an integer **sample count** under HF reject, and `UpdateCouplingUnit()` flipped only the label beside it: switching Noise→HF re-read the perfectly good `"0.05"` through `ParseInt(…, 2, 1, 1000000, …)`, which fails — and because `TryReadTriggerOptions` succeeds or fails as **one unit**, that refusal threw away the **whole** trigger update (level, edge, holdoff and all) over a knob the operator never touched. And the HF width being a sample **count** makes it a time that moves with the rate dial — the same `2` rejects anything under **2.0 µs at 1 MS/s** and under **200.0 µs at 10 kS/s**, a factor of 100, never shown. **Cured:** `UpdateTriggerControls` disables the combo (and dims its label) off the Edge family with the reason in its tooltip, pointing at R654's hysteresis box as the control that *does* work there; `UpdateCouplingUnit` keeps **one remembered text per unit** (`_rejectBandText`, `_rejectWidthText`) and re-seeds the box on a unit change; the box is disabled under DC/AC, which read nothing from it; and `DescribeRejectWidthTime()` prints the width's time at the rate in force. The comparator engines (AC corner fixed 10 Hz, armed hysteresis, sustained crossing, `CoupledEdgeDetector`'s validation, `RawDeltaFromVolts`) are untouched. Mirror: same file (H1–H12) |
| Segmented (sequence) | `SegmentedCheck`/`SegmentCountBox` | ⏸ (by design — a collector's windows are fixed at arm time) | 🔧 **CLOSED — R664.** | **The companion channels drifted off the trigger's clock, silently.** `RunSegmentedCapture`'s paired setup&hold branch guards the companion feed **twice** — a `SamplesEmitted` equality check *and* `TriggeredAcquisition.TryFillPairedChunk`, with a hard stop and a named `pairFault`. The **ordinary multi-channel branch**, which is the one almost every segmented run takes, pulled each channel with its own `_sources[ch].Generate(ChunkSize)` and enqueued `if (i < chunks[ch].Length)` — so a companion that returned fewer samples than the trigger channel had its missing indices **silently skipped**. Nothing substituted, nothing reported. Measured over eight chunks in which the companion returned 4000 and 3800 instead of 4096 twice: CH1's queue advances 32 768 samples and CH2's 32 376 — **CH2 is 392 samples (784 µs at 500 kS/s) behind**, and the lag is invisible downstream because `PushSegmentHistory` slices `QueueTail(queues[ch], segment.Samples.Length)`: the right **number** of samples from the wrong **moment**, filed under the trigger's own label (`"seg 3/8"`, `"edge CH1 · T+500 · 1000 smp"`). A cross-channel segmented measurement — the only reason to run two channels through one trigger — was reading a skew the instrument introduced itself. **Cured:** the trigger channel sets the count and every companion is filled to exactly that count through the **same** helper the paired path uses; a companion that cannot reach it **stops the run** and names the channel, the count it owed and the count it delivered. As a belt, `PushSegmentHistory` publishes a companion window only when its length **equals** the segment's, and a dropped one is named on the segment label — absent beats silently wrong. The collector's own laws (arming under `_triggerOptionsGate`, Stop keeping the in-flight segment, the drain pushing every segment) are untouched. Mirror: `tools/mirrors/mirror_r664_segmented_and_zone.py` (I1–I10) |
| Zone qualify / search marks | `ZoneQualifyCheck` etc. | 🟢 | 🔧 **CLOSED — R664.** | **A zone in volts, judged in divisions — R663's cursor defect in a second place.** `OnSearchMarkAll` handed `Transform(searchChannel, view)` to `ZoneTrigger.Qualifies(...)`, and `Transform` returns `(raw − position)/vdiv` — the channel's **divisions** — despite the comment beside it that said “display volts”. The bounds it was compared against came from two boxes the XAML labelled **“V (display)”**. So at the shipped 500 mV/div the shipped `0..10` zone really selected **0.000..5.000 V**; a `0.5..1.0 V` zone caught **0.250..0.500 V**; **the error factor *is* the rung**, spanning **×0.001 at 1 mV/div to ×5000 at 5 kV/div** across the 21-rung ladder — five million to one between the extremes of a knob that has no business in this calculation; and the **Y-position** knob shifted every bound too (2.0 div at 500 mV/div = 1.000 V of zone shift), so dragging a trace into view silently re-aimed the search. **Cured:** the zone judges `view` itself, which is already the coupled display volts every other consumer judges (`ApplyChannelFrontEnd` ran in place at capture time — the R260 law), so V/div and position no longer touch it; the XAML label reads **V**, and both tooltips name the fault. The bounds validator, the `ZoneWithinSegment` seam law (`incompleteZones`), `SearchEmptyWhy` and the `_lastWindowT0 + fire/fs` mark times are untouched. Mirror: same file (J1–J10) |
| ~~Proof bench (Load signal / Run check)~~ | ~~`ProofLoadButton`/`ProofCheckButton`~~ | — | ✅ **RETIRED (R255-b)** | ENF's ruling (said several times): the panel is a real-data surface — the synthetic 300 ms reference + 13-family golden table left the UI. Coverage kept in the console self-test (TriggerProofTests); pinned by static check #119 |
| Time/Div (in a triggered run) | `SdivSlider` | 🟢 **LIVE per capture (R255-b)** | 🔧 FIXED | Was: window frozen at Run; the knob only re-armed 400 ms after a drag-settle (Stop + full device re-open per change). Now the capture task recomputes pre/post from the cached knob before EVERY capture (RefreshTriggerWindow) — segmented alone still re-arms (its windows are fixed per collector) |
| Math's rolling time phase | — | — | 🔧 FIXED (BUG-016, R255-b) | The rolling math trace drew in its own time region (line 5 rode its OWN sample counter, which paused with every dropped prefix and re-zeroed on formula re-apply). Now: pending queues with absolute indices + AppendStreamAnchored — math draws ON the channels' grid; a lagging operand pairs next tick instead of dropping its partner's samples |

## 5. The Measure tab

| Option | Control | Live? | Status | Notes |
|---|---|---|---|---|
| Statistics panel (n/mean/min/max/sigma/RMS) | `StatsRows` | 🟢 live | 🔧 **RMS+mean drift — FIXED (R275/R636), VERIFIED R653** | **His report: "the longer time passes, the lower RMS reads (factor ~1e-4); mean too."** The since-start accumulators are `sum/count` — mathematically frozen on a stationary signal, and his own steady frequency rules out zero-dilution (a zero in the feed would mint crossings). Vpp CANNOT decay by construction (running min/max never forget). So the decay is either REAL source droop (the ENF board's synthesized output slowly settling) or an app effect the eye can't see. **The census now prints mean/RMS per second** (`meas=Vpp/avg/rms/freq/duty`) — and the discriminator is built in: rolling's meters are since-start, TRIGGER's are per-fresh-capture. If trigger's rms decays over minutes too → the source droops; if only rolling's does → the app. Next paste settles it **R653 — THE COMPLAINT WAS REPRODUCED AND THEN SHOWN CURED.** Under the OLD since-run-start record a 12%-drooping source reads RMS falling 5.5% while Vpp moves 0.00% — 'RMS and mean sag but Vpp is rock steady' is not an arithmetic bug, it is TWO MEASUREMENT LAWS in one panel (min/max LATCH, means AVERAGE), which is why a hunt for a 1e-4 factor could never end. Under the shipped law (rolling record = the VISIBLE WINDOW, R275; fallback is a RATE never a zero, R636) the same source reads RMS -11.1% and Vpp -11.0%: the pair agrees because both describe the span the operator is looking at. 5 laws + controls: `tools/mirrors/mirror_r653_single_and_stats.py`. |
| DMM readout + logging | `Dmm*` | 🟢 | 🔧 **FIXED R663** | **The engine was exact; the FACE printed two different kinds of number as one pair.** Vdc/Vac(true AC RMS)/Vrms/Vpp and the R5-1 median frequency re-derive exactly on a clean sine. But `f` (the median crossing interval) sat beside `edges N (R/s)` — the COUNTER's rate over the gate — with nothing to tell them apart, and they disagree *by construction*: on ONE 10 ms window of ONE unchanged 1 kHz tone the counter reads **900.0/s against the meter's 1000.000 Hz (a whole edge, 10 %)** purely from where the gate starts, and on a 2.5-cycle triggered window it swings **800…1200/s** while the meter holds still. The face now reads `f … Hz (median period)` and `edges N = R/s (edges over the gate — a count, not a period)`. Second cure: the gate label quoted the RAW cursor span even when the reading used a clamped slice (cursors `[-10 .. 0.001] s` over a 10 ms window ⇒ label `10.001000 s`, reading 1.01 ms) — it now names the **effective** gate, exactly like the statistics panel. Controls left alone: the meter reads the raw meter-window memo (never the drawn trace — the control that proves the cursor bug was local), the logger's six declared columns, one row per tick, a windowless row SKIPPED and said so, and `BumpMeterWindow()` before every logged row. 16 laws: `tools/mirrors/mirror_r663_dmm_deepmeasure.py`. |
| DeepMeasure | `DeepChannelCombo` etc. | 🟢 | 🔧 **FIXED R663** | **The refusal blamed the waveform for a hole in the data.** `SummarizeFiniteBlock` returns false on a single non-finite sample and both `Analyze` and `AnalyzeWithThresholds` return an empty result there — the engine's deliberate no-sewing law — so **one NaN in 100 000 samples of a clean 1 kHz tone turns 999 cycles into 0**, and the panel said *“no complete cycles (needs a repetitive waveform)”* while `NonFiniteSamples`/`ValidSamples`, already counted, were never printed. The empty branch now names the hole count and the policy. Controls verified and deliberately **not** touched: the integer-sample period (a steady 1000.4 Hz spreads f(stamp) 1000.0…1010.1 Hz — the sampling grid, not jitter — which is why the refined `~f` with its `(n/N)` coverage already sits beside it), the R65 seam skip plus the seam count on the panel, the `RowCap = 1000` table cap with its “showing first N of M”, the three-step data ladder (file → last triggered window → rolling ring) with its two clocks, and the worker + `_deepGeneration` guard. 16 laws: `tools/mirrors/mirror_r663_dmm_deepmeasure.py`. |
| Quick chips (Vpp per channel) | `QuickChip*` | 🟢 | ✅ | Agrees with the stats panel |
| A/B time cursors, C/D voltage cursors | `Cursors*` | 🟢 live | 🔧 **FIXED R663** | **The voltage cursors printed DIVISIONS and appended “ V”.** The chart draws `Transform(raw) = (raw − position)/vdiv` on a ±4 axis, so the value a cursor reads off the trace is a *division*; `FormatCursorVolts` just appended the unit. At the shipped **500 mV/div** default a 1.000 V sample read **“2.000 V”**; across the 21-rung ladder the factor spans **×0.0002 … ×1000**, and the Y-position knob moved the reading too (1.000 V at 2.0 div of position read 0.000 “V”). The same tab answered twice: statistics **Max 1.000000 V** beside cursor **2.000000 “V”**. And one C/D pair *cannot* be volts for two channels at once — a 2.0 div drag is 1.000 V at 500 mV/div and 4.000 V at 2 V/div. Cure: **A/B** per-channel readouts convert with `drawn × Vdiv + position` (round-trip **2.612e-16** relative over 21 rungs × 5 positions × 5 samples); **C/D and ΔV** print divisions (`F3 div`) with a per-enabled-channel `ΔV CH<n>` volts tail. Controls: `CursorMath.ValueAt` interpolation/endpoints/outside-null, the 40 %/60 % birth placement, and — **refuted** — the decimation hypothesis: `TryGetDrawnValueAt` reads the full-resolution mirror. 14 laws: `tools/mirrors/mirror_r663_cursors_and_gate.py`. |
| Measurements gated by A/B | `StatsGateText` | 🟢 | 🔧 **FIXED R663** | **The gate label named a span no measurement used.** A cursor pair that merely *overlaps* the window passes `TryGetGateSeconds` and is then silently clamped inside `GateWindow` — measured, cursors at `[-10 .. 0.001] s` over a 10 ms window printed **gate 10.001000 s** while the statistics beside it covered **0.001010 s (101 samples)**. The label now prints the intersection with the window and says *“(the effective gate — the cursors reach outside the window)”* when it differs. Controls: `GateWindow`'s ceil/floor-inclusive mapping (`[1.5..2.5] ms → (2,2)`, `[2..3] ms → (2,3)`, `[2.1..2.9] ms` **refused**), the no-cursor fallback to the whole window, and the single `MeterWindowCached` memo feeding the statistics, the gate label and the DMM. 14 laws: `tools/mirrors/mirror_r663_cursors_and_gate.py`. |
| Vpp trend (line 6) | `TrendButton` | 🟢 | 🔧 **FIXED R663** | **One trend point was one DRAIN TICK, so the frame rate moved the measurement.** At 125 ticks/s a 50 Hz tone gives 0.400 of a cycle per tick and the trend read **1.4153 of a true 2.0 Vpp (29.2 % low)**; the *same* signal at 48 ticks/s read **2.0000**. The ring also never reset — 512 points carried every earlier run in the window (4.10 s @125/s · 5.07 s @101/s · 10.67 s @48/s of history) — and the whole overlay returned early in TRIGGERED mode, where “one acquisition” is a physical event rather than a render tick. Cure: `ResetAcquisitionMeters()` on both run paths, one point per **capture** in triggered, and the guard flipped to `if (!_running && !_triggerMode) return;`. 14 laws: `tools/mirrors/mirror_r663_trend_histogram.py`. |
| Reference A (freeze/diff) | `RefAButton` | 🟢 | 🔧 **FIXED R663** | **Dead in Triggered mode — silently.** The store *and* the difference read `_deepBuffer`, the deep ring, which has exactly two feed sites (the rolling drain and the AUTO sweep) and is cleared at the start of every run. In triggered mode it is empty while `_deepWindow[ch]` holds the very window on screen, so the store took `n = 0 < 2`, **reset its own state and returned: the button did nothing and said nothing**. Both ends now follow the same ladder DeepMeasure and Zoom use, the nothing-to-freeze refusal is spoken, and a **shape guard** was added because a triggered window is anchored at its trigger, not at “now”: tail-aligning a 1000-sample reference against the next 950-sample capture of the *same unchanged* 1 kHz tone fabricates **2.000 V of “drift”** (the whole peak-to-peak — the shift is half a period). The R29 grid guard now also expires a rolling reference against a triggered window. 13 laws: `tools/mirrors/mirror_r663_refa_and_zoom.py`. |
| Histogram/acq stats | (internal) | 🟢 | 🔧 **FIXED R663** | **The strip's text and its histogram described different spans.** `_acqStats` (Welford, population σ) was built in the constructor and never reset, so a run's `n=`, mean and latched `[min..max]` carried every earlier run in the same window — a probe moved 1X→10X latched **both** scales into one min/max forever — and the text read `mean 3.660 ± 0.952 [1.0..4.0] n=4512` beside a histogram of 512 readings all at 1.0. The bars are also scale-free on both axes (a 0.0040 V wobble beside a 99.7 V swing renders 9 of 32 identical glyphs, and **12 of 32 populated bins draw as the empty glyph `▁`**). Cure: meters reset per run, the strip prints `n=… since Run` and the histogram prints `CH<n> … [lo..hi] last <k>`, so each number names its own span. `Histogram1D.Build` (bins over data min..max, top clamped into the last bin) and `BarsText` (share-of-peak) are unchanged — controls. 14 laws: `tools/mirrors/mirror_r663_trend_histogram.py`. |

## 6. History, mask, record, export

| Option | Control | Live? | Status | Notes |
|---|---|---|---|---|
| Capture history ring + load | `HistoryList` | 🟢 | 🔧 **FIXED R665** | **Four defects, and the worst one let a replay answer for a file.** A live start retires the file owner (`BeginLiveView` — from Run and from Single); **`LoadHistoryEntry` did not**, so with a `.enfcap` still open the screen showed the replayed capture while every owner-keyed consumer still answered about the FILE: **Export data** took `CollectExportChannels`' first branch (`!_running && _loadedCapture != null`) and wrote **the whole file** to disk, labelled `file (payload checksum verified when loaded) <name>`; **Mark all** computed its seams from the file's gap table against the replayed window; Deep measure and Go kept indexing the file. The replay is a new data owner and takes the screen like one now. **The ring's two App-side sidecars were unbounded:** `HistoryStore` caps itself twice over (100 captures AND a 2 GiB payload budget, evicting the oldest and counting the drops), but `_historyChannelMap` and `_historyTriggerOffsets` are keyed by entry id and nothing removed the key of an evicted entry — **99,900 dead rows in each after 100,000 captures**, the exact unbounded axis the ring exists to close. Ids are never reused, so no replay ever read a wrong map; the cost was pure growth. **The list was torn down once per capture:** `RefreshHistoryList` runs after every completed capture (triggered, segmented, single) and cleared and rebuilt up to 100 rows each time — with the History tab open at 10 captures/s that is **3,600,000 rows an hour** and, worse, **the operator's selection discarded 36,000 times**, so an entry could not be held long enough to press Load. The rebuild now happens only when the ring's own identity (`TotalAdded`/`DroppedCount`/`Count`) moves, and the selected id survives the rebuilds that do happen (guarded so the restore is not replayed as a click). **And the replay invented provenance:** `-1` is the session container's own *no trigger* sentinel — `OnSaveSession` writes it, the reader hands it back — and `LoadHistoryEntry` flattened it into `Triggered = true` with index `-1`, which `DisplayTriggered` clamps to 0. Everything that says *t=0 is the trigger point* (the mask's R256 origin note, the cursors, the frozen record's pre-trigger) was then asserting a trigger the stored capture had explicitly denied. Laws: `tools/mirrors/mirror_r665_history_mask_go.py`. |
| Mask test (build from lib, actions stop/save/log) | `Mask*` | 🟢 | 🔧 **FIXED R665** | **The mask was judged in DIVISIONS while every number around it says VOLTS — R664's zone bug, one panel over.** `DrawMask` handed `Transform(ch, window)` to `WaveformMask.Evaluate`, and `Transform` returns `(raw − position)/Vdiv`, the channel's divisions, under a comment that claimed *display units*. The segment editor's min/max are volts, `MaskLibrary.SineMask/TriangleMask/SquareMask` build them from an amplitude in volts, and the FAIL line prints the offending sample with a ` V` suffix. So a **±1 mask really tested ±0.500 V at 500 mV/div** and ±2.00 V at 2 V/div — the error factor is the V/div rung itself (×0.001…×5000 over the 21-rung ladder) — and the **Y-position knob, which touches no sample, slid the whole pass band** (at +1.5 V and 500 mV/div the lower edge moved from −0.500 V to +1.000 V). **The cure has two halves, and shipping only the first would have been worse than the bug:** the verdict now judges `window`, the coupled display volts every other consumer judges (R260, in place at capture), and the drawn band is converted the *other* way — volts → divisions through the mask channel's own `VdivOf`/`PositionOf`, exactly like R664's trigger-level marker — so it lands where those volts really are. Because the band's position now depends on two knobs, the overlay's cache signature carries them (it was keyed on the segment TEXT alone, which would have frozen the band in place while the trace moved) and `RedrawTriggeredVertical` refreshes it with the trace. The verdict is deliberately **not** recomputed there: after this round it no longer depends on V/div or position at all. The mask-fail auto-save's docstring also stopped calling its samples RAW — they are the front-ended volts the verdict judged, which is the property that file needs. Laws: `tools/mirrors/mirror_r665_history_mask_go.py`. |
| Recorder (channel, disk) | `RecordButton` etc. | 🟢 live | 🟢 | Writes the ACQUIRED volts, pre-transform; ceiling-safe |
| Export data / save-load session / open .enfcap / reference file | `ExportButton` etc. | — | 🔧 **FIXED R665** | **The export path itself is sound — worker, generation guard, honest WAV normalization, refusals that name their reason — and the fault was upstream of it, in who owns the screen.** `CollectExportChannels`' first branch is keyed on `!_running && _loadedCapture != null`, which is correct for a file but was reachable while a **history replay** was on the glass (see the history row): the operator exported the whole opened file, labelled as the file, instead of the capture in front of them. Fixed at the owner, not at the export: `LoadHistoryEntry` now calls `BeginLiveView()` like the two live starts do, so the first branch is only reached when the file really is the owner. **Audited and left alone, with reasons:** the session container carries all six zone keys and `trig.hyst`, so R665's own work round-trips; `OnOpenCapture` keeps the previous owner until the new preview has actually been read and restores it on failure; the reference reader is already a cancellable worker with a generation guard and states its sparse/full-rate and trigger-alignment limits in the hint. Laws: `tools/mirrors/mirror_r665_history_mask_go.py`. |
| Go-to-sample | `GoSampleBox` | 🟢 | 🔧 **FIXED R665** | **It clamped in silence and ignored Enter.** An index outside the recording was moved to the nearest legal window with no word of it — type `5,000,000` on a 1,000,000-sample file and the scope answers about sample **999,998** as though it had obeyed; the only trace was that the resulting `Go: samples [a .. b)` line held different numbers from the ones just typed, which reads as confirmation. A request outside the recording is an answer about a *different part of the file*, so the hint now names the clamp. And the box carried **no key handling at all**: typing an index and pressing Enter did nothing whatsoever — no jump, no refusal, no hint. Enter routes to the same handler the Go button uses, so there is still exactly one Go path. Laws: `tools/mirrors/mirror_r665_history_mask_go.py`. |
| Zoom (A-B window) | `ZoomButton`/`ScopeZoomChart` | 🟢 live | 🔧 **FIXED R663** | **Zoom A–B did not use A–B in Triggered mode.** R261 made the panel *show* data there (file → triggered window → rolling ring), but the window picker rides `_cursorOffsetA/B`, and `_cursorOffsetsValid` becomes true in exactly one place — inside `SlideRollingCursors`, which returns immediately when `_triggerMode` is set. So the zoom silently drew the centred eighth: cursors asking for samples **[200..300]** of a 1000-sample window got **[438..562] — zero samples in common**, with nothing on the panel saying the cursors had been ignored. A triggered window has absolute times, so the cursors now map onto it through the **same `GateWindow` the statistics and the DMM read** (one gate law, three panels), and a pair that misses the window falls back to the centred view **and says so** in the trace notice. The rolling arm is untouched (control), the clamp still yields the intersection rather than reading outside the data, and the live zoom is still drawn at full rate. 13 laws: `tools/mirrors/mirror_r663_refa_and_zoom.py`. |

## 7. What stops a live run today (the continuity ledger)

| Control | Behavior | Law |
|---|---|---|
| CH1/CH2 enable | **LIVE (display-only)** — 🔧 fixed this round | the channel keeps streaming/measuring; renegotiated at next Run |
| Rate, Mode, ADC sample time (the trigger tab left this list in R259) | `ConfigChanged()` → Stop("press Run") | ⏸ by design for Rate/Mode/ADC-sample-time (device renegotiation) — and **nothing else stops a run**. 🔧 **R652: the trigger-settings debt recorded here is CLOSED (R259 cured it; the line was stale).** A trigger change while running is applied live in Triggered and is a no-op in Rolling; neither path reaches the Stop. Witness: `tools/mirrors/mirror_r652_option_audit_stale.py` |
| Memory depth, timebase, V/div, position, coupling/probe/BW/invert/skew, acquire mode, sinc, display mode, cursors, math | live | ✅ |

## 8. Confirmed-benign observations from his logs

- The two ~1.9-2.1 s startup UI freezes — known, recurring, the splash/lock question is STILL open.
- 1 garbage datagram per session — known, harmless (accounted).
- `smax` spikes ~190-206 ms twice in a 190 s run (t=66, t=135) — serial-side stalls the wire absorbed (0 gaps, 0 drops).
- 1ch rolling tick ≈ 3 ms vs 2ch ≈ 8 ms — the render cost tracks the live channel count (his 1ch run: fps 64-95).

## 9. THE OPEN INVESTIGATION — Rolling vs Triggered (his discovery)

**His report:** trigger mode performs much better (even at 100k, where rolling read 15-30 fps), and the numbers look right; math works there; "our rolling mode seems buggy and trigger mode solved it."

**What the code says (hypotheses to be measured, not truths):**
1. **Work-per-second:** rolling drains + appends EVERY tick (~125/s) through the slice law; triggered pulls ONE window per trigger event (pacing `Sleep(40)` → ≤25 captures/s) and redraws statically. At 100 kS/s rolling's exact path may draw more points per frame than trigger's decimated static frames — consistent with the R251e render-density law applying per-append in rolling but per-frame (ScopeMaxPointsPerRender) in triggered.
2. **Measurement semantics:** rolling's stats are since-run-start (converged, steady — his 28.8%/29.5% readings); triggered's stats are the LAST CAPTURE's window (a 50 ms window holds 2.5 cycles of 50 Hz → duty wobbles per capture — his "CH1 duty variable"; a 100 Hz CH2 with ~5 cycles reads steadier). Both are honest; they answer different questions. Real scopes measure the record — the wobble is the short record, not a bug.
3. **Display stability:** triggered frames are phase-aligned to the edge (the trace stands still — "looks logical and correct"); rolling scrolls by design.

**The instruments shipped this round:** the census now runs in BOTH modes with `mode=roll|trg`, `trg=N/s` captures, and `meas=` carrying mean/RMS. **The deciding test:** same signal, 30 s rolling at 100k + 30 s triggered at 100k, paste both — g50/g95/upd/rnd/trg decide hypothesis 1 with numbers, and the meas= curves decide the duty-wobble explanation.

## 9-b. R663's bench card — the eight rows are CODE-fixed, not bench-confirmed

The eight Measure/Zoom rows above moved from 🔲 to 🔧 on **executable evidence only**: four mirrors
(`mirror_r663_trend_histogram.py` 14 · `mirror_r663_cursors_and_gate.py` 14 ·
`mirror_r663_dmm_deepmeasure.py` 16 · `mirror_r663_refa_and_zoom.py` 13), all four wired into the
static battery. **No .NET exists in the agent sandbox, so not one line of this round's C# has been
compiled**, and nothing here has been seen on a scope. What a bench run must confirm, in order:

| # | Do this | The row it confirms | What proves it |
|---|---|---|---|
| 1 | Rolling run, a 1 V amplitude tone, **500 mV/div**: drop C and D two divisions apart and read the panel | cursors | ΔV must print `2.000 div` **and** a per-channel `ΔV CH1 1.000 V` tail — the old build printed `2.000 V` |
| 2 | Same run: move the Y **position** knob with A/B parked on the trace | cursors | the A/B per-channel volts must **not** move with the knob |
| 3 | Drag A far left of the window (or Stop, change s/div, Run) and read the gate line | gated measurements · DMM | the label must carry `(the effective gate — the cursors reach outside the window)` and the numbers must match the clipped span |
| 4 | Rolling run, then press **Run** again: watch the strip | histogram/acq stats | `n=` must restart from the new run (`… since Run`), and the latched `[min..max]` must forget the previous probe setting |
| 5 | The same signal at two different frame rates (change s/div so the drain tick rate moves) | Vpp trend | the trend's level must **not** move with the frame rate — this is the 29.2 % error the mirror measured |
| 6 | Switch to **Triggered**, capture, then press **Ref A** | Reference A | the button must latch to `Ref A ✓` and line 6 must show the frozen window; if nothing is captured yet it must *say* “nothing to freeze yet”, never fall silent |
| 7 | Triggered + cursors on + **Zoom A–B** | Zoom | the zoom must show the span **between the cursors**, and a pair that misses the window must print the no-overlap notice |
| 8 | Feed a dropout (unplug/reconnect briefly), then press **DeepMeasure** | DeepMeasure | the refusal must name the non-finite sample count, not blame the waveform |
| 9 | DMM panel on any steady tone | DMM | `f … Hz (median period)` and `edges N = R/s (edges over the gate — a count, not a period)` must both be visible; the two numbers disagreeing is now *expected* and labelled |

Until a log comes back, every one of these rows is **fixed in code and unconfirmed on hardware**.

## 9-c. R664's bench card — the ten rows are CODE-fixed, not bench-confirmed

The ten rows above (the top of this document: the acquisition bar's **Average count**,
**Auto-scale Y**, **AUTOSET** and **Dock**, the Channels tab's **Vertical position**, MATH's
**Filter presets**, and the Trigger tab's **Source/level**, **Coupling/reject**, **Segmented**
and **Zone qualify**) moved from 🔲 to 🔧 on **executable evidence only**: five mirrors
(`mirror_r664_average_and_autoscale.py` 24 · `mirror_r664_autoset_and_dock.py` 26 ·
`mirror_r664_position_and_filters.py` 24 · `mirror_r664_autosweep_and_coupling.py` 27 ·
`mirror_r664_segmented_and_zone.py` 20), all five wired into the static battery. **No .NET
exists in the agent sandbox, so not one line of this round's C# has been compiled**, and nothing
here has been seen on a scope. What a bench run must confirm, in order:

| # | Do this | The row it confirms | What proves it |
|---|---|---|---|
| 1 | Rolling run at **100 kS/s**, a 1 V 1 kHz tone, Detect = **Average**, N = **64**: read Vpp on the measurement panel, then set Detect = Sample and read it again | Average count | the Average reading must be about **0.45** of the Sample reading (the mirror's 0.4454), and the hint line must print the corner as a number — about **505 Hz** |
| 2 | With that running, type `128` into the N box one character at a time and watch the trace | Average count | the trace must settle **once**, not three times — N must not walk 2 → 12 → 128; then clear the box and confirm the hint *names* the refusal instead of silently using 16 |
| 3 | Tick **Auto-scale Y**, then sweep V/div from 500 mV/div to 2 V/div | Auto-scale Y | the trace must not change size, the notice under it must say the graticule is suspended, and un-ticking it must restore an 8-division ruler. Tick it again with the run **stopped** — it must apply immediately, not at the next Run |
| 4 | Feed a **2.1 V DC** on CH1 at 500 mV/div, position 0, and press **AUTOSET** | AUTOSET | the trace must be brought on screen — the old build answered “every trace is already on screen and readable” for a trace at 4.20 divisions |
| 5 | Feed **10 mVpp of ripple on a +1.5 V rail**, press AUTOSET | AUTOSET | the hint must not claim “rescaled into readability”; it must name the achieved span (≈0.02 div) and point at AC coupling |
| 6 | Dock the options panel **Right**, drag it to 400 px wide, then dock it **Top** | Dock | the top panel must open at its own height (≈190 px), not 400 px tall; drag it, re-dock Right, and the width must come back |
| 7 | Save a session with the panel docked **Bottom**, closed, on the Trigger tab; restart and open it | Dock | side, size, open state and tab must all come back |
| 8 | **Triggered** mode, capture once, press **Stop**, then move V/div and Pos Y | Vertical position | the trace must move with the knob (the old build moved only the readout). Repeat after a **Single** — the same must hold |
| 9 | Rolling run, Filter preset **Low-pass**, param `16`, on a 1 kHz tone at 500 kS/s | Filter presets | the math trace must be a small, steady ≈16 mV sine — **not** a 125 Hz sawtooth swinging to the input's full amplitude. Switch to Triggered and back: the two must now look the same |
| 10 | **Triggered (auto)** with no trigger crossing (free-run), then press **DeepMeasure**, **Ref A** and **Mark all** | Source channel | all three must describe the trace on the screen; the old build described the last real trigger window, or refused |
| 11 | Set the trigger **level to 2.5 V** on a channel at 500 mV/div | Source channel | the level marker must either appear on the graticule or the notice must say it is at 5.0 div, **off** the ±4 div screen |
| 12 | Trigger type **Pulse**: look at the Coupling combo | Coupling / reject | it must be **disabled**, with a tooltip pointing at the Hysteresis box |
| 13 | Trigger type **Edge**, Coupling **Noise rej** with `0.05` in the box, then switch to **HF rej** | Coupling / reject | the box must re-seed to the remembered sample count (`2`) and the trigger update must **not** be refused; the unit tooltip must print the width in time at the current rate |
| 14 | **Segmented** run, 8 segments, two channels, with a source that can under-deliver on CH2 | Segmented | either every segment carries both channels in step, or the run stops and **names** the channel and the counts — never a silently skewed pair |
| 15 | Search + **zone-qualify**, bounds `0.5 .. 1.0`, on a 1 V tone at 500 mV/div; then change V/div and the Y position | Zone qualify | the marks must not move — the zone is volts now, not divisions |

Until a log comes back, every one of these rows is **fixed in code and unconfirmed on hardware**.

## 9-d. R665's bench card — the search, history, mask and Go rows

R665 closed the **last four 🔲 rows of this document** (Capture history, Mask test, Export/session/
`.enfcap`/reference, Go-to-sample) and, in the owner's book, the whole of **`B12`** — its four
remaining asks were *domain کامل، پاک‌کردن هدفمند، worker و hysteresis*, and all four were code-side.
Evidence is executable only: `mirror_r665_search_integrity.py` (50 laws) and
`mirror_r665_history_mask_go.py` (46 laws), both registered in the battery (**618 checks**).
No C# was compiled — this sandbox has no .NET.

| # | Bench step | Row | What a PASS looks like |
|---|---|---|---|
| 1 | Feed a bouncing edge (a real relay or a switch into 1 kΩ). Set the family to **edge**, hysteresis **0**, press Single, then **Mark all** | B12 hysteresis | the marks and the single trigger disagree — several ▲ on one physical edge. This is the **before** picture; capture it |
| 2 | Same capture, type hysteresis **0.200 V**, press **Mark all** again | B12 hysteresis | **one** ▲ on that edge, on the settled crossing — the same answer Run gives |
| 3 | Repeat step 2 with the probe set to **10X** | B12 hysteresis (the unit trap) | the band must still debounce. If 10X needs a 2.00 V band to work, the raw/display conversion came back |
| 4 | Change the hysteresis box between two Mark-alls on a **large file** | B12 / R22 cache | the second search must re-scan, not serve the first one's hit |
| 5 | Single at 5 M depth, then turn s/div **in** until the drawn window is a tenth of the record. Press **Mark all** | B12 domain | the status names the **whole record** and reports how many fires fell outside the viewport; widening s/div reveals them at the stated times |
| 6 | Press **Mark all** on a 5 M record and immediately drag a window / turn a knob | B12 worker | the UI stays responsive during the scan; the status reads `scanning N sample(s)…` first |
| 7 | Start a 5 M Mark-all, then change the trigger family **while it runs** | B12 worker + clearing | no marks from the superseded scan ever appear |
| 8 | With marks on screen, change family / level / edge / hysteresis / any zone box | B12 targeted clearing | marks clear and the status says the settings changed. Re-select the **same** family: marks must **stay** |
| 9 | Open a `.enfcap`, then load a **history** entry, then press **Export data** | History / Export | the exported file is the **replayed capture**, and the source string does not name the `.enfcap` |
| 10 | Same state, press **Mark all** | History / search | no file-seam notice appears for a window that did not come from the file |
| 11 | Open the History tab during a live triggered run at ~10 captures/s and select an entry | History list | the selection **holds** across incoming captures |
| 12 | Save a session containing a capture with no trigger, re-open it, load that entry | History provenance | the status says `no trigger recorded (t=0 is the window start)`; the mask's `t=0 is the trigger point` line does not appear for it |
| 13 | Build a mask from the library at amplitude **1.0 V**, run it at 500 mV/div, then switch to 2 V/div | Mask test | the verdict (PASS/FAIL counts) is **identical** at both rungs, and the drawn band stays on the same volts of the trace |
| 14 | With the mask on, move the **Y position** knob | Mask test | the verdict does not change; the band moves with the trace, not against it |
| 15 | Type an index past the end of an open recording and press **Enter** | Go-to-sample | it jumps (Enter works) **and** the hint names the clamp with both numbers |

Until a log comes back, every one of these rows is **fixed in code and unconfirmed on hardware**.

## 9-e. R666's bench card — ten BOOK rows, none of them from this document

R666 closed no row of this audit: **every 🔲 here was already closed by R665.** Its ten rows come
from the owner's book — `MS-01`, `MS-02`, `MS-04`, `MM-08`, `SL-05`, `SL-13`, `SL-15`, `SL-22`,
`A-PC-03`, `A-PC-04` — and stream 1 contributed nothing at all, because **all twelve of its open
rows need a bench or the board** (`F1 F9 F10 F11 B2 B5 B8 B9 B10 B11 B13 X1`). Evidence is
executable only: `mirror_r666_mso_math.py` (53 laws), `mirror_r666_signal_lab.py` (70 laws) and
`mirror_r666_la_pass_and_pool.py` (65 laws), all three registered in the battery (**621 checks**),
each carrying an independent numpy reference. **No C# was compiled — this sandbox has no .NET**, so
every row below is "right in the code, unconfirmed on hardware" until these steps are run.

| # | Bench step | Row | What a PASS looks like |
|---|---|---|---|
| 1 | Open Mixed Signal with a 500 k-sample record and a math card running the canceller. Nudge the trace's Y position, change its colour, toggle its visibility | MS-01 | the picture restyles **instantly** and the card's numbers do not change. Before: a visible stall and a re-demodulation per nudge |
| 2 | While a math card is computing, change a parameter twice quickly | MS-01 | the window stays responsive and only the **last** result is drawn; no flicker of an older answer |
| 3 | Point a math card at an empty/absent slot | MS-02 | the card **refuses by name**. It must never show 0 V or logic-low as if measured |
| 4 | Feed two slots with different lengths/rates and read the card's note | MS-02 | the note states the source length, the target grid, "nearest sample", "no anti-alias filter" and the ≤1-sample timing error |
| 5 | Run Cancel-Ref on a **short** record (a few hundred samples) with a long tap count | MS-04 | it either fits only the valid span or refuses outright — it must not report a confident result built from held edges |
| 6 | Run Cancel-Ref with a 1 mV coupled signal and a large DC offset | MS-04 | the solve stays conditioned; compare the recovered taps against a known injected delay |
| 7 | Read the Cancel-Ref label after any run | MS-04 | it names the peak tap and weight, the ±20-sample span **in µs at the current rate**, the fit span and the edge-hold policy |
| 8 | Open the Measurement Suite on a live source and drag the window while the suite updates | MM-08 | the UI stays responsive; the status reports any dropped (superseded) passes rather than hiding them |
| 9 | Plan a DAC tone at f/fs = 0.25 (4 samples per cycle) and measure the pin amplitude on a scope | SL-05 | the measured level is ≈0.91 dB below the table's own amplitude, exactly as the plan now predicts |
| 10 | Same plan: look for the first image at fs−f on a spectrum analyser | SL-05 | it is present at ≈−10.5 dB — the plan says so; the board does not remove it |
| 11 | Grow the table length for resolution and watch the stated ceiling | SL-05 | `MaxInSpecFoutHz` falls as S grows: one constraint, not two |
| 12 | Start live play, then stall the app (drag the window, open a dialog) for ~50 ms at 192 kS/s | SL-13 | the stop report shows a non-zero **pacing debt** and the underrun count; nothing is silently zero-padded |
| 13 | Play a long stream and press Stop | SL-13 | the accounting line balances: generated = drained + dropped + queued |
| 14 | Measure a 16-APSK stream that sits mostly on the **inner ring** | SL-15 | EVM reads ≈2.8× higher than the old build on the same data, and MER = −20·log10(EVM) to the digit |
| 15 | Compare EVM/MER on plain QPSK against the old build | SL-15 | **identical numbers** — PSK's reference power is n either way |
| 16 | Build a spectrum with 100 lines on a 1 M-sample table | SL-22 | the window stays responsive; the previously loaded table stays on screen until the new one is ready |
| 17 | Press Build twice in a row, changing a line between | SL-22 | only the second table is loaded |
| 18 | Decode a frozen record with more than 4,096 windows, pressing Decode repeatedly | A-PC-03 | each pass reports the sweep position and the undecoded remainder **falls**; the whole record is eventually decoded |
| 19 | Decode a 5 MS/s live stream and interact with the window during the pass | A-PC-03 | the UI stays responsive; superseded passes are counted in the summary |
| 20 | Run live view for a minute and watch the status line's pool ledger (and a GC profiler if available) | A-PC-04 | reuse approaches 100 %, allocations stay flat, and gen-2 collections during live view drop sharply |

## 9-f. R667's bench card — ten more BOOK rows, and stream 1 finally moved

R667 closed no row of this audit either; its ten come from the owner's book — `B5`, `B10`,
`MS-03`, `MM-02`, `MM-09`, `MM-11`, `B05`, `A-PC-01`, `A-PC-10`, `B20`. **The R666 card above
claimed all twelve open stream-1 rows need a bench. That was wrong about two of them**: `B5` and
`B10` asked for a code audit, and both are now closed by static law and controlled mirrors
(stream 1: 12/12 → **14/10**). Evidence is executable only: `mirror_r667_discard_ledger.py` (20
laws), `mirror_r667_measure_honesty.py` (40), `mirror_r667_write_pump.py` (44) and
`mirror_r667_fallback_paths.py` (37) — **141 laws**, all registered in the battery (**625
checks**), each with an independent numpy or model reference, and **14/14 revert controls caught**.
**No C# was compiled — this sandbox still has no .NET**, so every step below is the difference
between "right in the code" and "confirmed on the instrument".

| # | Step | Row | Pass condition |
|---|------|-----|----------------|
| 1 | Record 60 s at the highest rate the box sustains, onto the SLOWEST disk available (a USB stick is ideal) | B5 | the status line shows `rec queue` rising and falling; **zero** samples refused, and the acquisition thread never stalls the UI |
| 2 | Repeat step 1 while copying a large file onto the same disk | B5 | `DISK BEHIND` appears with a sample count, and every refused sample is in the capture's gap ledger — totals must agree exactly |
| 3 | Record to a disk that fills mid-recording | B5 | `WRITER FAULTED` on the status line, the exception reaches the producer, the file finalizes as an interrupted prefix |
| 4 | Record the same synthetic stream twice, once with the pump and once with it bypassed, and compare the payloads | B5 | byte-identical past the reserved header; `RecorderWritePumpTests` proves this in the Core suite, the bench proves it on the real path |
| 5 | Segment-roll a long recording (S7-03 path) while the queue is non-empty | B5 | the old segment closes only after its pump drains; no sample crosses from one segment file into the next |
| 6 | Stop a recording while `rec queue` is large | B5 | the finalize sentence carries the drain note; the stop takes at most 5 s and the file is complete, not truncated |
| 7 | Leave the FFT analyzer live for 10 minutes on a 65536-point block, with a GC profiler attached | B10 | gen-2 collections flat; the two pooled frame buffers allocate once and never again |
| 8 | Start an analysis on a 262144-point block and close the window before it finishes | B10 | no exception, nothing drawn, and `FFT live stop … superseded=1` in the log |
| 9 | Click Analyze repeatedly during live capture | B10 | one analysis at a time; superseded count stays 0 (the guard is for the window, not for clicking) |
| 10 | Two equal-amplitude tones inside one MSO peel search band | MS-03 | the lock prints **AMBIGUOUS** with the competitor margin in dB, and nothing downstream treats the frequency as certain |
| 11 | A tone just outside the coarse stage's chosen span | MS-03 | **PINNED TO SPAN EDGE**, never a confident clamp |
| 12 | A pulse with 20 % overshoot and 20 % undershoot, then the same pulse at 6 dB SNR | MM-02 | the dwell fraction is reported in both cases; the gate does not widen with the noise, and the refusal names its gate |
| 13 | A 12-bit record of a slow triangle with converter dither | MM-11 | the default (gate 0) reproduces the old count exactly; the App's retry at 2 × jitter reports the gate it used and how many turns it absorbed |
| 14 | A square wave at 10 MS/s with a 100–200 ns edge | MM-09 | `tr`/`tf` appear beside the duty cell with an `n` count and the `ref` marker, and agree with the Measurement suite's IEEE-181 figure to within the stated difference |
| 15 | A DC level on the same channel | MM-09 | **nothing** is printed — no `0 s`, no dash with a number behind it |
| 16 | Live logic capture with the board deliberately overrunning | B05 | every seam in the export carries a measured sample count, and the sum matches `board reported N dropped` |
| 17 | Attach the host to a logic push stream that is already running | A-PC-01 | `PUSH ORIGIN UNVERIFIED` on the status line, with the adopted sequence named as a lower bound |
| 18 | A sid-0 datagram source (legacy firmware path) | A-PC-01 | `UntrackedSequenceDatagrams` climbs beside `DataDatagrams`; neither replay nor hole is silently absorbed |
| 19 | Decode a 12 M-sample SPI capture with MOSI and MISO both mapped | A-PC-10 | the first 65,536 words per lane are listed, the omission is declared with its count, and the UI stays responsive |
| 20 | A CS-framed transfer longer than one decode window | A-PC-10 | the transaction count ADDS across windows while the longest-chunk figure is the MAXIMUM, not a sum |
| 21 | Dispose a command batch twice (a test build, deliberately) | B20 | the wire keeps serving; `RefusedDoubleReleases` is 1; nothing deadlocks |
| 22 | Leak a command batch and then issue any command | B20 | the caller gets a `TimeoutException` naming the holding thread after 120 s, and the queue behind it recovers |

### 9-g. R668's bench, and the one thing a mirror cannot do

R668 closed ten rows against independent models and 33 controlled
reverts. Every one of those laws is about the SHAPE of a claim, and a
shape can be proved without hardware. What cannot be proved here is
that the instrument, on a bench, behaves the way the shape says. These
are the steps that would settle it. Nothing below has been run.

A note on what R668 is NOT claiming, because the distinction is the
whole point of the round: the mirrors show that the product now
WITHHOLDS a skew it cannot license, and that the floor it prints is
arithmetically right for the alignment it was handed. They do not show
that the alignment handed in is TRUE. Only steps 1-4 can do that, and
until they run, `SameAcquisition` on a real capture is an assertion by
whoever wrote the call site.

| # | Setup | Row | What must be observed |
|---|-------|-----|------------------------|
| 1 | One generator feeding CH1 and a logic lane through a matched-length pair, 10 MS/s | MS-10 | the suite prints `Δt WITHHELD` or a value with `±100 ns` beside it — never a bare nanosecond figure, and never a phase to 0.01° |
| 2 | The same pair, with a deliberate 500 ns cable delay on the lane | MS-10 | the reported delay moves by 500 ns ± the stated floor, and the floor does not move |
| 3 | The same pair, delay reduced to 50 ns (half the floor) | MS-10 | the reading is withheld as `BELOW FLOOR`, not printed as 50 ns |
| 4 | A multiplexed front end sampling CH1 and CH2 in turn | MS-10 | the inter-channel offset is at most one sample period — the number the floor was derived from. If it is larger, the floor is too small and this round was wrong |
| 5 | A strobe lane LEADING its analog response by 1 µs at 1 kHz | MS-12 | the mean delay reads −1.00 µs. Under the old rule it read +999 µs; this is the single most visible before/after on the bench |
| 6 | The same, with the lead swept from −0.4 T to +0.4 T | MS-12 | the reported delay is continuous and monotone through zero, with no jump of one period anywhere |
| 7 | A digital edge before the first analog rise in the record | MS-12 | `UnpairedDigitalEdges` is 1 and the matched count excludes it — the old code dropped it from its own denominator |
| 8 | Two channels from one trigger, phase swept past 180° | MM-07 | the skew keeps its sign through the wrap, and `SkewAmbiguityPeriodSeconds` is printed whenever the phase came from a wrapped estimate |
| 9 | The same, with the true skew set to 1.25 reference periods | MM-07 | the window reads 0.25 periods AND declares the modulo. A reading of 1.25 would mean the ambiguity is being resolved by something — find out what, because nothing in the data can do it |
| 10 | Measurement Suite, reference = live tap, long match test passing | MM-12 | the evidence line says shared clock, names the missing per-channel trigger timestamp, and does NOT change when the reference combo box order is changed |
| 11 | The same, reference = file | MM-12 | the claim degrades to Unknown and the skew is withheld |
| 12 | The same, reference = synthetic with a known offset | MM-12 | the suite recovers the offset the window itself authored — the one end-to-end check of this mechanism that needs no external reference |
| 13 | A clean 100 MHz clock into the eye/jitter window at 1 GS/s | MM-03 | the TIE rms is at or below its own floor and the window says so; the corrected figure is 0.000 ps, not a small positive number |
| 14 | The same clock with 5 ps of injected jitter | MM-03 | the corrected figure lands within a quarter of 5 ps, and the floor does not move |
| 15 | The same clock with the vertical range widened 4× (coarser LSB, lower slew in code units) | MM-03 | the FLOOR rises and the corrected jitter does not — this is the test that separates the instrument from the signal |
| 16 | A clock with 40 ps of deterministic (bimodal) jitter | MM-03 | the histogram shows two humps and the window names it; the rms alone will not distinguish this from a single Gaussian of the same width |
| 17 | MSO math: `M1 = dCH1/dt`, then `M2 = M1 + CH2` | MS-08 | `M2` renders as a refusal, not as `[A]` with a span, an RMS and a mean |
| 18 | MSO math: `M1 = dCH1/dt`, then `M2 = ∫M1 dt` | MS-08 | `M2` renders in volts — the algebra composes back, which a per-operator label lookup cannot do |
| 19 | AM, fc = 490 kHz, fm = 20 kHz, depth 0.8, DAC at 1 MS/s | SL-06 | the Signal Lab refuses or warns by name that the 510 kHz sideband folds onto the 490 kHz carrier, and a scope on the output measures an envelope depth near 0.29, not 0.80 |
| 20 | The same recipe, DAC at 10 MS/s | SL-06 | no warning, and the measured depth is 0.80 |
| 21 | The same recipe at 1 MS/s, measuring true output rms | SL-06 | the meter reads ≈1.03, not the 0.81 the recipe-only guard computes. **If the bench disagrees with this number, the fold model is wrong and SL-06 must reopen** |
| 22 | Logic push at 2 MS/s × 16 lanes with a 64 KiB block size | A-PC-05 | the queue stops at the 64 MiB byte budget, `LogicPushByteBudgetRefusals` climbs, and the process RSS does not approach a gigabyte |
| 23 | The same at a few hundred bytes per block | A-PC-05 | the item cap fires first and the byte-budget counter stays at zero — the two bounds must be seen to bind in different regimes |
| 24 | Stall the consumer 40 ms mid-capture, then let it catch up | A-PC-08 | one seam is declared, the capture CONTINUES, `LogicPushResumedGaps` is 1, and the first event after the seam is marked an unverified origin |
| 25 | Stall it forty times in one run | A-PC-08 | forty seams, forty resumptions, and the episode counts in the messages differ from the run total |
| 26 | Configure an SPI plan in Digital Output, then open the Logic Analyzer at 4× the bit clock | A-PC-11 | the LA status line carries `CAPTURE RATE BELOW THE OUTPUT PLAN` with `4.0×` in it |
| 27 | Raise the LA capture rate to 10× | A-PC-11 | the line disappears entirely — a diagnostic that persists when nothing is wrong is the failure mode this row was closed to avoid |
| 28 | Close the Digital Output window, or switch its plan to non-SPI | A-PC-11 | the offer is WITHDRAWN and the LA stops reporting against it; a stale offer outliving its producer would be worse than no offer |


### 9-h. R669's bench: eight disagreements and two silences

R669 closed ten rows against 146 laws and 35 controlled reverts. Eight
of the ten share one shape — a quantity that was right in one window
and wrong in another — and for that shape a mirror is unusually
strong, because it can run BOTH paths over the same input and print
the difference as a number. What it cannot do is decide which path
the hardware agrees with. The other two rows, `B9` and `F9`, are the
opposite case: they are about what the product says when nothing goes
wrong, and nothing going wrong is exactly the condition this sandbox
cannot arrange.

A note on what R669 is NOT claiming. For `B8` the mirror proves that
one raw band cannot be correct for two channels at different probe
attenuations, and that the detector now receives a band per channel.
It does not prove that 0.200 V is the right band for any real probe,
or that the front end's own noise sits under it. For `SL-21` the DFT
is computed on the engine's arithmetic, not on the engine's output
through a sound card. For `B16` the pixel thresholds are the ones the
drawing code already used; whether 7.5 px is legible on a 4K panel is
a question for eyes. For `B11` the forward model is the planner's own
model run in the other direction — it proves internal consistency,
which is precisely what was missing, and not that the DAC lands where
the model says.

| # | Step | Row | Expected |
|---|------|-----|----------|
| 1 | Setup & Hold trigger, clock on a 1X probe and data on a 10X probe, Hysteresis set to 0.200 V | B8 | the band applied to the data line is ~655 raw counts and to the clock ~6554 — the box now has an effect on this family at all, which it did not before |
| 2 | The same, with a deliberately chattering data edge (slow slew, light load) | B8 | one violation is reported per real edge; with Hysteresis at 0 the same edge reports three |
| 3 | The same, with both probes at 1X | B8 | the two bands coincide — the per-channel conversion must not introduce a difference where the hardware has none |
| 4 | Swap the probes between the clock and data inputs mid-session | B8 | the bands swap with them; a band that follows the CHANNEL rather than the probe would survive this test unnoticed |
| 5 | Signal Lab DAC sweep 0 → 3.2 V with the calibration GainTrim at 0.90, measuring the pin with a DMM | B11 | the pin tops out near 2.97 V and the summary says so; the old build printed `pin 0.00..3.20 V` for the same physical output |
| 6 | The same sweep with an identity trim | B11 | no clip, and the summary's achieved range matches the DMM to within an LSB |
| 7 | The same sweep with a trim ABOVE unity (e.g. 1.05) on a request near zero | B11 | clipping at the BOTTOM rail is attributed the same way; the mirror only exercises the top |
| 8 | Play an 8 kS/s 3.5 kHz tone through the speaker path at 48 kS/s, with a spectrum analyser on the output | SL-21 | a tone at 3.5 kHz about 5.7 dB down and an image at 4.5 kHz about 4.3 dB below it. **If the bench shows no image at 4.5 kHz, the imaging model is wrong and SL-21 must reopen** |
| 9 | The same material through the decimating FIR path (96 → 48 kS/s) | SL-21 | no image, and the status line reports 0.0 dB for both figures |
| 10 | Listen to step 8 on a monitor speaker | SL-21 | the image is audible as roughness; this row began as a listening complaint and should end as one |
| 11 | Feed the Logic Analyzer's Manchester demo into the hardware decoder with the convention set to IEEE 802.3 | B24 | `ENF` decodes as `ENF`; the shipped build returned `0xBA 0xB1 0xB9` |
| 12 | The same stream with the convention switched to G.E. Thomas | B24 | the complement comes back — the switch must still be able to be WRONG, or it is not reading the stream |
| 13 | Replay all 26 recorded vectors against the board's decoder | B24 / R-08 | 26/26, with the CAN-FD frame yielding 0xC893 as the product computes it |
| 14 | Start a capture, STOP it, then let a stale unstamped feed arrive from a slow producer | B9 | the chunk is refused, the lock report counts 1 feed and its sample total, and the NEXT run's trace is clean |
| 15 | The same, with a stamped feed from the retired run | B9 | also refused, also counted — the two paths must agree, which is the half that was already silent |
| 16 | A live run with both feed paths active | B9 | zero refusals and no late-feed line in the report at all; a counter that prints `0` on every clean run is how operators learn to stop reading it |
| 17 | Tear down the window while a feed is mid-flight, 50 times | B9 | no stale samples and no UI lock; the teardown race is the part no host-side model can reach |
| 18 | A complete clean acquisition, then read the log | F9 | one line stating zero loss WITH the sample count that earns it, and the words identifying it as a host-side account taken before the device STOP |
| 19 | An acquisition with a deliberately induced overrun | F9 | the loss is stated with its numerator in the same format — the clean and the lossy verdict must be the same KIND of sentence |
| 20 | An acquisition where the device reports a tail loss AFTER the host STOP | F9 | the host-side line and the device's own report disagree, visibly. **This is the step that decides whether F9's scope note is honest or merely cautious** |
| 21 | Set an SPI plan in Digital Output, then open the Logic Analyzer at 1 MS/s | B19 | BOTH windows warn, and the Digital Output window names the rate to set (10 MS/s) and the rate in force (1 MS/s) |
| 22 | Raise the LA to 10 MS/s | B19 | both fall silent in the same repaint; a lagging window is a stale verdict |
| 23 | Close the Logic Analyzer | B19 | the capture rate is withdrawn and the planning window stops asserting one |
| 24 | Capture across a real 3 s acquisition gap, place markers either side, compare the readout with the exported CSV | A-PC-02 | the two agree; before this round they differed by a factor of about 3750 |
| 25 | The same with a gap the firmware could not measure | A-PC-02 | the readout shows `≥` and the words `unknown — the interval is a lower bound`, and the CSV agrees that it is unmeasured |
| 26 | Load an OLD capture file saved before seam lengths were recorded | A-PC-02 | the readout degrades to the lower bound rather than inventing a number — this path is residue and is the most likely place for the row to reopen |
| 27 | On a free licence, request 150 kS/s live | B-10 | denied naming `DeviceStreaming`, as before |
| 28 | On a free licence, request 2 MS/s live | B-10 | denied naming `HighSpeedCapture`, and the message says the rate ALSO needs it — the old build promised the full device here |
| 29 | Buy device streaming only, then request 2 MS/s | B-10 | still denied, for the second feature, with no surprise — the row exists because this sequence used to be a surprise |
| 30 | Open a decoded capture on a 1920 px wide window and count the bit-grid cells | B16 | the grid reaches the right-hand edge; the shipped build stopped after 180 of 256 |
| 31 | The same on a 2560 px window | B16 | the grid still reaches the edge, or says how many cells it did not draw |
| 32 | Zoom to 10,000 visible cells and pan continuously for 30 s | B16 | the guide truncates WITH its message, the frame time stays flat, and the allocation rate does not scale with cell count |


### 9-i. R670's bench: the firmware round, and what still needs silicon

R670 is the first round whose evidence is **executed rather than read**. The
sandbox compiles and runs the shipping C: 913 assertions, twice each
(`-Werror -O2`, then ASan/UBSan), across host, FFTA-parity on both backends,
and the port against a fake HAL/lwIP. Four of the ten rows were proved
entirely there, and two defects were found BY the compiler and BY existing
tests going red.

What a fake HAL still cannot do is drive a real FMC bus, a real DMA, or a real
UART at 115200 baud. These steps are the remainder.

| # | step | row | pass condition |
|---|------|-----|----------------|
| 1 | Flash a build made with the corrected `LinkerScript_H743_owner.ld` and read the boot map line | A-FW-08 | `DBG mem:` reports the pool inside SDRAM, and `ENF_IN_SDRAM` agrees with the linker's placement |
| 2 | `arm-none-eabi-nm` the ELF and confirm no symbol lands above `0xC2000000` | A-FW-08 | nothing is placed in the phantom megabyte past the 32 MB part |
| 3 | Grow a pool past 32 MB deliberately and relink | A-FW-08 | the link FAILS; the region no longer promises memory the chip does not have |
| 4 | Capture at 10 MS/s, then issue `ENF_DAC_TestTones` from the host mid-capture | A-FW-10 / B07 | the capture reports no new dropped samples attributable to the command |
| 5 | Repeat step 4 at 2, 5 and 10 MS/s, ten times each | A-FW-10 | zero diagnostic-induced overruns at every rate |
| 6 | Stop the capture and read the next diagnostic line | A-FW-10 | `DBG diag: N diagnostic line(s) held back` appears with a non-zero N and the ring budget in µs |
| 7 | Watch the UART during a 60 s capture with a tone command every second | B07 | silence during, then one tally line after — never a partial line interleaved with a capture |
| 8 | Read a logic record back in 50-sample chunks from offset 5 with the D-cache ON | A-FW-01 / B01 | every chunk matches the chunk boundary before it; no sample disagrees with itself across a boundary |
| 9 | Repeat step 8 under cache pressure (run the FFT engine concurrently) | A-FW-01 | still no boundary disagreement — this is the case the raw unaligned invalidate could corrupt |
| 10 | Compare a full record read in one shot against the same record read in 37-sample chunks | B01 | byte-for-byte identical |
| 11 | Free-run the LA at 20 MS/s with a slow host poll, then peek the RLE queue | A-FW-03 / B03 | an overrun reports a gap AND returns a salvaged suffix — not an empty answer |
| 12 | Sum `kept + dropped` across a 60 s lossy run against the elapsed-time estimate | B04 | the two agree within one poll interval; no sample is counted twice or lost from the accounting |
| 13 | Unplug the LA clock mid-capture (freeze the DMA cursor) and poll for 5 s | A-FW-03 | nothing is salvaged, and the loss is reported — the cursor, not the clock, decides existence |
| 14 | Force a DAC stop failure on real hardware (hold the peripheral busy), then send a DAC STOP frame | A-FW-07 | the latch stays up, and START still refuses with `BUSY_QUIESCE` |
| 15 | Release the peripheral and send the DAC STOP frame again | A-FW-07 | every output really stops on a scope probe, and the latch clears |
| 16 | Immediately START an ADC capture | A-FW-07 | it is accepted — the session is no longer disabled until a power cycle |
| 17 | Configure four SPI decode slots at 1 MS/s, then raise the rate to 10 MS/s and read | R-09 | the read is REFUSED; no holed frame stream reaches the host |
| 18 | Drop back to 1 MS/s and read again | R-09 | the admission is re-granted and frames flow |
| 19 | Enter and leave MAXPERF with decode armed | R-09 | the MAXPERF-exit rate reset is caught by the same re-test |
| 20 | Run the on-board decoder against the PC decoder on the same bus for 10 minutes | R-09 | frame-for-frame agreement, or an explicit refusal — never a silent partial stream |

Reopen triggers: step 6 (A-FW-10, if the tally never prints), step 9 (A-FW-01,
if any boundary disagreement survives), step 13 (A-FW-03, if a frozen cursor
still yields samples), step 16 (A-FW-07, if the session stays disabled), and
step 17 (R-09, if a holed stream is still delivered).

## 9-j. R671 — the bench steps the revert control cannot replace

R671 closed ten rows and, for the first time, every claim was tested by
putting the defect **back**: twenty reverts, twenty caught. That is a strong
statement about the *laws*, and a much weaker one about the *hardware*. The
revert control proves a law notices a change in the source. It cannot prove
the source describes an STM32H743. These are the steps that need the board.

Four of the ten rows were real firmware defects, and three of those four were
invisible to every test that existed before this round — not because the tests
were careless, but because each defect lived in a place a passing test does
not look:

- **B08** lived on the failure branch of an operation that normally succeeds.
  `la_arm` starts both DMA streams and *then* TIM4, so the
  `HAL_TIM_Base_Start` failure is the only branch reached with transfers
  already live — and it aborted nothing. Worse, `la_disarm`'s DIER cleanup sat
  inside `if (la_running)`, which a failed arm had already cleared. **The only
  state that needed the cleanup was the state that skipped it.** No mock had a
  knob to fail that call, so the branch had never once executed.
- **R-07** was a guard that could not fire. `la_timer_busy()` asked whether a
  PWM output maps to TIM4, scanning a table that holds TIM1/12/16/17/5 and
  never TIM4. Every input returned "free". **A refusal unreachable by any
  input is not a protection, and a test that sees it return 0 cannot tell the
  difference.**
- **B2** was a quantity that could not represent its own answer. The ADC ring
  cursor is a value mod `ENF_ADC_RING`; the difference of two reads expresses
  at most one lap, and reads exactly **zero** after N whole laps. Every test
  polled faster than the ring period, so the lap-blind sum was always right.
- **B29** was a CI that could not fail. The battery compiled the firmware
  under `-Werror`, which is a guarantee only while the toolchain really
  rejects the defect class. Nothing checked that it did.

The shared shape: **each was correct under every condition anyone had
arranged.** The bench arranges conditions nobody writes down.

| # | Step | Row | What makes it a pass |
|---|------|-----|----------------------|
| 1 | Arm the LA with TIM4 already counting for a foreign owner (start it from the debugger, then arm) | R-07 | the arm is REFUSED with `ERR_TIMER_OWNED` (−2) — on silicon, not against a stub register |
| 2 | Release TIM4 and arm again | R-07 | accepted; the refusal was about the timer, not about the attempt |
| 3 | Arm, and while the capture runs, re-arm | R-07 | accepted — the guard must not refuse our own capture, which is exactly the bug the `la_running == 0u` term prevents |
| 4 | Free-run a stream, stop the DWT (halt the core in the debugger for 2 s), resume, and read the declared loss | R-01 | **a measured warning, not a closure:** with the clock frozen the host-side loss estimate under-reports — 50 declared against 32150 actually missing in the stub. On the board, confirm the cursor-derived count still rules and the clock only supplies laps |
| 5 | Poll an engine slower than one ring period (500 kS/s, poll every 50 ms ⇒ 1.5 laps) for 60 s | B2 | W advances monotonically at the true sample rate; the lap-blind answer would stall at well under one ring per poll |
| 6 | Same, but stop the ADC mid-run and keep polling | B2 | **no samples are invented** — only whole laps are restored, so a dead converter adds nothing |
| 7 | Run step 5 at every supported rate, including 20 MS/s in Max-Perf | B2 / R-02 | the restored lap count matches a counted reference on the wire; this is the case where `dt × rate` is largest and rounding bites hardest |
| 8 | Force a TIM4 start failure on real hardware (deny the clock in RCC), then arm | B08 | the call returns −8, **both** DMA streams are idle, and TIM4's `DIER` reads 0 |
| 9 | Repeat step 8 fifty times, then arm normally | B08 | the good arm returns 0 and captures a correct record — the leak was cumulative, so one iteration cannot see it |
| 10 | After step 9, probe TIM4's `DIER` with the LA stopped | B08 | still 0 — nothing requests DMA into a record nobody owns |
| 11 | Arm the LA, then start a PWM pattern on a shared-block output, and inspect the record | B08 / R-07 | either the pattern is refused or the record is intact; **a corrupted record is the failure** |
| 12 | Stream at 3 MS/s for 10 minutes and compare `ENF_PortStreamClockUs()` against a counted reference | B13 | drift stays zero across 1.8 G samples — the rational remainder must survive a long run, not a 300 k-consume test |
| 13 | Feed a real SPI bus (external master, 4 modes, MSB and LSB) and compare on-board decode against a logic-analyzer capture | R-08 | frame-for-frame agreement — the host model and the firmware agree with each other, but both are software |
| 14 | Drive the SPI bus at the decoder's rate ceiling with marginal signal integrity | R-08 | either frames match or the read is refused; a plausible wrong frame is the failure |
| 15 | Fill the ring from a real converter at 20 MS/s with a deliberately slow host, for 10 minutes | R-01 / B22 / B-1 | `delivered + in-ring + declared == offered` holds on hardware; declared loss is non-zero and never silent |
| 16 | Pull the host link mid-datagram (unplug Ethernet) during step 15 | B-1 | the refused datagram commits nothing; after reconnect the stream resumes from the same sample |
| 17 | Build the firmware with the vendor toolchain (not host gcc) and confirm the `-Werror` self-test still rejects its fragment | B29 | the teeth are a property of the toolchain actually shipping the binary |

Reopen triggers: step 1 (R-07, if silicon still arms over a foreign TIM4),
step 4 (R-01, if a stalled clock under-reports loss on the board as it does in
the stub), step 6 (B2, if a dead converter ever advances W), step 9 (B08, if
the leak is still cumulative), step 12 (B13, if drift appears over a long
run), step 14 (R-08, if a wrong frame is ever returned instead of a refusal),
and step 17 (B29, if the vendor toolchain accepts the fragment host gcc
rejects).

**One residue this round names and does not fix.** Step 4 is a *measured*
caveat, not a guess: the declared-loss path consults the clock, so a frozen
DWT under-reports. It is recorded here rather than in a closed row, because
the row it would belong to (`R-01`) is closed on the accounting property that
was actually proven — conservation on the shipped reader — and a stalled debug
core is not a condition the accounting claims to cover.

## 9-k. R672 — the backlog is now hardware-bound, and one file explains why that matters

This round closed one row, not ten, and the reason is structural rather
than a matter of pace. Four rows are open and twenty-four are queued, and
almost every one of them needs something this sandbox does not have:
a .NET toolchain, Windows, the board, or a crash dump. The work that
software alone can close has very nearly run out.

That makes what R672 *did* find worth stating plainly, because it is the
counter-example to the comfortable version of that sentence.

**The gap was not in the hard-to-reach code. It was in the code nothing
looked at.** `libs/FFT_lib/glue/ffta_csharp_glue.c` is the P/Invoke
bridge. Its only build is a Windows `.bat` run by hand, so no battery in
618 rounds ever compiled it. It is also the only C in the repository that
executes inside the application's own process, where a fault has no
managed frame to surface through and arrives as a bare `0xc0000005`. The
file nothing tested and the exception code nobody could explain were the
same file. The firmware — which cannot be run here at all — has 941
assertions against it; the glue had none.

What the glue did, measured on the shipped code:

| call | before | after |
|---|---|---|
| `FftaCs_Bins` on a destroyed handle | **513** — the *correct* answer, read out of freed memory | `-1` |
| the same once the allocator reused the block | **757,935,406** | `-1` |
| `FftaCs_GetMagnitude` on a destroyed handle | 513 bins `memcpy`'d from a dead object | `-1` |
| the four float accessors | read freed memory (missed by the first fix; the new suite caught it) | `-1` |

The managed side turns the second row into `new float[757935406]` — a
3 GB allocation driven by a freed byte pattern. A value that merely
looked plausible would instead `memcpy` freed memory into the managed
heap. Both are intermittent access violations with no managed stack,
which is precisely the report X1 carries.

**Three method notes this round earned:**

1. **AddressSanitizer rejected the first fix, correctly.** The obvious
   guard is a magic cookie in the handle, cleared before the free.
   Reading that cookie to discover the handle is dead **is** the
   use-after-free; under an allocator that unmaps the page, the guard
   becomes the crash it was added to prevent. A registry decides
   liveness by pointer identity and never dereferences an unproven
   pointer. The sanitized run was not decoration — it changed the design.
2. **A fix applied to nine of thirteen entry points is not a fix.** Four
   accessors used `return h ? ... : ...` instead of `if (!h)`, so the
   bulk edit skipped them and they kept reading freed memory. The new
   suite failed on exactly one line and named it.
3. **Seven of twenty laws failed their first revert**, every one in a
   documented class: a needle that appears twice (deleting one copy
   leaves the law satisfied), a phrase an error message reintroduces,
   a renamed symbol that still contains the old substring. The fix for
   the behavioural ones is not a cleverer string — it is to let the
   *suite* judge behaviour and the *law* judge the suite's existence.

| # | Step | Row | What makes it a pass |
|---|------|-----|----------------------|
| 1 | Obtain the WER dump for event `0.1.486.0` and read the faulting frame | X1 | the frame is inside `Enf.Ffta.dll` / the glue, or it is not — this is the only step that can ATTRIBUTE the crash rather than describe a mechanism |
| 2 | Run Stop/Start in a tight loop against a live capture with the native engine selected, 30 minutes | X1 | no access violation, and any stale call returns `-1` rather than data |
| 3 | Same loop with the Application Verifier's heap page-protection on | X1 | a stale read faults immediately instead of returning plausible numbers — the condition this sandbox could only simulate |
| 4 | Build `Enf.Ffta.dll` from the **x86** prompt and launch the app | B6 | the build is REFUSED by the script; if it is forced, the app must say the DLL is the wrong bitness, not fall back silently |
| 5 | Build the installer and read the PE header of every shipped binary | B6 | the exe is x64 and no native payload disagrees — the half of B6 that needs a real Windows build |
| 6 | Run the app with the native engine on a machine with no VC++ runtime | B6 | the failure names the missing runtime instead of reporting "FFTA not available" |

Reopen triggers: step 1 (X1, if the dump's faulting frame is not the
glue, the mechanism found here is real but not the cause and the row
needs a different search), step 3 (X1, if a stale call still returns
data under page protection), and step 4 (B6, if a wrong-bitness DLL can
still reach a release).

### 9-l. R673 — the compiler is an oracle this sandbox does not have

R672 shipped and the owner pulled it. Then he did the one thing no
round here can do: he ran `dotnet build -c Debug -p:EnableNet10=true`
on Windows. **22 errors, 11 per target framework, all in
`OcsFFT.Core`** — and byte-identical before and after the pull, so
none of them were R672's. They had been there since **R667**. Six
rounds shipped on top of a solution that did not compile, every one of
them reporting a green battery of 646 static checks.

That sentence is the finding. The errors themselves are small; what
they measure is the boundary of this workspace.

**The first defect is a shape worth naming.** R667 closed `B05` by
threading a measured sample gap through `LiveIngestBuffer.Write`. It
added `long missingSamples` to the **offset-based** overload
`Write(uint[], int offset, int count, bool, long)` — and left the
**count-based** sibling `Write(uint[], int count, bool)` at three
arguments. Callers written against the short form then did
`Write(words, 40, true, 820)`, which C# cheerfully resolved against
`Write(uint[], int, int, bool)`: a `bool` where an `int` belongs and a
`long` where a `bool` belongs. CS1503, ten times.

Five of those call sites are in `LiveIngestBufferTests.cs`. **Two are
in the product** — `LogicAnalyzerWindow.xaml.cs:4181` and `:4266`.
That detail decided the repair. The tempting fix is to edit the call
sites, because the errors point at them; it is also wrong. The callers
were written correctly against an API that was later grown on one
branch only. **The missing overload was added and not one call site
was touched.** An overload family that grows on one side is a trap
laid for every future caller who reads the shorter form as a template.

**The second defect survived review because it reads correct.**
`RecorderWritePumpTests.cs:171` caught `InvalidOperationException`
before `ObjectDisposedException`. The derived type is unreachable
behind its base, which C# treats as a hard error (CS0160), not a
warning. Both clauses ran the same single statement, so the test's
behaviour is identical after the fix — nothing about the code's intent
was wrong, only its order.

**Both classes are decidable from the text alone, so both are now
laws** (646 ⇒ 648), and the revert control restores exactly the code
the compiler rejected and confirms each law fails: **2/2**.

**The first law was wrong on its first attempt, and the control is
what said so.** Its original form pooled every method of a given name
across the solution and asked whether *some* overload somewhere
accepted the arguments. `Write` is declared in ten classes. A
stranger's signature satisfied it, and the law passed over the very
defect it was written for. Rewritten to resolve the receiver's
declared type first, it fails correctly. *A law written the same hour
as the fix is most likely satisfied by something other than the fix —
only a revert proves otherwise.*

**What this round changes about method.** Six rounds of static
analysis could not see a type error, and no amount of additional
static analysis would have. The battery's green is now understood to
be a statement about text, not about compilability. Two laws recover
the two classes that happen to be textually decidable; the general
case stays out of reach until a build runs.

**A third defect surfaced while shipping the second.** Adding row
`SL-33` to the book turned the battery red — not in anything about C#,
but in `mirror_r643_ledger_register`, whose L1 asserted the book holds
`162` rows and whose L2 compared the three section sizes to a frozen
`{1: 27, 2: 60, 3: 75}` under a title that read *their sizes are
counted, not declared*. The count was written in two files, so the
round that added a row honestly broke a mirror that was right about
nothing except its own stale copy.

This is R671's lesson in a new costume. There, two mirrors pinned
another row's **status** and punished the round that closed it; here a
mirror pinned the register's **size** and punished the round that grew
it. The repair is the same shape: the floor now lives once, as
`ledger_rows.TRACKED_ROWS`, and the mirror reads it instead of keeping
a second copy; L2 now compares the book's section sizes to the
*ledger's* per-stream totals, so both sides are still counted and
neither can go stale. **A law may pin an invariant. It may not pin a
snapshot that another round is allowed to move.**

| Step | Who | Closes | What it would settle |
|---|---|---|---|
| 1 | owner | — | re-run `dotnet build -c Debug -p:EnableNet10=true`; the 22 errors should be 0 |
| 2 | owner | — | run the Self-Test suite once Core compiles — it has not run since R667 |
| 3 | owner | X1 | the WER dump for `0.1.486.0` (unchanged from 9-k) |

Reopen trigger: step 1. If the build is not clean, the repair is
incomplete and the remaining errors are the round's real subject.

### 9-l. R674 — upgrading the chart engine that nobody could measure

**Scope.** The owner asked for the in-house engine
(`OcsFFT.Charting.Native`, 33 files / 7803 lines) to be modernised "up
to this point", with SciChart to be displaced *gradually* (`یواش`) so
the effect of each step can be observed. That phrasing decided the
round: **upgrade in place, both engines alive, App keeps building.**

**The finding that reordered the work.** Before writing any
optimisation I went looking for the baseline it would be judged
against, and there wasn't one. The incumbent path carries
`Enf.OcsFFT.Charting.FpsMeter`: fps, worst gap in the window, worst gap
*ever* (latched across windows, R282at-B9), the P50/P95/P99 shape of
the gap distribution, and the count of gaps past 50 ms. The native
engine published **nothing at all**. "Swap it gradually and watch the
effect" against a blank is not an experiment — whatever the result
felt like, the record could not have contradicted it.

So the first deliverable is not the fast path, it is
`NativeRenderStats`, and it is deliberately **not a better
instrument**. Same 1 s window, same 240-slot rolling ring, same
nearest-rank index `ceil(p*count) - 1`, same 50 ms threshold, same
worst-ever latch, same saturating count — **including the
`sorted[n / 2]` median**, which is an *upper* median for even counts
and disagrees by one slot with the nearest-rank rule its own P95 and
P99 use. Copied on purpose. Correcting it on one side only would move
`g50` on every even-sized window, and that difference would be read as
an effect of the swap. *A replacement instrument must reproduce the
incumbent bug-for-bug, or the comparison measures the instruments
instead of the engines.*

**The hot loop.** The surface was immediate-mode throughout: one
`DrawingContext.DrawLine` per segment. Sixteen digital lanes at the
8192-sample trace cap puts on the order of **2.6e5 drawing
instructions** into a single frame's retained visual, rebuilt on the
next. `NativeStrokeSink` collects the same segments into one frozen
`StreamGeometry` per layer — **one figure per segment, never joined
into a polyline.** Joining would be faster still and would change
corners and caps: every endpoint keeps its butt cap, no corner gains a
miter join. *A faster render that changes the picture is a different
feature, not an optimization.*

**What this round does and does not claim.** Batching is **off by
default**. The measured claim is the instruction count — N submissions
per layer become 1 — and *not* a frame time, which this sandbox cannot
observe and which the round does not assert. Nothing here compiled.

**Three things the work turned up that were not the subject.**

1. **The test double would have gone quiet.** 207 assertions across 28
   probe files count `Lines` / `CyanLines` / `AmberLines`, one record
   per `DrawLine`. A fake that recorded "one geometry" would have left
   ~200 assertions passing while they silently stopped describing the
   picture and started describing the submission mechanism.
   `FakeWpf.DrawGeometry` therefore decomposes a batch back into
   exactly the per-segment records a legacy frame leaves — and also
   exposes `Geometries` / `UnfrozenGeometry`, because otherwise
   "identical output" is satisfied by a batched path that quietly
   never batched.
2. **An exception would have killed the surface permanently.** A render
   throwing between `Open` and `Flush` leaves the sink open, so *every
   later frame* throws on `Open`. One bad frame becomes a dead chart;
   the frame loop now abandons the sink in a `finally`, and the census
   runs on every exit.
3. **`tools/native_dead_surface.py` was mismeasuring.** Its
   `TYPE_DECL` matched `public` only, so a file whose *only* type is
   `internal` declared nothing, could never be reached, and was
   reported dead — which makes the tool's own closing promise, that it
   "can only ever UNDER-report dead code, never invent it", false.
   Latent since R596: `NativeGestureMath.cs` has carried
   `internal NativeAxisMath` all along, hidden because its public
   neighbours kept the *file* reachable. `NativeStrokeSink.cs` was the
   first file internal all the way through, and the census condemned
   it on arrival. *A tool's stated guarantee is a claim, not a
   measurement.*

**The independent model paid for itself on first use.**
`mirror_r674_render_batching.py` transcribes `FpsMeter` and
`NativeRenderStats` **separately from the spec** and drives identical
frame sequences through both. It caught the first draft deferring its
window start to the first frame where `FpsMeter` opens at construction
— a shift that moved fps, g50, g95, g99 and gN on a jittery second and
was invisible to every source-text law. Of the three initial failures,
one was the code and **two were my laws**: L13 forbade `Stopwatch`
while the file's own doc comment *names* it to promise it is never
called, and L14 demanded a projection expression appear once when
three pre-existing methods legitimately use it. *When a law fails,
decide which side is wrong before editing either.*

**And the round's own stamp was the fourth defect.** Bumping
`BuildInfo.Id` for the ship step revealed it had said `R282.646` since
R646 — **twenty-six recorded rounds**. The same lapse is already
memorialised a few lines above it in that file as R19, where it ran
fourteen rounds. It ran twice as long this time *under three guards*,
and why each one missed is the part worth keeping:

* The **R114 parity law** pins the Tag's first token to the Id, and
  says in its own docstring that it exists so "the NEXT forgotten
  stamp breaks the battery, not his bench". But forgetting to bump
  leaves Id and Tag **agreeing** — the law is satisfied by precisely
  the failure it was written to catch. It measures internal
  consistency, which a frozen pair has perfectly.
* **`verify_checkout.py`** pinned the literal `R282.646`, under a
  comment reasoning that the pin "would break on the next bump by
  design". True, and that *was* the defect: it breaks when the stamp
  **moves**. A stamp that never moves keeps it green forever. **A
  guard that fires only on change cannot report that change stopped.**
* The **B33 comment** asserts the duty. A comment is not a mechanism.

`check_r674_build_stamp_freshness` measures against an **external
moving reference** — the newest round in `docs/ledger.json`, which
`ledger_check.py` already forces to equal the shipping round — so
*falling behind* is what fails, not disagreeing with oneself. The
revert control shows the gap was real and not a duplicate: rolling the
Id back **alone** is caught by both laws, but rolling Id and Tag back
**together** — the actual shape of a forgotten stamp — is caught by
the new law **only**, with R114 green.

The cost was live. The owner is being asked for a WER record to settle
X1, and a crash in the binary he would build today would have
self-attributed to a build twenty-six rounds old: the exact
misattribution B33 exists to prevent, landing on the one piece of
evidence that row is waiting for. Both carriers now read R674 /
0.1.674, and the chart library's own `<Version>0.1.0</Version>` — which
had never been bumped at all — joins them.

**The round judged itself, and failed first.** The repo-wide dead-code
censuses (R282v/R282w) rejected the new instrument: `RenderStats`,
`BatchedStrokesEnabled` and six `NativeRenderStats` properties were read
by nothing, and `CensusLine()` was transitively dead. They were right.
An instrument nobody reads is the very defect this round diagnosed in
the engine it upgrades — **whitelisting them would have recorded the
blank instead of filling it.** The fix was the reader: `RenderStatsTests`
(pure — the class takes its ticks as parameters, so exact frame
sequences replay) and `RenderBatchUiTests` (fake-WPF — renders one
digital-lane scene *both* ways and compares segment for segment:
colour, endpoints, thickness, dash **and order**, because the same ink
in a different sequence overlaps differently). Only three assertions
look at the mechanism rather than the picture, and they must: without
them "identical output" is also satisfied by a path that quietly never
batched. The census's witness rule is strict by design — a property is
excused only while a named test file is *linked* by the runner, *called*
from `Main`, and actually *reads* it — so the exemption dies the moment
the test does. The dead-code census is now also the law that keeps the
new suites alive.

20/20 laws, revert control 17/17, battery 648 ⇒ 652.

| Step | Who | Closes | What it would settle |
|---|---|---|---|
| 1 | owner | — | `dotnet build -c Debug -p:EnableNet10=true` — the two new engine files have never seen a compiler |
| 2 | owner | — | run the Self-Test suite; dormant since R667 |
| 3 | owner | — | set `BatchedStrokesEnabled = true` on a 16-lane trace and read `CensusLine()` from both engines — the first real frame-time number this project would own |
| 4 | owner | X1 | the WER dump for `0.1.486.0` (unchanged from 9-k) |

Reopen trigger: step 3. If the batched path's `fps`/`g95` is not at
least as good as the legacy path's on the same scene, the batching is
not an upgrade and the sink should be reverted to immediate mode —
the instrument now exists to say so.

### 9-m. R675 — the mirror that checked itself, and the frame that was never drawn

**The visual verdict was exact, and worth restating as a measurement.**
The owner scored the native engine 2 out of 10 against the Encoder chart
in Digital Output. The reference, `OcsFFT.Charting/Views/DigitalLaneChart`,
is 4344 lines of code-behind over a 109-line XAML, and the thing that
makes it look like an instrument is structural rather than decorative:
`LaneRail` is a `Border` in **its own grid column**, 96 px wide,
`#E5141418` against a `#FF3A3A42` right edge, so it is physically
incapable of overlaying the plot. Each lane row carries a colour chip, a
name, a live level badge and decoder badges, and the rows track the Y
view so only visible channels take space.

The native engine's entire layout was `PlotRectBase`:

```
double left = 50.0, right = 12.0;              // DigitalLanes: left = max(left, 12 + 10 * name.Length)
double width = ActualWidth - left - right, height = ActualHeight - 42.0;
return new Rect(left, 10, width, height);
```

A ten-pixel top margin and a thirty-two-pixel strip for time labels.
No header, no sub-header, no rail, no row separators, no dashed-guide
vocabulary. **2 out of 10 was not harsh; it was arithmetic.**

`NativeChartChrome.cs` is that frame, written as **pure arithmetic in
its own file** — no `DrawingContext`, no `ActualWidth`, no clock. The
reason is not tidiness. The decidable part of a frame is whether two
bands overlap, whether a row sits inside its plot, and how the whole
thing degrades in a 120-pixel-tall window; none of that needs a screen,
and this sandbox has neither a screen nor a C# compiler. Keeping the
rectangles where a model can reach them is what made the rest of this
section possible.

The degradation order is a **decision**, recorded in the source: the
sub-header is surrendered first because it is an elaboration, then the
header because the data outranks its own title, then the axis band, and
the plot is never surrendered. Below its minimum the layout reports
`IsEmpty` instead of returning a sliver, because a one-pixel plot is not
a small chart — it is a wrong one. The frame **ships OFF**: enabling it
moves the plot rectangle, and 207 existing assertions are written
against the old geometry. R674 shipped `BatchedStrokesEnabled` false for
the same reason.

**THE FINDING OF THIS ROUND IS NOT THE FRAME. IT IS THE MIRROR.**

`mirror_r675_chart_chrome.py` passed **16 of 16 on its first run**, and
it was worthless. Every geometry law was evaluated against the Python
model — an independent re-derivation of the contract, which is exactly
the right thing to write, and which **never reads the C#**. So the laws
were checking the model against itself. A model that only checks itself
is a tautology with good manners, and it will pass forever no matter
what the shipped code does.

The revert control did not argue this; it demonstrated it. Twelve
deliberate defects were patched into the **shipped implementation** — a
header band that overlays the plot, an inverted surrender order, lane
bands with no inset, a pitch rounded so the rows stop tiling — and
**seven walked straight through. 5 of 12.**

The repair was not to add laws. It was to change what the laws read.
`tools/mirrors/cs_pure_eval.py` transliterates the deliberately small
subset of C# the frame is written in — `double`/`bool`/`int` locals,
`if`/`for`/`return`/`break`/`continue`, ternaries, `Math.*`,
`double.NaN`/`IsNaN`/`IsInfinity`, `Rect`, a flat struct — and
**executes it**. Anything outside the subset **raises**, including a
name it cannot resolve, because a transliterator that silently skips
what it does not understand hands back a confident wrong answer, which
is the precise failure it exists to prevent. The geometry laws now run
on the real code; the hand-written model is demoted to a **differential
cross-check** that must agree on all 320 size-by-option combinations,
which is what catches a transliterator that misreads its source.

Four escapes survived that change, and each was a different species of
weak law:

| escape | why it escaped | the lesson |
|---|---|---|
| orphaned sub-header | the sweep only ever passed `header=true`, so the forbidden input was never presented | **a law that never presents the input it forbids is a law about nothing** |
| lane bands not inset | the law said bands must not **overlap**; bands sharing an edge satisfy that | **"does not overlap" is satisfied by touching — and two touching bands are drawn as one tall band, which IS the defect** |
| blank title reserves its band | the defect is in the surface's **call site**, not the frame's arithmetic; the geometry law cannot see another file | **name the law that owns the defect, not the law nearest to it** |
| frame reads `DateTime` | the mirror **crashed** instead of failing | **a checker that dies reports nothing, and reporting nothing is indistinguishable from passing** |

Final: **12 of 12 caught by a NAMED law.** The last fix is worth keeping
in view — `cs_pure_eval` now refuses unresolvable names at load time and
the mirror reports a dead transliteration as a failed law, so the
crash-equals-pass hole is closed structurally rather than by hoping.

**Static I/O was deleted root and branch** on the owner's instruction:
`StaticIoWindow.xaml`, its 550-line code-behind, the 325-line
`StaticIoBoard`, the menu entry, the factory case, the tier case, the
self-test group case and the 182-line `StaticIoTests` class. The
justification is that Digital Output already owns every line the panel
pretended to drive. The catalogue pin moved **28 ⇒ 27**. Removing it
broke `mirror_r175_honest_workbench.py`'s hard-coded partition counts,
and **the first fix was wrong**: the id was guessed into the HW tier
from where it appeared in the file when it actually lived in **SIM**.
Measured by executing the module: `ALL 26 · HW 7 · LIVE 5 · FILE 9 ·
SIM 5`. **Measure a data structure before editing a literal that
describes it** — and a count pinned in N places fails N times, once per
run.

**The owner's `selftest.txt` was not debugged, deliberately.** It
reports 8 failures; line 2 reads `build R282.538 · 2026-11-03`, roughly
136 rounds stale. All 8 assertion strings are **absent from the current
tree**, and one family now asserts the *inverse* of its stale failure
(`LogicPresetLawTests.cs:29` asserts the table "ends slowest"; the log
complains it does not). **A self-test log carries its own build stamp,
and it must be read before anything in it is believed.** What is needed
is a fresh run from the R282.675 binary.

## 10. Roadmap (post-panel-debug)

Math's own V/div+position · trigger-panel continuity (no stop while rolling) · Single's repro round · BUG-009 (spike-poisoned Schmitt floor) · the maxrev fix deserves its own board-proven round · SuspendUpdates after §14 · SetXRange throttle · IGCC driver fix (the FPS front) · envelope mip.
