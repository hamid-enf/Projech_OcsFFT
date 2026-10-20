# AUDIT V3 — adjudication of ReportClaudeV3Udates.txt (R124 base, 0c2a5fa)

The third external audit (Claude round 3, IN PROGRESS — sections A(17),
B(partial), K-initial D-01..D-03, designs U1..U6, UX X1..X13). Every
finding below was re-verified against the LIVE code 2026-10-20 BEFORE
any acceptance (the report's own honesty block: no compiler, no build,
line numbers from its zip — drift was checked at every site). Rule:
nothing is fixed on the report's word; every accepted fix lands as a
round with a Python mirror first, SelfTest cards and a static check.

## Verdicts — Section A (scope path)

| id | verdict | live evidence | action |
|---|---|---|---|
| A-01 | CONFIRMED (crash class) | StreamEnvelope.Process (ScopeAcquisition ~384) has NO empty guard while Averager/StreamAverager do (S10-01: `if (chunk.Length == 0) return chunk;`). carry+empty: pairs=0, consumed=-1, `chunk[-1]` throws. Reachability: decimated slices can be empty at low rates (the S10-01 comment's own scenario). | R125: `if (chunk.Length == 0) return new double[0];` (NOT `return chunk` blindly — keep carry semantics: an empty chunk must not touch the carry; returning the empty input is the house convention). |
| A-02 | CONFIRMED | `_out[2k]=_minVal[_minHead]` unchecked; Push skips non-finite; Reset doesn't clear arrays → all-NaN window emits 0.0 (fresh) or stale (post-Run/Stop) = a plausible phantom line, against R19. | R125: emit NaN/NaN when min/max count==0. |
| A-03 | CONFIRMED (HIGH) | OscilloscopeWindow.ApplyChannelFrontEnd (the triggered path, ~4906) calls Process WITHOUT SetSampleRate; the only SetSampleRate sites are AutoSweep (3293) + drain tick (7319). ScopeChannel `_fs=1.0`, `_hpfA=1.0` (a=1 → AC passes DC unchanged), `_lpfA=0` (→ BW limit pins output to 0). Fresh session → Normal/Single first = broken AC / flat-zero BW. Stale-rate variant: triggered path silently inherits whatever rate the last rolling tick set. TriggeredCaptureResult carries no rate field. | R126: set the rate from `_sources[ch].SampleRateHz` (the capturing source's own clock, already used by PushCaptureHistory one screen below) inside ApplyChannelFrontEnd before Process. |
| A-04 | REAL PHYSICS, deliberate design — OWNER DECISION | R260 comment at ApplyChannelFrontEnd: "their AC-capacitor state stays continuous across windows, exactly like the rolling drain" — deliberate. The physics point stands: disjoint triggered windows + AC step → exponential artifact up to ~248 samples (simulated: window-2 mean +0.28 V on a 3.3 V step); the state carries BETWEEN captures (unrelated experiments share a capacitor). | Decide: (1) PrimeAc per triggered window (real-scope re-trigger behavior; breaks the R260 continuity on purpose), (2) keep + document + show a "settling" state, (3) prime only on topology change (new session/source/coupling). Recommendation: (1). NOT silently changed. |
| A-05 | CONFIRMED | ScopeChannel.Process (~314,330): NaN/Inf (incl. probe×scale overflow) → `_hpfY/_hpfPrevX/_lpfY` NaN forever until Reset. The sibling StreamAverager has the exact skip-law (~315). | R125: non-finite v → output NaN, state untouched (same law, same comment shape). |
| A-06 | CONFIRMED (label honesty) | ChannelFrontEndState Summary always prints "BW 20 MHz" (ScopeChannel ~137); at fs=1 MHz alpha≈1 → pure passthrough. The state is built INSIDE ScopeChannel (~225) which owns `_fs` → plumbing is one parameter. | R126: pass _fs; when fs/2 < 20 MHz print "BW limit inactive below 40 MSa/s"; add `BwLimitActive`-grade state if a consumer needs it. (After A-03 the rate is always real on both paths.) |
| A-07 | CONFIRMED (HIGH for short windows) | MeasurementMath.Frequency (~425): born-high `rising.Add(i0)` marker enters the spans; marker+1 real edge → 1 (wrong) span instead of NaN; marker+2 → median of [partial, full] = mean → up to +15% (Python-verified by the auditor; reproduces by reading). R58 comment: added so Phase wouldn't NaN on a console fixture — but Phase = Delay×Frequency (Phase body), NOT edge-pairing, so removing the marker from the SPAN math only makes Phase honest-NaN there. | R127: marker never opens a span; spans between real edges only; <2 real edges → NaN. Adjudicate the R58-era cards at fix time (the report's own test list). Add finite-skip in the crossing loop (prev=NaN stamps f=0 today). |
| A-08 | CONFIRMED at contract level (HIGH when exposed) | TriggeredAcquisition.CaptureMulti (~130): chunks pulled per channel and PRE/POST assembled by chunk-local index; the "lockstep keeps the channels aligned" comment asserts an invariant nothing enforces. PumpedSampleSource.Generate returns min(count, buffered) (StreamPump ~589) and sources carry independent `_drained/_emitted`; any earlier uneven consumer (AutoSweep per-channel Generate with skips, mode switches) desynchronizes the absolute bases; pre-rings then hold different absolute spans while TriggerIndexInWindow claims one index → skew = (emittedA - emittedB) samples. Same pattern in CaptureMultiAdvanced. `_emitted` already exists as the absolute clock. | R128: align by ABSOLUTE index — per-round common-prefix consumption with per-channel pending surplus (works for ANY ISampleSource), or equalize on SamplesEmitted at entry; design in the round. Worst consumer harm: Phase/Delay between channels + XY. |
| A-09 | CONFIRMED (precision + cost) | Delay (~527) `return bestLag / sampleRateHz` — integer lag; ±0.5 sample error dominates phase at high Oversampling... (at 20 samples/period ±9°). O(N·2·maxLag) ≈ 2e9 at 1M/1024. | R127: parabolic interpolation of the score curve around bestLag (neighbors recomputed or tracked); R19 finite-only means/pairs while in there (NaN input today → delay silently 0). FFT correlation (FftEngine) deferred as its own item. |
| A-10 | CONFIRMED (latent) | TopBase `hist[modeA] * 32 < count` int overflow above ~67M samples; today post-decimation ≤5M hidden it. | R125: one `long` cast. |
| A-11 | CONFIRMED (inconsistent NaN law) | Statistics (~121): NaN poisons Mean/StdDev/Rms/AcRms, Count includes NaN, Min/Max ignore it. Median (~170): Array.Sort sinks NaN first → biased median. TopBase (~229): NaN → bin 0 via the clamps (both clamps DO exist — no crash); `min=x[i0]` seed NaN-freezes min. Percentile: read at fix time (same sort family). RunningMeasurements has the house law already (finite-only + NonFiniteCount). | R125: ONE law across Statistics/Median/Percentile/TopBase — finite-only, Count = finite count, explicit empty-of-finite outcome (all-NaN result + Count 0). |
| A-12 | CONFIRMED as UI semantics, NOT a math bug | PulseWidthRule (~15138): `Rising → Negative` is DELIBERATE and documented ("the chosen edge CLOSES the half-pulse"). The combo label still reads Rising/Falling in Pulse mode → users read it as polarity (Textronix-style +Width). | R129 (small UI): relabel the combo entries in Pulse mode (Rising-close = negative pulse / Falling-close = positive pulse) or polarity-primary labels. Owner-visible wording; keep the mapping. |
| A-13 | CONFIRMED | NthEdgeRule call (~10068): `edge != Falling` → Both silently = Rising; NthEdgeTrigger itself (AdvancedTrigger ~600) judges every crossing with one bool — "both" needs an alternating-state counter. | R129: short-term honest label/disable Both in Nth mode (or hint text); alternating counter only if wanted. |
| A-14 | CONFIRMED-LOW (transient) | RunningMeasurements: `_upArmed=true` at rest (R282z) + born-high first sample stamps _crossings at absIndex 0 (~1058) → first interval = partial → MedianUpInterval wrong until ≥2 real edges; the median self-heals as intervals accumulate. Duty pairing (408) equally shifted for the born-high start. | R127 (with A-07): a born-high pseudo-stamp must not open an interval (design: skip-first-interval flag or don't stamp until the signal has been seen below mid; born-LOW first-rise preservation (R282z) unaffected). |
| A-15 | CONFIRMED (performance) | InterpolateSinc.ResampleKernel (ScopeAnalysis ~85): 3 trig calls × 32 taps × dense outputs; `s` takes only `2·Taps·factor` distinct values → a per-(factor) polyphase table (32·factor doubles) is bit-exact. ValueAt (cursor one-shot) stays direct — negligible. | R130: table built per (factor) once, cached; parity proof by mirror (bit-identical). |
| A-16 | CONFIRMED | AcquisitionStats.Add (Welford) no guard — one NaN poisons the whole stats history; Histogram1D.Build: NaN → bin 0 silently (clamps exist; (int)NaN → clamped 0). | R125: skip non-finite in Add; skip in Build (counts stay honest). |
| A-17 | CONFIRMED | WaveformRuleStream RiseTime/FallTime (TriggerCombo ~485-510): `_rfAnchor=index` long; `rise=(index-anchor)/fs` integer — a 1.4-sample true rise reads 1 or 2. FractionalCrossing already exists in the same class. | R127: fractional anchors via FractionalCrossing on threshold crossings. |
| AS-01 | CONFIRMED | OnAutoSet min/max over last 4096 RAW samples, no finite guard, no robustness: one spike (or +Inf) owns the scale. | R126: robust span (TopBase or 0.5/99.5 percentile) + finite skip. Independent of the U6 redesign. |

## Section B (FFT/windows) — partial, provisionally accepted
"Verified correct" list (window coefficients, NormalizeOneSidedAmplitude
with/without Nyquist doubling, WindowGain facts) is taken as provisional
until B completes; FftEngine/STFT/IFFT/SpectralDescriptors unexamined by
the auditor yet — no claims either way here.
R135: independently verified — the three listed claims were RE-PROVEN
here (numpy FFT physics, the Harris constants, scipy's own windows as a
third-party referee; mirror_r135, 42 laws): all true, incl. the odd-N
top-bin law he did not list. R136-R138 (our own audit, since his B
remains partial): FftEngine+FftMetrics verification mirrors all pass — the
radix-2/packed transforms track numpy, the STFT frame laws hold,
the metrics' definitions land on closed-form numbers. Section B's
column is therefore closed by proof end-to-end; what remains
unpublished is HIS B..J text, not our verification.

## Section K (dead code) — D-01/D-02 CONFIRMED dead-in-production
Zero production constructions verified by grep for: PulseWidthTrigger,
RuntTrigger (D-01 — the live path is WaveformRuleStream since R168-analog),
FftPeakDetector, SearchAndMark, ProtocolAutoDetect, LaneRules,
AudioWeighting, WorkbenchHub, KnobModel, LaneMeasurements (D-02).
OWNER DECISION per class: delete vs wire. Recommendation: D-01 delete
(the decoys actively mislead audits); D-02 ProtocolAutoDetect → WIRE
(needed by X7/U-roadmap), SearchAndMark → wire to X6 find-bar,
AudioWeighting → wire when U2 lands, the rest delete. D-03 (Roslyn
source-of-truth scan) needs a net10 SDK machine — carried as a standing
TODO; grep-based census is the interim law.

## The fix-round plan (from this extraction; each mirror-first)
- **R125 — finite honesty**: A-01, A-02, A-05, A-10, A-11, A-16.
- **R126 — rate truth**: A-03, A-06, AS-01.
- **R127 — frequency/time truth**: A-07, A-14, A-09, A-17.
- **R128 — lockstep truth**: A-08 (CaptureMulti + CaptureMultiAdvanced).
- **R129 — trigger-UI semantics**: A-12, A-13.
- **R130 — sinc table**: A-15.
- A-04 and D-01/D-02 and the U/X roadmap: owner decisions (below).

Known interactions to respect: A-03 makes AC actually filter on
Triggered windows (bench-visible); A-07/A-14 change frequency readings
on born-high/short gates from plausible-wrong to NaN/exact — existing
SelfTest cards that assert the old numbers must be individually
adjudicated in-round, never blanket-edited.

## U1..U6 + X1..X13 — designs, NOT bugs (parked, sequenced)
- U1 (3-4 ch scope), U2/U3 (real-time multi-FFT engine + compute
  modes incl. coh/waterfall), U4 (unified recorder), U5 (Spectral
  Lab/IFFT→DAC), U6 (full Autoset spec). These ride AFTER the fix
  campaign, in the report's own order (engine before the windows that
  consume it). U6 CONFLICTS with the standing R282y law unless the
  current rescue behavior remains the default button and the full
  Autoset is an explicit mode (the report itself proposes exactly
  this: Rescue-only menu item preserved). OWNER DECISION.
- X1..X13 predate R124: the report's LA complaints #8 (MaxHeight 340
  panels) and the equal-cell time axis were already fixed by R124
  (scrollable decoder page + EngineeringFormat.TimeTick). The rest
  (bus lanes, query bar, decoder wizard, minimap, command palette,
  workspaces, Digital Workspace merge) stay queued as UX roadmap;
  several overlap L2/L3 backlog language — one queue, not two.

