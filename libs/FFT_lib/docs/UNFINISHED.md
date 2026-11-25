# Unfinished work and deliberate limits

You asked the right question about the "what this library does not give
you" list: **is each item a choice, or is it just not built yet?**
They were never separated. They are now.

Every item is classified:

- **NOT BUILT** — nobody has done it. It is a task. It has an effort
  estimate and a definition of done.
- **DELIBERATE** — it was considered and rejected, with a reason. Do
  not "fix" these without overturning the reason first.
- **CANNOT VERIFY HERE** — the code may be fine; this environment
  cannot prove it. Needs hardware or a toolchain we do not have.

Status as of 2026-11-14. **Nothing in this file is a known wrong
answer** — no item says the library computes something incorrectly.
They are absences and unknowns.

---

## Summary

| ID | Item | Class | Size |
|---|---|---|---|
| U-1 | ARM: compiles clean; link/HIL/cycles still unrun | PARTIAL | M |
| U-2 | No hardware-in-the-loop test | CANNOT VERIFY | L |
| U-3 | Fixed-point path thinly tested | NOT BUILT | M |
| U-22 | STFT sample counter is 64-bit but frameIndex-to-time is still the caller's job | DELIBERATE | S |
| U-4 | CMSIS backend template unimplemented | NOT BUILT | S |
| U-5 | No real 2-D FFT (real-input optimisation) | DELIBERATE | M |
| U-6 | Power-of-two sizes only | DELIBERATE | L |
| U-7 | `STFT_` prefix inconsistency | NOT BUILT | S |
| U-8 | Octave bands are FFT summation, not a filter bank | DELIBERATE | L |
| U-9 | No modal parameter extraction | DELIBERATE | L |
| U-10 | No radar tracking or angle estimation | DELIBERATE | L |
| U-11 | Order tracking / tacho resampling | NOT BUILT | M |
| U-12 | Time-synchronous averaging | NOT BUILT | S |
| U-13 | Supraharmonics 2–150 kHz | NOT BUILT | M |
| U-14 | Gear-mesh sideband analysis | NOT BUILT | M |
| U-15 | DM/CM split for EMC | NOT BUILT | M |
| U-16 | 9 kHz RBW emulation | NOT BUILT | S |
| U-17 | DC arc-fault detection | NOT BUILT | M |
| U-18 | Capability ledger not updated for 6 new modules | NOT BUILT | S |
| U-19 | No single-call build script for the library | NOT BUILT | S |
| U-20 | Examples are not run by any CI gate | NOT BUILT | S |
| U-21 | Elliptic (Cauer) IIR family | NOT BUILT | M |

S = under a day · M = a few days · L = a project.

---

## CANNOT VERIFY HERE

### U-1 — ARM: the library now compiles for the target; link, HIL and cycles do not

**This used to say the library had never been built for the chip it was
written for. As of R692 it has been.** All 41 sources compile and
assemble for Cortex-M4F at `-Wall -Wextra -Werror -Os`, and the results
are in `MEMORY.md` section 4b.

The route matters, because "no ARM toolchain is installable here" was
true of every route tried before and is still true of the obvious ones:
the usual packages ship their binaries as GitHub *release assets*,
which redirect off the network allowlist, and nothing suitable exists
on PyPI. What works is a WASM build of GCC whose binaries live inside
the npm tarball itself:

```sh
npm install romdev-platform-gba@0.14.1     # cc1-arm 14.2 + binutils 2.42
node libs/FFT_lib/tools/arm_build.mjs build/arm
python libs/FFT_lib/tools/arm_measure.py build/arm
python tools/ffta_stack_budget.py --arm-dir build/arm
```

It is a GBA SDK; only its compiler and assembler are used, with our own
Cortex-M4F flags and none of its runtime.

**Settled by that build:**
- Thumb-2 code size: **82 986 B**, with `.data` and `.bss` both zero.
- The 1 KB stack law and the no-recursion law hold **on target**:
  worst path 952 B, zero cycles.
- `-Werror` has teeth there (verified with a deliberate sign-compare).
- The `double` cost is now a number instead of a worry: **2 142**
  software double-helper call sites, 526 of them in `ffta_iir`.

**Still open, and these are the real U-1:**
- **No link.** `arm-none-eabi-ld` is available in the same package but
  the library has no linker script, startup code or libc selection
  here. Section sizes are per-object; a real image may differ.
- **No execution.** Zero cycle counts, zero hardware. Everything above
  is static.
- **Float ABI in practice.** The objects are hard-float EABI5, but no
  call has crossed a real ABI boundary.
- **Unaligned access** in the packed complex arrays, and big-endian,
  remain untested — static inspection found no endian casts.
- The helper frames libgcc adds are **not** in the 952 B figure.

For the record, the external audit of 2026-11-14 reported ARM text
77 892 B and a worst frame of 664 B. Our 82 986 B and 816 B are not a
contradiction: that audit measured the tree before R690 rewrote the
IIR designer and R691/R692 added to it. `ffta_iir.o` alone is 14 604 B
on ARM now. The two measurements agree on everything structural, which
is the useful part.

