# The R753-build report: what it proves, and what is still broken

> `report.txt`, 2,015 lines. **Self-test: passed 8077, failed 0.**
> That number identifies the generation: the tree before R754 measures 8061,
> so this log comes from a binary that already contains R752 and R753.
> Every marker that was missing from the previous upload is present now:
> `channels` 97, `tapSpread` 97, `arm=full` 97, `verdict=` 97.
> **R753 compiled and its gate is alive.**

## The run

```
Run start (rolling): 2 ch · dial 5.00 M · grid 3.00 M adc=8b/1.5c/RAW
                     clamp=2.99 MS/s wire=LEGACY · win 2 ms
                     mirror 1.00 MS/ch · fifo 8.39 Mpts fixed · budget 144000/tick
```

93 seconds, 97 census lines, timebase swept 5 ms/div → 10 µs/div.

## What is healthy — and this is new

| quantity | measured | verdict |
|---|---|---|
| `yld=` | 0 … 491 | **the gate is being consulted** (R753's dead `EmitWireIndex` is fixed) |
| `lock=` | 82.4 … 165.0 kS | real values, not the old 0 |
| `tapSpread` | 0.000 … 1.043 ms | ≈ one slice. **the wire is locked.** |
| `x` vs `wire/5e6` | agrees to 5.5 ms at 7 s, 27 ms at 222 M | the ruler is the dial clock, and it is correct |

`tapSpread` never exceeds 1.043 ms except two transient spikes (27.4, 36.6 ms).
At the dial clock, one slice = 4,096 / 5e6 = **0.819 ms**, so `tapSpread`
sits at the bound — which is the gate doing its job.

## What is broken — and it is exactly one thing

```
time        t1-t2    (x1-x2)*5e6    p1-p2
00:19:34        0              0         0
00:19:43        0            195    82,401
00:20:00        0         43,100  -104,109
00:20:17        0         53,155   -46,408
00:20:25   -5,175         68,715  -160,860
00:20:42        0         73,890  -160,860
00:21:16    5,133         82,020  -164,956
```

`p1-p2` diverges to −164,956 and then **freezes**. The glass offset
`(x1-x2)` follows it to ~82,000 dial-samples = **16.4 ms** and also
plateaus.

**A plateau in the difference while both channels keep advancing means the
loss happened once, early, and both channels then ran at the same rate.**
This is not an ongoing race. It is a **one-time per-channel drop that X never
forgives**, because `p` (the pulled count) is the accumulator the X
origin is built on.

Both channels still advance X at the same measured rate (387 ms/s here,
because the wire ran at 1.94 MS/s of a 5.00 MS/s dial). So there is no
sustained divergence left — only a permanent offset.

## Where the one-time drop comes from

> ### ⚠ RETRACTED — 2026-11
>
> This section claimed the 16.4 ms came from the **5.00 M dial vs the
> 2.99 MS/s clamp**, with the shortfall "absorbed as drops".
>
> **That is wrong, and the retraction matters because it was the most
> quotable sentence in the document.** The arithmetic does not support it:
> a *rate* shortfall produces **continuous** drops spread over the whole
> run, not the one-time, permanent **step** the log actually shows. The
> measured signature is a plateau — `e = 195/195` constant across 71 of 97
> rows — and a plateau in a difference is a one-time step, not a race.
>
> The dial/clamp numbers in the block below are real and are worth keeping.
> The **causal sentence** that followed them is not, and is superseded by
> Round 1.
>
> **What actually produced the offset (Round 1, proven):** `MirrorXLocked`
> built each line's X from that line's own epoch chain. A channel that
> missed one 4096-sample datagram lost its seconds accumulated against its
> sibling — permanently. Reproduced: `ch1 12.287 ms · ch2 8.191 ms ·
> diff 4.096 ms`, permanent by chunk 19, using a Python twin of the old
> law. The run in this report carried **16.4 ms** of exactly that.
>
> Note the ironical detail that makes the retraction necessary: the same
> document already says in the next paragraph that "the offset in this
> report is delivered by **the drop, not by the gate**". That half was
> right. It was right about *drop → offset* and wrong about *clamp →
> drop*, and I did not separate the two at the time.

```
dial 5.00 M  ·  grid 3.00 M  ·  clamp=2.99 MS/s  ·  wire=LEGACY
```

The dial asks 5.00 MS/s, the hardware produces 3.00 MS/s, and the transport
clamps at 2.99 MS/s. Those three numbers are factual. What follows from them
is **not** the permanent 16.4 ms step — see the retraction above.

## What this means for R754

**R754 is still right and stays.** It fixes a real hole: a dry sibling
returned the full slice and released the leader from every bound, which is
the mechanism that lets the lead run to 139,700 samples. That hole had to be
closed regardless of what the log above shows.

**But R754 alone will not clear the 16 ms.** The offset in this report is
delivered by the drop, not by the gate. The next fix has to attack the two
things the table names:

1. **One X origin for the channel group.** A drop on one channel must open
   an honest hole on that channel's trace, not shift that channel's whole
   timeline relative to its sibling. The mirror already has the machinery
   (`MirrorEpoch` breaks on a wire gap); the X origin is the piece that is
   still per-channel.
2. ~~**The dial must not ask for more than the link can carry.**~~
   **Downgraded from a diagnosis to a UX nit.** Over-dialing the link is
   still worth surfacing, but it is *not* the cause of the reported offset
   and fixing it would not have moved a single trace. Round 1 removed the
   mechanism that turned a drop into a permanent shift; this item would
   only have made the resulting drops more visible.

## Answering «۱۰ مگاسامپل می‌خواد چیکار کنه»

At 10 MS/s the dial would be 2× further past the clamp than this 5.00 M run,
and the per-channel drop would be correspondingly larger — but the offset
mechanism is identical and independent of rate: **one lost drain slice on one
channel becomes a permanent time offset of that slice divided by the rate.**
The fix above removes the mechanism, so it holds at any dial the link
supports. The transport ceiling itself (10 MB/s ⇒ 8-bit 2ch = 5.00 MS/s each)
is unchanged and is not something a software change in the drain can move.
