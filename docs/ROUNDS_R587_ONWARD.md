# ROUNDS R587 ONWARD — the rolling round log

**Why this file exists.** Up to R586 every round produced its own
`THREE_SESSION_PROGRESS_*.md`. There are **67 of them, nearly all dated
2026-11-03**, and `docs/` reached **336 files / 26 MB**. Reading the project
started costing more than changing it. From R587 the round log is *this one
file*, newest round at the top. The per-round files stay where they are as
history; nothing is deleted.

---

## R588 — the logic analyzer stops losing samples (his order, finally actioned)

**Stamp:** `R282.588` · `0.1.588` · 2026-11-04

### What he asked for, and when

> «منطقی نیست که دیتا از دست بره … حافظه که زیاد داریم. از بافر حلقوی بیا به
> double buffer یا حتی triple buffer. تأخیر در نمایش مهم نیست، از دست رفتن
> دیتا مهمه.»
>
> *"Losing data makes no sense — we have plenty of memory. Move from the
> circular buffer to double or even triple buffering. A delay in the DISPLAY
> does not matter; losing DATA does."*

This has been a standing order for many rounds and was **never an active work
item**. R587's state-of-the-project report named that as failure #4. R588
actions it.

### The real loss site — it was not the ring

The first thing the audit killed was the obvious suspect. `LiveRecord` (the
100 MB … 100 GB retention ring) is **not** where samples were disappearing: it
only rotates when the user's own budget is full, and it counts every sample it
rotates out (`DroppedSamples`).

The loss was one layer upstream, in the hand-off:

```
board --UDP--> parser thread --> _logicPushQueue  (HARD CAP: 16384 events)
                                      |
                                      v
                 LA live worker: Parse + RLE Expand + ushort->uint widen + Append
                                      |   <-- takes _liveGate
                                      v
                                 LiveRecord
                                      ^
                                      |   <-- the UI takes the SAME _liveGate
                                 chart repaint, LatestContiguous, status line
```

The live worker is a **single thread** that did every expensive thing inline
and then blocked on the very lock the UI holds while rendering. Arithmetic at
the board's fastest logic rate:

| quantity | value |
|---|---|
| push rate at 20 MS/s, ~472 samples/event | **~42 000 events/s** |
| host queue cap (`LogicPushQueueCap`) | **16 384 events** |
| UI stall needed to overflow it | **~390 ms** |

One slow repaint over about four tenths of a second was enough. After that
`EnfDevice` refuses the whole stream until re-arm:

> *"Logic push queue overflowed on the host; retained events were drained,
> N event(s) rejected; missing sample count and continuity are unknown."*

That is exactly the sample-drop / sequence-discontinuity / queue-overflow trio
in his `error.txt`. It is a **single-buffer problem**: the producer could not
make progress unless the consumer was keeping up.

### What shipped

**`OcsFFT_Solution/src/OcsFFT.Core/Capture/LiveIngestBuffer.cs`** — the triple
buffer he asked for, by name.

```
[ fill block ]  ->  [ ready queue ]  ->  [ free pool ]
 producer-owned      published, FIFO      recycled
```

* The producer **never waits for the consumer**. It copies into a block it owns
  outright (no lock) and takes the gate only to publish a full block and pick
  up a free one — an O(1) reference swap.
* When the free pool is empty the producer **allocates a new block instead of
  dropping a sample**. That is the whole point of his order: a stalled consumer
  costs RAM and display latency, never data.
* Growth is bounded by an explicit **hard in-flight budget (512 MB default,
  ≈6.7 s of slack at 20 MS/s)** so a wedged consumer cannot OOM the app.
  Crossing it is counted and printed — never silent.
* **Seams are preserved exactly.** A discontinuous write starts a fresh block,
  so every published block is one contiguous segment with a single `IsSeam`
  flag that replays into `LiveRecord.Append(w, n, seam)` one-for-one.
  `LiveRecord` itself was **not modified**.

**Wiring in `LogicAnalyzerWindow.xaml.cs`** — all three live legs (UDP push,
circular-DMA poll fallback, and the finite-slice leg) now write to the ingest
buffer instead of locking `_liveGate`:

| site | before | after |
|---|---|---|
| push leg hot loop | `lock (_liveGate) { Append }` per event | `_liveIngest.Write(...)`, no lock |
| poll leg hot loop | `lock (_liveGate) { Append }` per slice | `_liveIngest.Write(...)`, no lock |
| gap with no payload | `lock (_liveGate) { MarkNextAppendDiscontinuous() }` | `firstSlice = true` — rides the buffer **in stream order** instead of racing ahead of queued samples |
| board rate | `_liveRate` written under the lock | `Interlocked` latch, applied at drain |
| worker, end of batch | — | `Flush()` + `DrainLiveIngest(false)` → `Monitor.TryEnter`, **skips if the UI is rendering** |
| UI status / chart | read the record directly | `DrainLiveIngest(true)` first — the UI is taking the lock anyway, so it pays the drain and guarantees the backlog always lands |
| `StopLive` | froze the record as-is | flushes + drains **before** anything reads it, so stopping no longer discards up to a block of real samples |

