# R170 — the analyzer becomes its own live instrument

**Version:** 0.1.272
**From:** his four orders on the Logic Analyzer, his report on the Digital
Output preview, and his bench failure right after a visit to Digital Output.

---

## 0. The five things he said, and what each one became

| His words | What changed |
|---|---|
| «سورس پیش‌فرض روی بورد نیست» + «اینم یک بخش مستقل برای خودش» | The board source is the **default** (`SourceCombo` index 19) and the window **opens the session itself** (`Connect board`). No Digital Output detour, no scope run. |
| «کپچر باید ریل‌تایم باشه … ۱۰۰ مگابایت، ۱ گیگ، ۱۰ گیگ، ۱۰۰ گیگ» | `● Live`: continuous capture into a **host-side ring** (`LiveRecord`) at a budget the user picks; newest samples kept, drop counted, real throughput shown. |
| «پریویو به چپ شیفت می‌خوره … سمت راست ۰/۱ می‌مونه … خط قرمز پایان درست نیست» | The preview's **repeat law**: window = LCM of every solvable group × repeats, patterns stretched to whole loops, sample count a **divisor** of the window, loop marks + an honest `LOOP END · ×N`. |
| «گزینهٔ `Pattern out` از لیست‌ها برداشته بشه» | Retired from the instrument rail and from the window menu. Its useful surface (Formula, UART text, per-output tables) already lives in **Digital Output** since R152/R153. The ID stays so a saved workspace still resolves. |
| «بعد از رفتن به Digital Output و برگشت … bad parameter … this flash predates the logic engine» | The board was **innocent**. The settle window was the fill time *exactly*, so `STOP` could beat the DMA's first sample; an **empty record** answers `ENF_ST_PARAM` from `LOGIC_BLOCK`. Fixed by law + one retry + honest wording. |

---

## 1. The analyzer opens its own board (`BoardButton`)

The session (`BoardSession`) is still the app's single serial link — but nobody
else has to open it first:

```
Connect board  → ThreadPool → BoardSession.EnsureOpen(link)
               → Dispatcher   → "Board connected — EWB-STM32H743… · FW"
```

* `Capture` with the board source and no session: the window opens the session
  **and re-runs the capture it was asked for** (`_captureAfterOpen`).
* `● Live` with no session: same door (`_liveStartPending`).
* The window **never** closes the session (the R152 owner law).
* The old sentence that sent him to the Digital Output window is gone, and the
  static check forbids it coming back.

## 2. Live capture into a host-side ring (`LiveRecord`)

The board holds 96 KB. Minutes of 14 lanes is the **PC's** job:

```
● Live → LiveLoop (worker):   CaptureRecord(rate, chunk, …, SettleMsFor(chunk, rate))
                              → ring.Append(words)
       → OnLiveTick (150 ms): ring.Tail(32768) → LaneChart.ShowCapture(tail)
■ Stop → ring.Snapshot() (or the newest 5 M) → PublishCapture(...)
```

| Budget | Samples (4 B each) |
|---|---|
| 100 MB | 26,214,400 |
| 1 GB | 268,435,456 |
| 10 GB | 2,684,354,560 |
| 100 GB | 26,843,545,600 |

* chunked storage (1 M samples / 4 MB per chunk) so the budget can pass the
  2 GB single-array ceiling;
* when it fills, the **oldest** samples leave — exactly enough, never a
  whole-chunk cliff — and `DroppedSamples` counts them (`ring wrapped`);
* `● Live` shows the **real** throughput (`smp/s`), because the board's
  read door — not the 1 MS/s sample clock — sets the data rate over the wire;
* `Stop` freezes the record through the **same publish door** a finite capture
  uses, so decoders, markers, the navigator, the statistics and the session
  save all work on a live record;
* `Clear` and the window's close both stop the worker (a ring never outlives
  its window).

## 3. The preview's repeat law (Digital Output)

His three complaints had one cause: the window was `anchor period × N`, so any
lane whose period was not a divisor of the anchor got a **partial cycle** at
the right edge (the "0/1 stays on the right" he saw) and the picture **slid**
whenever N changed.

```
window = LCM(period of every solvable group) × PreviewPeriods()      (cap 4 M ticks)
       × ceil → a whole number of every designed pattern loop
N      = the largest DIVISOR of the window ≤ 131072 (≥ 4096)
         … if none exists, the window gives up the remainder (integral ticks)
tick   = window / N          ← every sample lands on a whole tick
marks  = SetLoopMarks(loopSeconds, loopCount)
label  = "LOOP END · ×N"
```

## 4. His bench bug: "bad parameter … this flash predates the logic engine"

