# FFTA hardening round — compile it, prove it, measure it, extend it

This round started from a reasonable suspicion: a lot of code had just
been written quickly, and nobody had actually *compiled it with a real
toolchain and checked the claims*. The suspicion was correct on the
most important point. This is the record of what was checked, what was
found, what was fixed, and — just as important — what could **not** be
verified here.

---

## 0. What could not be verified, stated first

**`arm-none-eabi-gcc` could not be installed in this sandbox.** There
is no root (every `apt-get install` dies on the dpkg lock), and GitHub
*release assets* redirect to `objects.githubusercontent.com`, which is
outside the network allowlist — the xpack ARM toolchain download fails
with curl exit 35. No PyPI package provides it.

**Therefore: nothing in this round proves the library cross-compiles
for Cortex-M, and nothing here measures it on real hardware.** Where
this document gives a speed number, it is a host x86-64 number from a
real build, and it is labelled as such. Do not read it as an STM32
figure.

What *was* available and was used:

| Tool | Version | Used for |
|---|---|---|
| `gcc` / `g++` | 12.2.0 | strict `-std=c99 -Wall -Wextra -Werror -O2` builds |
| `gcc -fanalyzer` | 12.2.0 | path-sensitive analysis |
| `clang-tidy` | LLVM 23.1.4 (pip, in `/tmp/venv`) | the checks that actually found bugs |
| `clang-format` | LLVM 23.1.4 | — |

---

## 1. The CMSIS suspicion was right

The claim under audit was that the library uses CMSIS-DSP's fast
instructions. For the complex FFT it did not. `src/ffta_fft_complex.c`
contained **zero `arm_*` calls, zero CMSIS includes, and no backend
dispatch at all** — a hand-rolled radix-2 — while
`backends/cmsis/ffta_backend_cmsis_cfft_f32.template.c` had been
sitting in the tree unimplemented. Only the *real* FFT backend
(`arm_rfft_fast_f32`) was wired up.

It is wired up now. `FFTA_FftComplexF32` / `FFTA_InverseComplexF32`
dispatch to `arm_cfft_f32` when `FFTA_USE_CMSIS_DSP` is defined.

Two CMSIS facts the implementation had to respect, both read out of
the vendored sources rather than remembered:

1. **`arm_cfft_f32` with `ifftFlag=1` already multiplies by `1/N`**
   (`onebyfftLen` in `arm_cfft_f32.c`). Applying the library's own
   `1/N` on top would have scaled every inverse by `1/N²` — a bug that
   looks like "the IFFT is just quiet" and passes any test that only
   checks shape.
2. **CMSIS ships CFFT twiddle tables up to 4096 points only.** Above
   that `arm_cfft_init_f32` returns `ARM_MATH_ARGUMENT_ERROR`, so the
   portable core stays in the build as the fallback — the CWT
   legitimately asks for 8192 on long records.

A compile-time assertion guards the one unchecked assumption (that
`FFTA_Complex32` is exactly two packed floats, so the cast to CMSIS's
interleaved buffer is legal). A padding byte would otherwise turn the
transform into garbage rather than a compile error.

### Measured, host x86-64, `-O2`

Both binaries built from identical sources; one with the real vendored
CMSIS-DSP compiled in.

| | portable radix-2 | CMSIS `arm_cfft_f32` | speedup |
|---|---|---|---|
| complex FFT, N=1024 | 26.95 µs | **9.19 µs** | **2.93×** |
| CWT scalogram, 32 scales, N=2048 | 7.85 ms | **3.45 ms** | **2.28×** |

Accuracy was checked against an independent O(N²) double-precision DFT
oracle, not against the other implementation:

| | forward vs DFT oracle | round-trip error |
|---|---|---|
| portable | 6.841e-07 | 2.070e-07 |
| CMSIS | **5.180e-07** | **1.813e-07** |

The CMSIS path is slightly *more* accurate, and the round trip returns
the input exactly — confirming `1/N` is applied once, not twice.

This is the generic C path of CMSIS on x86. On a Cortex-M4F/M7 the gap
should be larger, because that is where the DSP instructions and the
FPU actually exist. **That has not been measured here** (§0).

---

## 2. Four real bugs

### 2a. From `clang-tidy` — `FFTA_FirProcessSample` had no guard

Every other public FIR entry point validated its arguments. This one
— the one the streaming path uses — did not. On a zeroed or
half-initialised struct it dereferenced a null `history` and then hit
`% fir->taps`, a **divide by zero**.

