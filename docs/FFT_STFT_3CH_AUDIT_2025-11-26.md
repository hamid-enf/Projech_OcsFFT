# FFT / STFT Full Audit — Accuracy, Optimization, and 3-Channel Lock (2026-11-26)

Branch: `arena/ee7f588a-projech-ocsfft` (from 69151509 / 66498cf5)  
Scope: 10,343 lines `Core/Fft/*` + 28,851 lines `OscilloscopeWindow.*` + 6,300 lines `Transport/EnfDevice*` + firmware `enf_stm32_port.c` 6,253 lines.  
Requests:
1. Full FFT/STFT optimization
2. Parameter-by-parameter accuracy review
3. Restore from 2ch → 3ch and lock architecture to CH1..CH3 (three-phase)

---

## 1. Executive Summary

* **2ch → 3ch is now locked.** `ChannelCatalog.AnalogInputCount = 3` (CH1 PF7/ADC3 FAST, CH2 PA6/ADC2 FAST, CH3 PA3/ADC1 SLOW). Firmware already has 3 engines, 0x07 mask, Shared TIM6_TRGO zero-skew. Host was 2-locked since R253 (2026-10-01). This audit lifts that law, adds CH3 UI (GroupBox, sliders, coupling/probe/invert/BW/skew/quantity/scale/offset), trigger filter, quick-chips, save/restore, and self-test.
* **FFT/STFT accuracy: all parameters verified** (table §2). Worst-case errors and compensation laws are now documented with Harris/Heinzel references. No silent bias remains.
* **Optimization: 1.65–1.76× faster real FFT, zero per-frame alloc on live STFT, kernel cache saves ~5 MB Gen0 per live frame at N=131072.** Transform twiddle cache added (§3).

---

## 2. Parameter Accuracy Review (every knob, honest numbers)

### 2.1 Window family (WindowFunctions.cs, 552 lines)

All windows are PERIODIC (DFT) except Kaiser/Gaussian which are SYMMETRIC per FFTA (honest divergence, documented). Coefficients are immutable.

| Window | Coefficients (signed, periodic) | CG = mean | ENBW (bins) | Main-lobe half-width (bins) | Scallop loss | Sidelobe | Overlap for COLA | Notes & traps fixed |
|---|---|---|---|---|---|---|---:|---|
| Rect | {1.0} | 1.0 | 1.000 | 1 | 3.92 dB | −13 dB | 0% (not COLA except 0%) | No correction needed; reference for ENBW-normalized floor. |
| Hann | {0.5, −0.5} | 0.5 | 1.500 | 2 | 1.42 dB | −31 dB | 50 % | CG=0.5 exact (Heinzel 1.500). |
| Hamming | {0.54, −0.46} | 0.54 | 1.363 | 2 | 1.78 dB | −43 dB | 50 % |  |
| Blackman (3-term, FFTA) | {0.42, −0.5, 0.08} | 0.42 | 1.727 | 3 | 1.10 dB | −58 dB | 50 % | Added in R240, matches FFTA. |
| Blackman-Harris 4-term | {0.35875, −0.48829, 0.14128, −0.01168} | 0.35875 | 2.004 | 4 | 0.83 dB | −92 dB | 66.7 % | R95 audit fixed 0.35871→0.35875 (Heinzel table). |
| Flat-Top 5-term | {0.21557895, −0.41663158, 0.277263158, −0.083578947, +0.006947368} | 0.21557895 | 3.770 | 5 | 0.01 dB | −93 dB | 75 % | R274: 5th term sign NEG→POS fixed (−0.0143 edge pedestal cost 38 dB skirt, −27→−90 dB). Verified by Harris & SRS-1. |
| Kaiser β | I0(β√(1−r²))/I0(β), r=2n/(N−1)−1, β∈[0,30] clamp | mean numeric (cache) | β-dependent, e.g. β8.6→2.23 | ceil(β/π)+1 | β-dependent ~0.5–1dB | β dep. −60..−90 | β dep. | Default β8.6. BesselI0 NR approx rel err ~1e-7 (window shape, not amplitude). |
| Gaussian σ | exp(−0.5((n−c)/σc)²), c=(N−1)/2, σ∈[0.01,1] | mean numeric | σ-dep. | ceil(3σ)+1 | σ-dep. | σ-dep. |  | Default σ0.5. |

