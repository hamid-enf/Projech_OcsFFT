# R171 — the bench round B: the preview's right edge, the ARM's refusals, the capture deck

**Version:** 0.1.273
**From:** his second bench report on the Digital Output preview, his Logic
Analyzer failure (`0x03 bad parameter` on every Capture and Live), and his
verdict on the Capture panel («ترتمیز، حرفه‌ای، به‌هم‌ریخته نباشد»).

> In the tree's own tags the chart half of this round is marked **R170b**
> (the R170 live round's first correction). Same round, same version.

---

## 1. His three sentences, and what each one became

| His words | What changed |
|---|---|
| «این دفعه بتونی کامل این بخش چارت دیجیتال آوتپوت رو درستش کنی» — «تا خط‌چین سفید اولی اوکی، بعدش شیب مثلثی» | **The emit order.** `ShowCapture` emitted the grid for the **previous axis window**, then pushed the new span; the right flank joined the old window's last sample to the capture's end with ONE straight line. The emit is now **range-explicit** (`EmitLanesForRange(w0, w1)`) and a capture emits the **whole record**. |
| «فرکانس رو که بیارم پایین … دوباره یک اکشنی باید بزنم» | **The sample grid.** R170's law capped the count at 131,072 whatever the span, so a long window (a low carrier, 16 repeats) marched thousands of ticks per sample and the square degenerated; only a resize re-rendered at another width. The grid now follows the **fastest edge**: 16 samples per period, an integer tick step, doubled only until the payload fits (`PreviewDensity`, in Core, self-tested). |
| «Capture/Live → `status 0x03 (bad parameter)`» | **The refusal classes.** The port answers with **named codes** now and the portable layer maps them: a pace timer owned by a PWM output → `0x04` (ORDER), a DMA/timer that will not initialise or start → `0x06` (OVERRUN), and only a real config problem stays `0x03`. `la_disarm` is **unconditional** and the arm clears a stream's `EN` bit before `HAL_DMA_Init` (an enabled stream makes that call answer `HAL_ERROR` — the wedge a dead run leaves behind, inherited by every later ARM). |
| «ترتمیز، حرفه‌ای، به‌هم‌ریخته نباشد» | **The capture deck** is three labelled rows: **source** (what / how deep / how much memory) · **the instrument** (Capture · Live · Connect board · trigger) · **tools** (everything that works on a record you already have). Every name, handler and tooltip survived the move. |

---

## 2. The preview: why a repeat looked half-right

```
  old: ShowCapture(words)
         BeginStream()                      // the FIFO, the clock
         emit( current AXIS window )        // <-- the PREVIOUS capture's view
         push the new span                  // the axis moves, the data does not
         ... then the right flank: one line from the window's last sample
             to words[N-1]                  // <-- the triangle he saw
```

Two samples of the picture were true and the rest was one long diagonal, and
nothing repainted it because the signature said "already painted". A resize
changed `Chart.ActualWidth`, forced a re-derivation, and the picture snapped
back: exactly the "I have to press something" he reported.

```
  now: ShowCapture(words)
         BeginStream()
         EmitLanesForRange(0, words.Length)  // the WHOLE capture, this pass
         SetDataEnd(...)                     // the end line rides the data
       EmitLanesForView()                    // zoom/resize: the CURRENT window
```

`EmitLanesForRange` is the same two-pass law as before (the R237 exact count,
then the exact emit; pooled min/max blocks above the pixel budget; the flank
anchors keep the drawn span equal to `[x0, x(N-1)]` at every zoom), only the
range is now an **argument** instead of a field read at the wrong moment.

## 3. The grid: `PreviewDensity`

```csharp
long step = PreviewDensity.StepFor(windowWhole, fastestTicks);  // max(1, round(fastest/16)), doubled while over the cap
int  N    = PreviewDensity.CountFor(windowWhole, step);         // ceil, at least 2
```

* **16 samples per fastest carrier period** — eight per half; the last partial
  period is under 1/16 of a period, i.e. below a pixel at any zoom.
* **an INTEGER number of timer ticks per sample** — the old requirement was
  never "a divisor of the window"; exact ticks are what an integer step gives.
* **the payload ceiling stays** (131,072; the lane chart pools above it) — the
  step doubles until it fits, so a 40,000,000-tick window costs 78,125 points,
  never a truncated shape.
* a period shorter than two steps is **not drawable** (`CanDraw`) — the law
  says so instead of drawing a decoy square.

Six self-test cards pin it (16 repeats of a 240,000-tick carrier = 160 points;
a low carrier keeps its 16 per period; the ceiling doubles the step, not the
shape; an empty window previews two points; the drawability gate).

## 4. The Logic Analyzer's ARM: what each answer means now

| Code | Constant | Status | What he should do |
|---|---|---|---|
| `-1` | `ENF_LOGIC_ERR_CONFIG` | `0x03` | the numbers are wrong (rate, depth, groups) — the window's own `Explain` prints why |
| `-2` | `ENF_LOGIC_ERR_TIMER_OWNED` | `0x04` | a PWM output owns the pace timer (TIM4): stop that output |
| `-3` | `ENF_LOGIC_ERR_DMA_INIT` | `0x06` | the DMA stream will not initialise |
| `-4` | `ENF_LOGIC_ERR_DMA_START` | `0x06` | the stream will not arm |
| `-5` | `ENF_LOGIC_ERR_TIMER_INIT` | `0x06` | the pace timer will not program |

Firmware facts behind it:

* `la_disarm()` runs **always** — the old early return on `!la_running` left
  DMA2_Stream4/5 enabled after a run that died before its first sample, and
  `HAL_DMA_Init` answers `HAL_ERROR` on an enabled stream: every later ARM
  inherited it;
* the arm clears `DMA_SxCR_EN` by hand (with a bounded wait) on **both**
  streams before `HAL_DMA_Init`;
* a failed `HAL_TIM_Base_Init` aborts the streams instead of leaving them armed;
* the window prints `0x06` as the **transfer path** and `0x04` as "TIM4 belongs
  to the PWM rack" — only `0x07` may mention the flash.

The host battery gained five named cards (`mock_logic_start_refusing` × 5 codes)
and the refusal mapping itself; `enf_logic.c` maps the codes to statuses in ONE
switch, so a new refusal cannot appear on the wire unmapped.

## 5. The capture deck

```
┌ capture ─────────────────────────────────────────────────────────────────┐
│ source: [Board capture — live, the logic engine ▾] depth: [10,000 ▾]     │
│         10,000 samples · 0 MB · 10 ms     │ memory: [100 MB ▾]           │
├──────────────────────────────────────────────────────────────────────────┤
│ [Capture] [● Live] [Connect board]  live · 1.2 M smp · 4.6/100 MB         │
│          │ trigger ☐  [X X 0 1 …]  pre: [0]  untriggered                  │
├──────────────────────────────────────────────────────────────────────────┤
│ tools: [Clear] [Fit] [End] [Detect protocol] [Record CSV…] [VCD…] …      │
└──────────────────────────────────────────────────────────────────────────┘
```

*The analyzer is its own instrument*: no Digital Output detour, no scope run.

## 6. Verification

| Battery | Result |
|---|---|
| `firmware/enf/tests/run.sh` — host | **237 / 237** |
| — FFTA parity | **27 / 27** |
| — port stub | **144 / 144** |
| `tools/mirrors/mirror_r170b_logic_arm.py` | **12 / 12** |
| `tools/static_checks.py` | see §7 |
| Core self-test | his run (needs VS2022; the sandbox has no .NET) |

## 7. What is NOT claimed

* `dotnet build` was **not** run here — the sandbox has no .NET SDK. The two
  C# edits are small and local (`EmitLanesForRange`, `PreviewDensity`), but the
  build is his to run; if it complains, the file and line are the ones above.
* The board was **not** reachable — `0x03` is fixed at the source of every code
  path, not confirmed on his bench. The next bench run is the proof.
* His fifth request (**the rest of Digital Output**) is still open.