Fixed by hoisting validation to the public entry and to once-per-block,
with an unguarded `static fir_tick()` holding the inner loop. Guarding
*inside* the per-sample loop was rejected: that would be 4096 redundant
branch sequences per block.

### 2b. From `clang-tidy` — a ternary with two identical arms

`ffta_iir.c:403` chose between `(double)d->cutoffHz` and
`(double)d->cutoffHz`. The highpass transform is the K↔1/K swap in the
section builder, so the pre-warp frequency is the cutoff either way.
The ternary decided nothing. Removed.

### 2c. From writing an example — the distortion guard band was hardcoded

This one no existing test could have caught, because no existing test
ran distortion through the top-level API with a flat-top window.

A **numerically clean** 1 kHz tone at N=4096, measured with a 2-bin
guard:

| window | reported THD+N | what it should be |
|---|---|---|
| Hann | 1.674 % | ~0 |
| flat-top | **17.927 %** | ~0 |

The window's own main lobe was sitting *outside* the guard and being
counted as distortion. A flat-top's main lobe is ~9 bins wide; a 2-bin
guard is a Hann-shaped assumption.

The guard is now derived from the window — `3 × ENBW`, using the
per-window ENBW the library already publishes. Same tone, same build:

| | before | after |
|---|---|---|
| clean tone, flat-top | 17.927 % | **0.028 %** |
| deliberate 1 % H2 | 17.956 % | **1.0004 %** |
| clean tone on a 5 V DC rail | 17.927 % | **0.028 %** |

A note that belongs in the measurement advice, not just the code: a
Hann skirt falls at only −18 dB/octave, so it sets a THD+N floor near
0.2 % no matter how wide the guard gets. **Hann is the wrong window for
distortion** — use `FFTA_WINDOW_FLATTOP` or `FFTA_WINDOW_HFT248D`.

### 2d. From the same example — IMD invented a second tone out of DC

`FFTA_ImdTwoToneF32` searched for its tones from bin 1, so the DC
residual was eligible. A **single clean tone** was accepted as a pair:

```
f1 = 11.7 Hz (the bin-1 residual)   f2 = 996.1 Hz
```

and produced an IMD figure out of nothing. The residual was 45.7 dB
down, so the existing 60 dB relative gate could not reject it — the
exclusion has to happen in the **search**, not in the gate. THD+N
already followed this rule; IMD did not. It does now, and a single
tone is correctly refused.

---

## 3. Memory audit

| Check | Result |
|---|---|
| `malloc`/`calloc`/`realloc`/`free`/`alloca` anywhere in `src/` | **none** — the no-heap law holds across all 33 sources |
| mutable globals (`.data`/`.bss`) | **none** — genuinely re-entrant, safe from an ISR |
| worst single stack frame | 768 B (`FFTA_IirDesign`), then 464 B (`FFTA_ComputeMetricsF32`) |

Caller-owned RAM, measured:

| Buffer | Bytes | |
|---|---:|---|
| `FFTA_Easy` arena, N=4096 | 114 752 | 112.1 KiB |
| … N=1024 | 28 736 | 28.1 KiB |
| … N=256 | 7 232 | 7.1 KiB |
| `FFTA_Easy` handle itself | 104 | — |
| CWT work, 4 oct × 8 voices, N=4096 | 196 608 | 192 KiB |
| CWT magnitude output, 32 scales | 524 288 | **512 KiB** |
| `FFTA_BiquadCascade` (8 sections) | 248 | — |
| `FFTA_CisprDetector` | 48 | — |

**The honest conclusion:** the CWT at N=4096 wants ~704 KiB and **will
not fit an STM32F4** (192 KiB RAM). It is a host / large-MCU feature.
`examples/cwt_usage.c` now prints the bill before allocating, and says
so in its header comment. Everything else in the library is
comfortably small.

---

## 4. The top-level-API rule

The one-call layer (`ffta_easy.h`) had not been extended for the v3
modules at all. It now covers distortion:

- `FFTA_EasyDistortion()` — THD+N / SINAD / ENOB from one buffer
- `FFTA_EasyImd()` — two-tone IMD from one buffer

**CWT and the CISPR detectors were deliberately left out**, and the
header says why: the top-level API only takes a measurement that is
genuinely one call on one buffer. The CWT produces a 2D scalogram whose
storage the caller must own; the CISPR detectors are stateful across
many frames. Wrapping either would mean hiding an allocation or a
handle behind a "simple" call, and this layer does neither. Keeping the
rule meant *not* adding things.

---

## 5. Examples

