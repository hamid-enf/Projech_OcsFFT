# R757 — Round 3: the disk layer

## The research

> «ring buffer backed by a **pre-allocated array**, with a **separate
> disk-writer thread** draining it into a memory-mapped file on local SSD …
> sustain multi-hour streaming at 1 MS/s on a laptop with a modern NVMe»
> — the PicoSDK streaming pattern

> «**CSV is always a bad format** for numerical data … use the **BINARY**
> format.» — Keysight manual, quoted on EE Stack Exchange

> «Storing streaming data to disk can be done with the **Disk writer sink**.
> It can handle multiple streams directly.» — TiePie

> «no limit on **total duration of capture**» — PicoScope 6000E

## What was wrong

Round 2 bounded the live view in time. That bound is correct for a **live
view** and fatal for a **record**: a staged sample evicted while nobody is
writing it is gone. The user's own direction was that the memory limit is
bypassed **on disk** — which only holds if the disk layer exists.

## What the references do NOT cover, and this does

Every reference above records **one** stream. This application records
**several channels of one acquisition** — and Round 1 established that those
channels share **one** sample index. So the record is keyed to that same
index, and a gap in the wire is recorded as a **hole**, never sewn onto the
previous tail.

That last point is not a refinement, it is the R282ac lesson moved one layer
down: counting samples hid a wire gap, and the drawn trace showed a phase
jump where the wire had honestly lost data. A disk layer with its own
per-channel clock would have reintroduced the exact defect Round 1 removed.

## The format

```
header (4096 B — one page, so the first sample starts on a page boundary)
[chunk]  ch:u16  reserved:u16  count:u32  wireStart:i64  payload:count × f64(LE)
...
tail: "ENFDEEP1.end" + samples/dropped/holes/faults + one line per hole
```

A reader is ~15 lines of any language. That is deliberate: a format the
field cannot read without the application has preserved nothing.

## The plumbing — and a mistake caught before commit

The first draft fed the recorder from the **spill sink** (Round 2's eviction
hook). That was wrong: a recorder attached there holds **the overflow and
nothing else**. The record sink is therefore fed from the **pump, before the
eviction decision**, so the record has every sample and the Round 2 window
stops being a loss at all.

**The class is `DeepRecordStream`, not `DeepRecorder`.** `Core.Capture`
already owns a `DeepRecorder` (one whole waveform, checksum, gap ledger), and
`SelfTestCases.cs` imports both `Core.Capture` and `Core.Storage` — a second
`DeepRecorder` would have made dozens of pre-existing mentions ambiguous
(CS0104). The existing class is untouched.

## Cost

* `Buffer.BlockCopy` for the payload, not a per-sample byte loop — the loop
  cost 8 stores/sample = 160 M stores/s at 10 MS/s on two channels.
* Flush **on a 250 ms budget**, not per chunk — a per-chunk flush is ~2,440
  syscalls/s at 10 MS/s. 250 ms bounds the data a crash can cost to 40 MB.
* The queue is **bounded** (8 MS ≈ 0.86 s at the ceiling). Queue-full is a
  **counted** drop, never a block: a record that blocks acquisition makes the
  display lie, and the display is the instrument.

## Headroom, explicit

| Rate | Channels | Bytes/s | 1 hour |
|---|---|---|---|
| 1 MS/s | 2 | 16 MB/s | 57.6 GB |
| 2.994 MS/s (real ceiling) | 2 | 47.9 MB/s | 172 GB |
| 10 MS/s (the bar) | 2 | **160 MB/s** | 576 GB |

Large — and **bounded, and knowable before the run starts**. That is the
whole difference from RAM growth, which was bounded only by when the process
died (9,227 MB in 93 s on the reported run).

## The record is findable

Files go to `%LOCALAPPDATA%\ENF\OcsFFT\records\record-<stamp>.enfdeep` — the
same tree as the logs the user already knows how to open (Tools → Open logs
folder). A recording he cannot find has recorded nothing.

## The test

Four assertions: the fixed frame size, the 160 MB/s requirement at the bar,
the one-hour byte count at the real ceiling, and the fact that the live
window and the recorder report the **same** quantity so the two layers
cannot drift apart. The format was also round-tripped in a separate script
before the C# landed: 364,720 bytes in, 11 chunks out, both channels intact,
byte-exact values, and the hole **visible** in the chunk wire indices
(`[0, 4096, 8192, 16384, 20480]` → one 4096-sample gap).

## Self-audit before commit

Five defects were found in my own first draft and fixed before anything was
committed:

1. A `double[]` smuggling an `int` and a `long` as a queue descriptor (loses
   precision above 2^53) → a proper struct.
2. `Close()` nulling the stream while the writer could still be running
   (a bounded `Join(5000)` that expires) → unbounded `Join`.
3. Per-sample `BinaryWriter.Write(double)` → `Buffer.BlockCopy`.
4. The hole ledger recorded the **queued** ordinal, not the ordinal that
   would reach the **file** → `_writtenByChannel + PendingFor(channel)`.
5. A dead `_writer` field left after the rewrite → removed.

## What this does NOT fix

The record exists and is correct, but nothing **reads** it back into a trace
yet. That is Round 4: drawing a long recording fast. Until then the disk
layer stores what the live ring forgets, which is exactly what it was for.
