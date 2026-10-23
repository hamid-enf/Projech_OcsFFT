# R173 — the Digital Output preview repaints (0.1.276)

His third report, split the way he put it:

> «محاسبات مشکل نداره، نمایش به چارت مشکل داره»

| he set | he saw | he expected |
|---|---|---|
| `n = 1` | the picture of `n = 2` | its own |
| `4` | 2 lines | 2 periods |
| `8` | 2 lines | 3–4 |
| `16` | 4 lines | 4+ |

…and a resize or a refresh always «fixed» it.

## What was really wrong

Digital Output repaints only when its **signature** changes (`RenderPreview`
returns early otherwise). The signature carried:

```
length : duties[0] : duties[length - 1]
```

A `PulseTrain` table always starts at 1.0 and ends at 0.0 — whatever `n` is —
and every table of 32 points or more produced **one single signature for
n = 1 … 16**. So the design was recomputed and the wire was re-baked, but the
chart kept the previous picture; only a resize (which nulls the signature)
repainted. That is exactly the "it shows the value before it" behaviour.

## The two laws now

1. **`PatternSignature.Of`** (Core / Signals): FNV-1a over the table's length
   and *every* duty's IEEE-754 bits. One changed sample — or two swapped ones
   — is a different signature. `0` is reserved for "this row has no table",
   and `Text()` spells that as `-` (the old spelling for "no design").
   `DigitalScopeWindow.PreviewSignature()` carries that hash and nothing else
   about the table.

2. **`PwmPatterns` PulseTrain clamp**: `pulses = min(param, points / 2)`.
   At `n == points` the phase `i·n/points` is exactly `i`, so every fraction
   was 0 and every sample 1.0 — a **flat high lane**, which is part of his
   short-table readings. A table of `points` samples can show `points / 2`
   pulses and not one more, so that is where the clamp sits (nothing changes
   for `n ≤ points / 2`, so every existing design keeps its numbers).

## Proof in this tree

* `mirror_r173_preview_signature.py` — **28/28**: it reproduces the old
  collision for tables of 8…256 points, proves the new hash separates every
  design the table can hold, pins the one-sample and swap cases, and pins the
  alternating train (`n = 1, 2, 4, 8, 16` → 1, 3, 7, 15, 31 edges).
* Core self-test, four cards: the collision itself, the one-sample case, the
  `-` spelling, the alternating train.

## Honest limits

The sandbox has no .NET compiler, so these C# cards run on his machine, not
here. The mirror and the static checks are the sandbox's word: the law, the
call site and the clamp are all pinned, and a checkout that loses any of them
fails `static_checks.py` and `verify_checkout.py` before a build.
