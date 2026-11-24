# R756 — Round 2: the buffer is bounded in TIME

## The research

The streaming literature is unanimous and blunt:

> «the complete option space is **buffer, block, or drop**; an **unbounded
> buffer is a deferred crash**»
> «**size the bound to your latency budget, not your memory limit**:
> `max_queue_depth = target_latency × processing_rate`»
> «**perishable samples → drop-oldest**; a late sample is worthless»
> «bound every queue … an unbounded queue is a **memory leak with a
> scheduling policy**»

A live oscilloscope trace is the definition of a perishable sample: a
sample that is 11 seconds old is not worth the RAM it occupies.

## What was wrong

`PumpedSampleSource` grew without bound, by order ("no sample is ever
thrown away"). That order is correct for a **record** and wrong for a
**live view**. The reported run reached **9,227 MB private / 7,747 MB
managed in 93 seconds**, with a 33.5 M-sample staging lag — **11.2 s of
signal at 2.994 MS/s**.

The nominal bound was `DefaultStagingCapacity = 1 << 20` samples. That
number means **1048.6 s of lag at 1 kS/s** and **0.35 s at 3 MS/s**. A
sample count cannot express a latency budget, which is exactly why the
"1 M per channel" assumption never bounded anything.

## The fix

The bound is now **seconds of signal**:

```csharp
private double _liveWindowSeconds = 2.0;   // DefaultLiveWindowSeconds
```

* `StagedSeconds` reports the **actual** latency the staging carries.
* `EvictBeyondLiveWindowLocked()` drops oldest down to
  `seconds × measured rate`. The sample count follows the **measured**
  rate, not the dial — so when the pace sits at 2.994 MS/s and the dial
  says 5.00 M, the window holds the right number for the rate that is
  really running.
* A zero/unknown rate **disables** the bound rather than guessing: a
  silent bound is worse than an honest unbounded one.
* The drop is **counted** (`LiveWindowDropped`) and surfaced in the
  census as `win=<s>s/<n>drp`.

## No data is silently lost

The destination that makes the bound safe is the **record sink**, not a
"spill" sink beside it:

* `SetRecordSink` is fed from the **pump, before** the eviction decision, so
  by the time a sample is evicted the recorder already holds it. Eviction is
  then a **read-pointer move** — no copy, no allocation on the acquisition
  thread.
* With **no recorder attached**, the loss is **counted**
  (`LiveWindowDropped`) and surfaced in the census as `win=<s>s/<n>drp`.

An earlier draft of this round had **two** sinks: a "spill" sink for evicted
spans and a record sink for every chunk. That was wrong twice — the evicted
samples would have been written to the record **twice** whenever both were
attached, and the spill sink was **never wired to anything**, so it was a
second path that could not fire, holding a copy of the ring nobody read.
Both were removed in R756b; `SetRecordSink` is the only destination.

## Locks

`_tap.SampleRateHz` takes **the tap's own gate**. Reading it while holding
ours is a lock-order hazard that fires only under contention. The eviction
therefore reads the rate **first, outside**, then takes our gate. Verified
by assertion, not by inspection.

An earlier draft also wrote `_drained` outside the gate. The growth
protocol's own comment states the law — "the gate's other users only ever
advance `_drained`" — so the eviction takes the gate for that write.

## Headroom, explicit

| Rate | Window | Per channel | 2 channels |
|---|---|---|---|
| 1 kS/s | 2 s | 16 KB | 32 KB |
| 1 MS/s | 2 s | 16 MB | 32 MB |
| 2.994 MS/s (real ceiling) | 2 s | 48 MB | 96 MB |
| 10 MS/s (the bar) | 2 s | 160 MB | **320 MB** |

Against the reported run: 33.5 M staged = 268 MB/ch = **11.2 s** of lag.
The old law had **no** ceiling; the new one has one at every rate.

## Why 2 s

A live trace 2 s behind the ADC is still readable, and it covers the
deepest window the live render asks for. Deeper time/div is **disk**
territory — Round 4 — not the live ring. The default is a judgement call
and it is configurable (`SetLiveWindow`).

## The test

Five assertions. The one that matters is **red against the old law**: a
single sample count is 1048.6 s at 1 kS/s and 0.35 s at 3 MS/s, proving a
count-bound cannot be a latency budget. The rest pin the seconds→samples
conversion at both ends of the range, the 10 MS/s headroom, and the fact
that the window follows the measured rate. Every assertion was simulated
against the real code first (six scenarios, including a **wrapped** ring
read where the front straddles the array end).

## What this does NOT fix

The staging is now bounded, so the 9 GB growth is gone — but a bounded
staging that **evicts while nobody records** throws data away. That is
exactly why Round 3 (`DeepRecorder`) exists, and why the spill sink was
built now rather than later: the sink is the interface Round 3 plugs into,
and it was made real (it carries samples) before being shipped.
