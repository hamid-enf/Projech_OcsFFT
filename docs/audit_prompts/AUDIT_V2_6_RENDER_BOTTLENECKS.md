# Audit master-prompt 6 of 6 — rendering bottlenecks: Oscilloscope, FFT Analyzer, Spectrum / Spectrogram

**Target:** the draw path of the three heaviest windows in the product.
**Question you own:** *where does the frame time actually go, and what
is the product doing on the UI thread that it should not be?*
**Depth:** 0 → 100. **Deliverable:** one report. **No code changes.**

---

## ABSOLUTE RULE — READ THIS BEFORE ANYTHING ELSE

**You may not modify a single line of code in this repository.**

Not a fix, not a typo, not a comment, not a formatting change. This
applies to every file tracked by git. Your sole output is **one
report**; `git status --porcelain` must show only that file when you
finish.

You may read anything, compile and run code **in `/tmp`**, modify
*copies* there to prove a hypothesis, and install tooling.

Fixes go **in the report**, as diffs or prose. Someone else applies
them.

---

## 0. Scope, and a mapping you must confirm before you start

Three windows, by the user's names. Their files, by measurement:

| User's name | Files | Lines |
|---|---|---:|
| Oscilloscope | `OcsFFT.App/Views/OscilloscopeWindow.xaml{,.cs}` | **20 801** + 146 KB of XAML |
| FFT Analyzer | `OcsFFT.App/Views/FftAnalyzerWindow.xaml{,.cs}`, `FftAnalyzerWindow.NativeSpectrum.cs` | 4 997 |
| Spectrum / Spectrogram | `OcsFFT.App/Views/SpectrogramWindow.xaml{,.cs}`, `NativeSpectrumPreviewWindow.cs`, `OcsFFT.Core/Fft/SpectrumAnalyzer.cs` | — |

There is **no window class literally named `SpectrumAnalyzerWindow`**.
The spectrum surface is served by the FFT Analyzer window, the
spectrogram window, and `SpectrumAnalyzer.cs`. **Your first task is to
establish, with evidence, which UI surface the user means by "Spectrum
Analyzer" and state that mapping in your summary.** Auditing the wrong
window is the most expensive mistake available to you here.

Shared draw machinery, all of which is in scope when these three use it:

```
OcsFFT.Charting/Views/SimpleLineChart.xaml.cs        5 751 lines
OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs        1 649
OcsFFT.Charting/Views/SimpleHeatmapChart.xaml.cs
OcsFFT.Charting/Views/XyTraceChart.xaml.cs
OcsFFT.Charting.Native/                              42 files
  NativeChartSurface.cs, NativeDenseAnalog.cs, NativeDenseProjection.cs,
  NativeHeatmapSurface.cs, NativeHeatmapSliceSurface.cs,
  NativeEnvelopePyramid.cs, NativeRenderStats.cs, …
```

`NativeRenderStats.cs` exists. **Find out what it already measures
before you build anything** — the product may already be telling you
where the time goes.

## 1. What makes this prompt different from the other five

Prompts 1–5 hunt a specific reported defect. **You are hunting cost.**
Nobody has filed a bug; the user wants to know where the bottlenecks
are. That changes the standard of evidence in one direction and relaxes
it in none:

> **A bottleneck you have not measured is a guess.**

This project has a hard, repeatedly-demonstrated record on this point.
Two measured results from its own history, both of which look obviously
wrong and are obviously right:

- **Fusing 13 per-lane statistics passes into one loop was 2.7× SLOWER**
  — 342.96 ms versus 127.85 ms. Thirteen tight predictable loops beat
  one loop with per-sample branching, because of the prefetcher.
- **An "obvious" deferral of a diagnostic tail moved 0.01 ms.** The
  expensive half had already been removed in an earlier round; the
  remaining code merely *looked* expensive.

So: **profile first, propose second.** A report full of plausible
unmeasured optimisations is worth less than a report with three
measured numbers and no proposals.

## 2. You cannot run WPF here. Here is how to measure anyway.

There is no .NET, no display, and no hardware in this sandbox. That
rules out a profiler. It does **not** rule out measurement.

