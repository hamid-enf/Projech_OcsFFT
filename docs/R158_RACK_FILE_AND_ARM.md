# R158 — the two remaining gaps, closed

Digital Output's persistence and the Logic Analyzer's jump. Then the test list
for him, and the honest state of everything else.

---

## 1. Digital Output: the rack survives the window

`Save rack…` / `Open rack…` in the toolbar write and read a **versioned text
file** (`*.rack`):

```
ENFRACK 1
title=his_bench
row timer=1 channel=1 negative=0 duty=42.5 invert=1 enabled=1 kind=3 points=512 min=10 max=90 param=7 formula=x*2 uart=ENF_test
row timer=17 channel=1 negative=1 duty=50 invert=0 enabled=1 kind=0 points=64 min=0 max=100 param=4 formula= uart=
```

Why text: he can open it, change one number and load it back; two setups diff
line by line; and a wrong file is refused **by name** instead of half-applied.

| Situation | Behaviour |
| --- | --- |
| same board | all rows restore (duty, fader, invert, enable, pattern shape, table size, min/max, param, formula text, UART text) |
| another board | rows match by **TIMER + CHANNEL + POLARITY**; a pin that does not exist is **named and skipped**, the rest loads |
| a file from a newer build | refused whole: "version 99 … this build reads version 1" |
| a bad row (`timer=0`, garbage) | reported with its line number, skipped, rest loads |
| the same pin twice | the second wins, said out loud |
| out-of-range numbers | clamped to the panel's own laws (duty 0..100, points 1..4096, kind 0..13) |

---

## 2. Logic Analyzer: jump to a decode match (post-capture arm)

`Go to decode match` decodes the record with the **active** decoder and moves
the view to the **earliest** row matching the decode filter (empty filter =
the first row of any kind). It reports the kind, the text, the time and how
many matches exist.

Honest label, printed in the hint: *the record is already in memory, so this
is arithmetic on the decode, not a hardware trigger; no board trigger was
armed and no pre-trigger depth is claimed.*

---

## 3. The window's own arithmetic

Next to the navigator header a live line follows every pan/zoom:

```
window 250 µs · 250 samples · 1,204 lane edges · 4,816,000 edges/s
```

It is computed from a **4096-bucket cumulative edge index** built once at
capture time, so a 5 M-sample record answers in O(1) while the glass is
dragged. The resolution is named in the tooltip rather than hidden.

---

## 4. Test list for the bench (all of it needs no motor wiring)

### A. Digital Output — persistence
1. `dotnet build -c Debug` → expect **0 errors**.
2. Digital Output → set three rows: one duty 42.5 %, one with `Inv` ticked,
   one with a pattern (e.g. `Ramp`, 512 points, 10–90 %).
3. `Save rack…` → pick `test1.rack`. The hint says `Rack saved: 8 row(s)`.
4. Change all three rows to something else. `Open rack…` → `test1.rack`.
   → the three rows come back exactly; the hint says `Rack: 8 of 8 row(s) applied`.
5. Open the `.rack` in Notepad and change one `duty=42.5` to `duty=70`, save,
   `Open rack…` again → that row shows 70 %.

### B. Logic Analyzer — deep record and navigation
6. Source `UART demo`, Depth `1,000,000` → `Capture`.
   → the line beside the depth reads `1,000,000 samples · 3.8 MB · 1 s at 1 MS/s`.
7. Below the chart: the navigator shows the whole record's density; the
   window statistics line shows span / samples / edges / edges per second.
8. Drag the glass → the chart follows. Drag its left edge → zoom. Wheel on a
   busy clump → zoom around the pointer. Double-click → fit.
9. `Home`, `End`, `F2`, `←`, `→`, `+`, `−` → each prints its one-line hint.

### C. Logic Analyzer — the arm
10. Same capture, decoder `I2C` (or run the `I²C demo` source), filter box
    `0x50` → `Go to decode match` → the view lands on that row; the hint
    names the kind, the time and the number of matches.
11. Type `zzz` in the filter → the button says *no decoded row matches* and
    moves nothing.

### D. Decoders (no hardware)
12. `Check decoders` → all round trips agree (UART at two bauds, I²C write
    and read, SPI 0/0 and 1/1).

---

## 5. Honest state after this round

| Area | State |
| --- | --- |
| Digital Output | rack, patterns, formula, UART, motors (dry-run) **+ persistence** — feature-complete for the bench |
| Logic Analyzer | capture, 18 decoders, deep records, navigator, window stats, post-capture arm, VCD/CSV export, sessions |
| Motors | logic + dry-run verified; **hardware day not started** (his call) |
| Protocols on pins | format proven by round trip; electrical proof needs the bench |
| Still open (named, not hidden) | open-drain I²C stage; per-channel DMA burst (real microstepping); I²S streaming; a hardware (pre-trigger) protocol trigger on the board itself |

---

## 6. Battery

* static checks **424/424**
* `mirror_r158_rack_file_and_arm` **14/14** · `mirror_r157_record_navigator` **16/16**
* `mirror_r156_percent_law` **14/14** · `mirror_r155_decoder_roundtrip` **13/13**
* censuses `mirror_r282v` **6/6**, `mirror_r282w` **5/5**
* app version **0.1.260**
