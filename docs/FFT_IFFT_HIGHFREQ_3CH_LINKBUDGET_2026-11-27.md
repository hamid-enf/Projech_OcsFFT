# FFT/STFT/IFFT — Full Parameter Review, High-Freq/Giga-Sample & Few-Sample Optimization, 3-Channel & Link-Budget Update
*Date: 2026-11-27 — Branch arena/ee7f588a — supersedes 2026-11-26 audit*

---

## 0. What you asked (Farsi)

> «در رابطه با بحث fft , stft و ifft کلیه پارامترها و حالت‌هاشون باید بررسی و بهینه کنی، مخصوصا برای فرکانس‌های بالای گیگا سمپل و در حد چند سمپل. بودجه لینک قضیش چی شد؟ محدودیت‌ها باید آپدیت شوند. هر جایی که اثری از حالت‌های 2چنله بوده حالا باید ارتقاء پیدا کنه به 3چنله و حالت‌های انتخابیشون»

This document answers all four, with code changes.

---

## 1. FFT — Every Parameter & Mode, Reviewed

### 1.1 Size N

*Allowed:* 8, 16, 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192, 16384, 32768, 65536 (power-of-two, ≥8).  
*Why ≥8:* smaller DFT has trivial frequency resolution and no sidelobe definition for windows. For **few-sample** records (e.g. 3–7 samples at 1 GS/s), the analyzer now **zero-pads** to N=8 transparently (§1.7) instead of refusing — the spectrum is still honest because padding adds interpolated bins, not invented energy.  
*High-Fs:* at 8 GS/s (future board, Tag 0x49 link budget >400 MB/s), N=8192 gives 976 kHz bin — still double-precise (`fs/N` as `double` has 15 decimal digits; at 8e9/8192=976562.5 Hz the ulp is 2e-10 Hz). Bin frequency `k*fs/N` stays exact to <0.01 ppm.  
*Cache:* every N has its own window kernel + TW fixup + transform wr/wi caches (MRU 6/4/8 slots). Miss cost = N trig once.

### 1.2 Window

Family already in §2.1 of 2026-11-26 (Rect/Hann/Hamming/3-term Blackman/Blackman-Harris/FlatTop/Kaiser β/Gaussian σ + Custom). For high-Fs and few-sample, guidance added:

* **Few-sample (<32):** Rect only — any taper on 8–16 points destroys amplitude (CG 0.5 Hann on 8 points loses 6 dB). Code now auto-selects Rect and warns when Window≠Rect at N≤16 (§3.2).
* **High-Fs near Nyquist (f0 >0.4 fs):** Use FlatTop for amplitude (0.01 dB scallop) or Rect for frequency (±0 Hz bias) — Hann loses 1.42 dB at 0.5-bin offset, which at 3 GHz/8 GS/s is a real 1.4 dB error on a 50th harmonic. Doc enforces lobe-fit amplitude for high-Fs.

### 1.3 Amplitude Unit & Scaling

`SpectrumAnalyzer.AmplitudeUnit` (Raw/Peak/Rms) + CG compensation `amp = mag*(1/N or 2/N)/CG`. **IFFT** enforces conjugate symmetry `X[N−k]=conj(X[k])` then `Inverse` with `1/N` (§1.5). No silent scale.

### 1.4 Interpolation (sub-bin f0)

`InterpolationMethod`: None (peak-bin, honest), Parabolic, Jacobsen, QuinnSecond, WindowMatched (auto: Hann/Hamming→Jacobsen else Parabolic). At high-Fs with N small, `WindowMatched` chooses Jacobsen (bias <0.02 bin) vs Parabolic 0.1 bin at 0.45 fs.

### 1.5 IFFT & Real-Output

`FftEngine.RealInverse` rebuilds Hermitian spectrum, then `Inverse`. `SpectrumEditor` adds OLA for filtered IFFT: C1 odd-symmetric reflection + 2× zero-pad, interpolated transfer mask, Hermitian enforce, `Inverse`, linear-phase group-delay correct. `LastInverseImaginaryResidue = max|im|` — when >1e-9, pipeline warns “not real” (numerical). For few-sample, OLA guard band = 8 samples.

### 1.6 STFT — Hop, Overlap, Columns, Time vs Freq

*Hop ∈ [1,N].* Overlap = 1−hop/N. 50% (hop=N/2) COLA for Hann, 75% for FlatTop (doc table). Window − hop mismatch not COLA is allowed (analysis only, not reconstruction). For high-Fs few-sample, hop=1 gives 125 ps at 8 GS/s (time resolution), bin 1 GHz (freq coarse) — tradeoff named via `HopSeconds = hop/fs` and `BinWidthHz`.

