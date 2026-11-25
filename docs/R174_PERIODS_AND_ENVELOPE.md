# R174 — the repeats multiply, the envelope stops ramping (0.1.277)

Three of his reports are the same disease — **the drawing, not the numbers**
— and this round closes all three.

## 1. The repeats control now means what it says

His bench: «پریودها رو ×۲ کنم چیزی تغییر نمی‌کنه» — set the repeats to 2 and
nothing changed; 1 and 2 were the same picture; 4 / 8 / 16 drew 2 / 2 / 4
loops.

The old window:

```
window = LCM(carrier periods) × periods
window = pattern loop × ceil(window / loop)      <- R152's "stretch"
```

The stretch multiplied the control's number **behind its back**, so for any
pattern longer than a few carriers the window snapped to one loop whatever
the control said.

Now:

```
unit   = LCM(pattern loops)            (0 when nothing is patterned)
unit   = LCM(unit, every carrier)
window = unit × periods
```

`PreviewDensity.DesignUnit` is the one home (ceiling 4,000,000 ticks; a unit
past it is refused and the caller falls back to the slowest carrier and says
so). The loop marks are taken from the **same** unit, so the number on the
control and the dashed lines on the chart cannot disagree: `periods = 16`
draws sixteen loops and fifteen marks.

## 2. The right-edge ramp was the pooled paint

When a view holds more points than the payload budget (twice the pixel
width), the lane is painted as min/max **blocks**. Each block emitted only
its bar — `(x_s, lo) … (x_s, hi)` — and SciChart joined that bar to the next
block's bar with **one diagonal**. On a dense square wave that zigzag reads
exactly as he described: correct on the left, then a sawtooth ramp to the
right edge.

Every block now also emits its own last sample's level, `(x_e, level(e-1))`,
so the joint between two blocks is a **vertical step**: bars and plateaus,
which is what min/max pooling is for. The count pass and the emit pass both
use three points per block (budget / 3 blocks), so the two-pass invariant
still holds and the paint stays inside the FIFO.

## 3. The analyzer's capture deck

Four rows, one job each:

| row | what it holds |
|---|---|
| source | source · depth · depth readout · memory budget |
| instrument | Capture · Live · Connect board · live readout |
| trigger | the trigger switch · **D14 qualifiers on one scrolling line** · pre · state |
| tools | Clear · Fit · End · Detect · CSV · VCD · Go to match · Check decoders · Save/Open session |

The fourteen qualifiers used to live inside the instrument row, where they
wrapped the buttons into three lines as soon as the window narrowed.

## 4. A refusal is visible, not faked

A design unit past the 4,000,000-tick ceiling cannot be sampled honestly. The
window still paints the slowest carrier so the panel is not empty — but it no
longer draws `periods` loop marks over it: the marks are cleared, the end
label reads `END OF DATA` instead of `LOOP END · ×N`, and one amber line says
which limit was hit and what to shorten. **A picture that cannot be honest
says so.**

## Proof in this tree

* `mirror_r174_design_unit.py` — **12/12**: it reproduces the old window's
  collapse (periods 1 and 2 identical, the drawn count the ceil and not the
  control), then proves the new unit for one loop, several loops, no loop,
  and past the ceiling.
* Core self-test: four cards (the loops' LCM, the carriers' LCM, the
  ceiling refusal, "periods 1 / 2 / 4 are three different windows").
* `static_checks.py` — the stretch may not come back, the pooled emit
  must keep its three-point block, and a refused unit must announce itself.
