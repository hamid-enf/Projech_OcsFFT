# FFTA v3 — the hardware/software parity round (2026-11-04)

## What this round was for

`libs/FFT_lib` (the C library the STM32 board runs, and the DLL the app
P/Invokes) had fallen behind `OcsFFT.Core/Fft/` (the C# stack). The gap
was not cosmetic: the app implemented in managed code things the
hardware simply could not do, so a measurement taken on the board and
the same measurement taken on the PC were not the same measurement.
`FftaCapabilities.cs` recorded each of those as a gap.

This round closed them. **Every capability in the C# FFT stack now has
a C counterpart**, and the C library went past the C# in several
places.

| | before | after |
|---|---|---|
| windows | 7 | 44 |
| capabilities declared | 25 | 54 |
| library sources | 25 | 32 |
| `FftaCs_*` exports | 22 | 57 |
| `FFTA_LIB_VERSION` | 2.4.0 | 3.0.0 |

## What was added

**Windows (44).** The Nuttall, Blackman-Harris and HFT flat-top
families, Tukey, Planck-taper, Bohman, Parzen and the rest, each with
its figures of merit (ENBW, sidelobe, flatness, recommended overlap).
37 non-parametric windows match the published Heinzel/Rüdiger/Schilling
table with **0 mismatches** (worst case 0.69 %, Bohman).

**Filters.** Butterworth / Chebyshev I / Chebyshev II / Bessel IIR
cascades, RBJ biquads, zero-phase (forward-reverse) filtering, windowed
sinc FIR design including Hilbert and differentiator, anti-aliased
decimation, overlap-add block filtering, mains notch, IEC 61672
A-weighting.

**Transforms.** Full complex FFT/IFFT, real cepstrum, envelope
demodulation, Welch PSD with ENBW, band power / occupied bandwidth /
ACPR, and the Morlet continuous wavelet transform with ridge
extraction.

**Power and EMC.** Rail ripple analysis, switching-frequency comb
detection with spread-spectrum recognition, modulation sidebands,
IEC 61000-3-2 and IEEE-519 harmonic-limit verdicts, noise-source
attribution, CISPR peak/quasi-peak/average detectors, EMC limit lines
with CISPR 32 presets, THD+N and two-tone intermodulation.

**The Easy layer.** One session object over one caller-supplied block
(`FFTA_EasyRequiredBytes(4096)` = 114 752 bytes, no heap), then one
call per job: `FFTA_EasySpectrum`, `FFTA_EasyNoiseDensity`,
`FFTA_EasyRipple`, `FFTA_EasyPowerQuality`, `FFTA_EasyEnvelope`,
`FFTA_EasyFilter`, `FFTA_EasyDescribePower`.

## Laws this round established

1. **Every peak read is scalloping-corrected.** Hann costs up to
   1.42 dB on an off-bin tone (measured −0.91 dB on a bin-409.6 tone).
   No reported amplitude comes from a raw bin.
2. **Any energy ratio integrates the same way on both sides.**
   Comparing a peak bin against a lobe integral silently capped the
   switching comb score at 1/1.5 = 0.667 — the window's power gain,
   mistaken for a measurement.
3. **Ambiguous spectral lines resolve to the lowest harmonic order**,
   capped at 50, with intermodulation competing on the same scale at
   order *m+n*. Otherwise 2 kHz is "the 40th harmonic of 50 Hz" and
   every switching line disappears into the mains.
4. **A capacity-limited result list keeps the strongest entries**, not
   the first found, and is returned sorted.
5. **Fail-open is a bug.** A non-finite reading is a violation, never a
   silent pass.
6. **Outside a limit line's span there is no verdict** — never a fake
   pass.
7. **Reports adapt to the signal**: Hz/kHz/MHz by magnitude, DC-rail vs
   AC-waveform sentence chosen by `|dc| > 2·rms`.

## Bugs the harnesses caught

Each of these looked plausible and produced a confident wrong number.

- **The CWT ridge.** Skipping each scale inside its *own* cone of
  influence leaves the argmax running over the surviving fine scales
  only, so the answer is biased high — a 300 Hz chirp start read about
  three octaves up, 23.8 voices of error. Gating each column on the
  *widest* cone fixed it: 0.52 voices worst case over 1882 columns.
- **THD+N and DC.** Excluding only bin 0 is not enough; the window
  smears a DC offset across the first few bins, so a 5 V rail under a
  1 V tone put the "fundamental" at 11.7 Hz and a clean tone read
  24.5 % THD+N. Excluding DC's whole main lobe gives 0.0023 %,
  identical to the same tone with no offset.
- **The IMD second-tone gate.** "10 dB above the median bin" is
  useless on a clean capture — the floor is ~1e-14, so a pure tone's
  own window leakage eight bins out gets promoted to a second tone.
  A single-tone capture is now refused.
- **Switching-fundamental detection.** `amplitude > 0` as the
  "harmonic is present" test makes every candidate tie (every bin has
  leakage), and a sub-multiple wins — 6250 Hz reported for a 12500 Hz
  switcher.
- **`FFTA_DefaultConfig` returns an uninitialised local by value.** Any
  new config field left unassigned there is stack garbage.

## Things deliberately NOT claimed

- `ffta_fir.h` advertised O(N log N) overlap-add. It is direct
  convolution with a carried tail — identical seam behaviour, different
  cost. The claim was withdrawn rather than left to mislead someone
  sizing a real-time budget.
- The CISPR detectors are the **switched charge/discharge engineering
  model**, not a certified receiver: no 9 kHz IF bandwidth, no dwell,
  no pre/post detector filters. They find problems and track fixes.
  They do not certify.
- The A-weighting curve carries a documented bilinear-warp error above
  ~16 kHz (−3.03 dB at 16 kHz at 48 kHz sample rate). This is inherent
  to the bilinear transform, was proven so, and was documented rather
  than papered over with coefficient tweaks.
- Even-order Chebyshev I is **not** renormalised to 0 dB at DC; that
  would destroy the exact −rippleDb band edge. The cascade carries
  `1/sqrt(1+eps^2)` instead.

## Blackman-Harris: a divergence closed, by proof

The C# engine's 4-term Blackman-Harris previously had no FFTA
counterpart; `FftaNative.WindowToFFTA` threw for it and the analyzer
refused it on the hardware-parity path. Both are gone, but not by
assuming a name match:

```
FFTA BH92 vs the C# WindowFunctions formula, N=4096:
    worst absolute difference = 3.124e-07   (float32 rounding)
    coherentGain 0.358750, ENBW 2.0044 (Heinzel's published 2.0044)
```

Both sides evaluate the same periodic cosine sum over the same signed
coefficients `{0.35875, −0.48829, 0.14128, −0.01168}`.

The wire protocol bound was a literal `> 6u` from when FFTA ended at
Gaussian. It is `ENF_FFT_WINDOW_COUNT` now, declared in `enf.h` so the
protocol TU needs no FFTA include (seven probe and mirror builds
compile it without the library on the include path), and pinned to
`FFTA_WINDOW__COUNT` by a compile-time assert in `enf_fft_engine.c`.
The assert was verified to fail the build when nudged.

## Verification

| harness | result |
|---|---|
| `/tmp/wtest.c` + `/tmp/fom.c` — windows vs a brute-force DTFT oracle | 0 mismatches |
| `/tmp/iirtest.c` — IIR | 0 failures |
| `/tmp/t3.c` — complex FFT, FIR, envelope, cepstrum, overlap-add | 31/31 |
| `/tmp/t4.c` — Welch PSD and power analysis | 40/40 |
| `/tmp/t5.c` — the Easy layer | all pass |
| `/tmp/t6.c` — Morlet CWT | 26/26 |
| `/tmp/t7.c` — EMC | 53/53 |
| `/tmp/t8.c` — THD+N and IMD | 24/24 |

Repository batteries, after the round:

```
firmware/enf host tests            700/700 and 700/700
firmware/enf FFTA parity tests     34/34   and 34/34
firmware/enf port stub tests       252/252 and 252/252
FFTA C# glue tests                 47/47   plain and sanitized
mirror_integrity   397 mirrors, no fabricated-pass constructs
mirror_coverage    350 battery-run, 34 executed here, 12 retired with a reason
native_dead_surface  the dead surface is exactly what is recorded (1 file)
ledger_check       145 3 15 | rows 163 | witnesses 95 | problems: none
```

All 32 library sources compile under `-std=c99 -Wall -Wextra -Werror`,
on the portable reference backend and on CMSIS-DSP.

## Still missing on BOTH sides

Recorded here so the next round starts from the truth rather than
rediscovering it:

- order tracking / angle-domain resampling from a tacho signal;
- time-synchronous averaging;
- kurtosis and crest trending over time;
- a DM/CM split for conducted emissions;
- the trapezoidal switch-node envelope corners `1/(pi*t_on)` and
  `1/(pi*t_rise)`.