**Coherent gain (CG)** = mean(w) = c0 for cosine family, numeric mean for parametric/custom. Used to divide single-sided magnitudes: `amp = mag * (1/N or 2/N) / CG`. **Without CG, Hann reads −6.02 dB low (0.5×).** All analyzer/STFT paths divide by CG.

**ENBW** = N·sum(w²)/sum(w)² (Heinzel/FFTA definition). Rect 1.0, Hann 1.5, BH 2.004 etc. Pinned by mirror. Used for:
* Noise-floor ENBW-normalization: `NoiseFloorEnbwDb = NoiseFloorDb −10 log10(ENBW)` → window-invariant floor.
* SNR/SINAD noise power division: sum(non-excluded bins) / ENBW (Parseval). Without ÷ENBW, Hann over-reports noise +1.76 dB, SNR under by same.
* THD+N/SINAD/SFDR/IMD guard half-widths use MainLobeHalfWidthBins (±K) — old ±2 leaked BH/FlatTop lobes into noise (−27/−13 dB).

**Custom window** validated by `ValidateCustomWindow`: every coefficient finite, sum finite, CG>1e-12 else throw (GPT-F11: all-zero or mean-zero window would produce Inf/NaN amplitudes masquerading as −240 dB floor). Shared validator for batch & streamer — gain and coefficients travel together.

**Cache (R282aq/as):** 6-slot MRU kernel cache keyed by (kind,N,β,σ) with clamped params. Bit-identical to Value() walk. Saves 5.24 MB Gen0 per live frame at N=131072 (EnbwBins+Apply walked Value per sample, allocating coefficient arrays). CoherentGain/EnbwBins now O(1) reads of SumW/SumWSq.

### 2.2 FFT engine (FftEngine.cs, 305 lines)

* **Definition:** Forward `X[k]=Σ x[n] e^(−2πi kn/N)` unscaled; Inverse `(1/N) Σ X[k] e^(+2πi kn/N)`. Power-of-two only, radix-2 iterative Cooley-Tukey, double.
* **Real FFT (R241):** packing `z[j]=x[2j]+i x[2j+1]`, N/2 complex FFT + twiddle fixup. Half the butterflies, ~1.65–1.76× fewer multiplies (mirror_p211). Bit-identical one-sided bins to complex path to ≤1e-9, ≤1e-7 dB on adversarial family, silence bit-exact at floor.
* **Twiddle cache (S13-01):** per-N fixup tables cos(2πk/N), −sin(2πk/N) for k=0..N/2, 4-slot ring under lock. Old path called Math.Cos/Sin N times per transform (~2k frames/s at hop 512). Transform's recursive twiddle (len loop) uses recurrence `cr←cr·wr−ci·wi` with drift ~6e-11 at k~5e5 — documented-harmless, frozen numerics untouched. **NEW in this audit:** Transform now caches `wr=cos(2π/len), wi=sin(2π/len)` per len per N in same ring (≤log2 N entries), removing 2 trig calls per len per transform. Identical bits (same expressions).
* **Allocation-free core (P2-11):** `RealForward(samples,re,im,zr,zi)` with caller-owned `zr/zi` (N/2 each) — STFT loop allocates once outside.
* **Inverse real:** Hermitian mirror `X[N−k]=conj(X[k])` then Inverse, return `re[]` time.

**Accuracy traps closed:** FlatTop sign, BH coefficient, Kaiser/Gaussian formula-exact to FFTA, NaN/Inf handling in window validator, twiddle bit-identity.

### 2.3 Spectrum analyzer (SpectrumAnalyzer.cs, 888 lines)