**Done when:** the library links into a real image with a startup file
and a linker script, and something executes on hardware or a
cycle-accurate model. Compile-and-measure is done; run is not.

### U-2 — No hardware-in-the-loop test
Everything is verified against synthetic signals and analytic oracles.
No test has ever fed real ADC data from the board through the library
and compared against an instrument.

**Done when:** one capture from the real hardware is processed by
`ffta_psd` and the result is compared against a bench analyser, with
the discrepancy explained.

---

## NOT BUILT — real tasks, in priority order

### U-3 — The fixed-point path is thinly tested
`ffta_fft_fixed` and `ffta_fixed_point` exist (Q15/Q31) and carry 18
public functions between them, but the oracle harnesses of the last
four rounds covered the float path almost exclusively. Saturation
behaviour and the scaling schedule are largely unexercised.

**Done when:** a harness compares Q15 and Q31 transforms against the
float transform across amplitude decades, with a stated error bound,
and deliberately drives saturation to confirm it clamps rather than
wraps.

### U-4 — The CMSIS backend template is a stub
`backends/cmsis/ffta_backend_cmsis_cfft_f32.template.c` is an
unimplemented template. The CMSIS fast path is instead wired directly
into `ffta_fft_complex.c` under `FFTA_USE_CMSIS_DSP`, so the template
is dead weight that reads like a supported extension point.

**Decide and act:** either implement it as a real function-pointer
backend, or delete it. Leaving a file that looks like a backend and is
not costs the next agent an hour.

### U-7 — `ffta_stft` uses the `STFT_` prefix
Every other module is `FFTA_`. A `grep -r FFTA_` misses the entire STFT
surface, and `(FFTA_Status)100` for a ready frame is outside the
8-value enum.

**Done when:** either renamed to `FFTA_Stft*` with compatibility
macros, or documented as permanent in the header's first paragraph.
Renaming touches the firmware and the C# glue — check both before
starting.

### U-11 — Order tracking / tacho resampling
Researched, never built. Variable-speed machinery smears its own
harmonics across bins; resampling to constant *angle* instead of
constant *time* fixes it. This is the single biggest gap in the
machinery story, because `ffta_machine` currently assumes steady speed
and says so.

### U-12 — Time-synchronous averaging
Averaging in the angle domain to extract the periodic component buried
in noise. Small and well-defined once U-11 exists; they are usually
built together.

### U-13 — Supraharmonics, 2–150 kHz
IEC 61000-4-30 Ed.3 territory. `ffta_grid` stops at harmonic 50.

### U-14 — Gear-mesh sidebands
`ffta_machine` covers bearings and cepstrum but not gear mesh and its
sideband families.

### U-15 — DM/CM split for EMC
`ffta_emc` measures total emission. Separating differential-mode from
common-mode is what actually tells you where to put the filter.

### U-16 — 9 kHz RBW emulation
CISPR Band B uses a 9 kHz resolution bandwidth. The detectors exist;
the RBW shaping does not.

### U-17 — DC arc-fault detection, 1–100 kHz
Researched for PV and battery systems. Not started.

### U-18 — The capability ledger is stale
`OcsFFT_Solution/src/OcsFFT.Core/Fft/FftaCapabilities.cs` lists **54**
capabilities. Six modules were added since (`xspectrum`, `tone`,
`octave`, `features`, `detect`, `fft2`) and none is listed. The ledger
gate still passes because it only checks internal consistency
(enum == All[] == Describe()), not coverage of the C library.

**Done when:** the six are added, or the ledger's scope is documented
as "C# surface only" so the next reader is not misled.

### U-19 — There is no build script for the library alone
To build it you either compile `src/*.c` by hand or go through
`firmware/enf/tests/run.sh`, which builds the firmware. There is no
`make`, no `CMakeLists.txt`, no `build.sh`.

**Done when:** one script builds a static library and the 17 examples,
and fails loudly if a source in `src/` is missing from `run.sh`'s two
lists — which would have caught the rebase that silently dropped six
sources from the battery.

### U-20 — Examples are not run by any gate
The 17 examples are the most effective bug-finder this library has:
the distortion defects in an earlier round were found by an example
*after* static analysis and unit tests had both passed. Nothing runs
them automatically. They rot silently.

---

## DELIBERATE — decided, with reasons

### U-5 — No real-input 2-D FFT
A real-input 2-D transform saves about half the work. It needs a
packed output layout, which makes every downstream function take a
"which layout is this?" flag. Rejected: the complexity lands on every
caller to save time for the few doing large images.
**Overturn if:** 2-D becomes a hot path on a real target.

