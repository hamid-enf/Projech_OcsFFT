# DEAD-CODE CENSUS — R282u

**مأموریت (سخن خودش):** «تمرکز روی کدهای مرده یا کدهایی که اعمال نمیشن یا در جای مناسب اعمال نمیشن ... روی اسیلوسکوپ روی FFT روی STFT و روی ویفام ایدیتور ... میخوام از اینجا به بعد بدونم که دیگه کد مرده‌ای نیست.»

## The engine

`tools/mirrors/mirror_r282u.py` — a PERMANENT mechanical gate. It proves every
finding class from the bytes alone (no compiler in the sandbox):

| Class | Proof |
|-------|-------|
| **M** — a method nothing can ever call | the name occurs NOWHERE else in the product source (comments and string literals stripped; XAML wiring counted; overrides excluded — the framework's call path) |
| **A** — same-named ambiguity | only other same-named declarations elsewhere — eye-audited, verdict recorded |
| **F** — a write-only field | every occurrence is an assignment/`++`/`out` — the value can never be read |
| **B** — a never-armed bool gate | tested true but only ever assigned `false` (or never armed at all) — **the R282t class** |
| **U** — a named control the code-behind never touches | `x:Name` with zero occurrences in the window's code |

Corpus: **287 .cs + 55 .xaml** under `OcsFFT_Solution/src`. Domains censused:
Oscilloscope (10,401 lines) · FFT Analyzer (4,188) · STFT Spectrogram (1,315) ·
Waveform Editor (1,912) + the engine layer — SimpleLineChart (2,658) and
ScopeTapHub (382). **614 methods · 401 fields · 405 named controls.**

Engine honesty: the first B-pass produced 34 raw flags; all dissolved as
false positives of two mechanical kinds — **array** bools (`_gridUniform[line]`
is armed per-index) and **expression** assignments (`_editingB = ...`). After
the array/expression fix: **zero real never-armed gates remain.** The F-class
found **zero** write-only fields.

## The findings and their verdicts (23 raw → all closed)

### M — dead methods (3)

| Finding | Verdict |
|---|---|
| `CreateBuffers` (Oscilloscope) | **REMOVED** — a `List<double>[]` factory orphaned by the R232 ring refactor (the deep buffers became `SampleRing`s) |
| `StreamPositionOf` (SimpleLineChart) | **REMOVED** — R264's math anchor; R269 superseded it with the sinc-proof raw counter (`_chanPulledTotal`); the check that pinned it retired to the census |
| `OnPulseCondChanged` (Oscilloscope) | **THE NEVER-APPLIED FIND** — see below |

### The never-applied law (his «کدهایی که اعمال نمیشن»)

`OnPulseCondChanged` was written to refresh the pulse-condition row —
`UpdateTriggerControls()` carries the `ranged` law (the «..» Max row appears
only for the under/between conditions, `SelectedIndex` 2/3). **But no combo
was ever wired to it**: `PulseCondCombo` fires `OnAcquisitionConfigChanged`,
which never calls `UpdateTriggerControls`. Switching the pulse condition to a
ranged one therefore never showed the Max row until an unrelated refresh
(trigger-type change, restart). The orphan handler is removed and the law now
rides the handler the combo is actually wired to — with the
InitializeComponent null guard (the parse-time `SelectedIndex="0"` fires
before the Max row exists; `PulseMaxLabel` sits 7 lines below the combo).

### U — dead names, live controls (20)

Every one of these controls is ALIVE (Click-wired in XAML or pure layout) —
only the `x:Name` was dead weight. Stripped:

- Oscilloscope (11): ExportButton · MathApplyButton · MathOffButton ·
  FilterPresetButton · MathHint · MaskLibButton · MaskSaveLogButton ·
  MaskClearLogButton · SearchMarkButton · SearchClearButton · QuickMeasureStrip
- FFT (2): PresetRunButton · WaveformSplitRow
- STFT (1): SpanFitButton
- Editor (5): GenerateButton · PageChartA · PageChartB · PageChartSum · PageChartXy
- Chart (1): OverviewLabel

Safety, verified per name: zero `ElementName=`/`TargetName=` references in any
XAML; zero raw-string occurrences (a `FindName` would live in a string — the
census counts on stripped text, so a raw grep was run separately); same-name
controls in OTHER windows (`ExportButton` in FFT/Editor) are per-window partial
classes — removing this window's name cannot touch theirs. The three old
static-check needles that pinned `PageChart*`/`SpanFitButton` names retired to
the census (the alive `ChartA/B/Sum/Xy` names and the `Click=` wiring carry
the same structure).

## The standing guarantee

The census is **check #174** in `tools/static_checks.py`. Any future change
that lands a never-callable method, a write-only field, a never-armed gate, or
an untouched named control **in these six files fails the build** with the
name and the line — «از اینجا به بعد بدونم که دیگه کد مرده‌ای نیست.»

The whitelist is EMPTY and must stay small: every entry needs a written
reason.

## Counts

static **174/174** · mirror_r282u **4/4** (census zero + the three round laws)
· console UNCHANGED **2858/0** (a UI round).
