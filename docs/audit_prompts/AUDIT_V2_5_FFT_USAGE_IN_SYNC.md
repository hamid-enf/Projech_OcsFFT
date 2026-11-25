# Audit master-prompt 5 of 6 — does the product use the FFT library correctly, in the modes it actually runs?

**Target:** every call site **outside** `libs/FFT_lib/` — the C# DSP in
`OcsFFT.Core/Fft/` (27 files, ~9 760 lines), the native bridge, and the
firmware's own use of FFTA.
**Question you own:** *the library may be correct; is the product's use
of it correct, and are its two engines actually the same engine?*
**Depth:** 0 → 100. **Deliverable:** one report. **No code changes.**

---

## ABSOLUTE RULE — READ THIS BEFORE ANYTHING ELSE

**You may not modify a single line of code in this repository.**

Not a fix, not a typo, not a comment, not a formatting change. This
applies to every file tracked by git. Your sole output is **one
report**; `git status --porcelain` must show only that file when you
finish.

You may read anything, compile and run code **in `/tmp`**, modify
*copies* there, and install tooling.

Fixes go **in the report**. Someone else applies them.

---

## 0. Your distinctive problem: this product has TWO FFT engines

Read this before anything else, because it defines your whole round.

`OcsFFT.Core/Fft/FftaNative.cs` is a P/Invoke bridge over `Enf.Ffta.dll`,
built from the FFTA sources in `libs/FFT_lib/`. Alongside it,
`FftEngine.cs` is a **pure C# mirror engine**. The stated rule is
*honest availability*: when the DLL is absent the C# engine keeps
working unchanged, the self-test reports the native section SKIPPED, and
native results are never faked.

That design is sound. It also means **every spectrum this product shows
can be computed two different ways, and the user is not told which.**

So your central question is not "is the FFT right?" It is:

> **For each mode the product actually runs, do the native path and the
> C# path produce the same answer — and if they differ, does anything
> notice?**

The header already records one such divergence being *closed*: the C#
engine offered a 4-term Blackman-Harris window that FFTA did not have,
and requesting it **threw**. The v3 parity round took FFTA to 44 windows
and the two now agree to 3.1e-07 at N=4096. **A divergence that
throws is the lucky case.** Your job is to find the ones that return a
number instead.

## 1. The modes actually used — enumerate them first, audit second

Do not audit the library surface. Audit what the product calls. Start by
listing, with evidence, every entry point the shipped UI can reach:

```
OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs    — the FFT Analyzer
OcsFFT.Core/Fft/SpectrumAnalyzer.cs    (897)  — the Spectrum Analyzer
OcsFFT.Core/Fft/StftAnalyzer.cs        (638)  — spectrogram
OcsFFT.Core/Fft/StftStreamer.cs        (637)  — live spectrogram
OcsFFT.Core/Fft/WelchPsd.cs            (335)
OcsFFT.Core/Fft/FftMetrics.cs          (457)  — THD, SINAD, ENOB, SFDR
OcsFFT.Core/Fft/DistortionMetrics.cs   (322)
OcsFFT.Core/Fft/EmcAnalysis.cs         (596)
OcsFFT.Core/Fft/CwtAnalysis.cs         (203)
OcsFFT.Core/Fft/WindowFunctions.cs     (552)
OcsFFT.Core/Fft/PeakInterpolation.cs   (344)
OcsFFT.Core/Fft/SpectrumAverager.cs    (196)
OcsFFT.Core/Fft/FftaCapabilities.cs    (233)  — what the DLL says it can do
```

For each mode, record: which engine serves it, with which window, which
scaling convention, which averaging mode, and whether the firmware ever
computes the same quantity on-target. **A table of that is the single
most useful artefact you can produce**, independent of any bug.

A mode nobody can reach from the UI is **not** your priority — say so
and move on. A mode reachable two ways that disagree **is**.

## 2. The contracts the library will not enforce for you

Prompt 4 audits the library from the inside. You audit whether the
product honours what the library requires. Known, and the pattern to
look for:

- **`FFTA_InverseRealFromComplexF32` DESTROYS its `spectrum` input.**
  Find every caller. Does any of them read that buffer afterwards —
  directly, or indirectly through a cached reference, a `ref` parameter,
  or a pooled array handed back to someone else? This is the exact shape
  of bug that produces "it was right the first time and wrong on
  redraw".
- **The CMSIS inverse already applies 1/N.** Re-applying it is a known
  error and has been rejected once. Verify every round trip in the
  product applies exactly one normalisation, and that forward/inverse
  conventions match across the native and C# paths. A factor of N in one
  path and not the other is invisible on a relative dB plot and fatal on
  an absolute one.
- **Buffer pooling.** This product pools arrays aggressively. A pooled
  buffer handed to a native call that writes past the logical length, or
  returned to the pool while a native handle still references it, is a
  corruption that will not reproduce under a debugger.
- **Disposal and lifetime.** `FftaNative` uses
  `Interlocked.Exchange` for an exactly-once dispose. Verify the handle
  cannot be used after dispose, and that a failed init leaves no
  half-open handle.

## 3. Windows, scaling and the quantities that must be absolute

This is where silent wrongness lives, because everything still *looks*
like a spectrum.

- **Window coherent gain and ENBW.** Amplitude readout must divide by
  coherent gain; power/PSD must divide by ENBW. Verify which correction
  each mode applies, and that the constant used matches the window
  actually applied. The header claims FFTA measures Blackman-Harris ENBW
  at 2.0044 against Heinzel's published 2.0044 — check the others
  against Heinzel too, and check the **C#** side's constants
  independently.
- **Single-sided vs double-sided.** The factor of 2 on all bins except
  DC and Nyquist. Off-by-one at the Nyquist bin is the classic.
- **dBV / dBm / dBFS.** Each needs a reference. Find where the reference
  comes from and whether it survives a probe-attenuation or
  vertical-range change.
- **THD, THD+N, SINAD, ENOB, SFDR.** These are *absolute* claims and
  they are the ones an instrument is judged on. Note the standing
  ruling: **"DC = bin 0 alone" in THD+N has been REJECTED** — DC
  occupies a window-dependent skirt. Verify the shipped code excludes
  the correct number of bins and that the number tracks the window.
- **Averaging.** `SpectrumAverager` — linear vs exponential vs
  peak-hold, and whether averaging happens in power or in dB. Averaging
  in dB is a different (and usually wrong) estimator. Verify which the
  code does and which the label claims.

For each of these, the test is cheap and conclusive: **synthesise a
sinusoid of known amplitude in `/tmp`, run your transliteration of the
product's arithmetic, and check the readout against the analytic
answer.** Do this for at least three windows and two N values.

## 4. The two-engine parity test — your flagship experiment

You cannot run .NET here. You can still do the decisive experiment:

1. Transliterate the **C# engine's** path for one mode into Python or C
   in `/tmp` — windowing, transform, scaling, readout, end to end.
2. Build or transliterate the **FFTA** path for the same mode. FFTA is
   C and **it compiles on the host**; you can call it for real.
3. Feed both identical inputs and compare bin by bin.
4. Report the maximum relative deviation, where it occurs, and whether
   it exceeds the tolerance the self-test enforces.

The self-test's tolerances were MEASURED, not assumed (~1e-5 relative to
the peak bin). **Verify that claim**: find the tolerance constants, and
check that they are tight enough to catch a real divergence and loose
enough not to be flaky. A tolerance of 1e-5 hides a 1/N scaling error
only if N is huge — but it hides a wrong ENBW constant completely.

## 5. Firmware-side use

The firmware also uses FFTA. `firmware/enf/tests/test_ffta_parity.c`
exists precisely to pin host-vs-target agreement; `run.sh` runs the
batteries (205/205 and 208/208 at last green run). Audit:

- whether the firmware's FFT configuration matches what the host assumes
  it is;
- whether any spectrum computed on-target is ever compared with, or
  displayed alongside, one computed on the host;
