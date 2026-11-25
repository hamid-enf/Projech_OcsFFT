# Audit master-prompt 4 of 4 — Logic Analyzer: rendering, display options and UI

**Your slice:** from decoded data to pixels on screen, and every
control the user touches. The native renderer, the lane chart, the
10 909-line window, display options, cursors, measurements, zoom and
pan.
**Deliverable:** one report. No code changes.

---

## ABSOLUTE RULE — READ THIS BEFORE ANYTHING ELSE

**You may not modify a single line of code in this repository.**

Not a fix, not a typo, not a comment, not a formatting change, not a
XAML attribute. Your sole output is **one comprehensive report**
documenting bugs and proposed solutions. The repository must be
unmodified when you finish.

You may read anything, compile and run experiments **in `/tmp`**
(including copies of source files you modify there to test a
hypothesis), install tooling, and write your report. A fix you are
certain about goes in the report as a diff, not into the tree.

---

## 0. The bug you are hunting

**The digital section is severely buggy, and the logic analyzer input
falls apart above roughly 2 million samples.** Visual, software,
hardware, or a mix — unknown. Three agents are auditing in parallel;
you have the last slice, and **"visual" is listed first in that list
for a reason: whatever the cause, the user sees it here.**

You own the question the other two cannot answer: **what does the
user actually see, and is it a faithful picture of the data?**

The two failure modes you must distinguish:

- **the data is wrong and you draw it faithfully** — hand it to
  prompt 2 or 3
- **the data is right and the drawing is wrong** — yours

Do not assume either. Prove which.

## 1. Your primary slice

| Layer | File | Lines |
|---|---|---:|
| The window | `OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs` | **10 909** |
| Its markup | `LogicAnalyzerWindow.xaml` | 1 161 |
| Preview | `LogicAnalyzerWindow.NativePreview.cs` | — |
| Native slice render | `OcsFFT.Charting.Native/NativeLogicSlice.cs` | — |
| Decode ribbon | `OcsFFT.Charting.Native/NativeDecodeRibbon.cs` | — |
| Lane chart | `OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs` | 3 060+ |
| Mixed signal | `OcsFFT.App/Views/MixedSignalWindow.xaml.cs` | — |

## 2. The thresholds live in your file

Every suspicious constant in this investigation is in **your** slice:

| Constant | Value | Location |
|---|---:|---|
| `AutoResumeMaxSamples` | **2 000 000** | `LogicAnalyzerWindow.xaml.cs:9414`, used 9435 |
| `FitMax` | 5 000 000 | `LogicAnalyzerWindow.xaml.cs:2710` |
| `FreezeMax` | 5 000 000 | `LogicAnalyzerWindow.xaml.cs:5240` |
| `MaxHoverWalk` | 500 000 | `DigitalLaneChart.xaml.cs:3060` |
| `CapturePyramidSlot.MaxSamples` | 4 000 000 | (prompt 3's slice) |
| `LogicLaws.MaxDepth` | 262 144 | (prompt 2's slice) |

**`AutoResumeMaxSamples = 2 000 000` is the number the user reported,
exactly.** It is documented as gating session auto-save only. Verify
that. Read line 9435 and establish precisely what it governs. Then
**hunt for siblings** — any other place where a capture is compared
against a magic number, gated, truncated or skipped. The comment may
be accurate and the behaviour still wrong, or the constant may be
reused somewhere nobody remembers.

`MaxHoverWalk = 500 000` is a different shape of bug: a bounded
search. Above half a million samples, what does hover do — give up
silently, return a wrong nearest edge, or scan a truncated range? A
cursor that silently stops finding edges is a classic "it fell apart"
report.

## 3. The 10 909-line file

`LogicAnalyzerWindow.xaml.cs` is 10 909 lines in a single partial
class. That is a finding in itself — but report it as a maintenance
risk, not as the bug.

Your practical problem is that you cannot read it linearly. Suggested
approach: index it first. Map every method over ~100 lines, every
field, and every place a sample count, a pixel count or a time range
is computed. Put that index in your report as an appendix — the next
agent will thank you, and it is cheap once you have done the reading.

Then focus on:
- the **sample → pixel** transform, and whether it is computed in
  `int`, `float`, `double` or `long`
- **zoom and pan** arithmetic at extreme zoom-out (5 M samples across
  ~2 000 pixels is 2 500 samples per pixel)
- which **LOD level** is selected for a given zoom, and whether the
  selection is correct at the extremes
- **cursor and measurement** positioning at large offsets
- anything that converts a sample index to `float` — **a `float` has
  24 bits of mantissa and cannot represent every integer above
  16 777 216.** At 5 M you are fine; at 20 MS/s for one second you
  are not. Check whether any coordinate path goes through `float`.

`NativeTrace.CoordinateLimit = 1 000 000 000` suggests the native
layer clamps coordinates. Find out what happens when a computed
coordinate exceeds it — clamp, skip, or wrap.

## 4. Display options — the full surface

The brief explicitly includes display options. Enumerate every one
the UI offers and test each against a large capture:

- lane visibility, ordering, grouping, renaming
- per-lane colour and height
- analog/digital overlay in mixed-signal mode
- decode ribbon visibility and placement
- time units, absolute vs relative, sample-index vs time display
- cursor modes, markers, delta measurement
- glitch highlighting, edge markers
- zoom to fit, zoom to selection, freeze
- export visibility (VCD, CSV)
- any persistence/intensity grading

For each: does it behave correctly at 5 M samples, and does toggling
it force a full re-decode or re-render? **An option that silently
triggers a 5 M re-render on every toggle is a bug**, even though it
produces correct output.

## 5. Rendering correctness at high density

At 2 500 samples per pixel, a correct renderer must show a *filled
band* wherever the signal toggles, not a flat line and not aliased
stripes.

- Does the renderer use the LOD pyramid's "any edge in this bucket"
  information, or does it subsample? **Subsampling at high zoom-out
  loses narrow pulses entirely** and looks like a dead channel.
- Is there a visual distinction between "constant low" and "toggling
  too fast to resolve"? If not, the user cannot tell a dead probe
  from a 10 MHz clock — which is close to the reported symptom.
- What happens to a pulse narrower than one pixel?
- Is the first/last partial bucket handled, or does the edge of the
  viewport drop data?

## 6. Threading and responsiveness

- Does rendering happen on the UI thread? What is the frame budget at
  5 M samples?
- Is there virtualisation — is only the visible window drawn, or the
  whole capture?
- During live streaming, how often does the view rebuild? At 20 MS/s
  the data grows faster than any sane redraw rate.
- Are there `async void` handlers that swallow exceptions? A
  swallowed exception mid-render leaves a half-drawn chart, which the
  user describes as "fell apart". **Search for empty catch blocks in
  the render and decode paths specifically** — that is the single
  most likely way a real bug became an invisible one.

## 7. You may cross the boundary — and should

Your slice is where you start, not a fence. **If the root cause of a
symptom lies outside it, follow it.** The explicit instruction: you
must not be the agent who sees a flat line and cannot look any
further.

Concretely, when you find a channel drawing flat, you are **expected**
to walk back: check the decoded edges, then the edge store, then the
pyramid bucket, then the raw block, until you know which layer first
had it wrong. That is the whole point of your slice — you are the
only agent who starts from the symptom.

Reasonable: reading any file in the chain to locate the first point
of corruption; reading the transport to understand what a live
capture delivers.

Not reasonable: a line-by-line audit of the wire protocol or all 28
decoders. Establish where the problem *enters*, then hand it over
under a clear heading.

## 8. Practical notes on this environment

- **There is no .NET toolchain and no display in the sandbox.** You
  cannot build, run or look at the UI. This is a hard limit on your
  slice specifically — be honest about it rather than writing
  confident prose about behaviour you could not observe.
- If you can install .NET, that is a major win — try, and report the
  result either way. Even compiling without running would catch real
  problems.
- Read `.cs` and `.xaml` as `utf-8-sig`; several have BOMs.
- You **can** extract an algorithm — the sample→pixel transform, the
  LOD level selection, the hover walk — into Python or C in `/tmp`
  and test it numerically at 5 M. Do this for every arithmetic path
  you suspect. It needs no .NET and it produces hard evidence instead
  of speculation.
- Much of your value is in careful reading plus arithmetic
  reproduction. Say clearly which findings are "read from the code"
  and which are "reproduced numerically".

## 9. Standards of evidence

Separate **confirmed** (reproduced, exact input and output) from
**suspected** from **cannot verify here**. Given that you cannot run
the UI, expect your report to be heavier on "suspected" than the
others — that is fine, provided it is **labelled**. A confident claim
about rendering behaviour you never observed is worse than useless.

For each visual symptom, state which layer you proved it originates
in, or that you could not determine it.

## 10. Report format

Write to `docs/reports/AUDIT_LA_RENDER_UI_<date>.md`.

```
1. Summary                 — 10 lines, lead with the 2 Msample verdict
2. The 2 Msample question  — AutoResumeMaxSamples and its siblings
3. Visual vs data          — for each symptom, which layer owns it
4. Critical
5. Major
6. Display options survey  — table: option, behaviour at 5 M, risk
7. Minor
8. Maintainability         — the 10 909-line file, stated as risk not bug
9. Verified correct        — what you ruled OUT
10. Could not verify       — and why; what a person at the bench should try
11. Handoffs               — findings belonging to prompts 2 or 3
12. Proposed solutions     — diffs or prose. NOT APPLIED.
13. Appendix               — your index of LogicAnalyzerWindow.xaml.cs
14. Method
```

Per bug: `file:line`, severity, reproduction, root cause, proposed
fix, confidence.

## 11. Final check

```sh
git status --porcelain
```

Only your new report under `docs/reports/` may appear.
