# Audit master-prompt 1 of 4 — the hardware FFT library

**Target:** `libs/FFT_lib/` — 44 headers, 41 sources, 17 examples,
256 public functions, 100 public structs.
**Depth:** 0 → 100. Complete. Assume nothing has been checked.
**Deliverable:** one report. No code changes.

---

## ABSOLUTE RULE — READ THIS BEFORE ANYTHING ELSE

**You may not modify a single line of code in this repository.**

Not a fix, not a typo, not a comment, not a formatting change, not a
"while I was there". Not even an obviously correct one-character
correction. This applies to every file tracked by git: C, C#, headers,
scripts, build files, documentation.

Your sole output is **one comprehensive report** documenting the bugs
you find and the solutions you propose. The repository must be exactly
as you found it when you finish — `git status` must be clean of
modifications to tracked files.

You may freely:
- read anything,
- compile and run code **in `/tmp`**, including test harnesses you
  write there,
- copy library sources into `/tmp` and modify *those copies* to prove
  a hypothesis,
- install tooling,
- write your report file.

If you find a critical bug, the fix goes **in the report, as a diff or
as prose**, not into the tree. Someone else applies it.

---

## 1. What this library is

A dependency-free C99 signal-analysis library written for Cortex-M
hardware, used by an oscilloscope / logic analyzer product. It
allocates no memory, has no mutable globals, and is intended to be
callable from an ISR.

Start with `libs/FFT_lib/docs/README.md`, then:
- `docs/FUNCTION_GRAPH.md` — layering and call graph
- `docs/CAPABILITIES.md` — the full surface by domain
- `docs/MEMORY.md` — measured memory behaviour
- `docs/UNFINISHED.md` — **known** gaps, already classified
- `docs/DECISIONS.md` — standing rulings and rejected approaches
- `docs/library_graph.json` — machine-readable, generated from source

Two generators keep those current. Run them first; if their output
disagrees with the prose, **that is itself a finding**:

```sh
python3 libs/FFT_lib/tools/build_library_graph.py
sh      libs/FFT_lib/tools/measure_memory.sh
```

## 2. Your mandate

Find every bug that exists. Install whatever you need. The sandbox has
gcc 12 and Python; it does **not** have clang, cppcheck, valgrind or
an ARM toolchain by default. Getting any of those working is part of
the job, and if you cannot, say so explicitly rather than skipping the
check silently.

Previous rounds established that **neither static analysis nor unit
tests caught the two real bugs** that were eventually found. Both were
caught by an example exercising the top-level API with a realistic
signal. Weight your effort accordingly: numerical verification against
independent oracles beats more linting.

### 2.1 Numerical correctness — the highest-value work

For each module, derive the expected answer **independently** — from
the defining standard, from a closed-form expression, from NumPy/SciPy
— and compare. Not "does it run", but "is the number right".

Priority order, roughly by risk:

1. **`ffta_fft_fixed` / `ffta_fixed_point`** — Q15/Q31, 18 public
   functions, and by the project's own admission thinly tested
   (UNFINISHED U-3). Drive saturation deliberately. Confirm it clamps
   rather than wraps. Compare against the float path across amplitude
   decades.
2. **`ffta_iir`** — the largest module (18 functions, 9.5 KB of code,
   768 B stack — the deepest frame in the library). Elliptic and
   Chebyshev-II design are easy to get subtly wrong. Check the
   cascade's numerical conditioning at high order and low cutoff
   ratio, where biquad coefficient quantisation bites.
3. **`ffta_cwt`** — admittedly less exercised than the rest.
4. **`ffta_emc`** — CISPR detector time constants are a standards
   question; verify charge/discharge behaviour, not just output shape.
5. Everything the last rounds covered heavily (`ffta_xspectrum`,
   `ffta_tone`, `ffta_octave`, `ffta_features`, `ffta_detect`,
   `ffta_fft2`, `ffta_grid`, `ffta_drive`, `ffta_machine`) — **spot
   check, do not re-derive from scratch.** ~200 checks already pass.
   Spend your time where nobody has looked.

### 2.2 Edge cases and input domain

For every public function: N = 0, 1, 2; non-power-of-two; NULL
pointers; NaN and Inf in the input; denormals; a DC-only signal; a
signal at exactly Nyquist; the maximum supported size. Does it return
a status or does it corrupt memory?

`FFTA_Status` has exactly 8 values — **except `ffta_stft`, which
signals a ready frame with `(FFTA_Status)100`, deliberately outside
the enum.** Check every caller that switches on a status returned by
an STFT call.