- **D-52: a new `.c` file must be added to ALL FIVE `run.sh` FFTA
  lists** — if you propose a new source file, name all five.

Build facts: host gcc **12.2.0**, no clang, no cppcheck, no valgrind, no
root. Host harnesses need `-std=gnu99` (`-std=c99` fails on `M_PI`); the
firmware batteries use `-std=c99 -Wall -Wextra -Werror`. Python needs
`/tmp/venv/bin/python` (PEP 668; system `python3` has no NumPy).

## 6. What is already closed — do not re-report

`ReportLaFFT_v1.txt` at the repository root: 65 findings, all resolved
or declined with a recorded reason; the FFT half is lines 1–530.
`docs/OPTIMIZATION_LEDGER.md` records the work.
`libs/FFT_lib/docs/DECISIONS.md` is the authority on library rulings.

Closed in your slice, among others: the v3 window-parity round (44
windows, Blackman-Harris at index 18); the FFTA power-domain and
domain-coverage rounds; the honest-availability SKIPPED reporting.

**Rejected, with reasons on record. Do not propose these again:**

- `net472` lacks `System.Runtime.Intrinsics` **and** `BitOperations` —
  the product targets `net472` with **zero NuGet dependencies**, so any
  proposal needing either, or a package, is dead on arrival;
- branchless min/max (measured 0.88×, slower);
- `float` in time / index / measurement / export / FFT paths;
- re-applying `1/N` on the CMSIS inverse;
- "DC = bin 0 alone" in THD+N;
- the naive Σx².

Note a constraint that will shape your proposals: **`LangVersion` is
7.3** on `OcsFFT.Core`. No `Span<T>`-era language features, no ranges,
no pattern-matching niceties. A proposal the compiler rejects is not a
proposal.

## 7. Standards of evidence

Separate **confirmed** from **suspected** from **cannot verify here**.
Never present a reading of the code as an observation of behaviour.

**If your harness disagrees with the shipped code, suspect your harness
first** — six such disagreements on this project were all harness
errors. Two traps that have caught people here:

- **a benchmark whose result array is never read is deleted by `-O2`**;
  mark it `volatile` and re-measure before believing a fast number;
- **transliterate the shipped constants, do not retype them from prose**
  — two transliterations can share one misreading. Read the constant out
  of the source file in your harness.

And the standing finding class in this codebase: **a label that claims
more than it tests.** If a readout says "measured", confirm something
was measured. If a self-test says "parity", confirm it compares the two
engines and not one engine with itself.

## 8. You may cross the boundary — and should

Prompt 4 owns `libs/FFT_lib/`. Prompt 6 owns rendering performance in
the FFT Analyzer and Spectrum Analyzer windows. You own correctness of
*use* in between.

If a defect is really inside the library, follow it far enough to prove
that, then hand it to prompt 4 in **Handoffs** — and say explicitly
whether the product's use would still be wrong after the library is
fixed. If a spectrum is correct but drawn wrongly, hand it to prompt 6.

## 9. Report format

Write to `docs/reports/AUDIT_V2_FFT_USAGE_<date>.md`.

```
1.  Summary                    — 10 lines
2.  Mode inventory             — the table from §1, every shipped mode
3.  Engine parity              — native vs C#, measured, per mode
4.  Scaling and windows        — amplitude, power, ENBW, single-sided
5.  Absolute metrics           — THD / THD+N / SINAD / ENOB / SFDR
6.  Contract violations        — destroyed buffers, pooling, lifetime
7.  Critical
8.  Major
9.  Minor
10. Verified correct           — what you ruled OUT, explicitly
11. Could not verify           — and what would settle it
12. Handoffs                   — to prompts 4 and 6
13. Proposed solutions         — diffs or prose. NOT APPLIED.
14. Method                     — every harness, and its own validation
```

Per finding: `file:line`, severity, reproduction, root cause, proposed
fix, **confidence**. For numerical findings give the measured error, the
N, and the window.

## 10. Final check

```sh
git status --porcelain
```

Only your new report under `docs/reports/` may appear.