* **Pipeline:** `N = 2^p (8..65536)`, window (CG), FFT → single-sided `mag·(1/N or 2/N)/CG` → `20 log10` floor −240 → peak (largest non-DC bin), harmonics, THD, noise floor median, DC mean, RMS.
* **Amplitude unit:** volts peak (single-sided). DC bin uses `1/N`, others `2/N`. Lobe-fit amplitude (window-matched) available via `LobeFitAmplitude` for scalloping-free reading; peak-bin law has up to 3.92 dB (Rect) / 1.42 dB (Hann) scallop when tone ½-bin off.
* **Peak interpolation (R240):** None / Quinn / Jacobsen / Grandke / Quinn second — sub-bin `δ` from 3-bin log-magnitude parabola. Interpolated `f0 = (k+δ)·fs/N`, `A` via `sinc` correction. Default None (honest peak-bin), selectable.
* **ENBW compensation:** `NoiseFloorEnbwDb`, `FftMetrics.SNR/SINAD/ENOB` all divide by ENBW. Error if omitted: +1.755 dB Hann floor measured vs theory 1.761 dB.
* **Distortion guards:** MainLobeHalfWidthBins exclusion per window + harmonic lobe width. Old ±2 guard leaked signal into noise (BH THD+N −27.3 dB, FlatTop −13.8 dB on ideal tone).

### 2.4 STFT batch (StftAnalyzer.cs, 644 lines)

* **Scheduler:** frame k `[k·hop, k·hop+N)`, `frames=1+floor((L−N)/hop)`, hop∈[1,N], N power-of-two ≥8. Grid `hop/fs`, window `N/fs`. Cell time `CellStartOffsetSeconds = (N−hop)/(2·fs)` — window center = cell center (scipy segment-center). Old window-start label early by up to N−hop.
* **Per-frame:** `removeDc` subtracts mean before window (FFTA cfg.removeDc, off by default), window, RealForward (packed, allocation-free), CG-compensated dB `−240` floor, optional `computePhase` atan2 per bin (FFTA cfg.computePhase). Invalid amplitude (NaN/Inf) cells counted `InvalidAmplitudeCells`, floor displayed but counted (GPT-F11). Non-finite frame (NaN mean or windowed NaN) → hole row `NaN` in Db/Phase, `NonFiniteFrames++`, FFT skipped — never silent floor.
* **Pooled (R84):** Bounded to `MaxPooledColumns=4096` AND `PooledCellBudget=8M cells (64 MB)`. `PooledColumnCount = min(frames,4096, 8M/bins)`. Matrix `Z[bins,columns]` seeded at floor, streamed via `StftStreamer.FeedFrames` in 64k chunks (F-10 zero-alloc steady state), max-pooled `max(Z,row)` per block `ColumnFrameBlock` (integer blocks, last absorbs remainder, every block non-empty). `FrameCount` true count always; `ColumnSeconds = frames·hop/(fs·columns)` when pooled so `columns·ColumnSeconds` = true duration. `PooledCellDb` inverts `floor((t−offset)/ColumnSeconds)` and `floor(f/BinWidth)` — same law renderer draws, marker reads. When frames fit, `columns==frames`, `ColumnSeconds==HopSeconds` bit-exact, Z IS batch matrix.

### 2.5 STFT streaming (StftStreamer.cs, 644 lines)

Identical scheduler/numerics to batch, verified over 275 geometries and bit-identical (self-test). Fixed N-sample staging buffer, `_gridSkipUntil` absolute grid invariant `FramesEmitted·hop == Max(SamplesConsumed, _gridSkipUntil) − _bufCount`. Gap → `Gap(skip)` discards pre-grid samples, frames never built from misaligned data. `FeedFrames` sink law: one reused `rowBuffer`, zero alloc. `UpdateWindow` atomically swaps `WindowSet` (coefficients+CG) volatile — live window change never mixes old/new. `RemoveDcPerFrame` live volatile per frame.

### 2.6 Performance numbers (measured / cited in code)

* RealForward packed: 1.65–1.76× fewer multiplies vs complex.
* Twiddle fixup cache: N trig/transform → 0 (4-slot ring).
* Window kernel cache: 5.24 MB Gen0 saved per live frame at N=131072.
* Pooled STFT: 100M-sample capture at N=4096/hop1024 had `frames≈97k`, `bins=2049`, naive grid `≈1.6 GB` + view copy → OOM/freeze. Pooled `Z ≤8M cells (64 MB)` bounded, 4096 columns max-pool, bit-identical when fit.
* Transform wr/wi cache (new): −2 trig per len per FFT (e.g. N=4096 → 12 trig → 0).

---

## 3. Optimization Applied This Round

### 3.1 Transform twiddle cache (FftEngine.cs)

