# Capabilities, by domain

What the library can actually do, with the entry point for each. If a
domain is missing here, check [`UNFINISHED.md`](UNFINISHED.md) before
concluding it is absent.

Counts come from [`library_graph.json`](library_graph.json).

---

## Transforms

| Capability | Entry point |
|---|---|
| Complex FFT, in place, radix-2 | `FFTA_FftComplexF32` |
| Real FFT, two-sided output | `FFTA_ForwardRealF32` |
| Inverse complex / real | `FFTA_InverseComplexF32`, `FFTA_InverseRealFromComplexF32` |
| Real cepstrum | `FFTA_RealCepstrumF32` |
| 2-D forward/inverse | `FFTA_Fft2ForwardF32`, `FFTA_Fft2InverseF32` |
| Short-time FT, streaming | `STFT_Init`, `STFT_ProcessBlock` |
| Continuous wavelet (Morlet) | `ffta_cwt` |
| Chirp-Z / zoom | `FFTA_ZoomSpectrumF32` |
| Goertzel, single and multi-target | `FFTA_GoertzelF32`, `FFTA_GoertzelMultiF32` |
| Fixed point Q15/Q31 | `ffta_fft_fixed` (lightly tested — U-3) |

Sizes are powers of two, 16…4096 on the CMSIS fast path, portable
radix-2 outside that. Non-power-of-two is deliberate — see U-6.

## Spectral analysis

| Capability | Entry point |
|---|---|
| 44 window functions | `ffta_window`, `FFTA_WindowEnbwBins` |
| Welch PSD with overlap | `ffta_psd` |
| Magnitude / phase / power | `ffta_spectrum` |
| Amplitude normalisation, dB | `ffta_power` |
| Peak detect, sort, prominence | `ffta_peak` |
| Sub-bin peak interpolation | `ffta_interpolation` |
| Noise floor estimation | `ffta_noise` |
| Spectrum averaging / peak hold | `ffta_average` |
| Harmonic location, aliasing | `ffta_harmonic` |
| Spectral masks and filtering | `ffta_mask`, `ffta_filter` |
| Bin editing | `ffta_spectrum_edit` |
| One-call everything | `FFTA_EasySpectrum` |

## Filters

| Capability | Entry point |
|---|---|
| IIR design: Butterworth, Chebyshev I/II, Bessel (NOT elliptic) | `FFTA_IirDesign` with `FFTA_IirSpec` |
| Biquad cascade runtime | `FFTA_BiquadCascade` (248 B, caller-owned) |
| Group delay | `FFTA_BiquadGroupDelaySamples` |
| FIR design by windowing | `FFTA_FirDesign` |
| Tap count estimation | `FFTA_FirEstimateTaps` |

## Two-channel — `ffta_xspectrum`

| Capability | Note |
|---|---|
| Cross/auto spectrum accumulation | caller owns three arrays |
| FRF, three estimators | H1 (output noise), H2 (input noise), Hv |
| Magnitude-squared coherence | **refuses below 2 frames** |
| Coherence report over a band | `FFTA_CoherenceReportF32` |
| FFT cross/auto correlation | enforces `fftSize ≥ 2·length` |
| Time-delay estimation | parabolic sub-sample peak |

Serves: experimental modal analysis, structural health, room
acoustics, plant identification, sonar, ultrasonic time-of-flight,
cable and pipe fault location.

## Acoustics — `ffta_octave`

IEC 61260-1 fractional octaves: 1/1, 1/3, 1/6, 1/12, 1/24, base-10
`G = 10^(3/10)`, odd and even designator formulas, exact centres and
nominal labels kept separate, A and C weighting evaluated
analytically, band analysis over FFT bins with a reliability flag
below three bins per band.

**Not a certified sound level meter — U-8.**

## Audio / speech — `ffta_features`

Spectral centroid, spread, skewness, kurtosis, flatness, rolloff,
entropy, slope, crest, flux. Hz↔mel, mel filter bank, orthonormal
DCT-II, MFCC with liftering. Bin 0 is excluded from every statistic.

## Detection and radar — `ffta_detect`

CA-CFAR and OS-CFAR in 1-D and 2-D, threshold derived from the target
false-alarm rate, guard cells, blind-zone reporting. FMCW geometry:
range resolution, max range, velocity resolution, max unambiguous
velocity, bin→metre and bin→m/s with correct negative Doppler.

**No tracking, clustering or angle estimation — U-10.**

## Imaging and 2-D — `ffta_fft2`

Row-column 2-D transforms, quadrant shift, element-wise spectral
multiply for fast convolution, radially averaged power spectrum,
memory-cost calculator. Serves MRI reconstruction, SAR, periodic-noise
removal, template matching, texture and surface metrology.

## Power quality — `ffta_grid`

IEC 61000-4-7 harmonic grouping and subgrouping, IEEE 1459 power
quantities under distortion, symmetrical components, unbalance by both
the IEC and NEMA definitions.

## Machinery — `ffta_machine`, `ffta_drive`

Bearing defect frequencies, envelope analysis, cepstrum, MCSA rotor-bar
sidebands with a measurability test, rectifier and DC-link ripple,
converter fault signatures.

**Assumes steady speed. Variable speed needs order tracking — U-11.**

## EMC — `ffta_emc`

CISPR quasi-peak, average and peak detectors, limit lines with correct
interpolation across a ramp, band A and band B/C/D.

## Distortion — `ffta_distortion`

THD (bin and spectral), THD+N, SINAD, two-tone IMD with product
enumeration.

---

## Verification posture

| Layer | How it is checked |
|---|---|
| Per-module | oracle harnesses in `/tmp`, ~200 checks for the newest six |
| Integration | 17 runnable examples that print checkable numbers |
| Firmware | `tools/firmware_host_battery.py`, 700/700 twice, both backends |
| Structure | four gates: mirror integrity, mirror coverage, dead surface, ledger |
| Static | `-Werror`, `clang-tidy`, `gcc -fanalyzer`, all clean |
| ARM | **never run — U-1** |