```
depth 10,000 @ 1 MS/s  →  fill time = 10.000 ms
old call site          →  settle   = 10.000 ms      (the fill time EXACTLY)
STOP                   →  arrives before the DMA's first sample
LOGIC_BLOCK            →  logic_read returns 0 words → ENF_ST_PARAM ("bad parameter")
window                 →  "… this flash predates the logic engine"
```

The flash was current; the arithmetic was not. Now:

```csharp
LogicLaws.SettleMsFor(depth, rateHz) = fill + max(25 ms, fill / 4)
   10,000 @ 1 MS/s → 10 + 25 = 35 ms
   24,576 @ 1 MS/s → 24 + 25 = 49 ms     (the board's two-group ceiling)
   10,000 @ 1 kS/s → 10,000 + 2,500 = 12,500 ms
```

* `CaptureRecord` enforces that floor itself — a caller may ask for **more**
  settle, never less;
* `PullRecord` re-arms **once** with a longer window when the first read comes
  back empty, and says so in `EnfLogicCapture.Note`;
* an empty record now reads: *"the engine answered no samples … the record is
  empty, not missing"*;
* only status **0x07** (`ENF_ST_UNSUPPORTED`) may mention the flash's age.

## 5. Pattern out leaves the lists

* `Workbench.Instruments`: the rail item is gone (the ID `pattern-out` **stays**
  so a saved workspace naming it still resolves — retired, not deleted).
* `MainWindow.xaml`: the menu item is gone.
* What he actually used it for is inside Digital Output per output: **Formula
  f(x)…**, **UART text…**, a point table, Min/Max, periods — all on the real
  pins with a live preview.

## 6. Proof without a compiler (there is no `dotnet` in this sandbox)

* `tools/mirrors/mirror_r170_live_record.py` — **17/17**: the settle law's five
  numbers and the ring's behaviour (capacity, counted drop, newest-first tail).
* `SelfTestCases.cs` — three new cards: the settle law, the ring, the budgets.
  Plus **four stale cards repaired** (the real cause of his `Failed: 4`):
  * R157 DC: the DIR pin is **TIM1_CH2N** — full drive on an N pin is `CCR 0`,
    not `ARR+1`; the card reads the level through `DutyPercentOf` → 100 %.
  * R159 CSV: the header is **three** lines (two comments + the column line).
  * R161 depth: the pool is 96 KB → 49,152 (one group) / 24,576 (both).
  * R160 SET_LOGIC: five TLVs since R161 → 25 bytes, `0x56` at offset 22.
* `tools/static_checks.py` — `check_r170_live_analyzer_round` pins all of the
  above (default source, self-connect, the ring, the settle law, the honest
  0x07 rule, and Pattern out's removal).

Measured on this tree (no `dotnet`, no board):

```
tools/static_checks.py            436 / 436   (was 435; +1 = the R170 check)
tools/mirrors/mirror_r170…        17 / 17
firmware/enf host tests          232 / 232
firmware/enf FFTA parity          27 / 27
firmware/enf port stub tests     144 / 144
tools/mirrors/mirror_r282v         6 / 6     (the dead-code census — it caught
                                              the retired OnPatternOut handler)
```

## 7. Still open

* **Wish 5** — "the rest of Digital Output". The rack, the pattern kinds, the
  dry-run motor tabs and the preview are complete; what remains is the next
  increment's audit of the window's remaining panels. Nothing was claimed
  here that has not been implemented.
* A real build + `Core self-test — Failed: 0` + a live capture from his board
  are still **his** to run: this sandbox has no `dotnet` and no board.

## 8. Files

```
New  Core/Capture/LiveRecord.cs                     the host-side ring
Edit Core/Signals/LogicLaws.cs                      SettleMsFor + SettleMarginMs
Edit Transport/EnfDevice.Logic.cs                   settle floor, PullOnce, one retry, Note
Edit App/Views/LogicAnalyzerWindow.xaml             board-first source, budget, Connect, Live
Edit App/Views/LogicAnalyzerWindow.xaml.cs          self-connect, live worker, publish door
Edit App/Views/DigitalScopeWindow.xaml.cs           the repeat law + window snapping
Edit Charting/Views/DigitalLaneChart.xaml.cs        SetLoopMarks
Edit Core/SelfTest/SelfTestCases.cs                 four stale cards + three R170 cards
Edit Core/Workbench.cs, App/MainWindow.xaml         Pattern out retired
New  tools/mirrors/mirror_r170_live_record.py        17/17
Edit tools/static_checks.py                          check_r170_live_analyzer_round
Edit App/OcsFFT.App.csproj                          0.1.272
```
