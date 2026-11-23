# R755 — Round 1: one time axis for all channels

## What the research said

Two sources decided the design:

> «The horizontal position of a waveform is determined using the **trigger
> event as the definition of time zero** … Waveform display is also carried
> out using this definition.»
> «the voltage on each input channel is sampled and measured **at the same
> instant** … allows very reliable time measurements between different
> channels.» — LeCroy 9300 Series timebase note

> «if your graph has ten 1 second divisions, and your **latest sample has a
> timestamp of 37 seconds**, you only want to show samples where the
> **timestamp is greater than 27**.» — Stack Exchange, oscilloscope timebase

One instant ⇒ one X, by construction. X must be a **function of the device
index**, never a per-channel accumulator.

## The defect, reproduced

The mirror produced X here (now the fallback branch):

```csharp
return eps[i].X0 + (index - eps[i].Start) * eps[i].Dx;   // per line
```

Each line integrated **its own** X0 through **its own** epoch chain. That is
arithmetically correct per channel — and therefore free to disagree between
channels. Fed two channels the same wire stream, but one of them misses a
single 4096-sample datagram:

```
chunk 2 :  ch1 X =  8.191 ms   ch2 X =  0.000 ms   diff = 8.191 ms
chunk 3 :  ch1 X = 12.287 ms   ch2 X =  8.191 ms   diff = 4.096 ms
chunk 19:  ch1 X = 77.823 ms   ch2 X = 73.727 ms   diff = 4.096 ms
                                  PERMANENT — never heals
```

The user's run carried **16.4 ms** of the same mechanism (≈82,000 mirror
samples). Any window narrower than the offset does not contain the lagging
trace at all — `cov=0`, `xdraw='-'`, one trace on screen.

## Why my earlier R753b revert was wrong

R753b removed `chunkX0 = wireStartIndex * dx + tSkew` because a self-test said
the accumulator did not drift. **That test asked a one-channel question and
could never fail:** with a contiguous stream, `expectedX0 + gap*dx` is exactly
`wireStart*dx`. It proved the arithmetic was faithful *for one channel*, not
that two channels agreed. The test is now replaced by one that needs **two**
streams and a gap on one of them.

Line 1165 still computes the correct absolute form and line 1256 overwrites
it; the new axis makes the absolute form the real one.

## The fix

`OcsFFT.Core/Signals/SharedTimeAxis.cs` — one axis, one anchor list:

```
X = SecondsAt(device index)      // pure function
```

* **`Seed(firstIndex, dx)`** — the run's anchor.
* **`Break(atIndex, dx)`** — a rate change. The new segment is anchored on the
  axis' **own** value at that index, so a break is continuous **by
  construction** and cannot smuggle in an offset.
* **`SecondsAt(index)`** — THE X of every line. Two lines reading the same
  index get bit-identical X because there is no per-line state to diverge.
* **`ApplyUserOffset`** — the deskew knob rides **after** the axis and can
  never move the shared mapping.
* **`Break` never throws** from the feed path: at the 4096-break cap it keeps
  the last segment and returns `false`. A throw reachable from acquisition
  would kill the run.

`NativeScopeChart.MirrorXLocked` — the **single** place X is produced — now
reads the axis first. Every reader (drawn window, tiles, X-Y, overview,
measurement) is fixed at once without touching its arithmetic. The per-line
epoch chain remains only as the fallback for a static/borrowed capture, which
a live multi-channel run never takes.

`BeginFixedFifoStream` resets the axis, so a new run starts a new timeline
instead of inheriting the last one's anchors.

## Proof

Eight assertions in `SelfTestCases.cs`. The first two are the ones that
matter, and **both are red against the old law**:

1. With no loss the old law *happens* to agree — proving a one-channel test
   could never catch this.
2. With one lost datagram the old law holds a permanent >4 ms offset —
   the reproduced defect.
3. Two channels on the shared axis get **bit-identical** X.
4. A lagging channel stays on the true instant of the samples it does have.
5. A rate change is continuous across the break.
6. The new rate applies to every channel at once.
7. The deskew knob cannot move the shared mapping.
8. `LiveSecondsPerSample` reports the live segment.

Every assertion was simulated against the real algorithms before being
committed.

## What this does NOT fix

Round 1 changes **where X comes from**, not **how much data arrives**. If the
drain still pulls uneven counts, the traces now agree in time while one has
holes — honest, but still holes. That is Round 2's job (bounded buffer, drop
oldest, counted), and Round 3 (disk) is what makes "no limit on total
duration" real. Rounds 2–4 ride on this axis.
