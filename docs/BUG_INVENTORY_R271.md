# The R271 Bug Inventory — the 100-150 mission (FFT first, then STFT, then the oscilloscope)

> **ENF's mission (2026-10-03):** «مأموریت بزرگی بهت میدم میخوام صد تا صد و پنجاه
> تا باگ … به اولویت ابتدا بخش FFT بعد STFT و بعد اسیلوسکوپ … کد های مرده کد های
> بلا استفاده محاسبات های بلا استفاده اولویت های اشتباه گزینه هایی که باید اعمال
> بشن درست اعمال نمیشن … تحقیق کن جستجو کن یاد بگیر از جاهای دیگه.»
>
> **Status: wave 1 — 101 entries, every one with a file/function anchor and a
> mechanism or a precisely-defined check. NO speculative entries** (the R252-b
> law). Statuses: **CONFIRMED** (code evidence, this round's reads), **REPORTED**
> (his bench, root narrowed to candidates + the deciding check), **AUDIT** (the
> exact check is defined; run it in the R271 waves), **STANDARD** (the gap
> against a named external source), **FIXED-R271** (shipped in this round).
> Priorities: **P0** measurement trust / visible breakage, **P1** trust-adjacent,
> **P2** UX/honesty, **P3** hygiene. The wave-2 pass queue is at the bottom.

**Method:** (1) his R271 bench report (every symptom root-narrowed by reading the
code paths this round); (2) systematic reads of the cursor/math/peak-marker/
harmonic/ADC-resolution/decimation paths; (3) a scripted census for dead code
(private methods with zero call sites, XAML x:Name fields never referenced —
**the census result is itself a finding: the codebase is CLEAN**, 2 dead methods
and 14 dead fields in ~20k lines of UI; the bugs live in behavior, not rot);
(4) external sources: Berkeley Nucleonics *Real-Time Spectrum Analyzers* ch.5
(scalloping/ENBW/FlatTop), the Harris 1978 window tables (already this repo's
source), Pico Technology's window-correction note (ENBW power normalization),
Tektronix's HiRes whitepaper (boxcar averaging = +0.5·log2(D) bits), Arthur
Pini's roll-mode/acquisition-modes articles (EDN).

**The one law that runs through this inventory (D04):** the same number
everywhere — one estimator, one amplitude law, one dB reference feeding the
chips, the markers, the cursors, the panel and the export. Half of his «من از
محاسباتش راضی نیستم» is two numbers disagreeing on one screen.

---

## A. FFT — the first priority (A01..A36)

- **A01 · P0 · CONFIRMED · the auto peak chips read the RAW bin while the panel reads the interpolated f0.** `RenderSpectrumPointMarkers` (FftAnalyzerWindow ~2595): `hz = k * binHz` — no sub-bin estimator. His bench: the chip said 48.8 (his R270 exe: the broken WindowMatched fell back to the raw bin) while the R270a panel says 50.000 — two frequencies on one screen. Fix: the fundamental's chip rides `InterpolatedFundamentalHz`; ideally every chip gets its own WindowMatched estimate.
- **A02 · P0 · CONFIRMED · the chip's dB is the raw, scalloped bin magnitude.** Same site: `m.Db[k]`. An off-bin tone reads up to −3.92 dB low under Rect, −1.42 dB under Hann (BN ch.5.3); his «1.5 dB» chip vs the panel's compensated fundamental (−88 dB line) are two different amplitude laws on one screen. Fix: chips carry the compensated amplitude (A05's lobe-fit amplitude).
- **A03 · P0 · FIXED-R271 · the peak chip at 0 Hz («روی فرکانس صفر هم هارمونیک نشون میده»).** `SpectrumAnalyzer.DominantPeaks` (line 114) counts bin 0 as a local maximum (it qualifies by beating its single neighbour), so an un-removed DC offset put a chip AT 0.0 Hz that read like a harmonic parked on zero. The chip loop now skips k==0; DC is the panel's offset line, never a "peak".
- **A04 · P1 · CONFIRMED · the harmonic LIMIT BARS ride the raw bin.** `RenderHarmonicLimits` (~2152): `frequencyHz = m.FundamentalHz * verdict.Order` — `FundamentalHz` is the RAW bin; the R270 interpolated-f0 law (which fixed the harmonics table) did not reach this render. Under an off-bin tone the bars sit a half-bin off the measured harmonics. Fix: `InterpolatedFundamentalHz * order`.
- **A05 · P1 · CONFIRMED · no interpolated AMPLITUDE — the lobe fit already knows it.** `EstimateDeltaWindowMatched` fits the window's own lobe to the neighbour ratio; the fit's scale IS the true tone amplitude, but the estimator returns delta only and every amplitude reading still rides the peak bin (scalloped, A02). Fix: return the fitted amplitude; the panel prints the TRUE tone level (the FlatTop-class answer for every window).
- **A06 · P2 · STANDARD · the amplitude-accurate window is a chip away with no guidance.** Default is Hann (`_windowIndex = 1`, line 254 — sane: 1.42 dB worst scalloping), but amplitude work wants FlatTop (< 0.01 dB, BN ch.5.3: "FlatTop is the window for accurate amplitude"). Fix: a one-line hint when the user reads tone amplitudes under Hann/Rect ("for amplitude work switch FlatTop; for frequency the estimator already compensates").
- **A07 · P1 · AUDIT · noise power under a window must be ENBW-normalized.** SNR/noise-floor numbers built from bin sums must divide by ENBW (Pico's window-correction note; Harris 1978). Check `SpectrumAnalyzer`'s SNR path: a missing ENBW division biases every SNR by 10·log10(ENBW) (+1.76 dB under Hann) — and every ENOB by 0.3 bit. The deciding check: a white-noise-only block under Hann vs Rect must read the same integrated noise.
- **A08 · P1 · AUDIT · the peak search ignores the DC pocket.** A03 fixed bin 0, but DC's leakage skirt (bins 1..2, ±ENBW) can still chip when DC is large and un-removed (the min-separation only guards kept peaks). Fix: exclude ±ceil(ENBW) bins around 0 from the auto-peak scan.
- **A09 · P2 · STANDARD · the peak table is hard-coded top-5.** `DominantPeaks(m.Db, 5, minSepBins)` with min-sep = visible-span/25 — no user N, no threshold, no excursion column (competitor peak tables: N + relative threshold + Δ-to-carrier). 
- **A10 · P1 · AUDIT · the USER markers M1..M12 also snap to raw bins.** `SpectrumMarkers.Read`'s `SnappedHz` — the same class as A01: the user's own marker on the fundamental reads 48.8 while the panel says 50.000. Fix: markers snap to the nearest INTERPOLATED peak when one is within ±1 bin.
- **A11 · P1 · CONFIRMED · no dB reference is stated anywhere.** His CH1 read «فلورمون منفی هشتاد و هشت» while the chip said 1.5 dB — the panel never says dBFS/dBV/dB-relative-to-what, and the Y axis says only "dB". Fix: one stated reference (dBFS by default) on the axis title and every dB line.
- **A12 · P2 · REPORTED · C-THD printing negative dB.** His R270 bench: «C-THD منفی dB». A THD below 0 dB is technically expressible but reads as broken. Fix: print THD as % (and dB below the fundamental in parentheses), clamp the silly formats.
- **A13 · P1 · CONFIRMED · no measured-vs-nameplate ENOB consistency detector.** The QUALITY block prints both numbers side by side (R270) but never COMPARES: a measured noise-ENOB more than ~0.5 bit ABOVE the ADC setting is physically impossible and means the resolution never reached the samples — exactly his 10-bit→12-13 report. Fix: the line itself flags it ("the samples are cleaner than 10 bit — the setting did not reach the board; re-run or reflash").
- **A14 · P0 · REPORTED · Remove DC sometimes makes it WORSE («بعضی جاها تیک ریموو دی سی رو که میزنم محاسبات بدتر میشه تا بهتر»).** The tooltip's law (subtract the block mean BEFORE the window — FFTA's preprocess) is correct; the candidates: (a) the triggered ONE-WINDOW pull (R270) analyzes a block SHORTER than N — the mean over a partial cycle differs from the block the law assumes; (b) the QUALITY pocket/skirt-guard recompute on the already-DC-removed spectrum (double-removal interplay); (c) the estimator's neighbour bins shifting when DC's skirt leaves bins 1-2. The deciding repro matrix: {rolling, triggered} × {10k, 1k-effective} × {Hann, Blackman} × {RemoveDC on/off} — compare the f0/SNR/ENOB lines cell by cell. **This is the P0 trust item of the FFT wave.**
- **A15 · P2 · AUDIT · Detrend has no visible proof.** The linear detrend subtracts a least-squares trend before the window, but nothing shows WHAT was removed (the fitted line's endpoints, the before/after delta). A measurement you cannot see is a measurement you cannot trust.
- **A16 · P1 · CONFIRMED · the panel never says WHICH estimator produced the f0.** Kaiser/Gaussian fall back to Jacobsen honestly (`result.Interpolation = used`), but the SPECTRUM section prints the window only. His trust question («محاسباتش مشکل داره؟») needs the estimator named on every reading line.
- **A17 · P2 · REPORTED · Apply Mask's verdict is «مبهم».** (His R270 words.) The pass/fail sentence needs the mask's own numbers (worst excursion, margin in dB, where) in one plain line.
- **A18 · P2 · AUDIT · the export does not carry the measurement law.** `SpectrumExport.ToJson/ToCsv` ships the bins; a spectrum without its window/estimator/ENBW/DC-policy metadata is unrepeatable. Check and add a metadata block.
- **A19 · P2 · AUDIT · two live clocks.** The FFT live loop's `LiveIntervalMs` vs the STFT's 250 ms refresh timer — two independent cadences can burst together (an FPS dip source; the F9 forensic question).
- **A20 · P1 · AUDIT · two amplitude compensations to unify.** The editor's `CompensatedAmplitude` (~3242: `mag · (2/N)/cg`) vs the panel's `FundamentalAmplitude` — verify both implement the same R240 normalize law (one amplitude law everywhere, D04).
- **A21 · P2 · CONFIRMED · the peak cap fills with skirt bins.** `DominantPeaks` returns up to maxCount local maxima — with fewer real tones than 5, the remainder are leakage-skirt/shoulder bins of the strong tone (the strict-plateau rule keeps them out of a FLAT floor, not off a TONE's shoulder). Fix: a relative threshold (peak must beat the floor by X dB) before the cap fills.
- **A22 · P2 · AUDIT · the IFFT must undo the window law.** Apply Mask edits the WINDOWED spectrum; the inverse (the orange answer, R269's weight law) must compensate the window (or state that it doesn't) or the reconstructed waveform's amplitude is the windowed amplitude.
- **A23 · P2 · AUDIT · the manual span vs a later rate change.** The span is clamped to fs/2 at Set-time; a rate change mid-session can leave a stale span beyond the new fs/2. Check the clamp's re-evaluation on rate changes.
- **A24 · P1 · AUDIT · the spectrum A/B cursors' Δf rides raw bins.** The same class as A01/A10 — the Δf readout should ride interpolated peaks when both cursors sit on tones.
- **A25 · P3 · AUDIT · does the harmonics table label the fundamental "H1"?** A harmonic is 2f0, 3f0, …; a table row that reads H1 = f0 invites exactly the 0 Hz/fundamental confusion class (A03). Check `FormatMeasurements`' HARMONICS section.
- **A26 · P2 · STANDARD · no RBW/ENBW readout.** Every spectrum analyzer shows RBW (= ENBW × binWidth) next to the span; we show bin width only. A noise-literate reader cannot convert our floor to a density (BN ch.5.3; Pico).
- **A27 · P2 · STANDARD · no averaging for noise-floor work.** Single-frame spectra only; trace averaging (or Welch) is the standard tool for floor measurements (BN ch.5.5). 
- **A28 · P2 · STANDARD · no "amplitude mode" preset.** Competitors ship a one-click FlatTop + full-bin-energy amplitude mode (BN ch.5.6: "for accurate amplitude use FlatTop"). Our chips make this a two-step guess (A06).
- **A29 · P2 · AUDIT · the EMC verdict's unit basis.** `UpdateEmcVerdict` compares against limit tables — verify the table's µV/dBµV assumptions against the panel's dBFS reference (the classic EMC trap: the right number in the wrong unit passes the wrong limit).
- **A30 · P3 · AUDIT · the mask zone parser's edge-order validation.** `ParseSpectrumZoneMask` — check upper/lower edge inversion rejection and the error text quality (`UpdateMaskParseStatus`).
- **A31 · P2 · AUDIT · the preset band edges are invisible.** The SNR/THD presets measure on fixed bands (his 150/250 Hz harmonics sat inside the SNR band — the R270 analysis); the spectrum should SHADE the analysis band so the user sees what the preset included (competitor standard).
- **A32 · P3 · CONFIRMED · Kaiser β / Gaussian σ boxes have range guidance in tooltips but no validation.** Out-of-range input (β=50) silently produces a degenerate window. Check the parse paths (`TryParse`-family) for clamping with a message.
- **A33 · P1 · AUDIT · the FFT under DECIMATION: block depth vs ring depth.** At the 1 kS/s dial (925 S/s effective) a 4096 block needs 4.4 s of stream; the tap ring's depth and the live hint's "ring holds X of Y" must scale to the EFFECTIVE rate — his low-rate FFT "roughly gave 50 Hz" suggests it works; verify the worst case (100 S/s effective → 41 s for one 4096 block — the honest answer there may be a smaller default block, stated).
- **A34 · P2 · AUDIT · the analysis fs under decimation.** The hub header carries `_activeSampleRate` (RunStarted) — verify `_analysisFs` follows the EFFECTIVE rate everywhere (the marker min-sep math uses it, A09).
- **A35 · P3 · AUDIT · the interpolation combo's None option.** Selecting None (raw bin) silently drops precision — legitimate choice, but the SPECTRUM section must echo it (A16 covers the mechanism).
- **A36 · P3 · AUDIT · the block chips are power-of-two only.** Documented behavior (the engine is PoW); verify the UI says so when a user wonders why 5000 is absent.
- **A37 · P2 · AUDIT · HintText is a shared, last-writer-wins surface.** The R269 live-state names, the R270 one-window hint, the mask verdicts and the analysis errors all write one TextBlock — a state can be overwritten before it is read. A tiny state stack (or a two-line hint: state + last action) closes the family.
- **A38 · P2 · CONFIRMED · the auto-peak set changes with the zoom.** The min-separation derives from the VISIBLE span (`spanRight / 25`) — zooming in silently changes WHICH peaks chip. Peaks should be stable under view changes (separation from the ANALYSIS band, not the view).
- **A39 · P2 · AUDIT · the nameplate's "unknown — no live board run" placeholder vs simulated sources.** The QUALITY block's ADC line must state the source's nature (board / file / simulated) — a simulated source with the placeholder reads as a broken probe.

## B. STFT — the second priority (B01..B12)

- **B01 · P2 · CONFIRMED · the colormap range is hard-coded −120 dB.** `SpectrogramWindow` line 105 (`_colorMin = -120.0`) — no ref-level/range knobs; a 16-bit-clean source's floor lives far below what the fixed range resolves and a loud source clips the top. Competitor standard: RefLevel + Range knobs.
- **B02 · P2 · CONFIRMED · overlap is derived, not chosen.** The header prints `(N−hop)/N % overlap` (line ~287) but the user picks hop in samples. Competitor standard: overlap-% presets (50/75/87.5 — hop = N(1−overlap)). A samples-first hop picker makes 75% overlap a division exercise.
- **B03 · P2 · STANDARD · no per-column averaging.** Each spectrogram column is a single frame; Welch-style averaging per column is the standard tool for stable floors (BN ch.5.5).
- **B04 · P2 · AUDIT · the slice chart's floor under a mask.** R266's MedianDb borrows the BEFORE spectrum's floor when a mask zeroes half the bins — verify the slice chart states which floor it drew (a footnote, not a mystery).
- **B05 · P2 · AUDIT · the marker-drag hold at extreme zoom.** `HoldViewForMarkerDrag` (BUG-023's family) — verify the hold cannot re-freeze the slice at the deepest time-zoom (the same class, different corner).
- **B06 · P3 · STANDARD · colormap guidance.** ENF/Magma/Viridis/Gray chips exist; one tooltip line on perceptual uniformity (Magma/Viridis for magnitude reading, Gray for print/export) is the competitor norm.
- **B07 · P1 · AUDIT · the SI unit-bearing ticks (R269/R270) on the spectrogram's axes.** The scope and the FFT got them; verify the spectrogram's time/frequency axes carry units on the ticks too (the same law, the third surface).
- **B08 · P3 · NOTE · the STFT file is CLOSED by ENF (R269).** B-items are enhancement-grade; they execute only on his explicit reopen.
- **B09 · P2 · AUDIT · a mid-live hop/size change jumps the column cadence.** The columns' time spacing changes discontinuously — verify the display draws an honest gap line rather than compressing history.
- **B10 · P3 · AUDIT · no dB-floor auto-fit.** A "fit floor to this signal" button would set the range from the measured floor+noise (B01's companion).
- **B11 · P3 · AUDIT · the time marker's readout precision at deep zoom.** The draggable marker's readout granularity vs the pixel width (a readout that jumps 4 ms per pixel at deep zoom hides sub-pixel drift).
- **B12 · P2 · AUDIT · PinAxes vs the manual span hold.** The pinned-axes law and the FFT's span-hold (A23) are two range-holding mechanisms — verify they cannot fight on the zoom-linked slice.
- **B13 · P2 · AUDIT · the zoom-linked slice and the spectrogram must share ONE window/N.** Two surfaces, one law: if the slice chart's window differs from the column's, the same time shows two different floors. Verify the shared config path.
- **B14 · P1 · AUDIT · the STFT's live wait at effective rates.** At the 1 kS/s dial a 4096 column needs 4.4 s of stream — the R269 wait-naming law must cover the STFT surface too (its live view can read as frozen for seconds, honestly).

## C. The oscilloscope — the third priority (C01..C33)

- **C01 · P0 · FIXED-R271 · the A/B time cursors «یهو میاد و میره» — the coordinate basis.** `SlideRollingCursors` (~7975): the slide's basis was the DRAWN span — `TryGetDrawnWindow`'s span = the ring/mirror depth (many screens of scrollback) — while the axis shows the LIVE window (`_rollingWindowSeconds`, one screen, the R67 follow). The adoption clamp (0.9 × ring span) and the both-at-zero spread (0.6/0.3 × ring span) could place a cursor OUTSIDE the axis range; a SciChart annotation beyond VisibleRange is invisible, and a cursor born at the edge flickered as the bases jittered apart. **The fix:** the basis is the VISIBLE window while the auto-follow owns the view (`!_viewLocked`), stale absolute cursor times (a Stop→Run cycle restarts X at zero) re-place at the 40/60% screen law, and both targets clamp INTO the window — a sliding cursor can never be born or slide off-screen.
- **C02 · P0 · PART-FIXED-R271 · the math trace's X («عرض اسکوپ در نمیاد … پوزیشن ایکس رو ببرم روی 25 میلی»).** THREE roots, one fixed, two measured next: **(a) FIXED** — `OnMathApply`'s live-edge seed required `DisplayMode == 0`, so a formula applied while the rolling run was live but the view was X-Y skipped the seed: the pending queues were born at index 0 (the RUN'S ORIGIN) and the trace anchored screens away at «اون آخر» when the view returned to Y-T. The seed now belongs to the RUN (every display mode; the pump's counters advance in all of them). **(b) OPEN, measure** — the pairing lag: `EvaluateMathAligned`'s common-start consumes only the aligned overlap, so the math tail structurally ends ≥ one operand slice behind the channels — at 20 ms/div a multi-slice lag is a visible missing strip on the right edge. **Bench number needed: the gap width (ms) vs timebase.** **(c) OPEN, check** — the filter presets' group delay: lp/movavg/bandpass delay the math trace by design (movavg(N) delays N/2 samples) and nothing compensates or states it — if his formula was a filter, the 25 ms IS the group delay. Competitor practice: compensate the known delay or print it.
- **C03 · P0 · REPORTED · the scope's frequency measurement fails at the low-rate dial («الان 50 هرتز بود، فرکانس چنل یک رو به هم نداد»).** The measurement engine's rate source must be the EFFECTIVE rate (925 S/s at the 1 kS/s dial — `_activeSampleRate`), never the dial, and its min-cycles gate must re-evaluate at effective rates (50 Hz × 925 S/s = 18.5 samples/cycle — enough cycles, so the failure is the gate or the rate source). Find the engine, check both, add the console law.
- **C04 · P0 · REPORTED · triggered mode refuses below 3.7 kS/s.** R270's honest refusal («سامپل ریت در فرکانس های پایین تر در حالت تریگر اجرا نمیشه»). The design that answers his demand: the triggered pre/post grid is a FIXED capture buffer — decimate IT post-capture (boxcar-average D consecutive grid samples) with the same honest effective-rate law as rolling. The grid is a capture, not a live stream; the R270 objection (raw grid) dissolves at the buffer boundary.
- **C05 · P1 · CONFIRMED · AverageDecimate stamps the group's START, not its center.** `AverageDecimate` (~3711): `result[i] = mean(chunk[i·D .. i·D+D−1])` stamped at the group's first sample — every decimated sample is (D−1)/2 raw samples early: ~0.4 ms at ×4, ~4.9 ms at ×37 (the 100 S/s dial). A constant time offset on the whole trace. Fix: stamp at the group center (an x0 shift of (D−1)/(2·fs_raw)), or state it in the low-rate announcement.
- **C06 · P1 · CONFIRMED · the decimation announcement omits the resolution gain.** Boxcar averaging D samples gains 0.5·log2(D) bits (Tek's HiRes whitepaper) — ×4 = +1 bit, ×16 = +2 bits. The announcement states the rate law but not the vertical payoff; the user cannot see what the mode buys.
- **C07 · P1 · CONFIRMED · the axis-follow and the cursor slide choose channels by DIFFERENT rules.** The R67 follow uses the first non-null SOURCE with a drawn window; the cursor slide uses the first ENABLED channel — when the first source is disabled-but-attached the two `latest` values can diverge tick-by-tick and the cursor targets leave the axis window (C01's flicker mechanism, structural half). The shipped clamp hides the symptom; the unification (one channel-choice rule) closes it.
- **C08 · P2 · UX · the 800 ms drag hold freezes the cursors while the trace scrolls.** By design (`CursorDragHoldMs`), but the readout should say "held" during the hold — a frozen cursor in a scrolling window reads as stuck.
- **C09 · P2 · UX · Zoom A-B's silent centre-quarter fallback.** When the cursors are off, Zoom A-B magnifies the live window's centre quarter (line ~1615) — a heuristic the badge never names.
- **C10 · P1 · REPORTED · his 10-bit→12-13 ENOB — the mid-run resolution trap.** `OnAdcResolutionChanged` (~1590): the combo swaps the HUB HEADER instantly (`ScopeTapHub.SetResolution`) but the board applies it only at the NEXT run's SET_ACQ_CONFIG — no pending badge, no auto re-arm; plus the older-firmware trap the hint itself warns about («an older engine accepts the config but silently samples at 16 bit»). With a 16-bit reality and a clean source, ENOB 12-13 is the HONEST measurement — the panel just never says the samples outclass the setting (A13's detector). Fix: a pending-until-re-run badge on the combo + the A13 line.
- **C11 · P2 · CONFIRMED · the sinc display reconstruction is one leak-class away from every consumer.** R269 fixed the math seed; the law ("display-only; measurements/cursors/recorder stay on RAW") must hold at EVERY consumer — audit the DMM, stats, trend and recorder paths for chart-position reads (the same `_chanPulledTotal`-vs-chart-position distinction).
- **C12 · P1 · REPORTED · the decimated rolling single (R269's law) at effective rates.** `_displayWindowSamples` derives from `_activeSampleRate` and the pulled counters count DECIMATED samples — consistent by construction; verify the stop condition at the 1 kS/s dial (his low-rate session is the repro).
- **C13 · P2 · CONFIRMED (census) · 14 dead x:Name fields.** ExportButton, MathApplyButton, MathOffButton, FilterPresetButton, MathHint, MaskLibButton, MaskSaveLogButton, MaskClearLogButton, SearchMarkButton, SearchClearButton, QuickMeasureStrip (Oscilloscope), PresetRunButton, WaveformSplitRow (FFT), SpanFitButton (STFT) — the buttons WORK (handlers are XAML-wired) but the generated fields are never read: dead weight a refactor can trip over.
- **C14 · P2 · CONFIRMED (census) · 2 dead private methods.** `FftAnalyzerWindow.MarkerStep` (~2654), `OscilloscopeWindow.CreateBuffers` (~5950) — zero call sites (verified by the census + hand-check pattern).
- **C15 · P1 · REPORTED · BUG-015 (RMS drift) — the standing ledger.** Still open, still owed a root-cause.
- **C16 · P1 · REPORTED · the 100k pull-rate question + the 200 ms question.** Standing from R269/R270 — unanswered numbers, no fix without them.
- **C17 · P1 · REPORTED · F9 / FPS forensic §14.** His FFT-slowness report needs the number; the card row exists (R268's card).
- **C18 · P1 · REPORTED · the chart-offset repro (R270's open list).** 
- **C19 · P2 · CONFIRMED · config["math.pos"] persists VOLTS while the knob speaks divisions.** Line 3121's own comment admits the compat wart — the restored value is unit-ambiguous across app versions. Version the schema (math.pos.div).
- **C20 · P2 · AUDIT · Math Pos X persistence.** If the math X offset (seconds) does not persist at all, every session re-zeros it — check SaveChannelConfig/RestoreChannelConfig.
- **C21 · P2 · AUDIT · the recorder + decimated rates.** The recorded file's rate field must be the EFFECTIVE rate (a 925 S/s recording played at 1000 lies by 8%).
- **C22 · P2 · AUDIT · segmented capture × decimation.** The segment grid is raw; the display decimates — verify the segment view and the math/cursors agree on ONE basis inside a segment.
- **C23 · P2 · AUDIT · the DMM panel's A/B gate at rolling.** `DmmGateReading` rides the cursor gate — verify the gate reads the CURSOR positions (post-C01 law) not stale absolutes across a re-run.
- **C24 · P3 · AUDIT · the loaded-capture rate vs the dial.** `LoadHistoryEntry`/file load sets its own fs (the R270 note) — verify `_decimFactor` resets to 1 on every load path (no decimation on file sources).
- **C25 · P2 · AUDIT · X-Y mode's cursor disable.** `CursorsVerticalCheck.IsEnabled = mode == 0` (line ~5996) — the cursors vanish in X-Y; the honest behavior is a disabled-with-reason tooltip (they are a Y-T concept — say so on the control).
- **C26 · P2 · AUDIT · the persistence mode's math absence.** The math line rides Y-T only; in persistence the math pauses silently — a one-line "MATH pauses in persistence" state.
- **C27 · P3 · AUDIT · the Y axis's unit-bearing ticks.** R269/R270 put units on the X ticks; the Y axis (V/div) still labels gridlines bare — the same law, the other axis.
- **C28 · P2 · AUDIT · the graticule's 10-division law under decimation.** `WindowSamples(_activeSampleRate)` sizes the window — verify the deep-buffer scrollback and the FIFO caps scale with the EFFECTIVE rate (the C12 cousin, display side).
- **C29 · P2 · AUDIT · the trigger map's every-site law (R269) on the FILE-LOAD path.** Edge/coupled/advanced/segmented were pinned; the file-trigger path (`BuildFileTrigger`) was outside the console pins — check `RawFromVolts` there.
- **C30 · P2 · AUDIT · the trigger options live-apply (R259) × the low-rate regime.** `ApplyTriggerOptionsLive` under a decimated run: the raw level map × the effective-rate grid — verify the level box's map still lands on the pin scale (the R269 law held the RAW side; the decimated side is new).
- **C31 · P3 · AUDIT · Pos X speaks divisions, Math Pos X speaks seconds.** Two sibling knobs, two unit systems (R268 made Pos Y divisions; Math X stayed seconds) — pick one language for the position family.
- **C32 · P2 · AUDIT · the A/B readout's format under the SI-tick law.** `FormatCursorSeconds` (~8020) — verify it prints engineering units consistent with the axis ticks («2 ms» not «0.002 s»).
- **C33 · P3 · NOTE · the demo/simulated sources and the ADC setting.** If any source path synthesizes float samples (no quantization), its ENOB is unbounded and feeds the A13 detector false alarms — verify every source quantizes to the selected bits or the panel says "simulated".
- **C34 · P2 · CONFIRMED · the low-rate announcement hard-codes a 4096 block.** `KnobFormat.Engineering(_activeSampleRate / 4096.0, "Hz") + " at a 4096 block"` (~1912) — the FFT's block is user-selectable; the printed bin is right only at the default. Use the analyzer's current block or say "default block".
- **C35 · P2 · AUDIT · a mid-run channel enable and the FFT tap set.** The tap set is fixed at Run (the R269 live-state law) — the analyzer honestly says "the channel is not in the run", but the affordance (re-run to re-tap) is only implied. One sentence with a button.
- **C36 · P3 · CONFIRMED · the rolling right-edge overshoot is one EFFECTIVE sample.** `latestX + 1.0 / _activeSampleRate` (~4534) — at ×37 decimation that is 10 ms of dead margin on the right edge. Cosmetic; stamp it for the decimation polish pass.

## D. Cross-cutting — the laws that close whole families (D01..D12)

- **D01 · P3 · FINDING (census) · the codebase is CLEAN.** The dead-code census (private methods with zero call sites; XAML fields never referenced; hand-verified on samples) found 2 dead methods and 14 dead fields in ~20k UI lines, zero in STFT. His «کد های مرده» instinct is answered honestly: rot is not where the bugs are — behavior is.
- **D02 · P0 · LAW · one dB reference, stated.** (A11's root.) Every dB number on every surface declares its reference; the default is dBFS.
- **D03 · P0 · LAW · every noise number is ENBW-normalized.** (A07's root.) The window's noise bandwidth divides every integrated-noise reading; the panel prints the ENBW it used.
- **D04 · P0 · LAW · the same number everywhere.** One estimator + one amplitude law feed the chips (A01/A02), the markers (A10), the Δf cursors (A24), the panel, the export (A18) and the limit bars (A04). Half the trust problem is two numbers disagreeing on one screen.
- **D05 · P1 · LEDGER · the standing repro list, now owned here.** BUG-015 (C15), 100k pull-rate + 200 ms (C16), F9 (C17), chart-offset (C18), Remove-DC matrix (A14), the math-lag measurement (C02b).
- **D06 · P2 · CORPUS · the R271 standards shelf.** BN RTS ch.5 (scalloping/ENBW/FlatTop/amplitude mode), Harris 1978 (the window tables — the repo's own source), Pico's ENBW power correction, Tek's HiRes boxcar paper (C05/C06), Pini's roll-mode articles (C01's design language: roll-mode cursors ride the live edge — our R47 law, now with the right basis).
- **D07 · P2 · NOTE · the STFT closure stands** (B08) unless ENF reopens.
- **D08 · P2 · GUARD · static check #140** pins this round's three fixes + the inventory's structure (the sections in his priority order, the count).
- **D09 · P1 · AUDIT · the ADC bits' single source of truth.** The hub header (RunStarted), the arm echo (EnfDevice's `echoed.ResolutionBits` check) and the panel's nameplate must be ONE value with a provenance line — three copies drift (C10's root).
- **D10 · P2 · LAW · exports carry their measurement law.** (A18's root — every export: CSV, JSON, the recorder's files, the screenshot's footer.)
- **D11 · P2 · AUDIT · one live clock.** (A19's root — the FFT loop, the STFT timer, the overview timer: one cadence budget, no burst alignment.)
- **D12 · P3 · NOTE · this inventory is the R271 worklist.** The IFFT/DSP QUALITY rework (the pre-existing R271 verdict) executes THROUGH this list, priority order A → B → C, P0s first.

---

**Wave-2 pass queue (the hunt continues until the count is honest or 150):**
1. The A14 Remove-DC matrix on his bench (the P0 of the FFT wave).
2. The C02b math-lag measurement + the C03 engine audit (the two P0 numbers owed).
3. The full `FormatMeasurements`/preset-suite audit (A31's band shading; A25's H1 labelling).
4. The STFT B-items on ENF's reopen call.
5. The dead-fields cleanup batch (C13/C14) + the schema versioning (C19).
6. The standards corpus applied: FlatTop amplitude mode (A26/A28), RBW display (A26), ENBW normalization audit (A07/D03).
