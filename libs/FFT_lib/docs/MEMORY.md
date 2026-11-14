# Memory graph

Every number here was **measured**, not estimated. Regenerate all of it:

```sh
sh libs/FFT_lib/tools/measure_memory.sh
```

If this document and that script disagree, the script is right and this
page is stale. Measured 2026-11-14 with gcc 12 on x86-64.

---

## 0. The one-paragraph answer

The library itself costs **96 KB of code, 1.5 KB of const tables and
zero bytes of RAM**. All working memory is supplied by you. Budget
**1 KB of stack** for any call. The only things that get large are
buffers you size and own yourself, and the two that get dangerous are
the 2-D image (`N²·8` bytes) and the CWT scalogram.

```
          flash                         RAM
  ┌────────────────────┐    ┌──────────────────────────────┐
  │ .text    96 380 B  │    │ .bss            0 B  ← law   │
  │ .data     1 520 B  │    │ stack      ≤ 912 B  per call │
  │ (const tables)     │    │ caller buffers  YOU decide   │
  └────────────────────┘    └──────────────────────────────┘
```

**`.bss` is 0 and that is a structural law, not an accident.** A
non-zero `.bss` means somebody added a mutable global. The measurement
script checks it every run.

---

## 1. RAM: who owns what

The library allocates nothing. Three ownership patterns exist and every
module uses exactly one of them:

```
  PATTERN A — stateless
  ────────────────────────────────────────────────────────────
  you pass data in, a result comes back, nothing persists.
      ffta_window  ffta_power  ffta_math  ffta_octave
      ffta_features  ffta_detect  ffta_distortion
      ffta_grid  ffta_machine  ffta_drive

  PATTERN B — caller-owned state struct
  ────────────────────────────────────────────────────────────
  you declare a struct, pass its address to Init, keep it alive.
      FFTA_Easy (104 B)        + arena you size
      FFTA_BiquadCascade (248 B)
      FFTA_XSpectrum (40 B)    + 3 arrays you size
      FFTA_CisprDetector (48 B)
      STFT_Engine (232 B)      + STFT_Buffers (136 B)
      FFTA_Context (392 B)

  PATTERN C — caller-owned scratch, borrowed for one call
  ────────────────────────────────────────────────────────────
  you pass a work buffer; the library uses it and forgets it.
      ffta_fft2    scratch = max(w,h) complex
      ffta_tone    zoom work = FFTA_ZoomWorkComplex(...)
      ffta_cwt     work = FFTA_CwtWorkFloats(...)
      ffta_psd     segment + window buffers
      ffta_xspectrum  correlation work = 2·fftSize complex
```

If you need to know which pattern a module uses, the answer is in
`library_graph.json` under `caller_owned_memory`.

## 2. The sizing functions — call these, do not guess

| Function | Returns | Use before |
|---|---|---|
| `FFTA_EasyRequiredBytes(fftSize)` | bytes | `FFTA_EasyInit` |
| `FFTA_Fft2Bytes(width, height)` | bytes, 0 on overflow | allocating a 2-D image |
| `FFTA_ZoomWorkComplex(length, points)` | complex count | `FFTA_ZoomSpectrumF32` |

Measured values:

| N | Easy arena | 2-D N×N image | Zoom(N, 512) work |
|---:|---:|---:|---:|
| 256 | 7 232 B | 512 KiB | 24 KiB |
| 512 | 14 400 B | 2 MiB | 24 KiB |
| 1024 | 28 736 B | 8 MiB | 48 KiB |
| 2048 | 57 408 B | 32 MiB | 96 KiB |
| 4096 | 114 752 B | 128 MiB | 192 KiB |
| 8192 | 229 440 B | 512 MiB | 384 KiB |

**Read the 2-D column again.** A complex pixel is 8 bytes, so a square
image costs `N²·8`. 256×256 is already 512 KiB — more RAM than most
Cortex-M4 parts have in total. `FFTA_Fft2Bytes` returns 0 on overflow
rather than a wrapped small number; check it.

## 3. Stack

Worst frames, measured with `-fstack-usage -O2`:

| Function | Stack |
|---|---:|
| `FFTA_IirDesign` | 800 B + 112 B callee = **912 B** |
| `FFTA_ComputeMetricsF32` | 464 B |
| `FFTA_MfccF32` | 336 B |
| `FFTA_EasyFilter` | 304 B |
| `FFTA_DtmfDetectF32` | 272 B |
| `FFTA_FirDesign` | 256 B |
| `FFTA_IecHarmonicGroupsF32` | 240 B |
| `FFTA_OctaveAnalyzeF32` | 208 B |
| `FFTA_ZoomSpectrumF32` | 192 B |