### 2.3 The ARM question — UNFINISHED U-1

**This library has never been compiled for ARM.** Every number in
`MEMORY.md` is x86-64. This is the biggest unknown in the project and
the highest-value thing you could resolve.

If you can get `arm-none-eabi-gcc` installed, build all 41 sources
with `-mcpu=cortex-m4 -mfpu=fpv4-sp-d16 -mfloat-abi=hard -std=c99
-Wall -Wextra -Werror -Os` and report real Thumb-2 sizes.

Pay specific attention to **`double` usage in hot paths**. Several
modules use `double` intermediates deliberately for precision
(`ffta_octave`, `ffta_features`, `ffta_detect`). On a Cortex-M4F every
`double` operation is a software library call. Quantify it. A function
that is correct and 40× too slow on the real target is a bug in a
hardware library.

Also check: unaligned access on packed complex arrays, and whether any
code assumes `sizeof(int) == 4` or a particular endianness.

### 2.4 Structural laws — verify, do not assume

The project claims these. Prove or disprove each:

- no `malloc`/`calloc`/`realloc`/`free` anywhere in `src/`
- `.bss == 0` (no mutable globals; the library is re-entrant)
- every public header includes `ffta_status.h`
- the library compiles under `-std=c99 -Wall -Wextra -Werror`
- nothing recurses (so the 1 KB stack budget holds)

On the last one: a recursion the stack analysis missed would
invalidate the published budget. Check it properly, including through
function pointers.

**One known false positive, do not re-report it:** `nm` shows
`FFTA_WINDOW_INFO` as `d`. It is `static const`; it contains pointers,
so PIC places it in `.data.rel.ro`. With `-fno-pic` it is `r`. This
was investigated and closed.

### 2.5 Concurrency and ISR safety

The library is advertised as ISR-callable. Verify: no static locals
holding state, no shared buffers between calls, nothing non-reentrant.
Check `ffta_profiler` in particular — a profiler is the natural place
to hide a global.

### 2.6 Build integration

A new `.c` in `src/` must be added to **both** source lists in
`firmware/enf/tests/run.sh` or it is silently never compiled. Verify
all 41 are present in both. A rebase once dropped six and no gate
complained.

Check also whether the examples are reachable from any automated
gate. (They are not — U-20. Confirm, and assess the risk.)

## 3. What is already known — do not re-report as new

`libs/FFT_lib/docs/UNFINISHED.md` lists 20 classified items. Items
marked DELIBERATE have a stated reason. **You may challenge a
reason** — that is useful — but do so by arguing against the stated
rationale, not by reporting the absence as if it were undiscovered.

`docs/DECISIONS.md` has a "rejected approaches" table. If you propose
one of those, explain why the original rejection was wrong.

The six FFT round documents in `docs/` at repo root record what was
already verified, with numbers. Read `docs/FFTA_DOMAIN_ROUND.md` first
— it is the most recent.

## 4. Standards of evidence

**Verify before claiming.** Every bug in your report needs a
reproduction: the exact input, the observed output, the expected
output, and how you derived the expectation.

**The test is as likely to be wrong as the library.** In the last two
rounds, six disagreements were investigated and **all six were
caller-side errors**, never library bugs. A non-Hermitian spectrum
produced an exact ×0.5 error that looked precisely like an FFT scaling
defect. Before reporting, re-derive the expected value a second way.
A suspiciously round error factor — exactly 0.5, exactly 2, exactly N
— almost always means your harness has a convention error.

Separate clearly:
- **confirmed bug** — reproduced, with evidence
- **suspected** — looks wrong, not yet proven
- **unverifiable here** — needs hardware or tooling you lack

An honest "I could not check this" is worth more than a confident
guess.

## 5. Report format

Write to `docs/reports/AUDIT_FFT_LIBRARY_<date>.md`. That file is the
one thing you create.

```
1. Summary            — what you examined, what you found, in 10 lines
2. Critical           — wrong numbers, memory corruption, crashes
3. Major              — edge cases, ARM risks, performance cliffs
4. Minor              — API inconsistency, docs that no longer match
5. Verified correct   — what you checked that is right (say so; it has value)
6. Could not verify   — and exactly why
7. Proposed solutions — per bug, as a diff or as prose. NOT APPLIED.
8. Method             — what you ran, so the next agent can repeat it
```

For each bug: location (`file:line`), severity, reproduction,
root cause, proposed fix, confidence.

Order by severity, not by discovery.

## 6. Final check

Before you finish:

```sh
git status --porcelain
```

Anything other than your new report file under `docs/reports/` means
you broke the rule. Revert it.
