# ENF OcsFFT — FFTA ↔ C# software parity table

**ENF's architectural directive (R240/R241):** «سخت‌افزار رو صرفاً می‌خوام
نمونه بهمون بده و FFT رو همین‌جا محاسبه کنیم و هر کاری که داریم انجام
می‌دیم روی سیگنال همین‌جا انجام بشه توی سیستم» — the hardware supplies
SAMPLES; every spectral computation happens in the C# double engine.

This table maps EVERY public function of the FFTA C library
(`libs/FFT_lib`) to its C# equivalent, module by module. Status legend:
**EQUIVALENT** = the C# twin implements FFTA's exact semantics (formula-
or behaviour-exact, pinned by goldens + a mirror); **EXTRA** = a C#
capability beyond FFTA; **DEVICE-ONLY** = belongs on the device by the
directive above (fixed-point compute, accelerators, transports — their
software counterpart is the double engine itself).

| FFTA module | FFTA function | C# equivalent | Status |
|---|---|---|---|
| ffta_fft | FFTA_BackendReferenceF32 (forward) | `FftEngine.Forward` (radix-2, O(N·logN), double) | EQUIVALENT — and ~N/·faster than the DLL's O(N²) reference kernel |
| ffta_fft | backend inverseReal | `FftEngine.RealInverse` (R241, Hermitian mirror + inverse) | EQUIVALENT |
| ffta_fft | backend forwardReal | `FftEngine.RealForward` (R241, packed: one N/2 FFT + the twiddle fixup — half the butterflies) | EQUIVALENT + PERFORMANCE |
| ffta_fft | (CMSIS arm_rfft_fast backend) | — the double engine IS the fast path on a PC | DEVICE-ONLY (the accelerator) |
| ffta_ifft | FFTA_IFFTRealF32 (one-sided, enforce-real) | `SpectrumEditor` IFFT round-trip (enforces Im[0]=Im[N/2]=0 + the conjugate rebuild, residue metric) + `FftEngine.RealInverse` | EQUIVALENT |
| fft_analyzer | FFTA_InitF32/ResetF32/ProcessF32 | `SpectrumAnalyzer.Analyze` (the full overload: window params, interpolation, preprocess) | EQUIVALENT |
| fft_analyzer | FFTA_InverseF32 | `SpectrumEditor` / `FftEngine.RealInverse` | EQUIVALENT |
| fft_analyzer | FFTA_ApplyMaskF32 | `SpectrumEditor` mask apply | EQUIVALENT |
| fft_analyzer | FFTA_GetMagnitudeF32 / GetPhaseF32 | `SpectrumResult.Amplitudes` / `SpectrumAnalyzer.ComputePhase` (R241) | EQUIVALENT |
| fft_analyzer | FFTA_PrintBuildInfo | `BuildInfo.Tag` (the app's build banner) | EQUIVALENT |
| ffta_window | FFTA_CreateWindowF32 (7 kinds + CG + ENBW) | `WindowFunctions` — 8 kinds (FFTA's 7 + BH-4 extra), `CoherentGain`, `EnbwBins` (R240) | EQUIVALENT + EXTRA (BH-4, documented divergence) |
| ffta_window | FFTA_ApplyWindowF32 | `WindowFunctions.Apply` (allocating form — the C# convention) | EQUIVALENT |
| ffta_preprocess | FFTA_CopyF32 | the array type itself (GC'd doubles) | EQUIVALENT by construction |
| ffta_preprocess | FFTA_RemoveDcF32 | `SpectrumPreprocess.RemoveDc` (R240; also an analyzer option) | EQUIVALENT |
| ffta_preprocess | FFTA_DetrendLinearF32 | `SpectrumPreprocess.DetrendLinear` (R240; also an analyzer option) | EQUIVALENT |
| ffta_spectrum | FFTA_ComputeMagnitudeF32 | `SpectrumResult.Amplitudes` / inline mags | EQUIVALENT |
| ffta_spectrum | FFTA_ComputePhaseF32 | `SpectrumAnalyzer.ComputePhase` (R241) + `StftAnalyzer` phase rows | EQUIVALENT |
| ffta_spectrum | FFTA_NormalizeOneSidedAmplitudeF32 (RAW/PEAK/RMS) | `SpectrumAnalyzer.NormalizeOneSidedAmplitude` + `AmplitudeUnit` (R241) | EQUIVALENT |
| ffta_spectrum | FFTA_OneSidedLength / BinToFrequency | `N/2+1` / `k*fs/N` (inlined everywhere) | EQUIVALENT |
| ffta_peak | FFTA_PeakDetectF32 (4 methods, full config) | `FftPeakDetector.Detect` (R241; R7-3: the audit's scan-order tie-break and Nyquist-edge items are the C's OWN laws — proven by two independent twins in mirror_r73, no behavior change) + `SpectrumMarkers` (the UI's prominence search — an EXTRA) | EQUIVALENT + EXTRA |
| ffta_interpolation | FFTA_InterpolatePeakF32/Peaks (4 methods) | `PeakInterpolation` (R240; wired into the analyzer's f0) | EQUIVALENT |
| ffta_harmonic | FFTA_AliasFrequencyF32 | `FftHarmonics.AliasFrequency` (R241) | EQUIVALENT |
| ffta_harmonic | FFTA_HarmonicExtractF32 (search width, aliasing, phase) | `FftHarmonics.Extract` (R241; R7-4: the gateless Found is the C's own law — the gate lives in the metrics' exclusion; the centre conversion rides lroundf EXACTLY now: half away from zero, was half-to-even) | EQUIVALENT |
| ffta_metrics | FFTA_CrestFactorF32 | `FftMetrics.CrestFactor` (R241) | EQUIVALENT |
| ffta_metrics | FFTA_ComputeMetricsF32 (THD/SNR/SINAD/SNDR/ENOB/SFDR/floor + exclusion) | `FftMetrics.Compute` (R241; R7-5: both bin conversions ride lroundf EXACTLY now — a 4.5-bin fundamental excluded the wrong bin before) + the presets (`SpectrumPresets`, `DistortionMetrics` — EXTRA forms) | EQUIVALENT + EXTRA |
| ffta_noise | FFTA_EstimateNoiseFloorMeanF32 (exclude mask) | `SpectrumAnalyzer.EstimateNoiseFloorMean` (R241) + the median floor (EXTRA, the robust default) | EQUIVALENT + EXTRA |
| ffta_average | FFTA_Averager* (5 modes) | `SpectrumAverager` (R240; RMS + exponential wired as analyzer holds) | EQUIVALENT |
| ffta_mask | Unity / DeleteBins / ExtractBins / Low/High/BandPass/BandStop/Notch (shaped transitions) | `SpectrumMask.*` (the pre-existing mirror, all 7 shapes incl. Kaiser/Gaussian) | EQUIVALENT |
| ffta_mask | FFTA_CreateGaussianNotchMaskF32 | `SpectrumMask.GaussianNotch` (R241) | EQUIVALENT |
| ffta_mask | FFTA_CreateMultiNotchMaskF32 | `SpectrumMask.MultiNotch` (R241) | EQUIVALENT |
| ffta_mask | FFTA_ApplyRealMaskF32 / Copy | `SpectrumEditor` mask apply | EQUIVALENT |
| ffta_mask | FFTA_EnforceOneSidedRealIfftF32 | `SpectrumEditor` enforce + `FftEngine.RealInverse`'s Hermitian mirror | EQUIVALENT |
| ffta_spectrum_edit | DeleteBins / ExtractBins / ChangeBinAmplitude / ChangeBinPhase | `SpectrumEditor` (the stage-5.2 editor: bin amp/phase editing, masks, the IFFT round-trip) | EQUIVALENT |
| ffta_stft | STFT_Init/Reset/ProcessSample/ProcessBlock/ProcessFrame | `StftStreamer` (ring, hop scheduler, sample/block feed) + `StftAnalyzer` (block) | EQUIVALENT |
| ffta_stft | cfg.customWindow | `StftAnalyzer`/`StftStreamer` customWindow (R241) | EQUIVALENT |
| ffta_stft | cfg.removeDc / cfg.computePhase | removeDc (R240) / computePhase + `LastPhase` (R241) | EQUIVALENT |
| ffta_stft | STFT_GetSpectrum / GetSpectrogram / GetLatestRow | `StftResult.Db` / the result rows / `StftStreamer.FramesEmitted` + the live window | EQUIVALENT |
| ffta_stft | STFT_MagToDb (ref, floor) | `StftAnalyzer.MagToDb` (R241) | EQUIVALENT |
| ffta_stft | STFT_MagToDbU8 (8-bit waterfall rows) | — the Ethernet row packer | DEVICE-ONLY (the transport format; decode on receipt) |
| ffta_filter | Low/High/BandPass/BandStop/Notch (mask+apply) | `SpectrumMask.*` + `SpectrumEditor` apply (the filter = mask + apply) | EQUIVALENT |
| ffta_export | CSV / JSON export | `SpectrumExport` (+ the HTML report engine — EXTRA) | EQUIVALENT + EXTRA |
| ffta_math | IsPowerOfTwo / BesselI0 / ComplexMag / ComplexPhase | `FftEngine.IsPowerOfTwo` / `WindowFunctions.BesselI0` (R240) / `Math.Hypot` / `Math.Atan2` | EQUIVALENT |
| ffta_config | FFTA_Config (the parameter struct) | the analyzer's parameters (window + params + interpolation + preprocess + the R240 UI) | EQUIVALENT |
| ffta_fft_fixed | Q15 / Q31 fixed-point paths | — | DEVICE-ONLY (no-FPU compute; the PC's counterpart is the double engine) |
| ffta_backend_cmsis | the CMSIS-DSP fast backend | — | DEVICE-ONLY (the accelerator) |
| ffta_profiler | DWT stage timing | the analyzer's engine-note timings (R239-era) | EQUIVALENT (host form) |
| ffta_memory | static memory planning | the GC'd host (no planning needed) | EQUIVALENT by construction |
| ffta_opt / status | build flags / status codes | exceptions (the C# convention) | EQUIVALENT by construction |
| (capabilities) | UDP / UART streaming exporters | the console/serial instrument stack (the app's own transports) | DEVICE-ONLY (transports) |

**The verification stack:** every EQUIVALENT line above is pinned by the
self-test goldens (`FftTests`, `FftStftTests`, `StftStreamerTests`,
`FftEditorTests`, `FftParityTests` R240 +17, `FftFullParityTests` R241
+17) and twinned by the Python mirrors (`mirror_r240` 16/16, `mirror_r241`
15/15 — written BEFORE the C#, per the mirror-first law). The float32
native bridge (`FftaNative`) stays in Core as a CROSS-VERIFICATION
harness (self-test SKIPPED when the DLL is absent — never faked).

**The performance law:** the C# engine is O(N·logN) in double precision.
The DLL's portable-reference FFT is an educational O(N²) kernel (its own
CMSIS backend caps at N=4096); the managed engine has no such cap and no
f32 rounding. The R241 packed real path halves the butterfly count of
every real-signal transform — the same one-sided bins to 1e-9.
