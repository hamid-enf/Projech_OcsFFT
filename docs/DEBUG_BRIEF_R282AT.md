# DEBUG BRIEF — R282at: THE DRAIN-OFF-UI ROUND (part 2 of the >1 MS/s charter)

## The verdict that opened this round (three benches, all with numbers)

R282ar (his 317-line bench) proved the wall is NOT GC (gen2 median 0.0/s)
and NOT the stuck mode (dead in R282ap): the drain is throughput-bound ON
THE UI THREAD. His own rate sweep (the 579-line session, 19:28-19:37)
now draws the wall as a curve:

| run | fps | tick med | drain dms95 | pull/cap per ch | debt max |
|---|---|---|---|---|---|
| 2ch/10k | 36-40 | 2 ms | 1-2 ms | 10k/s (100%) | ~0 |
| 2ch/100k | 35-38 | 11-18 ms | 10-19 ms | 92-101k/s | 0.1M (transient) |
| 2ch/1M | 18-21 | 96-133 ms | 101-133 ms | 680-930k/s | **15.1M / 74.8M (15-75 s of lag)** |

The arithmetic (the census's own tick/dms split): the per-sample pipeline
costs the SAME per sample at every rate — what scales is the rate. At
2ch/1M the arrival is 2.0 M samples/s against a single-thread pipeline
ceiling of ~3.9k samples/ms closed / ~3.12k with the FFT pane open
(agent F-09's own measure: a 51-64% DUTY on one thread) — the drain
eats the whole tick, the render gets the leftovers (fps 18-21), and the
deficit compounds into the never-repaid debt. The 4-minute 1M/10ms run
also shows drop up to 101.7 kS/s (the in-transit wire loss of R282am)
and 149.6M samples staged undrained at stop.

THE CHARTER (R282ar's pin, evolved by F-09): the per-sample pipeline
LEAVES the UI thread (the architecture's D1 — the GNU Radio dataflow /
SciChart FIFO law: every block on its own thread, the UI renders at its
own cadence). The UI keeps: the render cadence, the sliders (a
structural snapshot at run start), and the census (a structural
snapshot of the counters). Acceptance baseline: the census's new duty
field (dms/etk — box is NOT duty), tick back to ~16-20 ms at 2ch/1M
with the pane open, pull >= 900k/ch sustained, the debt REPAYING after
the pane closes, fps >= 50.

## THE STANDING ORDERS (the same law as the R282as brief)

- **READ-ONLY. REPORT-ONLY.** You change NO file, you run NO build. Your
  whole output is the report.
- **No phantom code.** Cite every claim as `file:line` from THIS
  repository (`/home/user/Projech_OcsFFT`, branch
  `arena/01a0aa09-projech-ocsfft`). If a line number moves, cite the
  token. A finding without a citation does not exist. (The R282as wave
  produced one invented snippet — `sessionChannelBytes`/`PendingFrame`
  exist nowhere here; the real frame type is `DeviceFrame` in
  Core/Devices. That report was discarded.)
- Numbers over theory. If you claim a race, name the two threads, the
  exact field, and the interleaving. If you claim a cost, count the
  bytes/iterations.
- Your reader is the engineer who will move the drain OFF the UI thread
  next week. Design-blocking findings (P0) beat style notes (P3).

## The code map (all line numbers from HEAD 422f1ca)

- `App/Views/OscilloscopeWindow.xaml.cs` — OnStreamTick :5272 (the
  dispatcher timer: the drain rotation + the render, ONE thread);
  the drain passes (fair PASS 1 :5592+, the box-gated PASS 2 :5724+);
  ProcessAcquiredChunk :6543 (decimate -> front end -> acquire mode ->
  recorder :6607 -> measurements :6700 -> deep buffer -> tap :6624 ->
  the mirror feed :6670+); the transform/render split (RenderRollingLiveView
  :6769, pull-owned); LiveBacklog :7810 (enumerates _runDeviceTaps and
  _runPumpStages — Lists the UI can mutate mid-enumeration);
  AttachPump :4858 / DetachPump :4880 / StopRunDevice :4921; Stop :5237;
  Single's auto-stop :5977 (calls Stop() ITSELF — a self-join if the
  drain moves off-UI); the recorder branch + FinalizeRecording :7782
  (ConfigHint.Text is written on the drain path today);
  SetRecordWindow knob :1374 (mid-run, feeds _measurements :1391);
  the XY/persist rings :8570/:8607; ReanchorStream callers :1045/:8040;
  EnsureRollingRetention -> growth :6855/:752; the census counter reads.
- `Charting/Views/SimpleLineChart.xaml.cs` — the mirror: MirrorAppend
  :2892, RenderStreamWindow :507, ReanchorStream :343,
  GrowStreamMirrorCapacity :953, PruneEpochs :2844, BeginStream :302,
  MirrorMaxCapacity = 4M :1952. ALL currently UI-thread-only.
- `App/Services/ScopeTapHub.cs` — the tap (already lock-guarded, the
  R282as SetStreamRate law) — the model for a thread-safe publisher.
- `App/Services/StreamPump.cs` — the staging pump (its own thread since
  R251m; the lock-ordering precedent at :38-41).
- `Core/Capture/DeepRecorder.cs` — Append/Close (single-thread today).
- `Core/Signals/RunningMeasurements.cs` — Add/SetRecordWindow (not
  thread-safe; the census reads its outputs).

## AGENT 1 — THE DRAIN'S INVENTORY (the ownership census)

Walk the drain path tick by tick and classify EVERY field it touches:
**drain-owned** (can move to the worker wholesale), **UI-owned** (the
drain must not touch it — name the marshal/snapshot), **shared** (needs
a gate or an immutable snapshot — name WHICH and the cost). Include:
the _drain* family, _chanPulledTotal, the per-channel state
(_avgers/_envelopes/_decimators/_chanCfg/_acqStats/_tickMeas/_trendRing/
_deepBuffer), the math pending queues (_mathPend*), _acqRateHz/_tapRateHz,
the FPS/readout counters, and every UI dependency on the path
(ConfigHint.Text, StatusText, any Control/DependencyProperty). For each
shared field, say who else touches it and from which thread TODAY.
Deliverable: the ownership table + the P0 list (whatever blocks the
move).

## AGENT 2 — THE MIRROR'S CONCURRENCY (the chart under a second writer)

The drain will write the mirror from a worker thread. Map EVERY reader
and writer of the mirror state (_mirrorY/_mirrorHead/_mirrorCount/
_mirrorCapTarget/_gridFifoCap, the epoch list, the cursor, the render
window), with file:line. Then design the gate set: the per-line lock
law (per-line, never held over a whole render iteration or a 4M copy),
the lock ORDERING against the existing pump/tap gates (the
StreamPump.cs:38-41 precedent — no nesting inversions), what
GrowStreamMirrorCapacity/ReanchorStream/PruneEpochs must take and what
they may NOT hold, and how the render takes a consistent snapshot
(epoch indices vs PruneEpochs' RemoveAt(0) — the R282as wave's finding:
ep=32/32 is real). Count the gate's cost on the render path (the
per-line critical section must be O(published points), not O(capacity)).

## AGENT 3 — THE LIFECYCLE (start/stop/join/marshal)

The drain thread's whole life: who starts it (both run paths), the
generation counter, the bounded join (~200 ms budget, then self-retire —
never block the UI), the ordering against DetachPump/StopRunDevice, and
the stop-path marshals (FinalizeRecording's ConfigHint, the census
finals, the single's auto-stop :5977 which today calls Stop() from
inside the tick — a self-join after the move). Also: SetRecordWindow
mid-run (:1374), LiveBacklog's enumeration (:7810 — snapshot or gate?),
the XY/persist rings' AddRange/RemoveHead (:8570/:8607), and the census
counter reads (one structural snapshot under one gate, or per-field
volatiles — recommend with costs). Deliverable: the join/marshal
protocol, P0 risks (deadlock/inversion), and the stop-path test matrix.

## The report format (the R282as convention)

Verdict lines `F-xx [P0..P3] file:line — the finding, the numbers, the
minimal fix direction`. End with your TOP-3 design-blockers. Do not
propose code rewrites — the design is ours; your facts are the input.