1. **Count the work, analytically.** For a given record length and
   viewport width, how many points are touched per frame, how many
   allocations per frame, how many layout passes? These are countable
   from the code and they are the real currency. A path that touches
   5 000 000 points to fill 1 200 pixels has a bottleneck you can prove
   on paper.
2. **Transliterate the hot loop into C in `/tmp` and time it.** This is
   the established technique in this project and it has produced
   actionable numbers before (the 2.7× result above came from exactly
   this). Transliteration gives you relative cost between two
   candidate implementations, which is what an optimisation decision
   needs.
3. **Read `NativeRenderStats`** and report what the product already
   knows about its own frame time.
4. **Trap:** a benchmark whose result array is never read **is deleted
   by `-O2`**. If a loop times suspiciously fast, mark the output
   `volatile` and re-measure before you believe it. Host gcc is
   **12.2.0**; use `-std=gnu99` (plain `-std=c99` fails on `M_PI`);
   there is no clang, no valgrind, no root; Python is
   `/tmp/venv/bin/python` (PEP 668; system `python3` has no NumPy).

## 3. The specific things to look for

### On the UI thread

Everything in WPF that happens on the dispatcher competes with input.
Find and quantify:

- per-frame **allocation** — any `new` inside a draw or a layout pass;
  LOH traffic (anything ≥ 85 000 bytes, which at 8 bytes a double is
  10 625 samples, i.e. *routine* here);
- **layout invalidation storms** — a `TextBlock` whose text changes
  every tick forces a measure/arrange of its whole subtree. This
  product has just fixed exactly that in the Logic Analyzer (R707: a
  status line growing **3 575 characters per second**, re-laid-out at
  5 Hz, ~1 950 wrapped lines after a minute). **Check whether the
  Oscilloscope and FFT Analyzer have the same shape** — a status
  `TextBlock` written on a timer, especially one that reads its own
  current text and writes it back;
- **timers**: how many, at what interval, and what each does. Several
  timers at 100–200 ms that each do a little work add up to a frame
  budget nobody owns;
- **binding churn** — `INotifyPropertyChanged` firing per sample;
- anything synchronous on the dispatcher that waits on I/O, the device,
  or a lock.

### In the draw itself

- **Points per pixel.** The correct number of draw operations is
  bounded by pixel width, not by record length. Where it is not, say
  so, with the ratio.
- **The LOD pyramid.** `NativeEnvelopePyramid` exists so line-drawing
  can be O(pixels). Verify the three windows actually use it for
  drawing — and verify they do **not** use it for anything else, which
  brings us to the boundary below.
- **Geometry churn** — rebuilding a `StreamGeometry`, `PathFigure` or
  visual tree per frame instead of updating one.
- **Text and chrome** — axis ticks, labels, markers and grid redrawn
  per frame when the axis has not changed.
- **Overdraw** — multiple traces, cursors, masks and annotations
  painting the same pixels.

### The §4 boundary — a law, not a preference

> Cursor/readout, measurement, export and FFT **must read source
> samples**. Only line-drawing may use the pyramid.

If you find a measurement or an export reading the pyramid, that is a
**critical correctness finding** and it outranks everything else in
your report. And a performance proposal that routes any of those
through the pyramid **will be rejected** — do not spend your round on
one.

## 4. The limit ladder is a performance document

These are the product's existing answers to "how much is too much".
Verify each is still the right number, and whether any is doing nothing:

| Constant | Value |
|---|---:|
| `LiveChartMaxTailSamples` | 1 048 576 |
| `FastPoolThreshold` (`DigitalLaneChart.xaml.cs:127`) | 65 536 |
| `FitMax` / `FreezeMax` | 5 000 000 |
| `MaxHoverWalk` | 500 000 |
| `CapturePyramidSlot.MaxSamples` | 4 000 000 |
| `BandBoxBudget` | 240 |
| native preview visible | 8 192 |

A cap that is never reached costs nothing and protects nothing. A cap
that is reached silently is a correctness bug wearing a performance
costume — if a view crops, **the user must be told**, and that rule has
produced real findings here before.

## 5. What is already closed — do not re-report

`ReportLaFFT_v1.txt` at the repository root: 65 findings, all resolved
or declined with a recorded reason. `docs/OPTIMIZATION_LEDGER.md` §13
is the record of the work, and **§11 is a list of optimisations that
were tried and rejected with measurements** — read it before proposing
anything, because several of the attractive ideas in this area are
already in it.

