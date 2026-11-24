# R760 — the new report: three separate defects, and only one of them is new

`report.txt`, build `R282.682`, two runs:

| run | window | duration | what it proves |
|---|---|---|---|
| 1 | `11:47:49` – `11:50:21` | 152 s | the 16-bit / 5 MS/s dial is accepted |
| 2 | `11:50:25` – `11:57:12` | 407 s | the Y jump, the X mismatch, and why |

The user's report: **"16-bit can run at 5 MS/s — the sample-rate limit is
gone"**, and **"the signal jumps badly on Y; sometimes infinity; and X no
longer matches between channels."** All three are real. They have three
different causes, and only the second is new.

---

## Defect A — the rate guard clamps instead of refusing, and the dial stays a lie

The guard exists and it runs. `OscilloscopeWindow.xaml.cs:10506`:

```csharp
if (HasKnownH743())
{
    double effectiveLaw = AdcSampleTimeTable.MaxRateHz(clampSmp, clampBits);
    if (!_manualAdcSampleTime && fs > effectiveLaw)
    {
        double clamped = AdcSampleTimeTable.AutoRunPaceHz(fs, clampBits, clampSmp);
        ...
        fs = clamped;                  // <-- silently lowered
    }
}
```

Three separate holes:

1. **`!_manualAdcSampleTime`.** With a manual SMP rung selected, the whole
   block is skipped and no clamp happens at all.
2. **It clamps instead of refusing.** The notice itself says *"The dial
   remains unchanged"*, so every other subsystem keeps believing 5.00 MS/s
   while the ADC paces at 1.80.
3. **The census then prints both numbers and reconciles neither**:
   `cfg=2ch/5000k` (`_activeSampleRate`, line 18209) beside
   `clamp=1.80 MS/s`. A reader has to work out that they disagree.

What the log shows for 16-bit / 2 ch / RAW:

```
dial 5.00 MS/s
silicon 36e6 / (1.5 + 8.5) = 3.600 MS/s     <- and this needs smp + 8.5 = 20
link    10 MB/s / (2 ch * 2 B) = 2.500 MS/s       i.e. 11.5 c, NOT the 1.5 c
                                                 the census prints
achieved clamp = 1.800 MS/s  = 36e6 / 20.0   <- consistent with 11.5 c
```

So the run's own numbers contradict each other: `adc=16b/1.5c` claims a rung
that would give 3.60 MS/s, while `clamp=1.80 MS/s` corresponds to 11.5 c. The
census prints the **requested** rung, not the **applied** one.

**5.00 MS/s at 16-bit is impossible twice over**: the link needs 20 MB/s against
a 10 MB/s budget, and the SAR maths cannot reach it at any legal rung.

### What the guard must do

Refuse, at the dial, before START — and say which of the three limits is
binding, with its number. Not clamp, not "the dial remains unchanged".

---

## Defect B — the board discards 20 % of what it converts, and the host draws the holes (NEW)

This is the new one, and it explains the Y jump.

```
ENF board finals — produced 1222335061, sent 974100928, dropped 248234133
```

`sent + dropped == produced`, so the arithmetic is sound. Over the 407 s run:

| | | per second |
|---|---|---|
| produced | 1,222,335,061 | **3.000 MS/s** total (1.50 MS/s/ch) |
| sent | 974,100,928 | 2.39 MS/s |
| dropped **inside the board** | 248,234,133 | **0.61 MS/s (20.3 %)** |

The host is not the bottleneck. `pull=1.50 M/1.50MS/s` matches `produced`
exactly. **The board samples at the dial, can only ship at the link rate, and
throws away the rest in its own pool.** Each discarded run is a hole in the
wire index; 44,037 `dseq` gaps in that run, and 199 `wire gap burst` warnings in
70 s.

The renderer handles this correctly — a hole becomes a NaN, the bucket is
gapped, no bridge is drawn. What is *not* handled is everything downstream:

```
14481  if (seamR65) { _measurements[ch].MarkDiscontinuity(); ... }
       MarkDiscontinuity() -> ResetRecord()          (RunningMeasurements.cs)
```

**Every hole resets the measurement window.** 44,037 gaps / 407 s = 108 resets
per second. The rolling record window at 20 ms/div wants 300,000 samples; a gap
arrives every ~14,000. **The window is never allowed to fill.** Every published
Vpp/mean/RMS describes whichever ~9 ms scrap happened to survive between two
holes, and which scrap you get depends on the 50 Hz phase — the signal jumping
up and down on Y.

Two corroborating numbers from the log:

* `-` (empty meters, `m.Count == 0`) in **6.1 %** of channel-slots.
* `0Hz / 0.000%` in **4.8 %** of channel-slots — the crafted 0 Hz that the
  project's own law forbids (`"a sentinel meaning not-ready must never be what
  a running system reports"`).

### The 20 V sample

The healthy rows read `2.01V / 0.000 / 0.707` — a 1 Vpk sine, Vpp 2.0, mean 0,
rms 0.707. Correct. The worst row reads:

```
t=339s   20.66V / -7.422 / 11.698
```

implying a lower rail of **−17.75 V** and rms 11.7 — a narrow deep spike, not a
sine that moved. **A min/max over a subset of a 1 Vpk signal cannot report a
bigger Vpp than the whole signal**, so the measurement is faithful and the
**sample values themselves are wrong**. On a 16-bit converter a code doing this
is a decode fault or a torn sample, not noise — and it is the only mechanism
that produces the "infinity" the user saw when a rail-bound reading is
autoscaled.

I have **not** yet found the line that produces it. The candidate is the
16-bit code→volt path on a stream that is 20 % holes, where a partial frame
can be decoded as a valid sample. **This is the next thing to find, and I am
not going to guess at it.**

---

## Defect C — X drift is real, and it is the render anchor, not the wire

`xdrift=` is the spread between channels' **drawn** `latestX`
(`DrawnWindowSpreadMs`, line 14003). In run 2 it ramps 0 → 42 ms and back:

```
t=1s   0ms      t=176s   1ms      t=340s  28ms
t=82s  20ms     t=232s  14ms      t=407s  35ms
```

It is not monotonic — it rises and recovers — which rules out a fixed offset and
points at the anchor moving with the arrival pattern. That is consistent with
`_sharedAxis` being correct but each line's **mirror head** landing on a
different index because one channel's datagram arrived first from a board that
is dropping 20 % of its samples.

`ep=` corroborates it: the epoch count runs 100–195 for most of run 2 against a
mirror cap of 256, so the ledger is full of hole-breaks and the two channels'
ledgers differ (`143/154`, `129/121`, `172/165`).

---

## What I am doing about it, in order

1. **A** — make the dial refuse, not clamp. One place, before START, with the
   binding limit named. *This is the user's first request and it is the
   smallest change.*
2. **B** — the board dropping 20 % is not a host bug, but **the host must not
   measure across it**. Stop resetting the record on every seam; instead skip
   the hole and keep the window (a hole is not a measurement, it is not a
   reason to forget the last 200 ms either).
3. **B2** — find the sample that reads −17.75 V. Not guessed at.
4. **C** — hold both channels' render anchors to the SHARED latest index rather
   than each channel's own mirror head, so a late datagram delays the glass
   instead of misaligning it.

## Honest limits of this analysis

* The 20.66 V is **arithmetically certain** to be corrupt data and **not yet
  located**. Everything above about it other than the arithmetic is a
  hypothesis.
* The board's 248 M drop is measured, not inferred. Whether it is the *pool*
  draining slowly or the *socket* is not distinguishable from this log; the
  census's own `ovf=0` and `rx=7.06 MB/s` suggest the pool.
* Defect C's cause is a hypothesis. The data rules out a constant offset; it
  does not yet name the mechanism.