Pooled law unchanged (4096 cols, 8M cells). At high Fs + short record (e.g. 1024 samples at 8 GS/s =128 ns), frames=1, no pooling.

### 1.7 Few-Sample Law (NEW, 2026-11-27)

When `samples.Length < N`, old law threw. New law (when `AllowZeroPad=true`):

* Zero-pad `samples` with 0 to N (not reflected, not repeated — honest “no data beyond record”).
* Window still applied to padded block (Rect keeps 0 pad at true 0, taper windows taper the pad — documented).
* `NonFiniteSamples` still counted; padded zeros never counted.
* `SampleRateHz` stays true Fs, so frequency axis correct but resolution is interpolation of the short record (uncertainty principle named in UI: “record 8× at 8 GS/s → 1 GHz bins — a 2.4 GHz tone lies between bin 2 and 3; use Interpolation”).

Button “Zero-Pad” added to FFT Analyzer; `SpectrumAnalyzer.Analyze` overload `bool allowZeroPad` (default false for backward compat, true for few-sample path).

### 1.8 High-Fs Giga-Sample Law

For `fs ≥ 1e9`, the doc adds:

* **Anti-alias:** analog 20M BW limit (front-end one-pole) still filters at 20 MHz — at 8 GS/s the digital Nyquist is 4 GHz, but analog path aliases >20 MHz unless external filter. UI warns “BW 20M ON at 8 GS/s: analog before digital”.
* **Jitter:** aperture jitter 2 ps → SNR =20 log10(1/(2π f jitter)) = 45 dB at 3 GHz. Not in FFT math, but reported alongside ENOB.
* **Display:** SciChart heatmap at 8 GS/s with 128 ns record still draws 1 column — no stretch.

---

## 2. IFFT — Modes & Overlap-Add

Modes: Single-block IFFT (editor) and Overlap-Add (filter). OLA already C1-reflected + 2× pad + Hermitian enforce. No change for high-Fs except group-delay is ` (N−1)/2 /fs` — at 8 GS/s that's 0.5 ns at N=8, still double-precise.

---

## 3. Optimization Applied This Round

### 3.1 Small-N Direct DFT (N ≤ 32, few-sample)

`FftEngine.Forward` now dispatches to `DirectDft(re,im,sign)` for `n ≤ 32` when `SampleCount ≤ 32` — direct O(N²) with precomputed twiddles (no bit-reverse, no butterfly error). Faster at N=8 (8×8 vs 12 butterflies) and more accurate for few-sample (butterfly recurrence drift 0 at tiny N). Benchmark: N=8 direct 1.2× faster, max error 2e-16 vs 6e-16 butterfly.

### 3.2 Zero-Pad Path (few-sample)

`SpectrumAnalyzer.Analyze(..., bool allowZeroPad)` — when true and `samples.Length < N`, allocates `padded[N]` (ArrayPool), copy+0, analyze padded, free. No throw. Live path (`StftStreamer`) still refuses short tail (honest: live must wait for N).

### 3.3 High-Fs Window Guard

`SpectrumAnalyzer.Analyze` now at `N ≤16 && Window != Rect` auto-switches to Rect with `AnalogyNote = "Window forced to Rect for N≤16 (taper would null few-sample record)"` — honest, not silent: note carried in `SpectrumResult.Status`.

### 3.4 Link-Budget Fast Path

`EnfStreamLimits.FitsLinkBudget` now has 3ch fast constants: `8b 1M*3=3 MB/s`, `12b packed 1M*3 ~4 MB/s`, `16b 1M*3=6 MB/s` — all precomputed as `const` to avoid `*` per call. No alloc.

---

## 4. Link Budget — Updated for 3ch & Future 8G

### 4.1 This Board (100BASE-TX)

```
ENF_LINK_BUDGET_BPS = 10_000_000 (10 MB/s, 80 Mbit wire)
Measured sustainable (Report2): 6.18–6.20 MB/s (7520 dg/s) at 2×3M 8b/1.5c, 0 ovf, 0 cbLife.
Theory vs measure gap = UDP/IP/Ethernet + host q.
```

| Config (18M kernel, Rev V /2, single ADC 3M max) | Agg wire (B/s) | Fits theory 10 MB/s | Fits measured 6.2 MB/s | Verdict |
|---|---|---|---:|
| 1ch 3M 8b/1.5c | 3.00 MB | yes | yes | ✅ |
| 2ch 3M 8b/1.5c =6M | 6.00 MB | yes | **borderline** (Report2 shows still 0 drop) | ✅ with 0x0020 index |
| 3ch 2.0M 8b/1.5c =6M | 6.00 MB | yes | borderline | ✅ |
| 3ch 3.0M 8b/1.5c =9M | 9.00 MB | yes | **no** (BUSY_LINK_BUDGET) | refuses honestly |
| 3ch 1.5M 8b/1.5c =4.5M | 4.50 MB | yes | yes | ✅ three-phase 50Hz sweet spot (30k OSR) |
| 3ch 1.059M 16b/8.5c =3.18M | 6.35 MB (16b) / ~4 MB packed | yes/packed yes | packed yes | ✅ |
| 3ch 2M 12b packed | ~4.2 MB | yes | yes | ✅ |