### U-6 — Power-of-two lengths only
Bluestein's algorithm (already implemented inside `ffta_tone` for the
chirp-Z zoom) would give arbitrary lengths. Rejected for the general
transform: it costs three transforms plus scratch, and silently making
`FFTA_FftComplexF32(data, 1000)` work would hide a 3× cost behind an
innocent call. `ffta_tone` exposes it where the caller is explicitly
asking for a non-grid transform.

### U-8 — Octave bands sum FFT bins; they are not a filter bank
IEC 61260-1 class 1/2 tolerances constrain a **filter's skirts**. Bin
summation does not inherit that conformance, so `ffta_octave` cannot
certify an instrument and the header says so. A real Butterworth SOS
bank (order ≥ 6 per band) is the alternative.
**This is a documentation boundary, not a defect.** Reclassify to NOT
BUILT if certification is ever required.

### U-9 — No modal parameter extraction
`ffta_xspectrum` gives FRF and coherence — the *measurement*. Pole
extraction, mode shapes and curve fitting are a different discipline
(LSCF, stabilisation diagrams) and a far larger project.

### U-10 — No radar tracking, clustering or angle estimation
`ffta_detect` takes a map in and gives a cell list out. Tracking
(Kalman/JPDA) and angle-of-arrival need multiple antennas and state
across frames — a different kind of module with a different lifetime.

---

### U-21 — Elliptic (Cauer) IIR is not implemented

`CAPABILITIES.md` and the graph generator's purpose string both
claimed "elliptic" until R691. They were wrong: `FFTA_IirFamily` has
only Butterworth, Chebyshev-I, Chebyshev-II and Bessel, and nothing
in `ffta_iir.c` ever built an elliptic prototype. Worse, an
out-of-range family value used to return `FFTA_OK` with Butterworth
coefficients, so asking for the missing family got you a silently
different filter. R690 made an unknown family `FFTA_ERR_BAD_CONFIG`
and R691 corrected both prose claims.

What it would take: an elliptic prototype needs Jacobi elliptic
functions (`sn`, `cn`, `dn`) and the complete elliptic integral
`K(m)`, usually via the arithmetic-geometric mean. That is real work
in double precision with no libm support for it, and it is the only
family whose poles and zeros both depend on two ripple parameters at
once. The zpk pipeline R690 built (prototype -> frequency
transformation -> bilinear -> pole-nearest-zero pairing) already
handles finite zeros, so an elliptic prototype would drop into
`proto_lowpass` without touching anything downstream.

Why it is not urgent: Chebyshev-II already gives an equiripple stop
band, and the orders this library supports (<= 16, 8 biquads) are
where elliptic's advantage is smallest.

## How to pick up an item

1. Read [`README.md`](README.md) §4 — the five rules that bite.
2. Read [`DECISIONS.md`](DECISIONS.md) — several items were shaped by
   a standing ruling; breaking one silently is worse than not doing
   the work.
3. Write the oracle harness **before** the module. Every round that
   found a real bug found it with an independent oracle or a runnable
   example, never with unit tests alone.
4. Add the `.c` to **all three** FFTA source lists in
   `firmware/enf/tests/run.sh` — there are three parity builds, not
   two, and a module that no battery compiles is a module no battery
   can catch. R691 added the last six holdouts, so every one of the
   41 sources is now built by all three.
5. Re-run `build_library_graph.py` and `measure_memory.sh`, and update
   this file. Also run `tools/ffta_stack_budget.py`: it fails the
   build if your call path exceeds the 1 KB stack law or if anything
   recurses.
6. **Exercise the happy path on the CMSIS build, not just the error
   paths.** R692 found that the STFT engine had never computed a
   single frame on the CMSIS backend in any test: every STFT test was
   a negative test, so a buffer-size contract that was wrong by a
   factor of two went unnoticed. A test suite that only ever asks
   "does it refuse bad input" will not notice that it refuses good
   input too.

### U-22 — mapping frameIndex back to stream time is still the caller's job

R692 made `STFT_Engine.samplesBuffered` 64-bit and replaced the modulus
scheduler with a countdown, so the engine's own counters no longer wrap
in any realistic run: at 48 kHz, 2^64 samples is about 12 million years.

What the engine still does **not** do is tell you *when* frame k
happened in your stream. `frameIndex` counts frames, and the mapping
`sample = frameIndex * hop` holds only if every sample went through
`STFT_ProcessSample` and nothing was dropped. If an acquisition gap
occurs, or the caller mixes in `STFT_ProcessFrame` (which advances the
ingest statistic but deliberately not the per-sample cadence), the
engine cannot know, and the product of frameIndex and hop quietly stops
being a timestamp.

**Why it is deliberate:** the engine has no clock and no concept of a
gap. Inventing one would mean either taking a timestamp argument on the
hot per-sample path or guessing, and guessing about time is exactly the
class of error this project treats as a bug (see the display-only
boundary rule, and the LA work on hole accounting).

**Done when:** either the streaming API takes an explicit sample index
from the caller, or the docs carry a worked example of keeping that
index alongside the engine. The second is probably right: it costs the
library nothing and makes the caller's responsibility visible.
