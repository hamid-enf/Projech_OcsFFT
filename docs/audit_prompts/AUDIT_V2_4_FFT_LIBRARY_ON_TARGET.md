# Audit master-prompt 4 of 6 — the FFT library, on the hardware it was written for

**Target:** `libs/FFT_lib/` — 44 headers, 41 sources, **261 functions,
101 public structs (7 676 bytes)**, 17 examples.
**Question you own:** *is this library correct when it runs on a
Cortex-M, under the constraints it claims?*
**Depth:** 0 → 100. **Deliverable:** one report. **No code changes.**

---

## ABSOLUTE RULE — READ THIS BEFORE ANYTHING ELSE

**You may not modify a single line of code in this repository.**

Not a fix, not a typo, not a comment, not a formatting change. This
applies to every file tracked by git. Your sole output is **one
report**; `git status --porcelain` must show only that file when you
finish.

You may freely: read anything; compile and run code **in `/tmp`**,
including harnesses and modified *copies* of library sources; install
tooling.

Fixes go **in the report**, as diffs or prose. Someone else applies them.

---

## 0. What this library is, and why this prompt is split in two

A dependency-free C99 signal-analysis library written for Cortex-M
hardware, used by an oscilloscope / logic analyzer product. It allocates
no memory, has no mutable globals, and is intended to be callable from
an ISR.

**This prompt is the library itself.** Prompt 5 is the product's *use*
of it. The seam between you is deliberate and it is where the
interesting bugs live: a library can be perfectly correct and still be
called wrongly, and a contract can be perfectly documented and still be
unenforceable. You own everything inside `libs/FFT_lib/`. Prompt 5 owns
every call site outside it.

Start with `libs/FFT_lib/docs/README.md`, then:

- `docs/FUNCTION_GRAPH.md` — layering and call graph
- `docs/CAPABILITIES.md` — the full surface by domain
- `docs/MEMORY.md` — measured memory behaviour
- `docs/UNFINISHED.md` — **known** gaps, already classified
- `docs/DECISIONS.md` — standing rulings and rejected approaches
- `docs/library_graph.json` — machine-readable, generated from source

Two generators keep those current. **Run them first**; if their output
disagrees with the prose, *that is itself a finding*:

```sh
python3 libs/FFT_lib/tools/build_library_graph.py
sh      libs/FFT_lib/tools/measure_memory.sh
```

## 1. The target is not your host, and that is the whole point

Everything you can run here runs on x86-64 with 80-bit intermediates
available, a different `double` policy, 64-bit pointers, no alignment
faults, and a compiler that is not the one the firmware uses. The
library's claims are about a **Cortex-M**. Treat every claim as
unverified until you have reasoned about it in those terms.

Concretely, audit for:

- **`float` vs `double` discipline.** This project bans `float` from
  time, index, measurement, export and FFT paths — but the library is
  the one place where single precision is legitimate on the target.
  Find every place where an intermediate that *must* be `double`
  silently becomes `float`, and every place where a `double` on the
  target is an expensive accident rather than a decision.
- **Accumulator width.** A sum of N squared magnitudes in `float` loses
  precision catastrophically well before N is large. The naive Σx² has
  already been rejected in this project for exactly that reason — find
  where the library does and does not use a compensated or widened
  accumulator, and quantify the error at the sizes the product uses.
- **Alignment.** Cortex-M will fault or silently misbehave on unaligned
  access where x86 will not. Any cast from `uint8_t*` to a wider type,
  any packed struct, any in-place complex reinterpretation is suspect.
- **Stack depth.** "Allocates no memory" is a claim about the heap. An
  ISR-callable function with a large automatic array is still a crash.
  `docs/MEMORY.md` reports measured numbers — verify the measurement
  covers the deepest call chain in `FUNCTION_GRAPH.md`, not just the
  leaf.
- **Integer width.** `int` is 32-bit on both, but index arithmetic that
  is fine at the host's test sizes can overflow at the product's.

## 2. Numerical correctness — the highest-value work

For every transform, window, and estimator:

- Compare against an independent implementation **you write yourself**
  in `/tmp` (NumPy is acceptable as the reference; a second C
  implementation is better, because it shares fewer assumptions).
- Test at N = 2, 4, 8 … up to the largest the product uses, and at
  non-power-of-two sizes if the API accepts them.
- Test the degenerate inputs: all zeros, a single impulse, a DC
  constant, full-scale, ±denormals, NaN and ±Inf.
- **Round-trip.** Forward then inverse must return the input to within
  a stated tolerance. State the tolerance you measured, not the one you
  expected.

Two contracts in this library are already known and are the kind that
bite:

- **`FFTA_InverseRealFromComplexF32` DESTROYS its `spectrum` input.**
  Verify this is documented at the declaration, not only in prose, and
  check whether anything in the library itself relies on the destroyed
  buffer afterwards.
- **The CMSIS inverse already applies 1/N.** Re-applying it is a known
  error, previously rejected. Confirm the library's own inverse paths
  are consistent about which convention they use, and that the
  convention is stated in the header.

## 3. The ARM question — UNFINISHED U-1

