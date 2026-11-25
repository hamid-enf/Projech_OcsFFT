# R174.2 — the per-lane page and the noise filter (0.1.279)

His order, in two halves: «برای هر لِین تیک فعال/غیرفعال … و یک فیلتر نویز».

## 1. Which lanes exist, and on which pin

The map has ONE home now (`LanePinName`), and it is the board's own census:

| lane | pin | lane | pin |
|---|---|---|---|
| D0–D7 | PH8–PH15 (Port H, high byte) | D8–D13 | PD2–PD7 (Port D) |
| D14–D15 | **not on this board** — dimmed, untickable | | |

PD0/PD1 are D/SDRAM and are never touched (the port's own rule).

## 2. The tick

A lane you switch **off** is dimmed in the chart (its place in the rail is
kept, so the picture never renumbers), skipped by the trigger, skipped by the
decoders and its statistics stop. What it does **not** do is shrink the board's
transfer: the wire's granularity is the group mask (Port H / Port D), so a
tick saves the host's painting, decoding and analysis — not the DMA. The
panel says the numbers instead of implying otherwise.

## 3. The noise filter

His words: «اگر داده توی اون محدوده بود دیگه تشخیصش نده … روی چارت همون خط
پیوسته ادامه خط پیوسته‌ش باشه». A lane declares a **minimum pulse width in
µs**; a pulse narrower than that is noise:

* it is **absorbed** into the level before it — the drawn line stays one
  continuous level, and the decoder downstream sees the same clean line
  (one filtered record, never a picture that disagrees with the decode);
* a pulse **at or above** the width survives with **both edges at their exact
  samples** — the decision is delayed, never the edge. A filter that shifted
  edges would move every decode by its own width;
* a width of **0 is off, byte for byte** — the default hands the very same
  array on;
* the width is **per lane** («روی فلان ورودی»), the record's length never
  changes, and the raw board record is kept, so a tick or a width re-reads
  what is already in hand instead of asking the board again.

The page reports what it did: `N lane(s) filtered · M pulse(s) removed from
the last record`, and each row shows its lane's edge count.

## Proof in this tree

* `mirror_r174_2_lane_filter.py` — **10/10**: a 1-sample glitch on a clean
  square disappears; an 8-sample pulse survives a 4-sample width with both
  edges intact; width 4 keeps a 4 and swallows a 3 (the law's own boundary);
  width 0 and width 1 are OFF; only the lane that asked is touched; the edge
  count falls; 5 000 random samples keep their length and their other three
  lanes.
* Core self-test: four cards (glitch absorbed, edge-exact survival, the
  untouched default, µs→samples).
* `static_checks.py` — the law, the one publish door, the page, the pin map
  and the trigger skip are pinned.