`examples/` had seven programs and **none** touched anything from v3.
Four were added, each written to be run and read:

| File | Covers |
|---|---|
| `distortion_usage.c` | THD+N / SINAD / ENOB, the DC-rail case, two-tone IMD, and the refusal path |
| `cwt_usage.c` | Morlet scalogram, ridge tracking against a known chirp law, and the RAM bill up front |
| `emc_usage.c` | CISPR detectors, the single-click vs pulse-train contrast that explains *why* quasi-peak exists, log interpolation of a CISPR 32 limit line, pass/fail verdict |
| `machine_usage.c` | bearing defect frequencies, ISO 20816 zones, crest/kurtosis, fault attribution, and a full raw-signal-to-verdict chain |

All compile `-Wall -Wextra` clean and their printed numbers match the
figures the module tests already established.

---

## 6. Where FFT is actually used — and the new module

The research question was where FFT earns its keep commercially, not
where it is interesting. Across every source the answer converged on
**condition monitoring of rotating equipment** — pumps, motors, fans,
compressors, gearboxes, turbines. The workflow has a fixed shape, and
the library covered only part of it (it had envelope analysis and
cepstrum; it had no bearing kinematics, no severity standard, no
impulsiveness indicators, no fault attribution).

`ffta_machine.h` / `ffta_machine.c` closes that:

- **`FFTA_BearingFrequenciesF32`** — BPFO / BPFI / BSF / FTF from
  bearing geometry, reported as orders *and* Hz. Verified against the
  published figures for a 6205 deep-groove ball bearing at 1800 rpm
  (BPFO 3.585, BPFI 5.415, BSF 2.357, FTF 0.398 — matched to three
  decimals) and against the invariant `BPFO + BPFI == N`.
  These are non-integer orders, which is exactly what distinguishes a
  bearing line from imbalance (1×), misalignment (2×) or looseness.
- **`FFTA_VelocityRmsMmPerSec`** — ISO 20816 band-limited RMS velocity
  from an acceleration spectrum. Integration happens in the frequency
  domain (÷2πf), because time-domain integration turns an
  accelerometer's DC offset into a ramp that swamps the answer — and
  that is also why the standard puts a 10 Hz floor on the band. DC is
  never divided by its own frequency.
- **`FFTA_Iso20816Zone` / `ZoneLimit` / `ZoneName`** — A/B/C/D zones by
  machine group *and* mounting stiffness. Both matter; neither is
  assumed.
- **`FFTA_TimeIndicatorsF32`** — crest factor, kurtosis, skewness from
  central moments in a single pass, so a large DC offset costs no
  precision. Documents the known trap: as a bearing goes from one pit
  to many, RMS rises faster than peak and the crest factor *falls*. A
  falling crest factor with rising RMS is a late-stage bearing, not a
  recovering one.
- **`FFTA_MachineDiagnoseF32`** — imbalance / misalignment / looseness
  / bearing, from where the energy sits. Looseness is tested *before*
  imbalance, or every loose machine reads as 1×. A flat spectrum
  returns "no clear fault" rather than a fabricated diagnosis, and
  `confidence` is documented as a separation margin, **not** a
  probability.

44 checks pass, including every refusal path.

### Still open, in priority order

Researched and scoped but not built this round: **order tracking /
angle-domain resampling from a tacho** (the standard fix for
variable-speed machines, where fixed-frequency FFT smears every fault
line), **time-synchronous averaging**, gear-mesh frequency and sideband
analysis, and 9 kHz RBW emulation for the CISPR detectors.

---

## 7. State at the end of the round

| | |
|---|---|
| headers / sources / lines | 36 / 33 / 9605 |
| sources passing strict `-std=c99 -Wall -Wextra -Werror -O2` | **33 / 33** |
| examples | 11 |
| `gcc -fanalyzer` on the new module | clean |
| `clang-tidy` on the new/changed modules | clean |
| firmware host battery | 700/700 ×2, parity 34/34 ×2, stubs 252/252 ×2, glue 47/47 plain + sanitized |
| structural gates | `ledger_check`, `mirror_integrity`, `mirror_coverage`, `native_dead_surface` — all green |

Remaining `clang-tidy` output across the tree is noise and is
documented as such: `misc-include-cleaner` (fires on every project
typedef), `bugprone-signed-bitwise` in the deliberate fixed-point Q
code, the intentional identical window-goal branches, the deliberate
`(FFTA_Status)100` STFT frame-ready sentinel, and `cert-err33-c` on
`snprintf` into fixed report buffers where truncation is acceptable.
