# Function and module graph

Generated from the headers and sources. Regenerate after any change:

```sh
python3 libs/FFT_lib/tools/build_library_graph.py
```

The machine-readable form is [`library_graph.json`](library_graph.json).
This page is the human reading of it.

**261 public functions · 101 public structs · 44 headers · 41 sources**

---

## 0. How to use this

- *"Which module owns `FFTA_Xyz`?"* → `function_index` in the JSON.
- *"If I change this signature, what breaks?"* → `called_by_modules`.
- *"Does this routine actually run a transform?"* → `call_graph`, which
  resolves **through file-static helpers**. `FFTA_CrossCorrelateF32`
  reaches `FFTA_FftComplexF32` via a static `correlate_core`; a graph
  that stopped at direct calls would say it performs no transform.

## 1. The layer diagram

Arrows point from caller to callee. This is a DAG — there are no
cycles, and introducing one would be a design error.

```
 L4  DOMAIN                fft_analyzer
     (one per field)       ffta_easy
       │                     │
       │  grid  drive  machine  emc  distortion  octave
       │  features  detect  tone  xspectrum  cwt  fft2
       ▼
 L3  ANALYSIS           ffta_psd ── ffta_window
                        ffta_power    ffta_peak
                        ffta_harmonic ffta_interpolation
                        ffta_mask ── ffta_spectrum
                             │
                             ▼
 L2  TRANSFORM          ffta_fft ──► ffta_ifft
                        ffta_fft2   ffta_stft
                        ffta_fft_fixed ─► ffta_fixed_point
                             │
                             ▼
 L1  FOUNDATION         ffta_math   ffta_config
                        ffta_types  ffta_status   (no code)
```

`ffta_math`, `ffta_types` and `ffta_status` are true leaves: they call
nothing. Everything else eventually reaches them.

## 2. Module dependency edges (complete)

| Module | calls |
|---|---|
| `fft_analyzer` | backend_cmsis, config, fft, harmonic, ifft, interpolation, mask, math, metrics, noise, peak, preprocess, profiler, spectrum, window |
| `ffta_easy` | distortion, fft, fir, iir, math, power, psd, window |
| `ffta_stft` | backend_cmsis, config, fft, preprocess, spectrum, window |
| `ffta_fir` | fft, ifft, math, window |
| `ffta_psd` | fft, math, window |
| `ffta_xspectrum` | fft, ifft, math |
| `ffta_fft2` | fft, ifft, math |
| `ffta_fft` | config, ifft, math |
| `ffta_ifft` | mask, math, spectrum |
| `ffta_tone` | fft, ifft |
| `ffta_cwt` | fft, ifft |
| `ffta_filter` | mask, spectrum |
| `ffta_fft_fixed` | fixed_point |
| `ffta_config`, `ffta_window`, `ffta_spectrum` | math |
| `ffta_harmonic`, `ffta_interpolation`, `ffta_mask`, `ffta_memory`, `ffta_peak` | spectrum |

**Standalone modules — depend on nothing in the library.** These are
pure computation over arrays you give them, which also makes them the
easiest to lift out and reuse:

`ffta_average` · `ffta_detect` · `ffta_distortion` · `ffta_drive` ·
`ffta_emc` · `ffta_export` · `ffta_features` · `ffta_fixed_point` ·
`ffta_grid` · `ffta_iir` · `ffta_machine` · `ffta_math` ·
`ffta_metrics` · `ffta_noise` · `ffta_octave` · `ffta_power` ·
`ffta_preprocess` · `ffta_profiler` · `ffta_spectrum_edit`

## 3. Most-depended-upon — change these carefully

| Module | Used by |
|---|---:|
| `ffta_math` | 9 modules |
| `ffta_fft` | 9 |
| `ffta_spectrum` | 9 |
| `ffta_ifft` | 6 |
| `ffta_window` | 5 |

A signature change in `ffta_math` or `ffta_fft` touches a third of the
library. A change in any of the 19 standalone modules touches nothing
else.

## 4. The transform API everything is built on

Memorise these six; every higher module calls them.

```c
FFTA_Status FFTA_FftComplexF32(FFTA_Complex32* data, uint32_t n);
FFTA_Status FFTA_InverseComplexF32(FFTA_Complex32* data, uint32_t n);

FFTA_Status FFTA_ForwardRealF32(const float* timeInput,
                                FFTA_Complex32* spectrumOut,
                                uint32_t length, float* scratch);

FFTA_Status FFTA_InverseRealFromComplexF32(FFTA_Complex32* spectrum,
                                           float* timeOutput,
                                           uint32_t length);

FFTA_Status FFTA_RealCepstrumF32(const float* timeInput, float* cepstrum,
                                 uint32_t length, FFTA_Complex32* work);

typedef struct { float re; float im; } FFTA_Complex32;
```

Three things that cost people a day each:

1. **`FFTA_ForwardRealF32` writes `length` complex entries, two-sided.**
   Not `length/2+1`. Bins above `N/2` are the negative frequencies.
2. **`FFTA_InverseRealFromComplexF32` destroys its input spectrum.**
3. **Build the upper half as the conjugate mirror** when you synthesise
   a spectrum by hand. Filling bins above `N/2` with a positive-frequency
   response breaks Hermitian symmetry and the inverse returns **exactly
   half amplitude** — which looks precisely like a library scaling bug
   and is not one. This happened while writing `twochannel_usage.c`.

## 5. Naming: one module breaks the rule

`ffta_stft` exports the **`STFT_`** prefix, not `FFTA_`:
`STFT_Init`, `STFT_ProcessBlock`, `STFT_Config`, `STFT_Engine`,
`STFT_Buffers`.

A `grep -r FFTA_` misses the entire STFT surface. It also signals a
ready frame with `(FFTA_Status)100`, a value deliberately outside the
8-value enum, so a `switch` over `FFTA_Status` is not exhaustive for
STFT calls. Both are recorded in `known_inconsistencies` in the JSON
and in [`UNFINISHED.md`](UNFINISHED.md) U-7.

## 6. Headers with no implementation

| Header | Why |
|---|---|
| `ffta_types.h` | type definitions only |
| `ffta_status.h` | the 8-value enum only |
| `ffta_opt.h` | compile-time feature switches |
| `ffta_backend_cmsis.h` | declares the backend; `backends/cmsis/*.template.c` is an **unimplemented template** (U-4) |

Everything else resolves to at least one `.c`. Note that a header is
implemented by whichever source *defines its functions*, not the file
with the matching name: **`ffta_fft.h` is implemented by
`ffta_fft_ref_f32.c` and `ffta_fft_complex.c`. There is no
`src/ffta_fft.c`,** and agents keep writing build commands that
reference it.

## 7. Where each example exercises the graph

| Example | Modules it drives |
|---|---|
| `twochannel_usage.c` | xspectrum → fft, ifft |
| `tone_usage.c` | tone → fft, ifft |
| `acoustics_usage.c` | octave, features |
| `radar_usage.c` | detect |
| `image2d_usage.c` | fft2 → fft, ifft |
| `power_usage.c` | grid, drive |
| `machine_usage.c` | machine |
| `cwt_usage.c` | cwt → fft, ifft |
| `emc_usage.c` | emc |
| `distortion_usage.c` | easy → distortion, window, psd |

Each prints numbers you can check by hand. They are the fastest way to
confirm a change did not break a layer you were not thinking about —
the distortion bugs in an earlier round were found by an example, after
static analysis and unit tests had both passed.
