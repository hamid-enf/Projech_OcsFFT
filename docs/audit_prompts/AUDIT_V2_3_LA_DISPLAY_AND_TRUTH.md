# Audit master-prompt 3 of 6 — Logic Analyzer: display, limits, and whether the screen tells the truth

**Target:** `LogicAnalyzerWindow` (11 000+ lines), `DigitalLaneChart`,
the native preview, the limit ladder, the status surface.
**Question you own:** *is the decode actually bad — or is a good decode
being shown badly?*
**Depth:** 0 → 100. **Deliverable:** one report. **No code changes.**

---

## ABSOLUTE RULE — READ THIS BEFORE ANYTHING ELSE

**You may not modify a single line of code in this repository.**

Not a fix, not a typo, not a comment, not a formatting change. This
applies to every file tracked by git. Your sole output is **one
report**; `git status --porcelain` must show only that file when you
finish.

You may read anything, and you may compile and run code **in `/tmp`**,
including copies of sources you modify there to prove a hypothesis.

Fixes go **in the report**. Someone else applies them.

---

## 0. The bug you are hunting, and your distinctive angle

> At 2 Msample decoding is good. Above 2 Msample it is a disaster:
> everything is "uncertain clock/data". It has not improved even 1 %.

Prompts 1 and 2 are asking whether the samples are right and whether the
decoders are right. **You are asking the question neither of them can:
what if both are right, and the screen is wrong?**

Take that seriously, because this window has a documented history of
exactly that failure mode. Three examples already closed:

- **R705j** — tail caps were real, but the labels mis-described them, so
  a truncated view read as a complete one.
- **R705j2** — the envelope was correct but unlabelled where it was
  read.
- **R707** (this week) — the status line *grew by 3 575 characters a
  second* during a live run, because each decode pass re-read the
  previous pass's output as its own preamble. After a minute it was
  ~215 000 characters and ~1 950 wrapped lines, and it pushed the chart
  off the bottom of the window. The decode was fine. The screen was not.

That last one came from his own report in this same session and it was
hiding in plain sight for rounds. **Assume there is another.**

## 1. The threshold that lives in your file

```csharp
// LogicAnalyzerWindow.xaml.cs:9967
private const int AutoResumeMaxSamples = 2000000;
```

Used at `:10000`:

```csharp
if (_capture.SampleCount > AutoResumeMaxSamples) { ... }
```

**This is a sample COUNT of 2 000 000. The firmware also has a hard
mode switch at a sample RATE of 2 000 000** (`LA_DIRECT_MAX_RATE`,
prompt 1). A user capturing one second at 10 MS/s crosses both at the
same instant, which is exactly why his report is ambiguous and why
nobody should guess.

Establish precisely what `AutoResumeMaxSamples` *does* when crossed —
what stops resuming, what the user sees, and whether anything about the
decode, the view, or the live pipeline changes behaviour rather than
just declining to auto-resume. Then answer: **can crossing it, alone,
produce "uncertain clock/data" on screen?** Yes or no, with the path.

Prompt 1 is running the rate/depth cross (2 MS/s × 3 M samples versus
10 MS/s × 1 M samples). Coordinate through your Handoffs section: if
their case C fails, the defect is in your half.

## 2. The rest of the ladder is yours too

| Constant | Value | Note |
|---|---:|---|
| `AutoResumeMaxSamples` | 2 000 000 | the one above |
| `FitMax` / `FreezeMax` | 5 000 000 | `:2835` |
| `MaxHoverWalk` | 500 000 | |
| `LiveChartMaxTailSamples` | 1 048 576 | `:460` |
| `FastPoolThreshold` | 65 536 | `DigitalLaneChart.xaml.cs:127` |
| native preview visible | 8 192 | |
| `BandBoxBudget` | 240 | |

For each: what happens at the boundary, is the user **told**, and is
what they are told **true**? A cap that silently crops is the defect
class this product cares most about. Several of these were audited and
repaired in the last round, so read the ledger before reporting one —
but the ladder as a *system* has never been audited for consistency,
and that is open work. Do two numbers in it contradict each other? Can
a record be large enough to be frozen but too large to be fitted?

## 3. The 11 000-line file

`OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs` is the largest file in
the product and most of the UI logic is in it. You are not expected to
read all of it linearly. Work from the symptom inward:

- the live pipeline: `_autoDecodeTimer` (200 ms), `ScheduleAutoDecode`,
  `RunDecodersCore`, `ApplyDecodePass`, the generation guard, the duty
  gate (`LiveDecodeDutyDivisor`, `_liveDecodeThrottled`);
- what the window does differently once a record is "large";
- every place a sample rate, a sample count or a time span is
  **formatted** — a correct number with a wrong unit is indistinguishable
  from a wrong number;
- `PublishRecordToNavigator` and the navigator profile (recently
  reworked in R705m — read §13.30 of the ledger before touching it).

## 4. Does the live path decode what it displays?

His paste shows successive passes over windows of very different sizes
in the same run: 144 802 samples, then 2 078, then 139 454, then 1 164.
That variation is worth explaining on its own.

- What determines the live decode window's size, pass to pass?
- A window of **1 164 samples at 2 MS/s is 582 µs.** How many SPI clock
  periods fit in that? If the answer is "few", then "too few complete
  periods" is the *correct* answer to a *badly chosen question*, and the
  defect is the window selection — which is yours, not the decoder's.
  **This is the single most promising lead in this prompt.** Chase it
  first.
- Is the throttle (`_liveDecodeNextAllowedMs`, the duty divisor) shrinking
  the window as the rate rises, to keep UI-thread occupancy constant? If
  so, the mechanism that protects responsiveness is the mechanism that
  breaks decoding at high rates, and that trade-off needs to be stated
  out loud rather than discovered by a user.