**Budget 1 KB of stack per FFTA call.** Nothing recurses, so frames do
not nest beyond two levels inside the library.

`FFTA_IirDesign` is the one that actually approaches the budget, and
it is the only entry above where the number is a PATH total rather
than a single frame: it calls `split_roots` for band types, so the
deepest path is 800 + 112 B. Almost all of it is one object, the
zero-pole-gain working set (`4 x 16` doubles = 512 B), which has to
stay live across the whole design. That object is pinned by a
compile-time assertion in `ffta_iir.c` -- raising `IIR_MAXROOT` past
what order 16 needs fails the build instead of quietly overflowing a
task stack. If you are running FFTA on a 1 KB task stack, design
filters from a thread that has room and copy the finished cascade:
the cascade itself is small and `FFTA_BiquadProcessSample` needs
8 B.

`FFTA_MfccF32` holds a 64-entry mel energy array on the stack; if you
raise `FFTA_MEL_MAX_FILTERS` you raise that frame directly.

## 4. Flash, by module

Relative weight at `-Os`, host x86-64. Thumb-2 figures will differ and
**have never been measured** — see `UNFINISHED.md` U-1.

| Module | text | Module | text |
|---|---:|---|---:|
| `ffta_iir` | 12 744 | `ffta_emc` | 3 160 |
| `ffta_power` | 6 179 | `ffta_drive` | 3 027 |
| `ffta_easy` | 4 944 | `ffta_machine` | 2 909 |
| `ffta_fir` | 4 812 | `ffta_fft2` | 2 706 |
| `ffta_window` | 3 995 | `ffta_detect` | 2 675 |
| `ffta_grid` | 3 800 | `ffta_octave` | 2 483 |
| `ffta_mask` | 3 518 | `ffta_cwt` | 2 264 |
| `ffta_features` | 3 409 | `ffta_psd` | 1 938 |
| `ffta_xspectrum` | 3 283 | `ffta_fft_complex` | 1 264 |
| `ffta_tone` | 3 225 | `ffta_fft_ref_f32` | 1 012 |
| | | **all 41 units** | **96 380** |

`ffta_iir` grew 9 475 -> 12 744 B in R690, when the designer stopped
approximating: it now carries the analog ZEROS as well as the poles
and does real LP->HP/BP/BS transformations instead of cascading a
low-pass with a high-pass and repeating one notch. That is 3.3 KB for
four filter families that previously returned the wrong filter.

The linker drops what you do not call. A firmware that only uses
`ffta_fft` + `ffta_window` + `ffta_psd` links roughly 7 KB, not 96 KB.

## 5. The `.data` that looks like a bug and is not

`nm` reports `FFTA_WINDOW_INFO` as `d` — writable data — which looks
like a violation of the no-mutable-globals law. It is declared
`static const`. The table's members include `const char*` names, so
under PIC the linker places it in `.data.rel.ro`, and `nm` spells that
`d`.

```
  with -fno-pic:  0000000000000180 r FFTA_WINDOW_INFO
                                   ^ r = read-only
```

On a bare-metal ARM build with no PIC this is `.rodata`. **Do not
"fix" it.** The measurement script prints this proof every run so the
next agent does not chase it either.

## 6. The three structs you must not put on a small stack

| Struct | Size |
|---|---:|
| `FFTA_PowerQuality` | 1 560 B |
| `FFTA_Result` | 1 224 B |
| `FFTA_HarmonicCompliance` | 1 148 B |

All three are report structs with fixed harmonic arrays inside. Total
across all 100 public structs is 7 396 B. On a 2 KB RTOS task stack,
declaring `FFTA_PowerQuality` as a local is an overflow.

## 7. Known memory hazards

| Hazard | Where | Guard |
|---|---|---|
| 2-D image is `N²·8` bytes | `ffta_fft2` | `FFTA_Fft2Bytes` returns 0 on overflow |
| CWT scalogram = octaves·voices·N floats | `ffta_cwt` | 4 oct × 8 voices × 4096 = 704 KiB, host-only |
| Zoom work grows with `length + points` | `ffta_tone` | `FFTA_ZoomWorkComplex` |
| Correlation needs `fftSize ≥ 2·length` | `ffta_xspectrum` | **enforced**, returns `FFTA_ERR_SIZE` |
| Mel array is on the stack | `ffta_features` | bounded by `FFTA_MEL_MAX_FILTERS` |

The correlation one is enforced rather than documented on purpose: a
circularly wrapped tail lands at a short lag and is indistinguishable
from a real echo, so a silent wrong answer was the alternative.
