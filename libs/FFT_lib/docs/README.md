# FFT_lib (FFTA) — start here

**You are an agent who has just been pointed at this library. Read this
page, then read at most one more. Everything else is reference.**

An embedded C99 signal-analysis library. Fourier transforms and the
whole family around them: windows, PSD, filters, time-frequency,
two-channel analysis, detection, and about a dozen domain layers built
on top (power quality, machinery, EMC, acoustics, radar, speech).

- **44 headers · 41 sources · 17 examples · 261 public functions · 101 public structs**
- C99, no heap, no mutable globals, no dynamic dispatch unless you ask
- builds clean under `-std=c99 -Wall -Wextra -Werror -O2`
- host-verified; **ARM cross-compilation has never been run** (see
  [`UNFINISHED.md`](UNFINISHED.md) item U-1)

---

## 1. The 60-second orientation

```
                   you call this
                        |
   ffta_easy  <---------+--------->  the domain layers
   (one call,                        (grid, drive, machine, emc,
    no setup)                         distortion, octave, features,
        |                             detect, tone, xspectrum, cwt)
        |                                       |
        +------------------+--------------------+
                           |
                    the analysis core
         ffta_psd · ffta_window · ffta_power · ffta_spectrum
                           |
                     the transforms
            ffta_fft · ffta_ifft · ffta_fft2 · ffta_stft
                           |
                       the backend
      portable radix-2  |  CMSIS-DSP arm_cfft_f32  |  fixed point
```

Nothing above a line may be called from below it. `ffta_math`,
`ffta_types` and `ffta_status` sit beside everything and are depended on
by all of it.

## 2. Which file do I actually open?

| I want to… | Open |
|---|---|
| know what the library can do, by domain | [`CAPABILITIES.md`](CAPABILITIES.md) |
| know how much RAM a thing costs before I call it | [`MEMORY.md`](MEMORY.md) |
| find which module owns a function, or who calls whom | [`FUNCTION_GRAPH.md`](FUNCTION_GRAPH.md) |
| know what is missing, broken, or deliberately absent | [`UNFINISHED.md`](UNFINISHED.md) |
| parse the whole library programmatically | [`library_graph.json`](library_graph.json) |
| not break the build | §4 below, then [`UNFINISHED.md`](UNFINISHED.md) §0 |
| understand WHY a decision was made | [`DECISIONS.md`](DECISIONS.md) |

`library_graph.json` is **generated**. Regenerate it after any change to
`include/`:

```sh
python3 libs/FFT_lib/tools/build_library_graph.py
```

It reads the headers, so it is either right or it crashes. Do not
hand-edit it, and do not trust a hand-written map over it.

## 3. The shortest working example

```c
#include "ffta_easy.h"

static uint8_t arena[FFTA_EASY_ARENA_STATIC(4096)];  /* you own this */

FFTA_Easy s;
FFTA_EasyInit(&s, arena, sizeof arena, 4096, 48000.0f);

float peakHz, peakAmp;
FFTA_EasySpectrum(&s, samples, 4096, &peakHz, &peakAmp);
```

There is **no** `FFTA_SpectrumResult` type. `FFTA_EasySpectrum` returns
the peak through two out-parameters. Agents keep inventing that struct;
it has never existed.

Runnable, end-to-end examples live in [`../examples/`](../examples) —
17 of them, one per major module. They are also tests: each prints real
numbers you can check. Build one with:

```sh
gcc -std=gnu99 -O2 -I libs/FFT_lib/include \
    libs/FFT_lib/src/*.c libs/FFT_lib/examples/radar_usage.c -lm -o /tmp/demo
```

Note `-std=gnu99` for examples and `-std=c99 -Werror` for the library
itself. Examples use `M_PI`, which strict c99 does not define.

## 4. Five rules that will bite you

1. **Adding a `.c` to `src/` does not get it compiled.**
   `firmware/enf/tests/run.sh` holds **two** explicit source lists
   (around lines 73 and 113). A new source must be added to **both**,
   or it silently never builds and no test complains.
2. **The library has no heap and no mutable globals.** State is
   caller-owned, always. If your design needs an allocation, it needs a
   sizing function instead — see `FFTA_Fft2Bytes`, `FFTA_ZoomWorkComplex`,
   `FFTA_EasyRequiredBytes`.
3. **A new public header must include `ffta_status.h` itself**, and
   `ffta_types.h` does **not** pull in `<stddef.h>`.
4. **`FFTA_DefaultConfig` does not `memset`.** Add a field to
   `FFTA_Config` and you must assign it there explicitly.
5. **Never `#include "ffta_types.h"` from `firmware/enf/enf_fft.c`.**
   It has been tried; it breaks the firmware battery.

## 5. Verifying a change

```sh
# strict compile - the library's actual contract
gcc -std=c99 -Wall -Wextra -Werror -O2 -Ilibs/FFT_lib/include \
    -c libs/FFT_lib/src/<yours>.c -o /dev/null

# the six-line firmware battery (~60 s)
python3 tools/firmware_host_battery.py

# the four structural gates (~45 s; needs numpy)
for g in mirror_integrity mirror_coverage native_dead_surface ledger_check; do
  python3 tools/$g.py; done
```

`mirror_coverage` spawns the per-round mirrors under `tools/mirrors/`,
several of which **import numpy**. Without numpy they fail with
`ModuleNotFoundError` and the gate reports a false regression. Install it
before believing a failure.

## 6. Every FFT document in this repository

Inside `libs/FFT_lib/docs/` — **current, maintained, read these**:

| File | What it is |
|---|---|
| `README.md` | this page |
| `CAPABILITIES.md` | the domain-by-domain feature matrix |
| `MEMORY.md` | measured memory and stack cost per module |
| `FUNCTION_GRAPH.md` | module dependency and function ownership |
| `UNFINISHED.md` | the honest backlog, triaged |
| `DECISIONS.md` | the standing design rulings and why |
| `library_graph.json` | generated machine-readable map |

At the repository root — **historical round records, do NOT read unless
you need the reasoning behind one specific decision**:

| File | Round | Read it only if |
|---|---|---|
| `docs/FFTA_V3_PARITY_ROUND.md` | v3 parity | you are touching windows, IIR/FIR, PSD or the easy layer and want the oracle used |
| `docs/FFTA_HARDENING_ROUND.md` | hardening | you are wiring CMSIS, or want the static-analysis findings |
| `docs/FFTA_POWER_ROUND.md` | power domain | you are touching `ffta_grid` or `ffta_drive` |
| `docs/FFTA_DOMAIN_ROUND.md` | domain coverage | you are touching the six newest modules |
| `docs/FFTA_PARITY.md` | C#/C parity | you are changing the C# glue surface |
| `docs/FFT_AUDIT_R277.md` | an older audit | **referenced by `tools/mirrors/mirror_r277_audit.py` — do not move or delete** |

Those six are append-only history. They are accurate about the day they
were written and say nothing about today. **This folder is the present
tense; the root docs are the past tense.**

## 7. What this library is not

It is not a certification instrument, not a modal analyser, not a radar
tracker, and it has not been run on ARM hardware. The full, honest list
with a reason for each — deliberate choice versus not-yet-built — is
[`UNFINISHED.md`](UNFINISHED.md). Read it before promising anything to a
user.