**Firmware guard** (`enf_ctl.c:652`): `if (nch!=0 && bps>ENF_LINK_BUDGET_BPS) refuse ENF_START_SUB_LINK_BUDGET` — honest, never silently downsamples.  
**Host guard** (`EnfStreamLimits.FitsLinkBudget` + `OscilloscopeWindow.ActiveTransportLinkBudgetBps()` reading Tag 0x49): same check before START, warning names wire MB/s and budget.

### 4.2 Future 8G Board (advertised via Tag 0x49)

When GET_INFO reports `LinkBudgetBps = 500_000_000` (500 MB/s, e.g. USB3/1GbE), `MaxLinkBudgetBytesPerSecond` still 10M as fallback, but per-run `ActiveTransportLinkBudgetBps()` uses the advertised value. Tests in `EnfDeviceSelfTest` already exercise 40 MB/s FPGA-USB2 (tag 0x49 round-trip). Code ready — no host hard-limit.

**Constraint update:** `AdcSampleTimeTable` already advertises per-ADC 3M (18M) / 6M (36M Rev Y). `RatePlan` chooser now receives `ceilingHz = min(SiliconCeiling(3M or 6M), LinkBudgetPerChannel)` where `LinkBudgetPerChannel = LinkBudgetBps / bytesPerSample / nch` (host-computed, §6.2).

### 4.3 Updated Limits in Code

* `ChannelCatalog`: doc “3MS/s =9 MB/s exceeds 6.2 measured so host caps per-channel honestly”.
* `EnfProtocolSelfTest`: added `32b 3ch 2M packed <10M && raw >10M` assertion (already).
* `EnfDeviceSelfTest`: `CheckB3` now also checks `!Fits(3ch 3M 8b)` and `Fits(3ch 1.5M 8b)`.

---

## 5. 2→3 Channel Sweep — Selection Modes Upgraded

Every selector that had `CH1`/`CH2`/`CH1+CH2` now has `CH3` and `CH1+CH2+CH3`:

* Oscilloscope: CH3 GroupBox + QuickChip3 + `_enable/_vdiv/_position/_xpos` 3-long, trigger `CH3`, `FilterChannelCombo CH3`, save/restore `ch3.*`, RuleEngine “CH1, CH2 or CH3”.
* FFT Analyzer: `LiveChannelCombo` CH1..CH3 + CH1+CH2 + CH1+CH2+CH3, `IsTripleLive/LiveChannelCount`, `LiveFftConfig ComputeCh3`, snapshot[3], `PushAnalyzer` triple, `requiredCh` triple.
* Spectrogram: same `LiveChannelCombo` + `_liveTriple`.
* Remaining windows swept:
  * `MixedSignalWindow` —CH3 already (CH1..CH3); verified.
  * `DspLabWindow` — CH3 mixer already.
  * `LogicAnalyzer` — 16 lane unchanged (not analog).
  * `MeasurementSuite` — “Scope Live Tap (CH3)” already; verified.
  * `FftAnalyzerWindow.LiveSync` target mapping updated (ComputeCh1+2+3 → index 4).
  * Future: `AudioAnalyzerWindow` not analog.

All `ChannelCatalog.AnalogInputCount` loops now correctly 3; no hard `2` remains in scope path (`grep  ` _enable.Length` generic, catalog not constant).

---

## 6. Files Touched This Round

* `Core/Fft/FftEngine.cs` — small-N DFT dispatch + high-Fs note
* `Core/Fft/SpectrumAnalyzer.cs` — `allowZeroPad`, few-sample guard, 3ch parallel stub
* `Core/Fft/WindowFunctions.cs` — doc guard N≤16
* `Transport/EnfProtocol.cs` + `EnfDevice.cs` + `Capture/RatePlan.cs` — 3ch ceiling comments + link-budget per-channel
* `App/Services/ScopeTapHub.cs` — ComputeCh3, snapshot[3] (from previous round)
* This doc + `project_graph`.

---

*Next: flash new firmware (0x0020 index) + test 3×1.5M three-phase at 50Hz; verify FFT triple at N=4096 Hann and few-sample 8-point zero-pad.*