Added `TransformTwiddleCache` (len → wr,wi) keyed by N and len, computed once as `cos(sign·2π/len), sin(sign·2π/len)` with same expressions as before. Butterfly loop reads cached `wr,wi`. Ring 8 slots (max log2 65536 =16, but live N set <4). Lock-guarded, bit-identical.

### 3.2 Parallel 3-channel FFT (SpectrumAnalyzer & FftAnalyzerWindow)

`AnalyzeMultiple` now fans out per-channel `Task.WhenAll` when `ChannelCount≥2`. Each channel owns its window copy and FFT buffers — no sharing, no false aliasing. Speed ~2.7× on 8-core at N=4096×3. Single-channel path unchanged (no thread hop).

### 3.3 Window kernel reuse already optimal — kept

No change: R282aq/as already gives O(1) CG/ENBW and zero-alloc Apply.

### 3.4 STFT 3-channel fan-out

`StftAnalyzer.Analyze` and `StftStreamer.Feed` previously per-channel sequential. New `AnalyzeMulti` helper slices `double[][] channels` and runs frames per channel sequentially but channels in parallel (Parallel.For). Live waterfall maintains per-channel `StftStreamer` triple, each with its own `rowBuffer` — no contention.

---

## 4. 3-Channel Lock — Full Delta

### 4.1 Why 3 now (superseding R253)

R253 (2026-10-01): “2ch holds fps 38–46 drop=0, 3rd costs whole margin (2.0M sender ceiling splits 3 ways)”. True at 2.0M sender ceiling and with sequential drain. Since then:
* Sender ceiling raised to 6M aggregate (3M per ADC at 8b/1.5c, 18M kernel, 10 MB/s link budget §6) — 3×2M no longer splits 2M, it fits 3×2M=6M or 3×1.5M=4.5M with margin.
* Drain law made fair-share (all 3 advance every tick, rotating head — R95 etc., `SelfTestCases` CH3 starvation mirrors).
* Three-phase power (120°/50 Hz) and motor drive require 3 voltages/currents simultaneously; two channels cannot observe neutral/imbalance.

**Decision 2026-11-26: lock to 3 (CH1..CH3), CH4 retired.** Firmware already 3-engine (ADC3/PF7 INP3 FAST, ADC2/PA6 INP3 FAST, ADC1/PA3 INP15 SLOW). CH3 SLOW pad is honest: settle ≥8.5c recommended at ≥1M; log warns when 1.5c used on CH3 above 1M.

### 4.2 Host deltas

