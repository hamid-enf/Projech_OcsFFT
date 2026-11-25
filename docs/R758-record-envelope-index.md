# R758 — Round 4: drawing a long recording fast

## The research

> «the scope display resolution is after-all fixed at a few hundred to a
> couple thousand pixels wide … **for 2Mpts there is no way that every
> single sample can be rendered on-screen**» — R&S / EE Stack Exchange

> «Data frame is processed producing a histogram … **min/max per pixel
> column**» — Tektronix peak-detect, standard since the mid-1990s

> «min/max pyramid (**16-sample leaves**, fan-out 8) … 10 M points:
> **first paint 3819 → 191 ms**, heap **1187 → 157 MB**, allocation per pan
> frame **405 → 1.05 MB**» — measured, Nebula PR #152

## The decisive finding

The application **already has** an `EnvelopePyramid` with the same 16-sample
leaves. It **cannot** be used for this, and the reason has nothing to do with
its maths:

```
int.MaxValue = 2,147,483,647 samples
at 2.994 MS/s  =  11.95 minutes
at 10    MS/s  =   3.58 minutes
```

Its indices are `int`. A recording the disk layer exists to make possible runs
for **hours**. Wiring that class to the record would have worked perfectly in a
demo and failed on the first real session — exactly the class of defect this
rewrite exists to stop shipping.

## The fix

`RecordEnvelopeIndex` — a **long-indexed**, append-only min/max index, keyed to
**the same shared device index Round 1 defined**. So the index needs no clock
of its own: a block's time is `SharedTimeAxis.SecondsAt(blockStart)`. That is
what stops Round 4 from undoing Round 1.

* **Append is O(1)**; a gap in the wire is **counted and flagged**, never
  smeared into the next block.
* **`FillBuckets` costs one block per output pixel** — 1000 pixels means 1000
  blocks, whether the record is one minute or ten hours.
* **Exactness law**: a block's extrema may be used **only** when the bucket
  covers the whole filled extent of that block. A bucket that clips a block
  must not borrow extrema from samples outside the request.
* **Boundary refinement**: clipping buckets are read exactly from the record
  via a `RecordReader` callback — at most two blocks per frame. Without a
  reader they are flagged `HasGap`, which draws an **honest break** instead of
  a peak that was never there.
* **Adaptive block size**: the index costs `samples / block × 24 B`. At a fixed
  256 that is **10.1 GB** for ten hours at the ceiling — a second unbounded
  consumer. `SuggestBlockSamples(rate, seconds, budget)` picks the coarsest
  power of two that keeps the index inside a stated budget.

## The oracle test — and the bug it caught

Before any C# landed, the algorithm was ported to Python and run against a
**brute-force oracle** over the raw sample sequence: 200 random streams ×
5 viewports, comparing every bucket's range, min, max and gap flag.

**First run: FAILED.**
```
VALUE t0 [0,27) got(-0.992135, 0.979207) exp(-0.903427, 0.894899)
```

A 27-sample bucket was reporting the extrema of the whole 256-sample block it
sat inside. The chart would have drawn peaks that were **not in the requested
range** — a waveform that was never there. That is the exactness law above,
written because the oracle found the violation.

After the fix, and after adding the boundary reader:

```
noreader : exact-value FAILURES=0   spurious breaks=92,149 / 600 viewports
reader   : exact-value FAILURES=0   spurious breaks=0      / 600 viewports
```

The reader path is both **exact** and **sharp**. The no-reader path is exact
but pessimistic — which is the right failure direction: it draws a break rather
than a lie.

## Headroom, explicit

A 1000 px view reads **24 KB** from the index. That number does not change with
the length of the recording:

| Record | Samples | Naive read | Index read (1000 px) |
|---|---|---|---|
| 1 min @ 2.994 MS/s | 179,640,000 | 180 M | 24 KB |
| 1 hour | 10,778,400,000 | 10.8 G | 24 KB |
| 10 hours | 107,784,000,000 | 107.8 G | 24 KB |

Index size, kept inside a 16 MB budget:

| Rate | 1 min | 1 hour | 10 hours |
|---|---|---|---|
| 2.994 MS/s | block 512 → 8.4 MB | 16384 → 15.8 MB | 262144 → 9.9 MB |
| 10 MS/s | 1024 → 14.1 MB | 65536 → 13.2 MB | 524288 → 16.5 MB |

Even at the coarsest setting the ten-hour index holds **411,163 blocks** — two
orders of magnitude more resolution than a 4K screen can use. The index never
becomes the coarse side of the trade.

## The test

Five assertions: the `int` ceiling in minutes at two rates, the 24 KB read for
a 1000 px view against 107.8 G samples, the adaptive block keeping the index
under budget, and the fact that the coarse block still beats the screen by 100×.
Every number was pre-verified numerically before the assertions were written.

## What this does NOT fix

`RecordEnvelopeIndex` is fed by the recorder and answers viewport queries, but
the live trace still renders through `NativeScopeChart`'s own path. Wiring the
index into the **draw** call (and reading the record for boundary refinement
during a live run) is the remaining step; it is a renderer change, not a data
change, and it is the first place a future round should look.