## 5. The display surface, in full

He also asked, in the same message, that the pass-summary text stop
taking over the window. R707 addressed the growth, the ceiling and the
drawer. **What R707 did NOT do is audit the other windows.** The same
`HintText` pattern exists in at least ten views
(`ArbWaveEditorWindow`, `CorrelationWindow`, `DigitalScopeWindow`,
`EresWindow`, `EyeJitterWindow`, `FftAnalyzerWindow`,
`FilterDesignerWindow`, `FraAnalyzerWindow`, `ImpedanceAnalyzerWindow`,
and more). Check whether any of them has the same
*snapshot-then-write-back* shape that made the LA line grow:

```csharp
base = HintText.Text;              // snapshot
HintText.Text = base + ... ;       // write back into the same control
```

on a timer. If any does, it is the same unbounded growth and it is a
finding.

Also audit the honesty of what remains on screen: counts, percentages,
"100 % of the record", the sweep sentence, and the spike census. The
standing rule in this codebase is that a diagnostic which prints on
every pass stops being read by the third one — but a diagnostic that is
*wrong* is worse than one that is ignored.

## 6. Rendering correctness at high density

When the record is large and the view is wide, many samples map to one
pixel. Verify:

- a pulse narrower than a pixel is **not** silently dropped (the
  min/max envelope must carry it);
- an edge is drawn at the pixel its time maps to, not off by one bucket;
- the pyramid's bucket boundaries do not alias into visible beating at
  particular zoom levels;
- the `§4` boundary holds: **only line-drawing may use the pyramid.**
  Cursor readout, measurement, export and FFT must read source samples.
  A violation here is critical regardless of the 2 MS/s question.

## 7. Practical notes on this environment

- **No .NET and no display in the sandbox.** You cannot run or screenshot
  the application. Read the XAML and the code-behind; transliterate
  arithmetic into `/tmp` and run it there.
- `LogicAnalyzerWindow.xaml` carries a BOM; `LogicAnalyzerWindow.xaml.cs`
  does not. Read `.cs`/`.xaml` as `utf-8-sig` to be safe, and note that
  the C# source mixes literal Unicode characters with `\uXXXX` escapes —
  grep for both spellings or you will conclude a string is absent when
  it is not.
- **XML comments may not contain `--`.** If you quote a diff in a report
  that is fine, but be aware when reading XAML.
- No hardware. Anything needing the board goes in "could not verify"
  **with the exact bench test that would settle it.**

## 8. What is already closed — do not re-report

`ReportLaFFT_v1.txt` (repository root): 65 findings, all resolved or
declined with a recorded reason. `docs/OPTIMIZATION_LEDGER.md` §13 is
the record of what was done. In your slice this includes R705j (tail
cap labels), R705j2 (envelope labelling), R705m (navigator publish
order), R682d/e, R688, R700, R701, R703 and R707.

**Rejected, with reasons on record. Do not propose these again:**

- deleting `_high` / `_low` / `RenderLane`;
- removing `MaxHoverWalk`;
- raising `LiveChartMaxTailSamples`, `FitMax` or `FreezeMax`;
- hoisting R703's zoom condition;
- skipping `FlushViewportLanesNow`;
- §11.9's 68-site `laneBit` hoist;
- silently cropping the native preview;
- a palette chooser;
- snapshotting `_liveChunk` at the first sample.

Two measured rejections worth knowing, because they look obvious and
are wrong:

- **fusing the 13 per-lane statistics passes into one is 2.7× SLOWER**
  (342.96 ms vs 127.85 ms). Per-sample branching destroys what thirteen
  tight predictable loops get from the prefetcher.
- **deferring only the census's diagnostic tail moves 0.01 ms.** Earlier
  rounds already removed that cost; the expensive half was elsewhere.

The lesson both encode: **re-measure the shipped code before accepting
any cost attribution, including one from an audit report.**

## 9. You may cross the boundary — and should

Upstream are prompts 1 (samples/clock) and 2 (edges/decoders). Follow a
root cause into either and say where it went; do not audit them.

If you find nothing, the most valuable thing you can deliver is the
negative with evidence: *"the rows the decoders produced are the rows
displayed, and the limits crossed at >2 MS/s do not alter decode"*. That
narrows the hunt for the other two even though you found no bug.

## 10. Standards of evidence

Separate **confirmed** from **suspected** from **cannot verify here**.
Never present a reading of the code as an observation of behaviour. If
your harness disagrees with the shipped code, suspect your harness
first.

Beware the failure mode this window specialises in: **a label that
claims more than it tests, and a number that is right with a word that
is wrong.** When the axis and the arithmetic are both honest, the defect
is the sentence.

## 11. Report format

Write to `docs/reports/AUDIT_V2_LA_DISPLAY_AND_TRUTH_<date>.md`.

```
1.  Summary                    — 10 lines, lead with the 2 MS/s verdict
2.  AutoResumeMaxSamples       — what crossing it actually does
3.  The live decode window     — why it varies, and whether it is too small
4.  The limit ladder           — consistency, and what the user is told
5.  Other windows' HintText    — does the growth pattern exist elsewhere
6.  Critical
7.  Major
8.  Minor
9.  Verified correct           — what you ruled OUT, explicitly
10. Could not verify           — and the exact bench test that would settle it
11. Handoffs                   — findings belonging to prompts 1 or 2
12. Proposed solutions         — diffs or prose. NOT APPLIED.
13. Method
```

Per finding: `file:line`, severity, reproduction, root cause, proposed
fix, **confidence**.

## 12. Final check

```sh
git status --porcelain
```

Only your new report under `docs/reports/` may appear.