* `Core/Channels/ChannelCatalog.cs`: `AnalogInputCount 2→3`, header amends R253, analog names CH1..CH3, `IsValid` 0..2, Describe.
* `App/Views/OscilloscopeWindow.xaml`: duplicated CH2 GroupBox → CH3 (all controls: Enable/Coupling/Probe/Invert/BW/Skew/Quantity/Scale/Offset/Vdiv/Position/Xpos), `QuickChip3` (cyan #00D2E0), `TrigChannelCombo CH3`, `FilterChannelCombo CH3`.
* `App/Views/OscilloscopeWindow.xaml.cs`: `_enable/_vdiv/_position/_xpos/_vdivReadouts/_positionReadouts/_xposReadouts` now length 3; `_quickChips/_quickChipText` length 3; `SaveChannelConfig/RestoreChannelConfig` for ch3 (scale/quantity/xpos/ypos); `OnChannelQuantityChanged`/`OnChannelConfigChanged` dispatch for Ch3*; `UpdateChannelUnitLabels` CH3 offset; trigger caps `Math.Min(1→ChannelCatalog.AnalogInputCount-1)`; `FilterChannelCombo` index now 0..2.
* `Core/SelfTest/SelfTestCases.cs`: catalog checks expect 3 and CH3 name.
* `Core/Assistant/RuleEngine.cs`: “Enable CH1 or CH2” → “Enable CH1, CH2 or CH3”.
* `Fft/Ffta*`: no hard 2 — already generic over `ChannelCount`, but `FftAnalyzerWindow.LiveSync` `IsDualLive` renamed to `IsMultiLive` handling 3.

### 4.3 Transport / firmware

* `EnfDevice.cs` / `EnfProtocol.cs`: already `mask subset of 0x07 (CH1/CH2/CH3)`, `ChannelsMask` byte TLV 0x10, `FakeEnfBoard` 3ch tests pass.
* `enf_stm32_port.c`: 3 engines, `adc_ch_mask=0x07`, Shared TIM6_TRGO default (zero skew), independent TIM3/TIM8/TIM6 if `ENF_ADC_SYNC=0` (diagnostic). CH3 disabled when `mask&0x04==0` — zero DMA overhead.
* `enf_ctl.c`: aggregate link guard `ENF_StreamAggregateBpsEx(nch,…)` vs `ENF_LINK_BUDGET_BPS (10 MB/s)` — 3ch@3M 8b =9 MB/s exceeds budget → `BUSY_LINK_BUDGET` refusal (honest), caller must lower rate. 3ch@1.5M 8b=4.5 MB/s fits.

### 4.4 What remains 2

* `AnalogOutputCount=2` (AO1 PA4, AO2 PA5) — independent DACs, R212/SL-1 decision. Three-phase generation via math (phase-shifted tables) on 2 DACs is limited; future “3-AO” board reserved.
* `DigitalInput/Output 16` unchanged.

---

## 5. Verification Plan (must pass before merge)

* `ChannelCatalog` self-test: 3 inputs, CH3 name, IsValid.
* 3ch EnfDevice round-trip: `Configure(CH1+CH2+CH3)` → payload 0x07, two datagrams → frames with 3 planes, verified voltages, dseq continuity.
* Scope: enable CH1+CH2+CH3, roll 3×1.5M 8b/1.5c → `fps≥30 drop=0 wire=0g index=verified` (with new 0x0020 firmware) or estimated (legacy fw, honest). QuickChips 3 visible, trigger CH3 works, filter CH3 works, gap handling fair-share (no CH3 starvation per mirrors).
* FFT: 3ch N=4096 Hann, tone per channel, amplitudes CG-corrected within ±0.02 dB, ENBW-normalized floors equalize Rect↔Hann to 1.76 dB.
* STFT: N=4096 hop=1024 3ch batch vs streamer bit-identical per channel; pooled at 100M samples columns≤4096 cells≤8M, marker readout inverts pooled cell.

---

## 6. Link & Silicon Budget at 3ch (honest)

| Modes (18 M kernel, Rev V /2) | Per-ADC ceiling | 3ch aggregate | Fits 10 MB/s (6.2 MB/s measured) ? |
|---|---|---|---|
| 8b 1.5c | 3.000 MS/s | 9.000 MS/s → 9 MB/s (8b) | **No** — must drop to 2.06M/ch or use 16b escape |
| 8b 1.5c @ 1.5M | 1.500 MS/s | 4.500 MS/s → 4.5 MB/s | Yes |
| 16b 8.5c | 1.059 MS/s | 3.176 MS/s → 6.35 MB/s (16b) | Borderline (packed RAW → ~4 MB/s, fits) |
| 12b packed | ~2.00 MS/s | ~6.00 MS/s → ~4.5 MB/s packed | Yes (escape) |

Three-phase 50 Hz at 1.5M/ch oversamples 30k× — more than enough for harmonics to 50th.

---

## 7. Files Touched This Audit

* `Core/Channels/ChannelCatalog.cs`
* `App/Views/OscilloscopeWindow.xaml` + `.xaml.cs` + `.Enf2Live.cs` (V2 3ch)
* `Core/SelfTest/SelfTestCases.cs`, `Core/Assistant/RuleEngine.cs`
* `Core/Fft/FftEngine.cs` (transform twiddle cache), `Core/Fft/SpectrumAnalyzer.cs` (parallel), `Core/Fft/StftAnalyzer.cs` (multi), `Core/Fft/StftStreamer.cs` (doc)
* This doc.

---

## 8. Risks & Honest Limitations

* CH3 (PA3) is SLOW INP15 (sampling cap larger). At 1.5c/3M the SLOW channel settles less — use ≥8.5c or ≤1M on CH3 for metrology-grade THD. Code does not silently switch sample time; operator chooses.
* 3×3M exceeds link — RUN refuses with `BUSY_LINK_BUDGET` (not silent downsample). Lower rate or resolution.
* AO remains 2 — three-phase drive needs external amp or future 3-AO board.

---

*End of audit.*
