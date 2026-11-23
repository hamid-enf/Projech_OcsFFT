# The channel race: root cause, measured

Date: 2026-11-22. Run: 93 s, 5 MS/s dial (1.01 MS/s actual), 2 channels.
Instrument: the R752 witness the user ran (`channels ch1 … | ch2 … | tapSpread …`).

## What the log proved, in its own numbers

| quantity | value at t=93 | what it says |
|---|---|---|
| `tap` difference | 5,154 samples | the two taps are 5,154 samples apart |
| `x` difference / mirror `dx` | 5,154 samples | the glass says the same thing |
| error between them | **0** | the mirror is faithful |

**The mirror was never lying.** Whatever produces the skew happens upstream of `FeedStreamMirror`.

## The one channel-skewing term: the lockstep gate

`SharedGridAllowance(wireCursor, leastWireCursor, slice, siblingCanCatchUp)`:

```
if (!siblingCanCatchUp || wireCursor <= leastWireCursor) return slice;   // NO LIMIT
lead = wireCursor - leastWireCursor;
return lead >= slice ? 0 : slice - (int)lead;                            // <= 1 slice
```

The gate permits a lead of **at most one slice** (4096). Observed leads:

| run | `lock=` | ms at that rate | x the permitted bound |
|---|---|---|---|
| report (16-bit, 1.79 M) | 139,700 | 78.0 | **34.1** |
| report (8-bit, 3.0 M) | 82,400 | 27.5 | **20.1** |
| R752 log (1.01 M) | 5,154 | 5.1 | **1.3** |

**The skew runs 20–34x past what the gate allows.** Two ways that happens, and
both are present:

1. **`siblingCanCatchUp == false` returns `slice` — no limit at all.** A channel
   whose own staging is dry cannot be "caught up with", so the *fast* channel is
   released from every constraint by the *slow* channel's starvation. The guard
   is disabled exactly when it is needed.
2. **`EmitWireIndex` answered 0 all run** (fixed in R753). Both cursors read 0,
   `lead` = 0, allowance = `slice` on every pull. The gate never fired.

## Why the shared render anchor does not save it

`BeginStreamRenderPass(sharedAdcMask)` takes `max(newestX)` and draws every line
in that one window. A laggard has nothing at the right edge: it renders its older
data at the left and stops. The log shows `cov=100/0%`, `xdraw=25/-ms`, `-` =
`TryGetRenderedTailX` false — no drawn bucket at all. **That is the laggard
falling off the view, not the traces being aligned.**

## The structural fact that makes a fix possible

Every channel of one ENF board comes from **one ADC clock** (the run announces
`clk=0.0001ms`, and `WireClockIdentity` is shared). A sample index *i* is therefore
one instant of *every* channel — the board assigns it. There is no physical skew
to compensate; the skew can only be **display-side lag from independent
per-channel queues on the PC.**

That means a skew bound is not a compromise: it can be made arbitrarily tight
without touching a single sample.

## The fix, in the shape the streaming literature names

Three policies exist for a consumer slower than its producer — buffer, block,
drop — and *an unbounded buffer is not a policy, it is a deferred crash*. This
program buffers without bound: `buf` reached 33.5 M samples/ch, `lag=6.7 s`, and
the per-channel queues diverge because nothing bounds them.

The industry shape for live telemetry:

* bound the buffer **by time, not by sample count** (a count is not a latency
  guarantee — it means a different thing at every rate);
* **drop-oldest**, never drop-newest (drop-newest keeps the stale past);
* **count every drop** and surface it;
* and **pace the channels to one shared cursor** so they cannot diverge at all.

For the scope the last point is the whole answer: a laggard must be pulled until
it *reaches* the shared cursor, and the leader must be held until the laggard has
had its turn. The existing gate does the second and refuses to do the first —
`siblingCanCatchUp` releases the leader when the laggard is empty.

---

# R754 — the fix that was shipped

## The one-line defect

`SharedGridAllowance` returns the **full slice** when `siblingCanCatchUp` is
false. Both drain passes computed that flag from `LockstepSiblingCanCatchUp`,
which is false **exactly when the sibling's staging is dry**.

> The guard was disabled by the very condition it exists for.

A starved laggard therefore released its peer from every bound; the peer took a
whole slice per rotation; the lead grew without limit. 139,700 samples in the
reported run — 34× the one-slice allowance.

## The policy now (`StreamDrain.LockstepDrainAllowance`)

