# Memory graph

Every number here was **measured**, not estimated. Regenerate all of it:

```sh
sh libs/FFT_lib/tools/measure_memory.sh
```

If this document and that script disagree, the script is right and this
page is stale. Measured 2026-11-04 with gcc 12 on x86-64, and (section
4b) with GCC 14.2 for Cortex-M4F.

---

## 0. The one-paragraph answer

The library itself costs **97 KB of code, 1.5 KB of const tables and
zero bytes of RAM**. All working memory is supplied by you. Budget
**1 KB of stack** for any call. The only things that get large are
buffers you size and own yourself, and the two that get dangerous are
the 2-D image (`N²·8` bytes) and the CWT scalogram.

```
          flash                         RAM
  ┌────────────────────┐    ┌──────────────────────────────┐
  │ .text    96 943 B  │    │ .bss            0 B  ← law   │
  │ .data     1 520 B  │    │ stack      ≤ 960 B  per call │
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
      FFTA_Easy (352 B)        + arena you size
      FFTA_BiquadCascade (248 B)
      FFTA_XSpectrum (40 B)    + 3 arrays you size
      FFTA_CisprDetector (48 B)
      STFT_Engine (248 B)      + STFT_Buffers (136 B)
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

What matters on an MCU is not the worst FRAME, it is the worst
**call path**. `tools/ffta_stack_budget.py` measures those: it
compiles every source with `-fstack-usage`, reads the call edges back
out of the objects with `objdump` (so the graph comes from generated
code, not from grepping source), walks for the deepest chain, and
fails the build if anything exceeds the budget or if any cycle
exists. Worst paths at `-O2`, host GCC:

| Path | Stack |
|---|---:|
| `FFTA_EasyFilter`/`Causal` → `easy_build` → `FFTA_IirDesign` → `split_roots` | **960 B** |
| `FFTA_IirDesign` → `split_roots` | 912 B |
| `FFTA_ProcessF32` → `FFTA_ComputeMetricsF32` → `FFTA_CrestFactorF32` | 544 B |
| `FFTA_ExportMagnitudeCsv` → `write_fmt` | 512 B |
| `FFTA_MfccF32` → `FFTA_Dct2F32` | 448 B |
| `FFTA_EasyNoiseDensity` → `FFTA_WelchPsdF32` → `FFTA_CreateWindowF32` → `FFTA_BesselI0F32` | 448 B |
| `FFTA_FirDesign` → `FFTA_CreateWindowF32` → `FFTA_BesselI0F32` | 432 B |

**Budget 1 KB of stack per FFTA call.** Nothing recurses — and that
is now checked rather than asserted. Both halves of this rule had
been broken before anything measured them: the v3 IIR designer called
**itself** to build band types (two designer frames, a 1120 B path),
and R690's first replacement sized its root working set for 32 roots
and reached 2352 B in a single frame. The designer is iterative as of
R690 and the gate has been run against that old revision to confirm
it reports both the cycle and the over-budget path.

The margin on the worst path is 64 B. That is deliberate rather than
comfortable: `FFTA_EasyFilter` used to stack a whole 248 B
`FFTA_BiquadCascade` that it threw away at the end of the call, and
R691 moved it into `FFTA_Easy.filterScratch` — caller-owned, like
every other working buffer here. `FFTA_Easy` grew 104 → 352 B as a
result, which is the right trade: the caller can size its own struct,
it cannot size your stack.

`FFTA_IirDesign` is the one that actually approaches the budget.
Almost all of its 800 B frame is one object, the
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

Relative weight at `-Os`, host x86-64. See section 4b for the same
library measured on the target.

## 4b. The same library on Cortex-M4F

**R692 built it.** U-1 had said since the beginning that the library
had never been compiled for the chip it was written for. It has now
been, and the numbers below are this repo's own measurements, not a
quotation:

```sh
npm install romdev-platform-gba@0.14.1
node libs/FFT_lib/tools/arm_build.mjs build/arm
python libs/FFT_lib/tools/arm_measure.py build/arm
python tools/ffta_stack_budget.py --arm-dir build/arm
```

| | host x86-64 | **Cortex-M4F** |
|---|---:|---:|
| `.text` (41 units) | 96 943 B | **82 986 B** |
| `.data` | 1 520 B | **0 B** |
| `.bss` | 0 B | **0 B** |
| worst single frame | 800 B (`FFTA_IirDesign`) | **816 B** (same) |
| worst call path | 960 B | **952 B** |
| recursion | none | **none** |

All 41 sources compile and assemble at `-mcpu=cortex-m4 -mthumb
-mfpu=fpv4-sp-d16 -mfloat-abi=hard -std=c99 -Wall -Wextra -Werror -Os`
with zero diagnostics. Three things worth saying plainly:

- **The 1 KB stack law holds on the target, with 72 B of margin** —
  and that margin does *not* include libc or `__aeabi_*` helper
  frames, which GCC's `.su` files do not cover. It is a tight pass,
  not a comfortable one. Had R691 not moved `FFTA_EasyFilter`'s 248 B
  cascade off the stack, this path would be over budget on ARM too.
- **`.bss` is zero on the target as well**, so the no-mutable-globals
  law is a property of the code and not of the host toolchain. This is
  why R692 put the profiler's wrap epoch in a caller-owned struct
  instead of a static.
- **Thumb-2 is about 14 KB smaller than x86-64**, which is the
  expected direction and a useful sanity check on both measurements.

### The cost of `double` on a single-precision FPU

An M4F's FPU is single precision. Every `double` operation is a call
into libgcc. Measured across the 41 units:

| helper | sites | | helper | sites |
|---|---:|---|---|---:|
| `__aeabi_dmul` | 583 | | `__aeabi_d2f` | 225 |
| `__aeabi_f2d` | 324 | | `__aeabi_dsub` | 128 |
| `__aeabi_dadd` | 317 | | `__aeabi_ui2d` | 110 |
| `__aeabi_ddiv` | 254 | | `__aeabi_dcmpgt` | 92 |

**2 142 call sites in total**, concentrated in `ffta_iir` (526),
`ffta_grid` (254), `ffta_features` (192), `ffta_power` (131). The
`__aeabi_f2d`/`__aeabi_d2f` pairs are float values being widened for a
double intermediate and narrowed again.

This is a cost, not a defect — those intermediates are deliberate, and
R690 showed what happens to filter accuracy without them. But it is
the number to look at before claiming any of these paths is fast on a
board, and it is why `FFTA_IirDesign` belongs in a setup thread rather
than an audio callback.

| Module | text | Module | text |
|---|---:|---|---:|
| `ffta_iir` | 12 753 | `ffta_emc` | 3 160 |
| `ffta_power` | 6 179 | `ffta_drive` | 3 027 |
| `ffta_easy` | 4 944 | `ffta_machine` | 2 909 |
| `ffta_fir` | 4 812 | `ffta_fft2` | 2 706 |
| `ffta_window` | 3 995 | `ffta_detect` | 2 675 |
| `ffta_grid` | 3 800 | `ffta_octave` | 2 483 |
| `ffta_mask` | 3 518 | `ffta_cwt` | 2 264 |
| `ffta_features` | 3 409 | `ffta_psd` | 1 938 |
| `ffta_xspectrum` | 3 283 | `ffta_fft_complex` | 1 264 |
| `ffta_tone` | 3 225 | `ffta_fft_ref_f32` | 1 012 |
| | | **all 41 units** | **96 943** |

`ffta_iir` grew 9 475 -> 12 753 B in R690/R691, when the designer stopped
approximating: it now carries the analog ZEROS as well as the poles
and does real LP->HP/BP/BS transformations instead of cascading a
low-pass with a high-pass and repeating one notch. That is 3.3 KB for
four filter families that previously returned the wrong filter.

The linker drops what you do not call. A firmware that only uses
`ffta_fft` + `ffta_window` + `ffta_psd` links roughly 7 KB, not 97 KB.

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
across all 101 public structs is 7 676 B (R691 moved
FFTA_EasyFilter's throwaway cascade into FFTA_Easy, +248 B; widened the
STFT sample counter and added its countdown, +16 B; and added the 16 B
caller-owned FFTA_TickEpoch so the profiler's wrap epoch does not become
a mutable global). On a 2 KB RTOS task stack,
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
