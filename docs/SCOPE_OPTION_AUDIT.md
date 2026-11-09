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
| Average count | `AvgCountBox` | 🟢 live | 🔲 | |
| Sample rate | `RateCombo` | ⏸ (device renegotiation) | ✅ | The ladder is the law (1M ceiling, R251-o) |
| Memory depth | `MemoryCombo` | 🟢 live | 🟢 | Rebuilds the deep ring, keeps the tail — no stop |
| Timebase s/div | `SdivSlider` | 🟢 live | ✅ | The rolling window re-pins per tick |
| Auto-scale Y | `AutoScaleCheck` | 🟢 live | 🔲 | |
| AUTOSET | `AutoSetButton` | — | 🔲 | |
| Sync (sinc ×2/×4/×8) | `SincCombo` | 🟢 live (display-only) | 🟢 | Answered in the R254-a card: display-only sin(x)/x reconstruction; measurements stay raw. Off at high rates |
| Display mode Y-T / X-Y / Persist | `DisplayCombo` | 🟢 live | ✅ | **His confirmation this round: "بخش display درست شد"** — the R254-a clean-slate law held (his log's X-Y segment: tick 6-9 ms, fps 49-71 — the 150 ms oven is dead) |
| Dock L/R/T/B + panels | dock buttons | 🟢 live | 🔲 | |

## 2. The Channels tab

| Option | Control | Live? | Status | Notes |
|---|---|---|---|---|
| CH1/CH2 enable | `Ch1Enable`/`Ch2Enable` | 🔧 **LIVE NOW (was: STOPPED THE RUN — BUG-013)** | 🔧→🔲 | **His report: "turning a channel off stops the scope, I must Run again."** Root: `OnEnableToggled → ConfigChanged() → Stop()`. Fixed: the toggle is display-only mid-run (the trace hides via SetLineVisible; the channel still streams, measures and counts — the census keeps its numbers). The device channel set is renegotiated at the next Run |
| V/div per channel | `Ch1Vdiv`/`Ch2Vdiv` | 🟢 live | ✅ | Read 4.46 V / 4.48 V on his bench signals |
| Vertical position | `Ch1Position`/`Ch2Position` | 🟢 live | 🔲 | |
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
| Filter presets (movavg/lp/hp/bandpass/envmax/envmin) | `FilterPresetCombo` etc. | 🟢 | 🔲 | Composes an editable formula; rides the same engine |
| **Math scale** | `MathVdiv` + `MathPosition` (+ `MathXPos`) | 🟢 live | 🔧 **CLOSED — R652 (the row was stale).** **R261 shipped the knob and this row never moved.** The math trace has its OWN V/div off the same `VdivValues` ladder the channels use, its own Y position in DIVISIONS OF THAT SCALE (R268) and its own X position; `math.pos.div` persists it unit-free (R74, the C19 fix). Verified wired, not decorative: `(mathRaw[i] - mpos) / vdiv` appears in **both** draw paths (rolling and static/file), and the drain snapshot carries `MathVdiv`/`MathPosition` so the scale that draws is the scale that was captured (R282at law 2). The draw site's own comment reads «the math trace's OWN scale + position (was CH1's V/div, no position)» — this row was quoting the BEFORE. Witness: `tools/mirrors/mirror_r652_option_audit_stale.py` |
| Math in Triggered mode | (same controls) | — | ✅ | **His confirmation: math "comes and displays completely" in trigger mode** — the static path (DrawMath: clear + full-window SetLineData per capture) was always sound; rolling is now the same law |
| Latent: math + reshaping modes | — | — | 🔧 FIXED (BUG-014) | In peak/hi-res/envelope the math result holds half the samples but was appended at the FULL rate — a 2× time-compressed math trace. Found in review; one rate now serves both uses |

## 4. The Trigger tab

| Option | Control | Live? | Status | Notes |
|---|---|---|---|---|
| Trigger type (edge/pulse/band/window/runt/glitch/timeout/nth/rise-fall/combo/video/holdoff) | `TrigTypeCombo` + panels  | 🟢 live (R259) | 🔧 **CLOSED — R652 (the row was stale).** **R259 cured it** and the row never moved. No trigger-tab setting reaches `ConfigChanged` any more: the handlers return early while running — a **Triggered** run re-reads the panel through `ApplyTriggerOptionsLive` (the capture loop rebuilds the trigger from the fields every window, so the trigger FAMILY switch applies live too) and a **Rolling** run returns untouched, because the trigger panel never fed it. Counted: 5 remaining `ConfigChanged()` callers — the rate dial, the ADC sample time and the run MODE, the three that genuinely renegotiate the device and which this very document calls «by design». Witness: `tools/mirrors/mirror_r652_option_audit_stale.py` |
| Source channel / edge / level | `TrigChannelCombo` etc. | ⏸ | 🔲 | Level/edge verified working in his trigger session (captures fire) |
| Coupling / reject | `TrigCouplingCombo`/`TrigRejectBox` | ⏸ | 🔲 | |
| Segmented (sequence) | `SegmentedCheck`/`SegmentCountBox` | ⏸ | 🔲 | |
| Zone qualify / search marks | `ZoneQualifyCheck` etc. | 🟢 | 🔲 | |
| ~~Proof bench (Load signal / Run check)~~ | ~~`ProofLoadButton`/`ProofCheckButton`~~ | — | ✅ **RETIRED (R255-b)** | ENF's ruling (said several times): the panel is a real-data surface — the synthetic 300 ms reference + 13-family golden table left the UI. Coverage kept in the console self-test (TriggerProofTests); pinned by static check #119 |
| Time/Div (in a triggered run) | `SdivSlider` | 🟢 **LIVE per capture (R255-b)** | 🔧 FIXED | Was: window frozen at Run; the knob only re-armed 400 ms after a drag-settle (Stop + full device re-open per change). Now the capture task recomputes pre/post from the cached knob before EVERY capture (RefreshTriggerWindow) — segmented alone still re-arms (its windows are fixed per collector) |
| Math's rolling time phase | — | — | 🔧 FIXED (BUG-016, R255-b) | The rolling math trace drew in its own time region (line 5 rode its OWN sample counter, which paused with every dropped prefix and re-zeroed on formula re-apply). Now: pending queues with absolute indices + AppendStreamAnchored — math draws ON the channels' grid; a lagging operand pairs next tick instead of dropping its partner's samples |

## 5. The Measure tab

| Option | Control | Live? | Status | Notes |
|---|---|---|---|---|
| Statistics panel (n/mean/min/max/sigma/RMS) | `StatsRows` | 🟢 live | 🔧 **RMS+mean drift — FIXED (R275/R636), VERIFIED R653** | **His report: "the longer time passes, the lower RMS reads (factor ~1e-4); mean too."** The since-start accumulators are `sum/count` — mathematically frozen on a stationary signal, and his own steady frequency rules out zero-dilution (a zero in the feed would mint crossings). Vpp CANNOT decay by construction (running min/max never forget). So the decay is either REAL source droop (the ENF board's synthesized output slowly settling) or an app effect the eye can't see. **The census now prints mean/RMS per second** (`meas=Vpp/avg/rms/freq/duty`) — and the discriminator is built in: rolling's meters are since-start, TRIGGER's are per-fresh-capture. If trigger's rms decays over minutes too → the source droops; if only rolling's does → the app. Next paste settles it **R653 — THE COMPLAINT WAS REPRODUCED AND THEN SHOWN CURED.** Under the OLD since-run-start record a 12%-drooping source reads RMS falling 5.5% while Vpp moves 0.00% — 'RMS and mean sag but Vpp is rock steady' is not an arithmetic bug, it is TWO MEASUREMENT LAWS in one panel (min/max LATCH, means AVERAGE), which is why a hunt for a 1e-4 factor could never end. Under the shipped law (rolling record = the VISIBLE WINDOW, R275; fallback is a RATE never a zero, R636) the same source reads RMS -11.1% and Vpp -11.0%: the pair agrees because both describe the span the operator is looking at. 5 laws + controls: `tools/mirrors/mirror_r653_single_and_stats.py`. |
| DMM readout + logging | `Dmm*` | 🟢 | 🔲 | |
| DeepMeasure | `DeepChannelCombo` etc. | 🟢 | 🔲 | |
| Quick chips (Vpp per channel) | `QuickChip*` | 🟢 | ✅ | Agrees with the stats panel |
| A/B time cursors, C/D voltage cursors | `Cursors*` | 🟢 live | 🔲 | Re-applied on new data in mode 0 (R254-a audit said "probably fine"); needs his 1-minute test |
| Measurements gated by A/B | `StatsGateText` | 🟢 | 🔲 | |
| Vpp trend (line 6) | `TrendButton` | 🟢 | 🔲 | |
| Reference A (freeze/diff) | `RefAButton` | 🟢 | 🔲 | |
| Histogram/acq stats | (internal) | 🟢 | 🔲 | |

## 6. History, mask, record, export

| Option | Control | Live? | Status | Notes |
|---|---|---|---|---|
| Capture history ring + load | `HistoryList` | 🟢 | 🔲 | |
| Mask test (build from lib, actions stop/save/log) | `Mask*` | 🟢 | 🔲 | |
| Recorder (channel, disk) | `RecordButton` etc. | 🟢 live | 🟢 | Writes the ACQUIRED volts, pre-transform; ceiling-safe |
| Export data / save-load session / open .enfcap / reference file | `ExportButton` etc. | — | 🔲 | |
| Go-to-sample | `GoSampleBox` | 🟢 | 🔲 | |
| Zoom (A-B window) | `ZoomButton`/`ScopeZoomChart` | 🟢 live | 🔲 | |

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

## 10. Roadmap (post-panel-debug)

Math's own V/div+position · trigger-panel continuity (no stop while rolling) · Single's repro round · BUG-009 (spike-poisoned Schmitt floor) · the maxrev fix deserves its own board-proven round · SuspendUpdates after §14 · SetXRange throttle · IGCC driver fix (the FPS front) · envelope mip.