Report sections C..J, rest of B/K: not yet published by the owner;
adjudicate each drop on arrival the same way.

## Campaign progress (updated as rounds land)
- R125 (`a70c72e`): A-01, A-02, A-05, A-10, A-11, A-16 CLOSED.
- R126 (`6136030`): A-03, A-06, AS-01 CLOSED.
- R127: A-07, A-09, A-14, A-17 CLOSED. Addendum found in-round:
  DeepMeasure carries its OWN born-high marker (`rising.Add(0)`) —
  a deliberate batch-cycle semantic (cycle 0 measured from record
  start, R59 goldens), NOT the A-07 defect shape; left untouched
  and flagged here for the auditor's section on cycle engines.
  Also: Delay's sub-sample parabola is ill-conditioned on flat
  peaks at very high Oversampling (100+ samples/period, 600-sample
  gate: 0.41 vs the integer's 0.6 samples) — the FFT-phase
  refinement is the named future step for that regime.
  [R134 superseded that step: the census showed Delay/Phase (and
  Frequency/Median + Area/Overshoot/Preshoot/AddMeasurement) have
  NO production callers — the live paths are RunningMeasurements
  and DmmAnalysis' own counter. The refinement is moot until a
  two-channel phase/delay measure is wired (a feature decision);
  A-07/A-09's fixes stand as golden-tested API truth.]
- R128: A-08 CLOSED. In-round addendum: a SECOND skew source the
  report did not name — the dry-trigger round discarded sibling
  chunks on `continue`. Both are covered by the one law
  (entry equalization + trigger-led rounds).
- R129: A-12, A-13 CLOSED. Both is real in Nth Edge (BothEdges over
  stream + batch; directed counting bit-identical); the Pulse-mode
  edge combo names the polarity it selects — the closing-edge
  mapping itself was the documented law, the words were the bug.
- R130: A-15 CLOSED. Polyphase (sinc, win) table for power-of-two
  factors (bit-exact by IEEE decomposition); others keep the direct
  loop. ValueAt parity re-proven at every node.
- R131: A-04 CLOSED (owner decision = Prime). Triggered windows no
  longer inherit the capacitor (+1.69 V ghost measured); the rolling
  drain's continuity stands untouched via save/restore.
- R132: D-01 CLOSED (deleted). The decoys and their 302 card lines
  are gone; the laws they witnessed ride live doors; absence pinned.
  CAMPAIGN COMPLETE for A-01..A-17 + AS-01 + D-01. D-02 + U/X remain
  owner decisions; sections B-J of the report remain unpublished.

## CAMPAIGN CERTIFICATION (R139, closing census)

The V3 follow-through is complete and mechanically censused
(mirror_r139; battery 405/405 at R282.240):

- Section A (A-01..A-17 + AS-01): closed in R125-R131.
- Section K: D-01 deleted (R132); D-02 remains an owner decision
  (asked, skipped by the owner 2026-10-20 — parked, untouched).
- Section B: closed BY PROOF — his three provisional claims
  re-proven (R135) and the engines he never examined verified by
  us (FftEngine R136, STFT R137, FftMetrics R138). Zero production
  findings in the sweep.
- The two follow-ons the campaign itself created: S17b2-02 closed
  (R133, the ISO CAN FD field shape) and R127's own FFT-phase
  future step truthfully retired (R134: no consumer exists).
- The open queue is EXACTLY the owner-parked set: S17a2-04 (a UX
  decision), S17a2-05 (the hardware era), S17d-02 (the license
  call), D-02 (deletion consent), plus parked U/X and U6 — and
  his unpublished B..J text, which only the owner's hand can
  deliver. Everything else in both audits (V2's 74 rows, V3's A+K)
  is closed in the tree.