**Rejected, with reasons on record. Do not propose these again:**

- fusing the per-lane statistics passes (**2.7× slower, measured**);
- deferring the census's diagnostic tail (0.01 ms);
- branchless min/max (0.88×);
- deleting `_high` / `_low` / `RenderLane`;
- removing `MaxHoverWalk`;
- removing the monotonic fill in `BuildWindowIndex`;
- raising `LiveChartMaxTailSamples`, `FitMax` or `FreezeMax`;
- hoisting R703's zoom condition;
- skipping `FlushViewportLanesNow`;
- §11.9's 68-site `laneBit` hoist;
- §11.7's double-copy `ref uint[]`;
- §11.8's `idleRun`;
- §11.1's verbatim profile-branch deletion;
- silently cropping the native preview;
- a palette chooser;
- a block-envelope projection inside a labelling fix;
- snapshotting `_liveChunk` at the first sample.

Two platform constraints that kill proposals on sight:

- **`net472`, `LangVersion 7.3`, zero NuGet packages.** No
  `System.Runtime.Intrinsics`, no `BitOperations`, no `Span<T>`-era
  language features, no new dependency. (The user also runs a **net10**
  build of the same sources, so a proposal may not depend on *either*
  target's exclusive features.)
- **`float` is banned** from time, index, measurement, export and FFT
  paths. A memory-bandwidth proposal that halves a buffer by switching
  to `float` is rejected unless the buffer is purely for line-drawing —
  and then you must say so explicitly.

## 6. Ranking — what the report is actually for

Produce a **ranked table of bottlenecks with estimated frame-time
cost**, most expensive first, each with:

- the measurement or count that establishes the cost;
- the conditions under which it bites (record length, zoom, live vs
  frozen, number of traces);
- the fix, and its risk;
- whether the fix touches correctness (if it does, say so loudly).

An honest "the draw path is already bounded by pixel width and the cost
is elsewhere" is a **good** outcome, provided you show the counting.
Say where the cost went instead.

## 7. Standards of evidence

Separate **confirmed** (measured, with the harness shown) from
**suspected** (reasoned from the code) from **cannot verify here**
(needs a profiler, a display, or hardware — name the exact experiment).

Never present a reading of the code as an observation of behaviour. If
your transliteration disagrees with the shipped code, **suspect your
transliteration first**; six such disagreements on this project were
all harness errors.

And the standing finding class: **a label that claims more than it
tests.** If `NativeRenderStats` reports a frame time, confirm what it
includes before quoting it.

## 8. You may cross the boundary — and should

Prompts 1–3 own the Logic Analyzer; 4 and 5 own the FFT library and its
use. If a rendering cost is caused by something upstream — a decode
running on the UI thread, a spectrum recomputed when only the view
changed — follow it far enough to prove it, then hand it over in
**Handoffs**.

The Logic Analyzer window is **not** yours, but the chart machinery it
shares with the Oscilloscope **is**. Say which side of that line each
finding falls on.

## 9. Report format

Write to `docs/reports/AUDIT_V2_RENDER_BOTTLENECKS_<date>.md`.

```
1.  Summary                    — 10 lines, lead with the ranked top three
2.  Window mapping             — which surface is the "Spectrum Analyzer"
3.  Ranked bottleneck table    — cost, conditions, fix, risk
4.  Per-frame allocation       — counted, per window
5.  UI-thread occupancy        — timers, layout storms, synchronous work
6.  Points per pixel           — per window, with the ratio
7.  The §4 boundary            — any violation, as a CRITICAL finding
8.  The limit ladder           — which caps bite, and whether users are told
9.  Verified efficient         — what you measured and found already good
10. Could not verify           — and the exact profiling run that would settle it
11. Handoffs                   — to prompts 1-5
12. Proposed solutions         — diffs or prose. NOT APPLIED.
13. Method                     — every harness, and its own validation
```

Per finding: `file:line`, severity, measurement, root cause, proposed
fix, **confidence**.

## 10. Final check

```sh
git status --porcelain
```

Only your new report under `docs/reports/` may appear.