```
lead <= slice                 -> take (slice - lead)     // converging smoothly
lead >= slice, sibling wet    -> take 0, do not count     // backlog: just wait
lead >= slice, sibling dry    -> take 0, count one dry round
   ... 120 consecutive dry    -> take one slice, re-arm   // dead channel: breathe
```

Two properties that took a second pass to get right:

1. **Only DRY rounds burn the budget.** The first draft counted every held round,
   so a sibling that alternated dry/wet leaked one slice every 120 rounds — a
   skew that regrows forever. Now a wet sibling resets the counter, and the lead
   stays at exactly one slice (verified: peak 4096 over 600 rounds; the old
   policy reached 1,232,896 = 301 slices).
2. **The release is one round, not a mode change.** A genuinely dead channel
   lets the display breathe at 0.8 %/2 s instead of freezing it — the R282b stall
   and the R282w thin-stage freeze both stay closed.

The decision lives in **Core**, not in the two UI passes, so the two passes
cannot drift apart again — which is exactly how this defect was born.

## Why the old design failed at the root

`LockstepSiblingCanCatchUp` was introduced to avoid two real freezes. But it
answers the wrong question: *"could the sibling pull right now?"* when the
question is *"has the sibling stopped pulling?"* Those differ precisely under
load — the sibling runs dry on every other tick while still being perfectly
alive. Using liveness as a **gate** made the bound a no-op exactly when it
mattered. Using it as a **release timer** keeps both properties.

## The witness the log now carries

`lock=` in the census is computed from `PulledTotal` — a **count**. It can read 0
while the true grid positions are far apart, which is why the old count-only
allowance kept paying both channels equally while the older one never caught up.

R754 adds `wlock=` — `max(wireCursor) - min(wireCursor)`, the quantity the gate
actually bounds:

| reading | meaning |
|---|---|
| `wlock=0` | the channels sit on the same instant |
| `wlock<=4.1 kS` | R754 is holding (one slice, at any sample rate) |
| `wlock>2 slices` | the bound is **not** holding — report it |

`yld=` (the honest yields) will now be **non-zero in a healthy 2-channel run** —
that is the gate working, not failing. An all-zero `yld=` with non-zero `wlock=`
would mean the gate is not being consulted at all (the R753 bug, now fixed).

## Headroom at 10 MS/s — stated in samples, not milliseconds

The bound is **one slice = 4,096 samples, at every rate**. The transport budget
is the wall, and it is not in the drain:

| configuration | wire rate | per-channel ceiling |
|---|---|---|
| 8-bit, 1 ch | 1 B/sample | **10.00 MS/s** |
| 8-bit, 2 ch | 2 B/sample | 5.00 MS/s each |
| 16-bit, 1 ch | 2 B/sample | 5.00 MS/s |
| 16-bit, 2 ch | 4 B/sample | 2.50 MS/s each |

`EnfStreamLimits.MaxTotalStreamSamplesPerSecond = 10e6` and `10 MB/s` are the
fixed constraints. **10 MS/s is reachable only at 8-bit single-channel.**

What R754 costs at each of those rates — the same 4,096 samples, tighter in time:

| rate | one-slice skew in time |
|---|---|
| 2.50 MS/s (16-bit 2ch) | 1.638 ms |
| 5.00 MS/s (8-bit 2ch) | 0.819 ms |
| 10.00 MS/s (8-bit 1ch) | **0.410 ms** |

**This is the answer to «۱۰ مگاسامپل می‌خواد چیکار کنه»: raising the rate
cannot widen the skew, because the bound is in samples.** At 10 MS/s one slice is
0.41 ms — twelve times tighter than the 5.09 ms he measured at 1 MS/s.

## Throughput is not sacrificed

The gate only fires when the lead has reached a full slice *and* the laggard
cannot pull. In steady state both channels are fed at the same device rate, so
the lead is a few hundred samples and the allowance is a near-full slice. What
the fix removes is not throughput — it is the *permission to run ahead*.

## Proof

`SelfTestCases.cs` R754 block — six assertions; (a), (b) and (e) are **red
against the old code** (which returned 4,096 for a dry sibling and reached 301
slices in the simulation) and green against this one. (c) and (d) pin the new
policy's own invariants so the next hand cannot re-introduce the shortcut.

Also repaired: the R753 ledger fixture pushed `Frame(904)` after a frame covering
900–905, so the walk-back answered 898 against an assertion of 900. The fixture
now uses `Frame(906)`, contiguous with its own history.
