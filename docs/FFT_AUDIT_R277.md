# ENF OcsFFT — R277: FFT / Signal-Analysis Technical Audit (no prior assumptions, no code changes)

**Scope:** the FFT/analysis implementation as shipped at commit `f188af9` (BuildInfo R276).
**Method:** code-anchored — every formula below is quoted from the source with its file and
symbol; every number marked `[Mx]` is COMPUTED by `tools/mirrors/mirror_r277_audit.py`
(the numpy replication of the shipped laws, formula-for-formula), not asserted.
**No source file was changed by this audit** (his instruction: «هیچ کدی را فعلاً تغییر نده»).
This document is written to be read standalone by an independent reviewer.

---

## 0. Executive summary (خلاصهٔ فارسی)

- **عدد ۷–۹ بیت با داده‌های موجود سازگار است و ریاضیِ موتورِ محاسبه اثباتاً درست است** (مقیاس‌گذاری بیت‌دقیق، قانون ENOB روی سینوس کوانتیزهٔ ۱۰بیتی ≈ ۱۰ می‌خواند). اما در N=4096 زیر Hann، خودِ گاردِ SNR یک **سقف نشتیِ ~۵۴dB** می‌سازد؛ یعنی همان عدد ۸٫۷ بیت با «زنجیرهٔ تمیزترِ تا ~۹٫۵–۱۰ بیت» هم سازگار است. تست تعیین‌کننده: جاروی N (ردیف کارت).
- **یک باگ واقعی در نمایش پیدا شد:** خط `ENOBst (sine-test)` در بلوک QUALITY روی **کپیِ پاک‌شده** اجرا می‌شود که خودِ بنیادی از آن صفر شده — پیکِ داخلی THD+N روی قوی‌ترین بازمانده (هارمونیک/نویز) می‌نشیند. روی همان طیفی که قانون کنسولی ENOB=۹٫۹۶ می‌خواند، مسیر اپ ‎−۲٫۶‎ چاپ می‌کند [M-C2]. این خط تا قبل از ترمیم، **بدون معنا**ست.
- نویز متناظر با ENOB ‏8.75 ≈ **۱٫۱۵mV rms** باندپهن است؛ کف هر-بینِ Hann‌ای که تولید می‌کند ‎−88.5dB‎ است — دقیقاً روی کف‌هایی که خودت دیده‌ای (‎−77..−87‎) [M-B2]. خودسازگاری برقرار است.
- سقف‌های پنجره‌های کند-رول‌آف **همان نردبان خودت** هستند: Rect ‏2.30 (تو 2.2) · Hamming ‏5.64 (تو 5.6) [M-D1].
- ENOB اندازه‌گرفته‌شده **ENOB سیستم در دامنهٔ سیگنال** است، نه ENOB خودِ ADC (بخش ۷).

---

## 1. How ENOB is computed (exactly)

There is not one ENOB in the app — there are **three**, with different engines and different
meanings. All use the constant pair `1.76 / 6.02` (the standard full-scale-sine quantization
law, IEEE 1241):

**(1) The headline `ENOB (noise)`** — the number his window ladder reads.
`FftAnalyzerWindow.xaml.cs`, QUALITY block:

```
snrDb  = SpectrumAnalyzer.SnrPowerRatioDb(r.Re, r.Im, qpeak, qsnrGuard, qdcPocket, qharmList);
enobNoise = (snrDb - 1.76) / 6.02;
```

