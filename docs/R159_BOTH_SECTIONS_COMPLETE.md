# R159 — both sections finished

Digital Output got the last two things it was missing; the Logic Analyzer got
the three it was missing. Everything below runs **without wiring a motor**.

---

## Digital Output

### 1. The computed plan leaves the screen

Two buttons in the toolbar:

* **Plan…** — writes the plan to a text file **and** copies it to the clipboard;
* **Copy** — clipboard only (no dialog).

The document is built from the same solved plans the rows print:

```
ENF PWM RACK PLAN
title: EWB-STM32H743-NANO-FULL V6.0
timer clock: 240 MHz

TIM16  target 16000 Hz  PSC 0  ARR 14999  actual 16000 Hz  error 0 ppm
  PB8    CH1   duty 7.5 %    CCR 1125
  PB9    CH1N  duty 50 %     CCR 7500  invert  pattern 1024 pts  dead 500 ns

total: 1 timer(s), 2 output(s)
```

The CCR comes from `PwmClockSolver.CcrForDuty` — the **same call** the wire
path makes (`RackPlanText.CcrOf` is the single percent→CCR door), so a printed
plan cannot disagree with Apply.

### 2. The rack comes back

On close the rack is written to the app-data folder (`rack-last.rack`); on the
next open it is restored **once per board identity** — the assumed list first,
then again when a live board introduces itself. The hint says it happened.
Rows the board does not have are named and skipped (the R158 law), and the
explicit *Save rack…* file remains his long-term record.

---

## Logic Analyzer

### 3. The raw record exports as CSV

**Record CSV…** writes the capture itself — the thing that was missing
(VCD and decode-CSV existed):

* default: **lossless run-length** — the first sample plus one row per change;
* **Shift+click**: a uniform grid, the stride chosen so a 5 M-sample record
  stays near 200 000 rows, and the stride written into the header.

Both files start with the rate, the sample count and the lane range; every row
is `sample, time_s, word, D0, D1, …` in invariant numbers, so a spreadsheet or
a Python script reads it without guessing.

### 4. The protocol detector is wired in

**Detect protocol** runs `ProtocolAutoDetect` on the record and:

* lists the ranked guesses with their evidence and confidence
  (`PWM`, `I2C`, `SPI`, `UART`), or says honestly that it recognised nothing;
* configures the decoder from the best guess — the pin map, and the baud for
  UART (standard baud when the measured one is within 3 %).

### 5. The capture resumes

On close (captures up to 2 M samples) the record and the whole decoder setup
go to `la-last.enfla`; the next open restores them through the **same** apply
path the *Open session…* dialog uses. A deep 5 M record is not silently written
on close — the explicit *Save session…* covers that.

---

## Test list (no hardware needed)

### Digital Output
1. `dotnet build -c Debug` → **0 errors**.
2. Set three rows (e.g. 42.5 %, one `Inv`, one pattern 512 pts).
3. **Plan…** → save `plan.txt` → open it: PSC/ARR per timer, CCR per row,
   the pattern size; the clipboard holds the same text (paste into Notepad).
4. Close the window, reopen Digital Output → the three rows are back and the
   hint says *Resumed the last rack*.

### Logic Analyzer
5. Source `UART demo`, depth 100 000 → **Capture** → **Record CSV…** →
   save → open in Excel: the header names 1 MS/s and D0..D15; rows are
   `sample,time_s,word,bits`.
6. `Shift`+**Record CSV…** → the grid file's header says the stride.
7. Source `I²C demo` → **Capture** → **Detect protocol** → the hint lists the
   guesses and the pin map is already set to SCL/SDA → **Decode** shows the
   bytes.
8. Same for `UART demo` (the baud is filled in) and `SPI demo`.
9. Close the analyzer, reopen it → the capture and the decoder setup are back.

---

## Battery

* static checks **425/425**
* `mirror_r159_plan_and_csv` **17/17** · `mirror_r158_rack_file_and_arm` **14/14**
* `mirror_r157_record_navigator` **16/16** · `mirror_r156_percent_law` **14/14**
* censuses `mirror_r282v` **6/6**, `mirror_r282w` **5/5**
* app version **0.1.261**

One structural fix this round: the per-round version pins kept rejecting the
*next* round's number (three times). They are now ONE law —
`app_version_at_least(...)` — so a version bump can never turn the battery red
again.