`docs/UNFINISHED.md` classifies this. Read it before you start so you
do not re-discover a known gap as if it were new.

Note two platform facts that have already been established on the host
side of this product and that constrain what you may propose:

- the product targets **`net472`**, which lacks
  `System.Runtime.Intrinsics` **and** `BitOperations` — any proposal
  whose C# half needs those is dead on arrival;
- **branchless min/max measured 0.88×** here — slower. Do not propose
  it as an optimisation without a measurement that overturns that.

Within the C library itself, the open question is whether the
hand-written paths and any CMSIS-DSP path agree bit-for-bit, or merely
closely, and whether the product is allowed to notice the difference.
Quantify "closely".

## 4. Structural laws — verify, do not assume

- **No mutable globals.** Grep for non-`const` file-scope state. One is
  a finding.
- **No allocation.** Grep for `malloc`, `calloc`, `realloc`, `free`,
  and for VLAs (which are allocation by another name on a small stack).
- **ISR-safety.** No blocking, no I/O, no unbounded loops, no recursion.
  Recursion in particular: an FFT written recursively is correct and
  unshippable here.
- **Const-correctness** on every input pointer. A missing `const` is a
  documentation bug that becomes a real one the first time someone
  passes a buffer they still need.
- **Re-entrancy.** Two instances of the same function, interleaved, must
  not interfere. If any function takes a context struct, verify nothing
  escapes it.

## 5. Build integration — the rule that has already caught people

**D-52: a new `.c` file must be added to ALL FIVE `run.sh` FFTA lists.**
If you propose adding a source file, your report must name all five
sites. A file compiled in one list and not the others produces a test
suite that passes while testing less than it claims.

Build facts for your harnesses:

- host gcc here is **12.2.0**; there is no clang, no cppcheck, no
  valgrind, and **no root**;
- `-std=c99` on the host fails with `'M_PI' undeclared` — use
  `-std=gnu99` for host harnesses;
- the firmware batteries use `-std=c99 -Wall -Wextra -Werror`, and new
  code must survive that;
- Python needs `/tmp/venv` (PEP 668 blocks the system interpreter);
  the system `python3` has **no NumPy** — use `/tmp/venv/bin/python`.

## 6. What is already closed — do not re-report

`ReportLaFFT_v1.txt` at the repository root carries the previous audit:
65 findings across the whole product, **all resolved or declined with a
recorded reason**. Its FFT sections are lines 1–530. Read them.

`docs/OPTIMIZATION_LEDGER.md` records what was done, and
`libs/FFT_lib/docs/DECISIONS.md` carries the library's own standing
rulings — **that file is the authority on what has been rejected
inside the library, and it outranks this list.**

Known-rejected, with reasons on record:

- `net472` lacks `System.Runtime.Intrinsics` and `BitOperations`;
- branchless min/max (0.88×, slower);
- `float` in time / index / measurement / export / FFT paths;
- re-applying `1/N` on the CMSIS inverse;
- "DC = bin 0 alone" in THD+N;
- the naive Σx².

## 7. Standards of evidence

Separate **confirmed** (reproduced, with exact input and output) from
**suspected** from **cannot verify here**. Never present a reading of
the code as an observation of behaviour.

**If your harness disagrees with the library, suspect your harness
first.** On this project, six such disagreements were investigated and
**all six were harness errors.** Two specific traps:

- **A benchmark whose result array is never read is deleted by `-O2`.**
  A suspiciously fast number is a dead-store bug until proven otherwise;
  mark the output `volatile` and re-measure.
- **Transliterate the shipped constants; do not retype them from
  prose.** Two transliterations can share one misreading. Read the
  constant out of the header in your harness if you can.

## 8. You may cross the boundary — and should

Your slice is `libs/FFT_lib/`. If a defect only *matters* because of how
the product calls it, follow it far enough to say so, then hand it to
prompt 5 in **Handoffs**. Do not audit `OcsFFT.Core`'s DSP yourself.

The reverse is also true and is the more likely direction: if you find a
contract that is correct but *impossible to honour from outside* — an
input destroyed without warning, a scaling convention the header does
not state, an alignment requirement nobody can satisfy through the
public API — that is one of the most valuable findings available to you,
because prompt 5 will be looking for its other half.

## 9. Report format

Write to `docs/reports/AUDIT_V2_FFT_LIBRARY_<date>.md`.

```
1.  Summary                   — 10 lines
2.  Generator vs prose        — did the two docs generators agree
3.  Numerical correctness     — per transform, with measured error
4.  Target-vs-host hazards    — float/double, alignment, stack, width
5.  Critical
6.  Major
7.  Minor
8.  Verified correct          — what you ruled OUT, explicitly
9.  Could not verify          — and what would settle it
10. Handoffs                  — findings belonging to prompt 5
11. Proposed solutions        — diffs or prose. NOT APPLIED.
12. Method                    — every harness, and its own validation
```

Per finding: `file:line`, severity, reproduction, root cause, proposed
fix, **confidence**. For numerical findings, give the measured error and
the N at which you measured it.

## 10. Final check

```sh
git status --porcelain
```

Only your new report under `docs/reports/` may appear.