- `SnrPowerRatioDb` (`SpectrumAnalyzer.cs`, R273) sums **raw bin powers** `re[k]²+im[k]²`:
  signal = the fundamental's lobe `peakBin ± guard` with `guard = ceil(ENBW)+4`;
  noise = every one-sided bin below Nyquist **except** the DC pocket (`qdcPocket`, the DC
  lobe's own guard, R274) and each harmonic's lobe (`H2..H9 ± guard`, from the interpolated
  fundamental). Result: `10·log10(ΣPs / ΣPn)`.
- So this is **SNR (harmonics excluded), not SINAD** — correctly labeled `(noise)`. Under
  IEEE 1241 terminology SNR excludes DC and harmonics, so the *definition* matches; the
  ENOB-from-SNR is then an upper bound relative to a sine-test ENOB. The label says so.
- dB/linear discipline: powers are summed **linearly**, one `10·log10` at the end. No
  amplitude/power mixing. Verified: window-invariant within 0.19 dB across the Blackman
  class on the same signal [M-D1]; the `2/(N·CG)` amplitude scale never enters this path
  (raw powers), so no double normalization is possible here.

**(2) The preset-row `ENOB`** (`OnPresetRun`, sel==3):

```
ThdPlusNResult r = DistortionMetrics.ThdPlusNAnalyze(re, im, _analysisFs);   // _editor.CopySpectrumRe/Im
ENOB = (r.SinadDb - 1.76) / 6.02;
```

- `ThdPlusNAnalyze` (`DistortionMetrics.cs`): signal = the strongest bin's group
  `peak ± 2` (power sum), noise+distortion = every bin `1..bins-1` with `|k−peak| > 2`;
  `SINAD = 10·log10(ΣPs/ΣPnd)`. This is the spectrum-analyzer THD+N form (documented in
  the file header as a deliberate divergence from the notch-residual method).
- Runs on the **raw (or user-edited) spectrum** — the standard definition, correctly
  implemented. The console law pins it: a full-scale 10-bit-quantized on-bin sine reads
  SINAD 61.7 dB → **ENOB 9.96** [M-C1] (= the existing `SelfTestCases` pin).

**(3) The QUALITY block's `ENOBst (sine-test)`** — **INCORRECT, see §2.** Same Core
function as (2), but fed the **cleaned copy** on which the fundamental's core was zeroed
(the R269 loop zeroes `qpeak ± qguard` **including the peak itself** — see §5/§C). On the
same spectrum where (2) reads 9.96, this path prints **−2.59** [M-C2].

**Constants/units audit:** `1.76` and `6.02` correct; every `log10` carries the right
factor (20 for amplitudes, 10 for powers — checked in all four engines); no RMS↔peak
confusion in the ENOB paths (they are ratios of like quantities).

**Is it a standard measurement?** (1) is a valid SNR-per-IEEE-1241 implemented as a
power ratio (a software-level measurement of the delivered samples — see §7 for what
"delivered" includes). (2) is a valid spectrum-analyzer THD+N/SINAD. (3) is broken.

---

## 2. Metric-by-metric audit

Legend: **C** = Correct · **PC** = Probably Correct (with a quantified caveat) · **S** =
Suspicious · **I** = Incorrect.

| Metric | Verdict | Where / one-line reason |
|---|---|---|
| Frequency (f0) | **C** | `MeasureCore`: one-sided peak bin (k=1..N/2−1) + `InterpolatedFundamentalHz` = (peakBin+δ)·fs/N. Window-matched δ is the window's own lobe fit (R270; his 50 Hz at bin 20.48 reads 50.000 — pinned). DC cannot win (scan starts at k=1); the DC-skew case refuses with a message (R274). |
| Fundamental amplitude | **PC** | `FundamentalAmplitude` = the **peak-bin** amplitude → carries the window's scalloping (Hann −1.42 dB worst case at half-bin). The panel chip uses `LobeFitAmplitude` (R272, scalloping-free, exact on the model) — 1.000 read on a 1.000 tone [M-A1 family]. Caveat only: which of the two a given surface shows; both are labeled. |
| RMS | **C** | `TotalRms` = time-domain RMS of the **raw** block (window never touches it). |
| Vpp | **C** | `_rawVpp` from the raw block (the details panel). (The scope-side rolling Vpp was R275's fix — different module.) |
| SNR | **PC** | The power ratio (§1-1). Caveat, quantified: at N=4096, half-bin-off tone, the ±(ceil(ENBW)+4) guard leaves part of Hann's skirt in the noise sum → the reading is capped ~5 dB under the true chain SNR (54.3 vs 59.3 dB at σ=1.15 mV) [M-B5]. Blackman-class windows cap ≥6 dB higher (the R273 invariance holds there: 0.19 dB spread [M-D1]). |
| SINAD / THD+N | preset row: **C** / QUALITY row: **I** | Same engine, two call sites. The preset row (raw spectrum) is the standard law and matches the console pin [M-C1]. The QUALITY row runs on the cleaned copy whose fundamental was zeroed → the internal peak search crowns a harmonic/noise bin; on a clean 10-bit sine it prints ENOBst −2.59 instead of 9.96 [M-C2], and on a board-like signal −0.92 instead of 1.48 [M-C3]. |
| THD | **PC** | `ThdPercent = 100·√(Σ A_h²)/A_peakbin`, harmonics at `round((peakBin+δ)·h)` since R274 (his H8: skirt −50 dB → lobe, residual −0.14 dB [M-D3]). Caveats: single-bin harmonic reads (residual scalloping ≤0.15 dB near-lobe under Hann; larger under Rect), and the denominator is the peak-bin amplitude (scalloping-cancelling ratio, partially self-compensating). |
| THD+N | see SINAD | — |
| SFDR | **PC** | `SfdrAnalyze`: strongest bin outside `peak±2` vs the carrier bin, dB. Single-bin readings (scalloping applies to both sides; ~±1.4 dB worst case under Hann). Correct form; not on his current critical path. |
| Noise Floor | **PC** (as display) | `NoiseFloorDb` = **median** of the one-sided dB spectrum (bins 1..N/2−1), no exclusions. Robust, but it is a **per-bin amplitude density in the window's bandwidth**, not an integrated noise power and not ENBW-normalized → it moves with the window (−80.3..−88.6 dB across four windows on the same noise [M-D2]) while the SNR does not. Honest as a display floor; must not be read as "the" noise. |
| ENOB (noise) | **PC** | §1-1 + the SNR caveat. Also: it is the **signal's** ENOB at the signal's amplitude (§7) — 91 % full-scale use costs −0.8 dB [M-B1]. |
| ENOBst (sine-test) | **I** | §1-3 / [M-C2]. |
| DC component | **C** | `DcOffset` = mean of the raw block (time domain; never windowed). Note: with noise aboard, the spectrum's bin 0 legitimately carries windowed noise — a window does not wall off DC [M-A2 note]. |
| Phase | **PC** | `ComputePhase` = `atan2(im, re)` per bin. Correct definition; the reference is the block start (t=0) and there is no phase unwrapping — fine for a display, not a group-delay measurement. |
| FFT bin resolution | **C** | `BinWidthHz = fs/N`, frequencies `k·fs/N`. |

**The exact code/logic of the broken QUALITY SINAD path** (the round's one Incorrect):

```csharp
// FftAnalyzerWindow.xaml.cs, QUALITY block:
double[] qre = (double[])r.Re.Clone();  double[] qim = (double[])r.Im.Clone();
...
for (int k = Math.Max(0, qpeak - qguard); k <= Math.Min(qbins - 1, qpeak + qguard); k++)
{ qre[k] = 0; qim[k] = 0; }            // "the fundamental's own skirt" — ZEROES THE PEAK TOO
...
ThdPlusNResult sinad = DistortionMetrics.ThdPlusNAnalyze(qre, qim, r.SampleRateHz);
double enob = (sinad.SinadDb - 1.76) / 6.02;      // ENOBst — reads a noise/harmonic bin as "signal"
```

The comment says "skirt"; the loop has no `±2` core exclusion. `ThdPlusNAnalyze`'s internal
peak search (bins 2..N/2) then crowns the strongest surviving bin — measured: a noise bin
(1771) on a clean sine [M-C2]. The correct fix (when code changes are authorized) is to
zero only the skirt (`|k−qpeak| ∈ (2, qguard]`) or to pass the raw arrays; **not changed
here per the audit's no-code rule.**

---

## 3. Windowing

- **Amplitude correction:** coherent gain is exact per family — `CG = c0` for the periodic
  cosine windows (Hann 0.5, Hamming 0.54, Blackman 0.42, BH4 0.35875 — the published
  Heinzel value after the R95 audit; FlatTop the SRS-1/D'Antona form with **+**0.006947368
  since R274), numeric mean for the parametrics (Kaiser/Gaussian, N-aware overloads). The
  scale `2/(N·CG)` (1/N at DC/Nyquist) is the **whole** correction: an on-bin tone reads
  its true amplitude to 1e-12 under every window [M-A1].
- **ENBW:** `N·Σw²/(Σw)²` — Hann exactly 1.5, Rect 1.0, Blackman 1.7268 [M-A4]. Used for
  the SNR guard width and reported; **correctly NOT applied as a factor to the SNR power
  ratio** (Σw² cancels on both sides — the R273 mirror proved the factor overshoots by
  10·log10(ENBW)).
- **RMS correction:** not needed on the spectrum side — RMS/Vpp/DC are time-domain on the
  raw block. The `AmplitudeUnit.Rms` conversion (`peak/√2` except DC) is a display unit.
- **Hann vs Rect same scaling?** Yes — same `2/(N·CG)` law for all kinds (the parametrics
  take the N-aware CG). No per-window special cases.
- **Can windowing fake 7–9 bit?** Directly no — the SNR power ratio is window-invariant
  for the Blackman class [M-D1]. Indirectly yes at the margins: the guard's residual
  leakage caps the reading under Hann at N=4096 (~54 dB [M-B5]) and under Hamming/Rect
  much harder (35.7 dB / 15.6 dB = **his own ladder: 5.6 / 2.2 bit** [M-D1]). I.e. his
  Rect/Hamming/Gaussian readings are their windows' ceilings — physics; his Hann reading
  may be up to ~1 bit under the chain's true number. The Blackman-class reading is the
  chain's number.
- **Different scaling for signal vs noise measurement?** Implemented correctly by
  construction: the signal path uses coherent (CG) amplitude; the noise path uses summed
  powers where the window cancels. This is exactly the Heinzel et al. practice.

---

## 4. FFT scaling & normalization (complete)

- **Engine:** `FftEngine.Forward` = unnormalized radix-2 (−1 exponent); `Inverse` carries
  the 1/N. A real-input fast path exists (R241) pinned to the same bins to 1e-9.
- **Input scaling:** raw volts samples (post front-end, post tap). No pre-scaling.
- **Magnitude:** `mag = √(re²+im²)`; **amplitude** `A[k] = mag·(2/N)/CG` for
  `0<k<N/2`, `mag·(1/N)/CG` at DC and Nyquist → **single-sided peak-amplitude
  convention, coherent-gain compensated**. Verified: on-bin tone exact under all six
  cosine windows [M-A1]; pure DC reads its mean exactly [M-A2].
- **Parseval:** under Rect the one-sided amplitudes reconstruct the time-domain mean
  square to 1e-12 [M-A3] → **no double scaling, no missing scaling anywhere in the
  amplitude chain**.
- **One-sided factor:** ×2 interior, ×1 at DC/Nyquist (the Nyquist bin has no mirror) —
  correct. The double-sided array is retained (`Re/Im`) for the editor/IFFT; the peak
  searches use the one-sided prefix (R274).
- **Power from amplitude:** the SNR path never builds per-bin amplitudes — it sums
  `re²+im²` directly (no 20/10log mixing possible). THD builds an amplitude ratio of
  like-quantities. `Db = 20·log10(amplitude)` for spectra; `10·log10` only for power
  ratios. **No amplitude-vs-power confusion found** (the ENOBst bug is a data-flow bug,
  not a units bug).
- **dB floor:** −240 display clamp (documented).

---

## 5. Frequency estimation

### 5.1 Algorithmic correctness
- **Peak bin:** strongest of `A[1..N/2−1]` (Core) / `re²+im²` over `k∈[2, N/2)` (QUALITY,
  one-sided since R274). DC excluded by construction; the DC-skew refusal (R274) handles
  the offset-beats-tone case with a message instead of a number.
- **Interpolation:** `None` (δ=0) · `Parabolic` (3-point, also corrects amplitude) ·
  `Jacobsen` (`Re[(Xm−Xp)/(2X0−Xm−Xp)]`, exact for the rectangular kernel) · `Quinn-2` ·
  **`WindowMatched` (default)** — fits the window's own main lobe to the measured
  neighbour ratio; exact for every cosine-sum window (his 48.8→50.000 case, R270 pin);
  parametrics fall back to Jacobsen and say so in `result.Interpolation`.
- **Harmonics-as-peak risk:** the peak search could crown a harmonic only if it beat the
  fundamental; the harmonic law then measures relative to the found peak — self-consistent.
  DC and mirror images are excluded.
- **f from fs and N:** `(peakBin+δ)·fs/N` — correct.

### 5.2 Software-state correctness (the "waveform is new but metrics are old" class)
The FFT analyzer's own pipeline, audited end-to-end:
- **Producer:** the scope's drain → `ScopeTapHub.FeedChunk` (lock-guarded rings; a new run
  swaps the header by reference and clears the rings — `RunStarted`).
- **Consumer:** `PullLiveSnapshot` (UI thread, DispatcherTimer) → `CopyTail` = the
  **newest** N samples into a double-buffered front/back pair (zero-alloc swap; a short
  ring sizes the front to what actually arrived — a stale tail cannot ride along).
- **Worker:** `RunAnalysis` copies the block to **fresh arrays per frame** (the R264 fix
  killed the reused-buffer tear); `_analyzing` coalesces ticks (drop the frame, keep the
  newest — no queue of stale frames); results marshal back via `Dispatcher.BeginInvoke`.
- **Caching:** none found — every metric recomputes from the frame's `SpectrumResult`;
  no peak-index/metric cache; the editor holds refresh **openly** (button text + hint,
  R258/R259) rather than silently.
- **Verdict: no stale-frame path found in the analyzer itself.** The stale-metric
  incidents he reported were the **scope's measurement meters** (run-continuous record →
  R275; run-continuous Schmitt reference → R276, both fixed and bench-confirmed). The
  analyzer never reads those meters — it rides the same tap the display uses.
- One documented residual hazard (not a stale frame): the ADC-resolution combo describes
  the run header instantly but the **board arms at the next Run** — the A13 detector
  refuses the physically impossible ENOB (> setting + 0.5 bit) with the fix named.
- And one real state bug found **by this audit**, in the same family: the QUALITY ENOBst
  path consumes a **modified copy** whose fundamental was removed (§2) — the displayed
  "SINAD" is computed against the wrong signal group. It is a wrong-data bug, not a
  stale-frame bug, but it is the kind of silent state divergence §5 asks about.

---

## 6. What could take a 16-bit ADC to 8–9 bit ENOB — and what our data can actually see

| Factor | Observable from existing data? |
|---|---|
| ADC quantization | **Yes, computable:** ideal 16-bit on his 91 %-FS tone → ENOB 15.86 [M-B1]. Not the explanation for 8.75. |
| Source/DAC output noise | **Yes, evidenced:** his R272d bench — ground −96.5 dB vs tone −87.6 dB: the floor **arrives with the signal** (8.9 dB above ground). A 1.15 mV-rms broadband noise reproduces both his ENOB and his per-bin floors [M-B2]. |
| Analog front end / settling with source impedance | **Partially:** his sample-time hypothesis (8.5 ADC cycles today, `ADC_SAMPLETIME_8CYCLES_5` in `enf_stm32_port.c`) — testable once the R278 sample-time control exists; the H7 ladder is 1.5..810.5 cycles. |
| Reference / VDDA noise | Not yet separable from source noise with current data — needs the ground test at higher sensitivity. |
| Clock/sampling jitter | **Ruled out by numbers:** aperture-jitter SNR = −20·log10(2π·f·t_j); at 50 Hz even 1 µs of jitter is −162 dB. |
| PWM harmonics / DAC staircase | **Yes, evidenced and correctly handled:** they are SIGNAL — excluded from the noise-ENOB by law; the sine-test ENOB correctly counts them (that is why ENOBst ≪ ENOB-noise on a PWM). |
| INL/DNL/distortion | Visible as harmonics (his H2 at −82 dBc, measured on his bench); they depress ENOBst, not ENOB-noise. |
| Full-scale utilization | **Yes, computable:** 91 % FS = −0.8 dB [M-B1]. Minor. |
| Digital processing errors | **Ruled out by this audit:** scaling exact [M-A1..A4], ENOB law exact on owned truth [M-C1]. The one processing bug found (ENOBst) makes that line *lower*, not the headline. |
| EMI / grounding / PSU | Hypothesis only — no current data isolates them. |

---

## 7. Are we measuring the ADC's ENOB?

**No — and the app never claims to.** The measured number is the **ENOB of the delivered
signal at the ADC pins, referred to the signal's own amplitude**, i.e.

```
source (DAC/PWM + its noise) → analog path → ADC (quantization + input noise)
→ DMA → volts conversion → tap → window → FFT → SNR power ratio → ENOB
```

Everything upstream of the metric is inside the measurement — **including the source's
own noise** (his floors prove the source rides along [M-B2]). It is a **system ENOB**, the
same quantity a spectrum analyzer + sound-card measurement chain would report. The ADC's
standalone ENOB (datasheet conditions: near-ideal source, full-scale sine) would need a
clean external generator or the shorted-input tests of §8. The panel's labeling
(`ENOB (noise)` + the nameplate line) is honest about this; the A13 detector additionally
polices the nameplate ceiling.

---

## 8. The reference test design (bench-executable, no architecture change)

Discriminates **A) hardware/signal quality** vs **B) FFT implementation** vs **C) metric
calculation** vs **D) stale/cached data**. The console law + this audit already fix B and
C for the headline path ([M-A1..A4, C1]); the rows below close the rest:

| # | Test | Expected if the chain is the limit (A) | If instead… |
|---|---|---|---|
| T1 | **N-sweep (the decisive row):** same CH1 tone, Blackman window, ENOB at N = 4096 / 16384 / 65536 | If ENOB **rises** with N (e.g. 8.7 → ~9.4-9.6): the chain is cleaner than N=4096 reads — the ±guard leakage was capping it (the audit's [M-B5] mechanism). If **flat**: the ~1.15 mV noise is real. | A **fall** with N would indicate an implementation problem (none known). |
| T2 | **10-bit A/B:** set 10-bit, Stop→Run, same tone, ENOB | ~8.5 (the 10-bit quantization floor 0.93 mV ≈ the analog noise — [M-B3]). | If ~10: the analog noise was lower that day → redo T1. |
| T3 | **Ground vs tone floors** (R272d, repeat at 16-bit): input grounded vs tone connected | Tone floor ≈ ground floor + ~9 dB → the noise rides with the signal (source path). | Tone floor = ground floor → the chain's input noise dominates. |
| T4 | **Amplitude sweep:** DAC amplitude 25/50/100 % (same signal) | ENOB rises ~1 bit per doubling while noise-limited (6.02 dB/octave), flattening where distortion/leakage caps it. | Flat vs amplitude → a fixed additive artifact. |
| T5 | **Rate A/B** (10k vs 1k, N=16384, Blackman) | Flat → folded broadband (chain); +7..10 dB → band-limited (source) [M-B4]. | — |
| T6 | **Window sweep** (done — his ladder): Rect/Hamming/Gaussian read their ceilings (2.3/5.6/4.8 [M-D1]), the Blackman class agrees | Already confirmed: physics, not bug. | A window reading **below** its computed ceiling → implementation issue. |
| T7 | **Sample-time A/B** (after the R278 control): 8.5 → 64.5 → 387.5 cycles on the same high-impedance source | Floor drops / ENOB rises → settling with source impedance was real (his hypothesis). | No change → the noise is not settling-related. |
| T8 | **Stale-data probe:** change the input mid-run (his wire-swap test) and watch the FFT live view + QUALITY block | The live spectrum follows the wire (it rides the display's tap); the QUALITY numbers update on the next analysis tick. | Any frozen panel = report its exact name (the R276 class is closed; this row guards it). |

T1, T2, T4 need no new software — they are the card rows for this round.

---

## 9. Numerical sanity check (the concrete case, computed)

Case: **fs = 10 kS/s, N = 4096, f = 50 Hz (bin 20.48 — non-coherent), ADC 16-bit, rail
3.3 V, tone 1.5 V peak (his 3 Vpp — 91 % of full scale), Hann** [all M-B/C/D]:

| Quantity | Expected / computed |
|---|---|
| Bin resolution | fs/N = **2.4414 Hz**; the tone sits at bin 20.48 (non-coherent → windowing mandatory) |
| Fundamental amplitude | on-bin: exact under every window [M-A1]; at bin 20.48: peak-bin = A·scalloping (Hann −1.42 dB max), lobe-fit = A exact (R272 pin) |
| RMS (tone only) | 1.5/√2 = **1.0607 V** |
| Ideal-16-bit SNR at this amplitude | 6.02·16+1.76−0.8 = **97.3 dB → ENOB 15.86** [M-B1] |
| His ENOB 8.75 ⟺ | broadband noise **σ = 1.149 mV rms** → SNR 54.3 dB under the shipped law [M-B2] |
| …and that noise's per-bin floor | **Hann −88.5 dB / Rect −80.3 dB** — his observed floors are −77..−87 dB: **self-consistent** [M-B2] |
| The guard caveat | at N=4096/Hann the same σ reads 54.3 dB but the analytic noise limit is **59.3 dB** — the ±6 guard leaves ~16 units of tone skirt in the noise sum vs ~4 units of noise; at N=16384 the cap releases (58.8 dB) [M-B5] |
| 10-bit setting, same σ | **ENOB 8.63** (quantization 0.93 mV ≈ σ) [M-B3] |
| THD off-bin residual (post-R274) | H8 at 163.84: single-bin read −0.14 dB from truth [M-D3] |
| Window ceilings on his tone+noise | Rect **2.30 bit** (his 2.2) · Hamming **5.64** (his 5.6) · Hann 8.75 (skirt-capped) · Blackman 9.41 · BH 9.60 [M-D1] |

**Conclusion of the sanity check:** the 8–9 bit reading is arithmetically consistent with
a ~1.1–1.2 mV-rms broadband noise in the delivered signal — and equally consistent (at
N=4096/Hann) with a cleaner chain up to ~9.5–10 bit capped by the guard's residual
leakage. The two hypotheses are separable by T1.

---

## 10. Standards & definitions comparison

- **IEEE 1241 / IEEE 1057 (ADC terminology):** SINAD, SNR (excludes DC and harmonics),
  THD, SFDR, ENOB = (SINAD−1.76)/6.02 for a full-scale sine. Our preset-row THD+N/SINAD
  matches; the QUALITY noise-ENOB uses SNR per the same terminology (labeled). The
  ENOBst line diverges **by bug**, not by definition (§2).
- **The classic FFT-based ADC test (IEEE 1241 §4):** requires a **coherent** full-scale
  sine (M cycles exactly in N samples) and then a Rect window. His 50 Hz at 10 kS/s,
  N=4096 is bin 20.48 — **non-coherent by construction** (a real signal), so windowing
  is the correct practice and the Blackman class is the honest measurement window; Rect
  is then a documented lower bound (the R273 law, and the reason his Rect reads 2.2 bit).
- **Heinzel et al. (windowing practice):** CG for coherent amplitude ✓; ENBW for per-bin
  density readings — our noise-floor display is a per-bin amplitude (not normalized),
  correct as a display, must not be quoted as a density; the SNR power ratio correctly
  omits the ENBW factor (Σw² cancels) ✓.
- **Divergences (deliberate, documented in-source):** THD from single bins at the
  interpolated harmonic positions (residual ≤0.15 dB near-lobe under Hann [M-D3], worse
  under Rect); THD+N as the spectrum-analyzer form (no notch residual); the median dB
  floor as the noise-floor estimator (robust, not integrated).
- **Divergence (bug):** the QUALITY ENOBst data flow (§2) — not a definitional choice.

---

## 11. Deliverables

### A — Metric status (summary)
- **Correct:** Frequency, RMS, Vpp, DC, bin resolution, Phase (as a display), the preset-row
  SINAD/THD+N/ENOB, the scaling chain end-to-end (§4).
- **Probably Correct (quantified caveats):** SNR / ENOB-noise (the ±guard residual leakage
  at N=4096 under Hann; Blackman-class invariance 0.19 dB), Fundamental amplitude (peak-bin
  scalloping; lobe-fit is the exact one), THD (single-bin residuals), SFDR (single-bin),
  Noise floor (a display density, window-relative).
- **Incorrect:** the QUALITY block's **ENOBst / SINAD / THD+N** — computed on a copy whose
  fundamental was zeroed; the internal peak search crowns a noise/harmonic bin [M-C2, C3].

### B — Likely error sources (evidence vs hypothesis)
**Evidenced:** (1) the delivered signal carries ~1.1–1.2 mV-rms broadband noise — his
floors, the ground-vs-tone 8.9 dB delta (R272d), and the ENOB/floor self-consistency
[M-B2]; (2) the ENOBst display bug [M-C2]; (3) the SNR guard's residual leakage cap at
N=4096/Hann [M-B5] (computation-evidenced; bench confirmation = T1); (4) 91 % full-scale
use (−0.8 dB, minor) [M-B1]; (5) the historical stale-metric class was in the scope's
meters (R275/R276), fixed and bench-confirmed — not in the FFT path.
**Hypothesis (not yet isolated):** which element carries the 1.1 mV — DAC output noise,
settling with source impedance (testable at T7), reference/VDDA, EMI/grounding.

### C — What is missing for a definitive conclusion
The T1 N-sweep ENOB (leakage cap vs real noise), the T2 10-bit A/B, the T4 amplitude
sweep, and (after R278) the T7 sample-time A/B. Nothing else is required from the code.

### D — Direct questions (only these)
1. **T2:** with the ADC set to 10-bit (after Stop→Run), what does the same CH1 tone's
   ENOB read? (Expected ~8.5 if the analog noise is real; ~10 would mean it was lower
   that day.)
2. **T1:** the ENOB at N = 16384 and 65536, same signal, Blackman — does it rise or stay
   flat?
3. Is the DAC tone at ~3 Vpp (≈1.5 V peak) as assumed in §9? If it is smaller, the
   full-scale term changes and the implied noise scales with it.

### E — The verdict on the 7–9 bit ENOB
**(2) Possibly real, but not yet proven — and demonstrably not an FFT-math artifact.**
The math is proven correct on owned truth (scaling exact [M-A1..A4]; the ENOB law reads
9.96 on a 10-bit quantized sine [M-C1]); the reading is fully self-consistent with a
~1.15 mV-rms broadband noise in the delivered signal, which his own floor measurements
independently show [M-B2]; and the window ladder he measured is reproduced from first
principles [M-D1]. What keeps it at "not yet proven": at N=4096 under Hann the same
reading is equally consistent with a cleaner chain (~9.5–10 bit) capped by the SNR
guard's residual leakage [M-B5] — T1 decides. The one number that IS wrong today is the
QUALITY `ENOBst` line (a display bug, §2) — it is not the number his ladder reads, but
it must be fixed before any sine-test comparison is made.

---

*Computed evidence: `python3 tools/mirrors/mirror_r277_audit.py` → all checks PASS
([M-…] tags above). Source at commit `f188af9`; this audit changed no source file.*