The status line now states its own position out loud: `staged N`,
`buffer grew N×`, and `INGEST BUDGET FULL: N refused` if it ever happens.

### The witnesses were MEASURED, not guessed

This is the deliberate fix for the pattern that cost the last several rounds.
The sandbox has no C# compiler, so expected values were written by eye and
ENF's bench was the first compiler the code ever met — 6283/8, 6288/3, 6325/2,
6336/2, and **every one of those failures was a wrong expected value, not a
product bug**.

So: **`tools/mirrors/mirror_r588_live_ingest.py`** transcribes the same
semantics in Python and *executes* the scenarios. Every number in
`SelfTest/LiveIngestBufferTests.cs` is that mirror's printed output.

```
$ python3 tools/mirrors/mirror_r588_live_ingest.py      -> exit 0
```

| scenario | measured witness |
|---|---|
| sub-floor budget raised | 0 → **192 bytes / 48 samples** |
| ctor pre-allocation | **3 blocks**, free pool 2 |
| 100 samples @ block 16 | **6 ready** before flush, **7** after, 7 segments, seams `[T,F,F,F,F,F,F]` |
| seam placement | segments **(8, seam)**, **(4, seam)** |
| stalled consumer, 128 samples, 640 B budget | dropped **0**, growth **5**, allocated **8**, peak **128** |
| ceiling: offer 160 into a 64-sample budget | accepted **64**, refused **96**, refusals **1**, ready **3** |
| recovery after drain | refused **0** |
| interleaved fuzz, 408 141 samples | received **408 141**, dropped **0**, in order |

`LiveIngestBufferTests.Run` is registered in `SelfTest.cs` and adds **36
checks**. If the battery and the mirror ever disagree, the mirror is the one
that actually ran — re-run it before touching product code.

### Oscilloscope audit (his second question: "does the ADC path lose samples?")

**Yes, in two places, and one of them is silent.** His suspicion was correct.

1. **`ScopeAcquisition.DeepRing` — silent overwrite, no accounting at all.**
   `AddRange` wraps and overwrites with **no `DroppedSamples`, no
   `TotalAppended`, no overflow flag** — unlike `LiveRecord`, which counts
   everything it evicts. `OscilloscopeWindow._deepBuffer[ch].AddRange(chunk)`
   is therefore a path where data can vanish with nothing on screen saying so.
   This violates the project's own no-fake-data rule.

2. **`ScopeTapChannel.RingCapacity = 1 << 19` = 524 288 samples per channel.**
   At the single-ADC ceiling of 3.58 MS/s that is **0.146 s** of history. Any
   consumer slower than ~7 Hz starts losing samples. This one *is* counted
   (`overflowDropped`, `GapSeq`, `WireGapMark`), so it is honest — but it is
   still loss, and the same `LiveIngestBuffer` is the remedy.

Not fixed this round — the LA was the named order and the scope deserves its
own round rather than a rushed second refactor in a file that cannot be
compiled here. **Queued as the first item of R589.**

### Verification run in-sandbox

| check | result |
|---|---|
| `tools/mirrors/mirror_r588_live_ingest.py` | exit 0, all invariants hold |
| `tools/static_checks.py` | **all 543 checks passed, EXITCODE=0** |
| `tools/ledger_check.py` | 40 / 89 / 33, no problems |
| `tools/verify_checkout.py` | CURRENT |
| `firmware/enf/tests/run.sh` | 214/214 |
| C# compile | **not possible here** — see R587 §5.0 and the CI note below |

Three static failures were raised by this round's own edits and all three were
fixed before commit: missing UTF-8 BOM on the new sources (the `edit_file`
tool strips BOMs — watch for this), the R279 permanent check that guards
`tools/ci/console-selftest.yml` (restored byte-identical), and the R282v dead-
code census catching an unused `WaitTake` overload (removed, along with the
now-pointless `Monitor.PulseAll`).

---

## R587 — state of the project

See **`docs/STATE_OF_THE_PROJECT_2026-11-04.md`** (Persian): what the project
is, where it actually stands against a verified health baseline, why progress
had been slow, and the proposed P0–P3 order.

**CI (R587 §5.0, carried into R588).** `tools/ci/build-and-selftest.yml` is
ready: a Windows leg that builds the **whole solution including the WPF App**
and runs the Core self-test, plus a 1×-cost Linux leg for the static battery,
the firmware C tests and the mirrors. Both publish their verdict to a git
branch (`ci/selftest`, `ci/static`) so the result is readable with a plain
`git fetch` — no Actions UI, no Actions API token.

**It is still not active.** The agent token may not write `.github/workflows/`,
so activation is a one-time copy by the repo owner:

```bash
git pull
mkdir -p .github/workflows
cp tools/ci/build-and-selftest.yml .github/workflows/
git add .github/workflows/build-and-selftest.yml
git commit -m "ci: activate build + self-test"
git push
```

Note that an earlier agent left the same kind of harness at **R279**
(`tools/ci/console-selftest.yml`) and it was never activated. Roughly 300
rounds of blind-compiled test witnesses followed. This is the single highest-
leverage five minutes available on this project.
