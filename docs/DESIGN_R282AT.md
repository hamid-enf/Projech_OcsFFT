# DESIGN R282at — THE DRAIN-OFF-UI ROUND (D1, the >1 MS/s charter's architecture round)

Evidence base: the three parallel agents' reports (Agent_reports, his
65f4430) + the on-code verification pass (every load-bearing claim
re-derived at HEAD 65f4430; the spot-checks: the etk clamp OW:5402, the
plain bools OW:195/196/322 vs the volatile :299, the chart's own
admission SLC:44-49, the pump's never-nested law StreamPump:42, the
math line's series appends OW:6024/:6036 + SLC:748, the _recOpenBuf
null-then-Length pair RM:846/:851, the LiveBacklog foreach OW:7981/:7989,
the in-tick Stop OW:6094, the mid-run swaps OW:1704/:1711).

## THE CORRECTED ACCEPTANCE (the reports' two amendments, verified)

- **Duty = dms × tk / 1000, from one coherent snapshot.** etk= is a
  clamped constant (OW:5402, `> 3.0 × TickIntervalMs` → 48 ms): 379/379
  census lines of the 579-line bench read etk=48, dms95 > etk in 225/379
  (median ratio 2.02, max 7.83). etk stays in the census AS THE CLAMP'S
  OWN EVIDENCE, never a denominator. The measured duty at the 1M rungs:
  **0.49-0.74 of one thread** (2ch/1000k: 1ms med 0.52, 2ms 0.51,
  20ms 0.60, 5ms 0.74; max 2.78 = seconds the drain overran the whole
  second); at 100k: 0.06-0.15; at 10k: 0.01. THE TARGET: the WORKER's
  duty <= ~0.6 sustained at 2ch/1M with the pane open (one worker
  thread has ~2x the headroom of the 0.5-0.6 tax), while the UI tick
  returns to ~16-20 ms, pull >= 900k/ch sustained, the debt REPAYING
  after the pane closes, fps >= 50.
- **The box is inert on lockstep runs** (boxs=0/yld=0 in 379/379; the
  budget, not the box, bounds the 1M drain — the two-pass structure +
  the R282ag lockstep exemption are why the duty is a duty). The census
  gains `duty=`; the box stays as the anti-oscillator it is.

## THE ARCHITECTURE (D1 — the GNU Radio / SciChart-FIFO law)

Four threads, one flow: NETWORK (UDP receive, existing) → PUMP (staging,
existing, own thread since R251m) → **DRAIN WORKER (NEW — pull,
ProcessAcquiredChunk, the publishes)** → UI (render at its own cadence,
knobs, census read, marshals). The tap already arbitrates three threads
(pump network trigger); the mirror gate adds the fourth leg.

## THE EIGHT LAWS

1. **THE GENERATION IS THE GUARANTEE; THE JOIN IS AN OPTIMIZATION.**
   One `volatile int _drainGeneration` (++ at every rolling start and
   as Stop()'s FIRST statement — the _deepGeneration OW:519 /
   _triggerGeneration OW:300 precedents, the StreamPump recipe
   :486/:524 for the thread). The worker checks it (a) as the loop
   condition, (b) before every pull, (c) before EVERY publish (mirror
   feed, measurements, deep buffer, tap, recorder, math). A
   stale-generation chunk is DROPPED AT THE FEED (agent 3's F-03: a
   late chunk must never reset the new run's mirror grid — MirrorAppend
   SLC:2906 restarts the ring when !gridUniform). The join lives in
   TeardownDevice (the background chain, OW:5088+), NEVER on the UI
   path, NEVER after DetachPump (the pump join already costs 2000 ms
   there).
2. **SNAPSHOT-IN (the _sdivIndex law, generalized — agents 1 F-01/F-21/
   F-31).** One immutable tick-head snapshot of every knob the drain
   reads: the sliders' doubles (vdiv/position/xpos/skew — read today
   per slice at OW:1171-1172/6722/6727), the mode, the window, the
   visibility bits, plus the run-frozen trio (_decimFactor/
   _activeSampleRate/_pointsPerTick). UI refreshes knob doubles via
   volatile fields; the worker applies them at the tick head — a mode
   flip and its two rate halves (OW:6616-6618/6717) agree within a
   tick. WPF DependencyObjects are NEVER touched off the UI thread.
3. **THE MIRROR GATE LAW (agent 2 §3).** Per-instance, per-line leaf
   gates (`object[LineCount]`, never static — ~15 windows host the
   chart; only ScopeChart gets the second writer). Writer hold
   O(published points) (one slice <= 4096 ≈ 3-10 µs); the render takes
   a consistent SNAPSHOT under the gate (scalars + the epoch list copy
   <= 1.5 KB + the window's samples) and folds OUTSIDE (~0.1-0.3 ms
   hold ≈ 2% of a 16 ms tick; fold-under-gate would cost ~76 ms —
   rejected with the arithmetic). Never a gate over a SciChart call,
   a whole render iteration, or the 4M copy. PruneEpochs is
   caller-holds-gate (the writer only). The render NEVER indexes the
   live epoch list (ep=32/32 is real).
4. **GROW/REANCHOR FENCE TO THE SINGLE WRITER (agent 2 F-04/F-06).**
   GrowStreamMirrorCapacity: the UI posts the ask (the pump's
   growth-notice pattern), the WORKER executes the O(held) seam copy at
   a chunk boundary, the gate holds only the O(1) swap; with no worker
   running the UI grows under the gate directly. ReanchorStream: the
   O(<=64) X0 mutation under the gate; the series rebuild rides the
   next pull's rewrite (it is redundant today). BeginStream/EndStream/
   Clear* are lifecycle resets ordered by the generation (before the
   first feed / after the join).
5. **THE CENSUS STRUCTURAL SNAPSHOT (agents 1 F-18 / 3 F-05/F-15).**
   The worker publishes ONE double-buffered block per tick (~24 words:
   pulled totals, drainMs sums/max, cap sum, yields, box, tick count,
   stuck, mathLastEnd, the anchor pair); the census/heal/ledger/Single
   read one pointer. Per-field volatiles are rejected (no cross-field
   coherence — the pull= delta and the second-boundary sums stay racy).
   The per-second accounting belongs to the accumulator's thread; the
   census reads, never resets, the worker's block. duty= rides this
   snapshot. The heal (RebuildStreamFromMirror, ~2 MB/event, 35% of the
   bench's seconds) STAYS UI and becomes a queued request.
6. **THE MARSHAL LIST (agents 1 F-13 / 3 F-07).** The worker never
   touches: ConfigHint.Text, StatusText/_cells/RecordButton (via
   UpdateStatus), SetRecordWindow, any chart call beyond the gated
   mirror feed, any UI-owned List/Dictionary. All marshals use the
   file's own shape: Dispatcher.BeginInvoke + generation check (the
   DeepMeasure/TeardownDevice precedents).
7. **OWNERSHIP (agent 1's census, the binding table).** Drain-owned
   wholesale (zero gate): _drainSlice/_drainPartial, the tick/budget
   clocks, _tickMeas, _decimators, _tapRateHz, the displayStride cache,
   the worker's FORKED transform scratch (F-20 — the UI keeps its own;
   DrawZoom was the one live sharer). UI-owned: everything in law 6,
   the render window/nav/cursor, the series, SetLineVisible, the
   XY/persist RENDER side. Shared -> gate or snapshot, per finding:
   _chanPulledTotal (single-writer + snapshot), _measurements (one
   gate; the window becomes a published int applied at a slice
   boundary — the _recOpenBuf null-then-Length pair RM:846/851 dies
   with it), _recorder (drain-owned for the run + DeepRecorder's own
   lock + marshalled finalize — the header-vs-payload corruption
   window DR:125-136 closes), _xyRings/_persistRings (per-ring gate;
   Ensure* to the worker; never held across XyFrame/map calls),
   _deepBuffer (one ring gate covering AddRange, the four readers, and
   the knob's swap), _acqStats/_trendRing (small gate or census
   shadow), the math queues (generation bump on math-off; the worker
   nulls at the tick boundary — zero hot lock, agent 1 F-09's
   preferred shape), FpsMeter (one lock; holds are ns), _sources/
   _runDeviceTaps/_runPumpStages (FROZEN ARRAYS published by reference
   at attach/detach — LiveBacklog's foreach and the census drops read
   the frozen copy), _avgers/_envelopes/_chanCfg (tick-boundary apply:
   the UI's mid-run swaps become published requests the worker applies
   between slices — the fresh-object law OW:1704/1711 survives, the
   race does not), _running/_triggerMode/_singleShot/
   _singleRollingPending (volatile — free, agent 1 F-14).
8. **THE LIFECYCLE ORDER (agent 3's protocol).** START: freeze inputs →
   publish the frozen arrays → BeginStream → spawn the worker (the
   triggered path NEVER inherits it — _streamTimer.Stop() OW:3007 is
   the seam where the drain retires first). STOP: bump the generation +
   signal (no wait) → the worker retires at its next slice boundary →
   RunStopped → DetachPump → tap accounting/clear → EndStream →
   FinalizeRecording → UpdateStatus → TeardownDevice (background: join
   the drain, then the device, the settle, the finals). The Single's
   auto-stop (OW:6090-6095) becomes: the worker publishes the pulled
   total in the snapshot, the UI's own half performs Stop — never
   Stop() from inside the drain. Lock law: every gate is a LEAF, taken
   alone, in the worker's fixed order staging → recorder → tap →
   mirror → ungated tail; no nesting, no inversions (StreamPump:40-43).

## THE TWO-PART PLAN (the standard decomposition — each part ships green)

**PART A (the hardening round — UI-thread-correct TODAY, every piece
exercised single-threaded, outputs bit-identical except the census's
new duty= field):**
A1. The volatiles (law 7's free list) + the frozen arrays for
    _sources/_runDeviceTaps/_runPumpStages + LiveBacklog/census reads
    on the frozen copies.
A2. The per-line mirror gates + the render's snapshot-copy + the epoch
    list copy + PruneEpochs caller-holds-gate + the Interlocked
    counters (appendCount/_dataSerial/_renderFifoRetarget).
A3. The math line (5) rides the MIRROR LAW (FeedStreamMirror +
    RenderStreamWindow — the R282y law the channels already ride; the
    anchored grid is the wire-clock feed's job). This removes the last
    chart-series write from the drain path (agent 2's largest finding,
    F-02).
A4. Grow/Reanchor: the ask-posting shape + the O(1) gated swap (the
    worker-side execution arm arrives with part B; until then the UI
    executes its own asks under the gate — the law's letter holds).
A5. The census structural snapshot + duty= (dms×tk/1000, etk kept as
    clamp evidence) + the heal-as-request.
A6. The seams: SetRecordWindow → published window int applied at the
    slice boundary; the Single auto-stop → flag + the UI's half
    performs Stop; the recorder → DeepRecorder's own lock + marshalled
    finalize + ConfigHint marshal; _measurements' gate; FpsMeter's
    lock; the mid-run swaps (_avgers/_envelopes/_chanCfg/_deepBuffer)
    → published-request apply at the slice boundary (the ring gate for
    the deep buffer's four readers); the transform-scratch fork.
**PART B (the thread round):** the worker + the generation + the join
in TeardownDevice + the teardown reorder + the frozen-inputs snapshot
struct wired to the worker + the acceptance bench (the 17-row stop-
path matrix + the 10-minute 2ch/1M soak with the pane open).

## THE STOP-PATH TEST MATRIX (agent 3's 17 rows, binding for part B)

Run/Stop; rolling Single auto-stop (no self-join, the frozen window =
the census's pull=); Single armed on the first tick; Stop→Run /
Run→Run (BeginStream after the retiree's last feed, ep back to 1);
Single-while-running + RestartAfterTeardown (a queued start can never
stack a second worker); _rearmTimer; mode switch (the triggered task
never shares the live objects); OnClear; OnOpenCapture; window close
(retire before FinalizeRecording — the post-close Append corrupts the
.enfcap header); record start/stop (no Append concurrent with Close;
the ceiling failure marshals both); s/div mid-run (no NRE from the
record window's double read; the mirror grow never under a drain
gate); display-mode switch mid-run; channel show/hide (no second
scratch writer); AUTO re-arm (the sweep's direct Generate cannot race
a live worker); census seconds spanning a stop (no ghost tick, no
double-counted delta); Grow/Reanchor mid-run (never while the worker
is inside MirrorAppend).

## VERIFIED CLEAN (do not re-hunt — the agents' own list, accepted)

The tap (per-channel gates, the immutable header swap — the model);
StreamPump's thread lifecycle and lock order; DeviceStreamSource's
gated counters; Log (worker-legal, an open/append/close per line);
the existing task-side marshals (TriggerLoopTail, the display-
coalescing gate, RestartAfterTeardown, DeepMeasure) — the patterns to
copy; the triggered path's stop bookkeeping; _sdivIndex (the snapshot
precedent); _profile read-only; StreamDrain statics pure. The Phantom
rule stands: any agent code that does not exist at a cited file:line
is discarded (one already was in the R282as wave).

## PART A LANDED (the chart surgery — commit pair on this branch)

The four surgical laws, as built (every pin evolved in the same round —
static 199/199, mirrors 8/8 + 16/16 + 5/5 + 6/6 + 4/4 + 8/8 + 10/10):

**A2 — the mirror gate law.** Per-instance, per-line LEAF gates
(`_mirrorGates[LineCount]`, ctor-initialized — never static; fifteen-odd
windows host this chart). The writer (FeedStreamMirror → MirrorAppend →
MirrorAppendLocked) holds a line's gate for one slice's append; the render
(RenderStreamWindow) takes ONE consistent SNAPSHOT under the same gate —
the scalars, the epoch table DEEP-copied into a per-line MirrorView pool
(Reanchor mutates the live epochs' X0 under the gate, so references are
not enough), and the window's own samples as a linear view of the ring
(two memcpys, the growth law's own seam) — then folds OUTSIDE. The
per-epoch fold ranges are precomputed under the gate with the same clamps
the fold applies, so the copy touches exactly what the fold reads. Never
a gate over a SciChart call: Clear/Append stay outside. The heal
(RebuildStreamFromMirror) and Reanchor take the full-span snapshot the
same way (TrySnapshotMirrorAll). PruneEpochs is CALLER-HOLDS-GATE. The
counters (_appendCount, _dataSerial, the Takes) are Interlocked;
_renderFifoRetarget is int[] + Volatile. The snapshot view is grow-only,
one per line, shared by render/heal/reanchor (all UI — never concurrent
with each other).

**A3 — the math line rides the mirror law (F-02, the largest finding).**
Line 5 feeds the mirror ONLY (FeedStreamMirror(5, mathView, mathRate,
MathXPosSeconds(), mathAnchor) — the anchor IS the wire index; BUG-016's
law carried by the parameter) and the render tick rewrites its window
beside the channels (RenderStreamWindow(5, spanWidth, ...) — it folds the
min/max pairs itself, per epoch, holes honest). The anchored append pair
(AppendStreamAnchored/AppendStreamEnvelopeAnchored) retires, and the
envelope decimator goes WHOLE: StreamEnvelope.cs deleted, DisplayStride
retired (transitively dead), the R251e/R251f self-test blocks retired
with a note — the dead-code census's own verdict (mirror_r282w P Stride,
mirror_r282v T DisplayStride), not a manual sweep. The render-density law
lives in RenderStreamWindow's fold; the anchor law lives in
FeedStreamMirror's wireStartIndex.

**A4 — the grow ask.** GrowStreamMirrorCapacity posts the ASK
(_mirrorCapTarget, Volatile) and ApplyMirrorGrowAsks executes: the
O(held) seam copy runs OUTSIDE the gate (the executor is the ring's
single writer), the gate holds only the O(1) swap with an under-gate
re-check. Reanchor's O(<= MirrorEpochCap) X0 mutation rides the gate;
the series rebuild is the snapshot's own walk outside.

**A5 — the census structural snapshot (law 5).** The drain rotates ITS
OWN second at the tick head (the completed second's meters move to the
done-registers; the live meters start clean) and publishes ONE immutable
double-buffered block per tick (DrainStats: the pulled-totals CLONE +
dms/etk/tmax/rmax/smax/cap/yld/boxs + the second's own length). The
census grabs one pointer and READS, never resets — pull=/heal gate/
lock=/lead= read the block's totals (LockstepSpread/Leader take the
totals array), dms=/duty=/tk=/yld=/boxs=/cap= print the completed second
(duty= = the block's own max×count/1000, one coherent second). The heal
becomes a QUEUED REQUEST: the census detects sickness and queues
(_healRequests), the render tick performs the rebuild — the ~2 MB/event
walk never runs inside the census's second. NOTE the metric semantics:
the per-second meters are now the drain's OWN second (± a tick of
boundary), not the census's interval — same magnitude, honest window.

**A6 — the seams, in their final shapes.** The transform-scratch fork
(F-20: TransformDrain + the one Transform body over either pool — DrawZoom
and the display paths never read the buffer the drain writes). The
recorder's ceiling failure: the drain disarms NOW (the recorder is
drain-owned for the run) and marshals the UI half (FinalizeRecordingCore)
via the file's own BeginInvoke shape — the captured recorder is the
guard. The math-fail streak marshals ClearLine + the text. The
record-window knob PUBLISHES; the tick head applies every channel
together. The acquisition geometry (averager/envelope fresh objects) and
the deep-memory rings publish as asks and are adopted at the tick head
(the fresh-object law survives, the race does not); with the drain
stopped the UI adopts its own ask directly. DeepRing gets its own leaf
gate over the whole ring (AddRange/Add vs Count/indexer/CopyTail/
CopyHead/ToArray/RemoveHead/Clear — law 7; the class also backs
_xyRings and _persistRings).

**His build's verdict (the compiler is the judge).** The first build of
part A caught CS0136 x3 in RenderStreamWindow — `pool`/`gLo`/`snap` were
declared BOTH inside the lock block AND after it at method scope (C#
forbids the nested-block name even when the method-level declaration
comes later in the text). The fix is the hoist shape: the snapshot
locals are declared ONCE at method scope before the gate and only
ASSIGNED inside it — one declaration per name, definite assignment by
the early-return structure. The twenty MC3074 XAML errors were the
cascade (Charting failed -> the namespace unresolved in every window).
Lesson repeated: the eye-audit is not the compiler; his build is the
acceptance gate.

**Bit-identity.** Data outputs are bit-identical by construction: the
fold reads the same clamped ranges over the same ring contents (the
snapshot is taken under the writer's gate); Reanchor = move-then-snapshot
(the old snapshot-then-move sum, one shape); the census prints the same
fields over its own (now self-rotated) second. The visible differences
are the census's own accounting window and the ≤1-frame deferrals the
design itself ordered (the heal queue, the tick-head adoptions, the
recorder's UI-half marshal).

**Pin evolutions (this round is the completing round for each):** R232
(the fork), R235 (the ordering law re-homed on ProcessAcquiredChunk — the
old slice rode OnStreamTick's incidental topology and the new
PublishDrainStats exposed it), R236 (the sinc fold's declaration moved
inside the gated snapshot), R251c/R254a/R253c (the mirror-law carriers +
Interlocked), R251s/R282ag (the totals-param + the block's census
tokens), R255b/R268/R272 (the anchor's new carrier; the own-counter BAN
survives), R270/R278 (the flow-census tokens retired with the block; the
slice law's product carrier pinned), R275 (the tick-head apply), R282h
(Interlocked.Read), R282ak (cap= over the block's own second),
R282s/R282t (the snapshot walk + the block's totals + the queue),
A8/mirror_r282y D1 (the retirement, whole-repo liveness — the D1 lesson
stands verbatim). Static #199 pins the whole surgery; the corpus count
pins moved 286→285 cs with the file's deletion.

B's base is ready: the worker inherits the leaf gates, the snapshot
contract, the block, the ask shapes, and the marshal list.

## PART A's FIRST LIVE VERDICT (his 677-line post-surgery bench, 0519027)

«در کل رو به بهبود» — and the census proves it (393 lines, six runs,
2ch at 25k/100k/1M, the whole timebase ladder swept mid-run):

| metric @ the verdict config (2ch/1M/10ms, n=41) | 491-line bench | 677-line bench |
|---|---|---|
| pull med /ch | 699k | **959k** |
| lag max | 41.4 s | **4.3 s** |
| overflow drop max | 35 S/s | **0** |
| duty max | 1.12 | **0.66** |
| fps med | 29 | 30 |

The whole 1M family (n=282 across the ladder): fps med 29, duty med
0.45 max 0.96, gen2 max 1/s, yld=0 boxs=0 lock=0 in EVERY line, heal
total 5. 100k: fps med 44-48 at duty 0.08. The first-census race is
visible and honest: each run's t=1s line reads the empty block (etk=0,
tk=0) because the census's second races the drain's first rotation —
exactly the A5 accounting-window note; every settled second reads 48.

**The wall, named by the same bench:** 2ch/1M/2ms (n=103) holds pull
med 621k against the 2M arrival — debt at +0.95M/s, lag to 86.6s, duty
med 0.46, dms max 958ms. That is the UI-thread drain ceiling at the
narrow-window config, arithmetic on the line — part B's charter config,
now pinned (M9's wall assertion).

**THE FEEE ANATOMY (the crash his report caught).** The session died at
00:51:27.462+: three rapid timebase knob turns (500µs -> 1ms -> 2ms/div
inside 213 ms — each a render-FIFO retarget + an axis-range churn) on a
HEALTHY 2ch/100k run (the last census: fps 45, duty 0.10, fmax 89 ms),
then a 70-second hole and the restart. The debugger's frame landed in
SetPointMarkers' Chart.Annotations.Add (a TextAnnotation creation — the
busiest WPF/SciChart allocator on that path); the Mscorlib
CollectionDebugView evaluation that "timed out and needed to be aborted
in an unsafe way" was a func-eval INTO AN ALREADY-DEAD runtime — a
symptom, not a cause (VS's own warning names the post-crash corruption
risk of the abort). This is the R282an signature's SECOND occurrence
(his first: a timebase change past 50 ms/div, zero managed trace, the
FEEE MDA that only fires under a debugger). The corruption surface
candidates remain outside the managed code: SciChart VisualXccelerator
D3D11 (the only always-on native code) under rapid axis-range/FIFO
churn, and/or the debugger itself. Part A carries zero unsafe surface
(no P/Invoke, no marshaling — locks, Interlocked, Array.Copy only), and
SetPointMarkers is caller-throttled with a bounded, self-replacing
family. The finding and the anatomy are PINNED (M9); the cause is NOT
claimed. The hunt belongs to the native-render round; until then, the
practical advice for crash hunts: disable Tools->Options "Enable
property evaluation" (the func-eval abort corruption) and expect the
MDA only under the debugger.

The preservation convention, a FOURTH time: the 491-line verdict bench
preserved at docs/logs/bench-2026-10-06-r282at-491lines-verdict.log,
M8 repointed to it, M9 owns the live 677-line bench (the post-surgery
verdict + the FEEE anatomy). Static #198 evolved with both.

## PART B LANDED (the thread round — the worker, the generation, the join)

The drain moved off the UI thread, exactly per the eight laws. The
shape, as built (static #200 + mirror M10 pin every line of it):

**The split.** `RunDrainTick(myGen)` owns the WHOLE drain body verbatim
(the elapsed law, the second rotation, the registration + fair/round
passes, the math line, the pull anchor, the census publish);
`OnStreamTick` keeps the UI half (the frozen-inputs refresh, the live
rewrite, the single's PERFORM, the mode views, the cursors, the readout
throttle + its own census second). The worker is a dedicated background
thread at AboveNormal priority, cadence-clocked (absolute `next +=
interval`, a late tick re-anchors and never bursts a catch-up train),
generation-gated at the head, EVERY slice loop, the math block, and the
publish — a retired worker drops its in-flight chunk and leaves within
one slice.

**The lifecycle (law 8).** START: freeze + publish the inputs ->
BeginStream (already ordered) -> spawn. STOP: the generation bump is
Stop's FIRST statement (never a wait); the join lives in TeardownDevice
on the background chain, BEFORE the trigger wait and BEFORE device.Stop
(never after DetachPump); the close path (OnWindowClosed) retires
BEFORE FinalizeRecording (the .enfcap row); a queued start can never
stack a second worker — the new worker joins the RETIREE at its loop
head (bounded by one tick), and StartTriggered bumps the generation
too (the never-inherits seam, belt and braces). The UI thread NEVER
joins the drain.

**The inputs (law 2).** One immutable `DrainInputs` snapshot — the
per-channel V/div + position sliders, the X offsets (skew + X
position), the show toggles, the math line's own scale, the XY pair,
and the display mode (a WPF combo read the drain used to make four
times a tick) — published at run start and each UI tick head; the
worker takes ONE reference read per tick. `Transform` grew
vdiv/position parameters (the UI wrapper reads the sliders, the drain
wrapper reads the snapshot); `ProcessAcquiredChunk` reads the snapshot
for showCh, the X offset, the XY pair and the mode.

**The crossings (laws 5/7).** The live-pull anchor + the acquired rate
retire their plain fields (a torn double cross-thread) and ride the
census block (PullTimestamp/PullIntervalSeconds/AcqRateHz); the publish
gained a small gate (two publishers: the worker's tick + the UI's
run-start reset); rmax/smax LEFT the block — they are measured, rotated
and printed on the UI thread that owns them; AcquisitionStats took the
DeepRing-shaped leaf gate (worker Adds, UI readout reads); the
mirror-grow seam copy moved fully under the line gate AND the ask
execution moved to the WRITER's arm (the worker's tick head at its
chunk boundary; the knob executes only while no worker is live — the
A4 promise, landed).

### THE STOP-PATH MATRIX (agent 3's 17 rows, walked against the code)

| # | row | verdict |
|---|-----|---------|
| 1 | Run/Stop | CLEAN — Stop bumps the generation first (no wait); the worker retires within one slice; the teardown join precedes the device stop. |
| 2 | rolling Single auto-stop | CLEAN — the worker SIGNALS (`_singleAutoStopPending`), the UI tick performs Stop; no self-join exists (the drain never calls Stop). The frozen window = the block's last publish (pull=). |
| 3 | Single armed on the first tick | CLEAN — `_singleRollingPending` arms at start; the worker's tail checks the first channel's pulled total against the window every tick. |
| 4 | Stop->Run / Run->Run | CLEAN with a documented residual — BeginStream (UI) precedes the spawn; the retiree is dead before the new worker's first tick (the retiree join). Residual: a retiree's ALREADY-in-flight slice could land after BeginStream only if Stop->Run completes inside the slice's own ~1 ms (humanly unreachable; if it ever fired, the feed's epoch law places the stray slice as an honest epoch — real data, correct grid, no corruption). |
| 5 | Single-while-running + RestartAfterTeardown | CLEAN — every start path bumps the generation at spawn; the new worker joins the retiree first; RestartAfterTeardown only ever starts TRIGGERED (which bumps too). No stacking path exists. |
| 6 | _rearmTimer | CLEAN — the rearm lives entirely in the triggered half; the rolling worker never sees it. |
| 7 | mode switch | CLEAN — the switch funnels through Stop (retire) and StartTriggered bumps again (belt); the triggered task shares no live drain object. |
| 8 | OnClear | CLEAN — funnels through Stop. |
| 9 | OnOpenCapture | CLEAN — funnels through Stop. |
| 10 | window close | CLEAN — FOUND AND FIXED THIS ROUND: OnWindowClosed does not funnel through Stop; the retire bump now goes out BEFORE FinalizeRecording (the .enfcap header can never race an Append), and the teardown's join rides the existing 5 s bounded wait. |
| 11 | record start/stop | CLEAN — the record window is A6's published int applied at the slice boundary; DeepRecorder's own lock + the ceiling-failure marshal carry; the close-path retire (row 10) bounds the last Append. |
| 12 | s/div mid-run | CLEAN — the window is a render-side read (UI-only); the mirror grow posts an ASK (the worker executes it at its own chunk boundary, never under a drain-held gate; the seam copy is under the LINE gate, which the worker holds only for its own appends); the record window is the published int. |
| 13 | display-mode switch mid-run | CLEAN — the mode rides the frozen snapshot (<= one tick staleness); the worker branches on the snapshot's copy; the UI renders the switch immediately. |
| 14 | channel show/hide | CLEAN — the toggle rides the snapshot; the transform scratch pools are forked (F-20) — the worker's pool and the UI's are never the same arrays. |
| 15 | AUTO re-arm | CLEAN — AUTO runs only in the triggered mode (the worker already retired); AutoSweep's direct Generate is UI-thread. |
| 16 | census seconds spanning a stop | CLEAN — the retired worker stops publishing; the block freezes (the census's pulled delta goes 0 — no ghost tick, no double count); the UI's rmax/smax rotate on their own thread's second; the next run's reset publishes a clean block before the spawn. |
| 17 | Grow/Reanchor mid-run | CLEAN — the grow executes on the writer's own arm at its chunk boundary (never inside its own MirrorAppend) with the whole seam copy under the line gate as the belt; Reanchor's X0 mutation holds the same line gate an append would — serialized, never interleaved inside an append. |

### THE ACCEPTANCE BENCH (what the user's 10-minute run must show)

2ch/1M/10ms with the pane open, ~10 minutes: worker duty (tmax x tk /
1000) <= ~0.6, UI tick (tick=) ~16-20 ms, pull >= 900k/ch, the debt
repaid (lag bounded), fps >= 50; and the 2ms window that named the wall
(2ch/1M/2ms): pull med >= ~1.8M (the wall the UI-thread drain could
never pay — the worker's whole charter). The full 17-row matrix above
is the stop-path battery; the numbers are the verdict.

## PART B2 — the <200 ms/div back-shift (his a88bec5 bench, 196 lines)

His verdict: at time/div >= 200 ms the signal sits correctly in the
window; below it the signal shifts back — «نقطه شروعش می‌ره عقب». The
census's own xq= field (the axis right edge minus the live edge) names
the mechanism with numbers:

| rung | window | xq (his bench) | reading |
|------|--------|----------------|---------|
| 200 µs/div | 2 ms | -465..-16 ms | the window parked up to 232 window-widths back (through the freeze gaps) |
| 2 ms/div | 20 ms | -112..-2 ms | up to 5 window-widths back |
| 100 ms/div | 1 s | -179..0 ms | sub-division, borderline |
| 200 ms/div | 2 s | -132..-1 ms | the trail is THERE too — his "correct" boundary is where it drops under a division |
| 2 s/div | 20 s | -441..-8 ms | the R282aj label-stability floor's designed division steps (unchanged) |

The contrast that convicts: his pre-B 677-line bench closed to the edge
(xq max >= 0) in EVERY one of its 393 census lines — the same-thread
anchor and the steady DispatcherTimer closed the sub-tick lag to ~0 each
cycle. The worker round's measured interval + the publish phase park it
at -1..-16 ms permanently. (The rare huge POSITIVE maxes, +9904..+63676
ms, appear in BOTH benches — the unlock/zoom transition's one stale
frame, census noise, not the bug.)

**The mechanism.** The R282ah law computed
`right = latestX + 1/fs − (offset + max(0, lookahead − sincePull))` —
the window rides up to one full pull interval BEHIND the newest sample
(the axis "waits" for the wall clock to catch the next landing). At the
2 s windows that price is 1-2% — invisible; at the 20 ms window it is
the whole window. The time-driven motion was never wrong; only the
anchor point was.

**The fix (the flip).** `right = latestX + 1/fs − offset +
min(sincePull, lookahead)` — the axis ADVANCES from the pull with the
wall clock, capped at the next pull's expected landing. At the pull the
newest sample pins exactly AT the right edge; between pulls the strip
the axis leaves ahead is the honest pull latency — blank, because
nothing has landed there yet. The R282ah time-driven motion survives
(the «بریده بریده» fix is untouched — the axis velocity is the wall
clock, exactly as before), continuity across the pull is preserved by
arithmetic (pinned in M11a), and the newest data is NEVER hidden — the
standing law: every frame every trace alert on screen.

**The residual, named honestly.** At the smallest rungs (window < ~10
pull intervals) the blank strip is still a visible fraction of the
window — the pull quantum itself (16 ms of data lands per pull, no
render law can invent what has not landed). The standard next step is
the ADAPTIVE DRAIN CADENCE: the worker's tick interval scales down with
the window (the worker round makes this cheap — the same bench measures
the UI tick at 4.1 ms once the drain left it: the part-B dividend).

**The same bench's other findings (pinned as the next hunt's numbers,
not claimed fixed).** UI freezes of 2.0-10.2 s around the timebase knob
turns and at the 20 s window (fps 6-9, tick= up to 306 ms, rmax up to
306 ms, fmax up to 420 ms there); the readout throttle's cost riding
the 2M-point windows. The suspects: the knob-turn rebuild family and
the native-render territory the FEEE anatomy already owns (M9).

## PART B3 — the readout round + the crash #3 anatomy (his 0d6be72 bench, 64 lines)

His verdict after B2: the shift below 200 ms/div persists, and the app
crashed. The 64-line bench convicts the NEW driver and pins the third
FEEE death.

**The flip is verified live.** The small windows' xq maxima went
POSITIVE (+4 ms at 2 ms window, +16 ms at 20/200 ms) — arithmetically
impossible under the retired law (xq <= 1/fs). The anchor is fixed;
what remains is a different disease.

**The residual shift = the render gaps, and the readout is the fuel.**
The xq minima track fmax exactly (20 ms window: fmax 131 ms -> xq min
-113; 500 ms: fmax 34-59 -> min -43..-61; 5 s: fmax 168-231 -> min
-229..-442): whenever the UI thread stalls, the axis freezes while the
worker keeps pulling — the window parks back for the gap's whole
duration. And the census names the stall's biggest single component at
the big windows: **rmax 97-161 ms** (the readout throttle) with
**gen2=2/s** — because `MeterWindow` copied the visible window out of
the deep ring **3-4 times per 66 ms refresh** (the DMM + the stats
probe + one per stats row), each a fresh `new[vis]`: 12-16 MB per
refresh at vis 500k/ch ~= 200 MB/s of LOH churn. fps 11-21 at the 5 s
window is the arithmetic working itself out.

**The fix (values identical, cadence honest).** ONE memoized window per
channel per refresh — the stamp bumps at every refresh owner (the
throttled tick, a cursor move, a DMM channel change, a logged row), and
the DMM + the probe + the rows share the same array; the whole-window
gate's redundant second copy dies (Analyze is a pure single pass); and
the throttle ADAPTS to its own measured cost — next due =
max(66, 3 x the last read), capped at 2 s. A 150 ms readout waits
450 ms instead of firing again 66 ms later; a 5 ms readout keeps the
15 Hz cadence; user-driven cursor moves stay immediate (they bypass the
gate, as before). The user-facing contract is a bench DSO's own: the
meter's VALUES never change, only its refresh rate under load.

**The crash #3 anatomy (pinned, the cause NOT claimed).** The log ends
mid-run (t=43 s, 2ch/100k/500 ms, fps 41-50, tick 31-58 ms — healthy)
with NO stop, NO finals, NO exit marker: the process died. The third
FEEE-signature occurrence — and this one **13.2 s after the last
timebase knob turn**: NOT the rapid-churn signature of #1/#2 (R282an's
past-50ms/div change; M9's trio inside 213 ms). The trigger surface
widens to steady-state running. The last census carries xdrift=16 ms
(the channels' drawn ends 16 ms apart — a render-gap symptom, also at
t=34 s). The suspects, unchanged in kind: the only always-on native
code (SciChart VisualXccelerator D3D11) — now WITH a new named managed
aggravator that B3 removes (the 200 MB/s LOH storm: Gen2 pressure
fragments the heap the native renderer's managed wrappers live in). The
hunt stays with the native-render round; B3's dividend will show in the
next bench (gen2 -> ~0, rmax -> single digits at the 5 s window).

**The next bench's acceptance.** 2ch/100k at the 5 s window: rmax
single-digit ms, gen2 <= 1/s, fps >= 35, tick <= 40 ms; at the small
windows the xq minima bounded by fmax (the flip's honest blank) with
the maxima positive. The crash watch: any death's log tail goes to the
FEEE file — anatomy first, cause never guessed.

## PART B4 — the window law round (the three agents, his 710142f bench, 134 lines)

His verdict: below 200 ms/div nothing shows; at >= 200 ms/div the
signal shows "compressed". No crash this session (clean exit). The
three-agent audit (the R282as pattern — read-only, findings by
file:line, triaged):

**Agent 1 — the window geometry (the verdict: the B2 flip overshoots).**
The advance lets the viewport lead the data edge by up to one pull
interval (~17 ms measured): the blank strip = 17ms/W. At W=2 ms that is
89% of the window blank; at W=200 ms, 8.5%; at W=2 s, 0.85% — his exact
«below 200 ms/div nothing shows» boundary (where the blank drops under
a percent). The «compressed» at the big rungs is the CONSEQUENCE, not a
second bug: the small windows being blank forces the retreat to 2 s
windows, where a 50 Hz tone is inherently a dense band. THE FIX: the
advance is capped at W/8 — the honest blank never exceeds 12.5% of the
window, decaying with the rung; at the small windows the newest sample
pins AT the right edge (the pull quantum itself: nothing has landed
beyond it). The mid-rung smoothness (W >= 136 ms > 8 x L) is unchanged.

**Agent 2 — the fold's budget (the verdict: no decimation at all).**
RenderStreamWindow's grid is honest (per-epoch true Xs, the epsilon
law, the honest NaN holes — no compression mechanism there). But the
budget was `ScopeMaxPointsPerRender(1M) x span/W` — at every rung the
stride collapses to 1 and the series holds EVERY window sample as a
min/max pair: his census ser=209.6k pts/ch at the 1 s window (2.1M
samples/s of pair churn into SciChart), and the chart paid dmax up to
286 ms drawing them EVERY frame (fps 13-25; the gaps that park the
axis, xq min -319). THE FIX: the fold's bucket ceiling is the SCREEN's
own budget — 8192 buckets (16384 pts, >= 4 pairs/px at any width <=
2048). The R71 canon survives by construction (a min/max pair per
bucket — nothing hides between two points); the profile's
ScopeMaxPointsPerRender stays the ceiling for the static paths, never
the live fold's target. Expected: ser <= 16.4k pts/ch at any window, a
~13x cut in the series the GPU draws each frame.

**Agent 3 — the cadence/census (the verdict: pinned, not claimed).**
The xq minima track fmax (the axis parks for the whole render gap: the
draw cost is the gap's engine at the big windows — agent 2's fix cuts
it); the one-frame +17.6 s xq artifact at the 500 ms rung is the
series-rebuild class (the axis pinned against a momentarily-empty
drawn window — census noise, both benches' unlock transitions carry
it); the freeze family (2.0-15.3 s, several BEFORE any run) stays the
native/system territory the FEEE anatomy owns. The census gains
**adv=** — the advance's own max ms per second, the blank's honest
measure: the next bench verifies the cap by number (adv <= W/8, and
adv <= ~17 ms always).

**The adaptive drain cadence stays the declared next step** (the
pull quantum shrinks with the window: L <= W/8 by construction instead
of by the render's mercy) — B4's cap restores visibility first; the
cadence round owns the smallest rungs' step smoothness.

**The next bench's acceptance.** The timebase sweep: the signal visible
at EVERY rung (the newest AT the right edge); adv= <= W/8 and <= 17 ms;
ser <= 16.4k pts/ch at any window; dmax at the 1 s window down from
286 ms (the GPU's share named honestly if it stays high — the native
territory); fps at the 1 s window >= 35.

## PART B5 — the pull-owned rewrite, THE REAL ONE (the agents v2, the 213-line bench)

**Agent 3 — the root.** The R282ai rewrite was TIMER-owned in
practice: rwr median 9.1/s against 57.5 pulls/s (17%). The series' Δ
behind the mirror ran median 110 ms / p95 1000 ms / max 1442 ms — and
the median IS the cadence: 1/rwr = 110 ms, reproduced from the cadence
alone. 23/49 census rows sat Δ > W: at W=10 ms the visible band rode
OUT of the drawn series for 144 windows («زیر 200ms/div هیچی دیده
نمی‌شه»). mirror_r282ai.py:143-149 had assumed Δ≡0 — B4-advCap was
capping a wrong sentence at ≤1.25 ms.

**Agent 1 — the observation artifact.** The quake sampler read its xq
BEFORE the re-pin: the census latched the PREVIOUS pass's stale range
for the whole second — and at a run start the PREVIOUS RUN's range
against the re-zeroed grid: the +9.9..34 s one-frame maxima, 6/6 runs,
residuals 43-112 ms. The «one-frame SciChart apply» theory died with
it: the sampler was the witness, not the window.

**Agent 3 — the freeze meter.** The heartbeat rode DispatcherTimer's
DEFAULT (Background): a healthy 57 fps session starved its own freeze
meter — the 2-15 s in-run freezes were real stalls, but their SIZE was
the meter's, measured at Background mercy. The 182 ms row with 92%
ownership-free keeps three candidate owners: the pin path (now
measured, pmax=), post-Rendered (the native-render round owns it), the
GC pause (needs the pause instrument).

**THE LAW.** The worker bumps a monotonic PullGeneration once per
publish (the run reset's own publish carries 0 == the UI's watermark —
no phantom rewrite). The composition hook consumes the newest UNSEEN
generation in its pass: coalesced — a stalled frame absorbs every
missed generation into ONE rewrite, at most one rewrite per pass,
never a worker-to-UI dispatch (the R282ah storm arithmetic respected:
the render count does not move). The axis pins on the DRAWN edge —
the span's own right at its last rewrite (the mirror edge only until
the first rewrite): the axis never outruns its pixels, and continuity
holds by construction (each consumed pull moves the drawn edge and
sincePull by the same quantum). The quake sampler reads AFTER the
re-pin — the census reports the axis the user SEES. The heartbeat
rides Normal.

**The census gains.** utk= (the UI tick's own MAX — the EMA hid
one-offs), pmax= (the composition pin path — the one per-frame path
that had no instrument), srs= (the series' own staleness, bounded by
the pull + frame quantum under the generation law).

**The next bench's acceptance.** rwr ≈ the pull rate (57/s at his
config, not 9.1); srs ≈ 0..(pull + frame) ms; the +9..34 s one-frame
xq maxima dead (the sampler reads post-pin); xq from the -47..-50 ms
floor to ~0..+quantum; the signal visible at EVERY rung below 200
ms/div; pmax naming the pin path's honest cost — the 182 ms row's
first candidate owner, measured or exonerated.

## PART B5's LIVE VERDICT (his 229-line bench, 1fa9d00) + PART B6 — the priority law

**What the bench confirmed.** The generation law works: rwr = every
composition pass (91/s at 2ch/100k, 140/s at 2ch/1M — the rewrite
rides the pulls, not the 9.1/s timer); srs = 33-41 ms = the pull +
frame quantum exactly where the meters rotated; the drain at wire
rate everywhere (pull 985-999k vs cap 3037k at 1M, lag 0.0s, drop 0)
— his mega-sample parity verdict («تفاوت چندان احساس نمی‌شه»).

**What it broke.** The rewrite moved into the composition hook's
RENDER-priority lane — and a WPF Dispatcher runs Background-priority
items ONLY when the Render queue empties. The per-pass append keeps a
render permanently queued, so the queue never drains: every Background
timer on the live path starved to ZERO fires for whole runs. The UI
tick (utk=0, tick=-1.0 for 104 straight seconds at a HEALTHY 49 fps):
the inputs refresh (his position/V-div knobs «ریل تایم کار نمیکرد»),
the readout and measurements («محاسبات خراب شده»), the cursors. The
status timer: the census printed 7 lines in ~475 run-seconds
(0.015 Hz — the evidence channel itself went blind). The FFT live
timer: five sessions, every one frames=0 («اجرا شد ولی کار خاصی
انجام نداد و چیزی روی چارتش هم نبود»).

**The proof of the fix lives in the same log.** The Normal-priority
heartbeat (B5's own instrument) held its cadence through the very
same starved seconds — not one freeze warning in run 1's 84 s while
Background got zero slots. Normal preempts the queued Render items;
Background waits for an empty queue that never comes.

**THE B6 LAWS.** The tick rides Normal and its rewrite call RETIRES
(the generation law owns the rewrite — a Normal tick forcing one every
TickIntervalMs would be a 62/s storm against the hook's pull-rate
cadence, the R282ah arithmetic). The status/census, DMM and FFT live
timers ride Normal. Census tf= names the tick's own fire count —
utk measures cost, tf measures life; the starved bench read utk=0
because the tick never ran, and a cost meter can never say that.

**The open numbers this bench pins (no theory, numbers only).**
(1) The xq positive maxima +16/+23 ms EXCEED the W/8 advance cap
(6.25/0.625 ms at those rungs) — unexplained; the negative floor
-29..-37 ms is the drawn-edge basis's honest lag (the ring writes
ahead of the publish, ≤ one drain tick). (2) The SAME 1M/5ms rung ran
fps=7/dmax=262/tmax=31 at t=33 and fps=45/dmax=14/tmax=20 at t=101 —
the transient's owner is the next hunt. (3) Two deaths: the silent
one at 14:42:12 (51 s into a 100k run, no stop/finals/exit) and the
FEEE under the debugger at the session's end (List\<T\>.Add,
0xc0000005 — the 4th/5th FEEE deaths, the native-render hunt's
numbers).

**The next bench's acceptance.** tf ≈ the tick's cadence (≥ 50/s at
the rungs that starved); the FFT live frames > 0; the census one line
per second at every rung; the readout/panels/knobs real-time at every
rung; utk naming the tick's honest cost; srs ≈ pull + frame quantum
(everywhere now, not just the small rungs); rwr ≈ pull × channels.

## PART B6's LIVE VERDICT (his 352-line bench) + PART B7 — the span law + the slow-sweep cadence

**What the bench confirmed.** The priority law works: 252 census lines
(was 7 — the evidence channel restored, one line per second at every
rung), the FFT live session running (block=65536, frames > 0 — his
«FFT هم کار کرد»), fps 33-44 at the rungs that starved, tf alive, utk
naming the tick's honest cost. The mirror and the render FIFO proved
grow-only (the rapid knob shrinks posted no allocations — the
reallocation-storm suspect is dead).

**THE TRIANGLE (his «حالت مثلثی شد» on the 100 kHz ARB at the 1 M
dial).** The span's slide was a fossil from the timer-owned era — a
constant 3 × TickInterval = 48 ms — so at W = 20 µs the span was 2400×
the window and the 8192-bucket fold gave the window ~3 buckets (his
census at the 0.02 ms rung: ser=4 k/ch, vis=20): one min/max pair for
two whole cycles of 100 kHz = the triangle.

**THE DROWNING (the 1 s rung at 1 M: fps 13 → 6, fmax → 448 ms, the
6th death at two rapid knob turns 4 ms apart).** The generation law
rewrote the WHOLE 1.05 s span at the PULL rate — pmax=21.9 ms × 50
rewrites/s = 110% of the UI thread walking 2 × 1.05 M samples per
second. Zero managed trace at the death — the native-render hunt's
territory, but the drowning that preceded it is ours.

**THE B7 LAWS.** (1) THE SPAN LAW: the slide is the axis's own reach
between rewrites — min(W/8, max(pull interval, W/10)), one home
(RollingSlideSeconds) serving the render site and both retention
targets. The span rides the window's scale: stride-1 folds at the
small rungs, the walk cut ~95% at the mid rungs, the big rungs
unchanged. (2) THE SLOW-SWEEP CADENCE: a slow sweep STEPS — every
DSO's own law, the R282aj label floor's twin. The rewrite coalesces to
quantum = max(pull interval, W/10); the watermark still consumes EVERY
pull (the generation law intact — only the rewrite defers, srs= names
the honest staleness ≤ the quantum), and the axis's advance widens to
the same quantum so the sweep stays continuous (each consumed rewrite
moves the drawn edge and sincePull by the same quantum — the B5
argument, one level up). At the fast rungs W/10 < the pull interval
and both laws are IDENTICAL to B2/B5 — zero regression risk where he
praised the reactivity.

**The next bench's acceptance.** The 100 kHz ARB reads a proper trace
at EVERY rung below 200 ms/div (ser ≥ the window's samples, no
triangle); the 1 s rung at 1 M holds fps ≥ 25 with pmax × rwr ≤ 25% of
the UI; srs ≤ max(pull + frame, W/10) at every rung; adv ≤
min(W/8, max(interval, W/10)); the rapid-knob descent through the
whole ladder at 1 M survives ×10 (the drowning it fed on is gone; the
native death watch stands — a clean survival is evidence, not proof).

## PART B8 — the three agents' laws (Agent_reports_v3 on the 463-line lean bench)

The B7 bench passed the round's acceptance (the triangle dead, the full
1M ladder swept alive, clean exit); three agents audited its residue.
Their verdicts land here in one round — every law below is theirs,
pinned by number.

**Agent 2 — the 270 ms read.** utk ≈ rmax (Δ ≤ 0.6 ms) at the big
rungs: the whole tick was the READOUT. The meters read the DeepRing
(the 1M-sample window at the 1 s/5 s rungs, cap = DeepBufferCap), and
`MeasurementMath.Statistics` sorted a fresh n-double copy for the
MEDIAN — a value the panel never displayed (the cells are n/mean/min/
max/sigma/RMS; the only other consumer is SelfTest). The model:
n·log n on 270 ms at n=1M predicts 47.7 ms at n=200k against the
observed 49.5 (±4%), the B3 bench reads the log law's ~2.2× for 2× n,
and `due = 3× read` (774-811 ms) explains the one-read-per-second
cadence. THE SORT DIES: an on-demand `Median(x, i0, i1)` method
carries it, the field retires, SelfTest rides the method. His second
find: the DMM's `MeterWindow` call bypassed the B3 memo — a third
8 MB copy per refresh; it rides the memo now. His third: **the ser
unit** — FormatRate prints <1000 BARE; ser=454 was 454 POINTS (2 × 227
buckets, stride 1: the lawful fold), the "456k breach" was our own
legend's unit misread. The full table reproduces the B7 law at every
rung (0.2 ms→454, 5 ms→11.3k, 50 ms+→16.1-16.4k = the B4 budget cap).

**Agent 1 — the "storm" that wasn't.** The census counters are
READ-AND-RESET totals over the census's OWN interval, and that
interval is variable: upd=544 spread over the 5.749 s between its
census line and the previous one = 47.3 passes/s per channel — an
average, not a 272/s burst. The freezes are real (the ≥6 s one stands)
but the feed edge stayed unproven by the counters. Three laws land
anyway, each the class's own fence: (1) **cint=** — the census names
its own true interval, so no stretched second ever reads as a burst
again; (2) **the canonicalization** — the offset's sub-sample snap and
history cap ran AFTER the span identity stored it, so the next pass
compared against a stale identity and rewrote for nothing; both move
ABOVE the span law, one canonical form, one identity; (3) **the dam**
— a single-flight guard at OnCompositionFrame (a re-entrant Rendering
callback coalesces into the running pass). Agent 2's bracket joins
them: the span identity's slide field rode the exact == and broke
spanFresh on every pull-interval flutter (17..31 ms) and every stalled
drain swing — the 1 s rung's every-pass walk. The slide rides a 12.5%
relative epsilon now (the span's own coverage margin); a genuine law
change still rebuilds.

**Agent 3 — the acceptance audit.** 10 PASS / 7 TRANSIENT / 1 FAIL
(the 1 s rung: the sort's own cost — this round's first law). xq⁺ =
F0(cap) at every clean row: the +16/+23 ms puzzles closed. The
survival ×10 owes its shape to the sweep (6 turns / 3.3 s, min knob
gap 34 ms vs B6's deadly 4 ms pair) — credited, not claimed. The
wire: 28 dseq gaps + 337k unaccounted cluster in the STALLED seconds
(7 at the freeze, 17 entering the 1 s rung) — the host receive path
under a stall (4 MB socket buffer, one receive thread), not the
device. The record corrected: "first non-zero wire loss" was OUR
misread — B4/B5 were non-zero too; B7's run 2 at 0.269% unaccounted
is the CLEANEST high-rate run in the benches' history. The census
gains a WARN per second that gains gaps (the prominence the row
lacks) and adv= prints at F1 (the 0.75 ms question).

**The next bench's acceptance (B15-B21, in MANUAL_TESTS).** No
spontaneous freeze; cint= ≈ 1.00 s on every row with the true rate
upd/(2×cint) ≤ ~120/s; tf ≥ 20/s everywhere; at 1 s/5 s: fps ≥ 25 and
utk << 270 ms; the triangle dead at every rung with ser in POINTS
(454-456 at 0.2 ms); the rapid-knob descent ×10 with finals 0/0 on
every run; the wire 0/0 outside the stalled seconds with unaccounted
≤ 0.05% per run.

## PART B9 — the stall-ownership round (audit-only, on the B8 229-line bench)

The B8 bench verified the round's law live (utk 270 -> 12 ms max,
rmax <= 0.7 ms, cint= 1.00-1.11 s, the wire WARN in production, wire
0/0 on runs 1/3) — and left two new leads, both now numbered.

**The ownerless stalls.** Seven UI stalls 0.2-2.4 s in run 1 plus the
pre-run zoom (2.17 s), with EVERY census counter healthy through them
(pmax 1.1, dmax 11.8, tick 0.2, rmax 0.7, gen2 0) — because
pmax/dmax/utk/rmax are maxima of COMPLETED passes, and a pass that
never completes is invisible. The freeze-1 signature: the
"View: frozen (user zoom/pan)" log at 18:20:03.559 landed INSIDE the
beat gap 02.304 -> 04.470 — one long handler ran with the whole
dispatcher starved inside it. Event Viewer (the user's own check): no
Display 4101 at either freeze time — the GPU TDR hypothesis is dead;
the hcmon/e1dexpress/NDIS warnings sit at app start/end, unrelated.
The t=34 freeze also exposed THE SWALLOW: a real 2052 ms freeze that
never showed in any census fmax= (the rows read 60/52 ms) — FpsMeter
publishes its window only on the next Frame(), and the stalled window
landed between censuses.

**The FFT live tax.** fft=1 read fps median 32 / gN median 5 against
44 / 0 with it off (119 rows, both rate ladders) — for a 4096-point
block at 250 ms cadence. Disproportionate; unowned.

**The round owns nothing and changes nothing — it WITNESSES.** (1) THE
STAMP TRAIL: every top-level UI-thread entry point (frame, beat,
ui-tick, knob, view, fft) marks a preallocated ring (a lock and two
writes, ~20 ns — the R253-c law); the freeze WARN dumps its tail, so
the stall names its street. A trail that keeps flowing through a
"freeze" would instead name the dispatcher-priority class — the B6
starvation law one level up. (2) fgap=: FpsMeter latches the run's
worst inter-frame gap ever (re-armed per run) — the biggest event can
never be swallowed again. (3) fftms=: the FFT live tick's own
RunAnalysis cost, ceiling-latched on the ScopeTapHub, armed at live
start, printed in the census while fft=1 and in the FFT stop line
(tickmax=).

**The next bench's acceptance (B22 rides B15-B21).** Every census row
carries fgap=; fftms= while fft=1; any freeze WARN carries its trail —
reported verbatim. The 1M@1s/5s dwell, the ARB sweep, the x10
descents and the 10-min soak (B15-B17, B19) still owed their numbers.

## PART B10 — the native death, caught (the debugger's own evidence)

The user ran the scope under the debugger and caught the crash class
R282aj has hunted since the ladder crossed 50 ms/div:
**FatalExecutionEngineError, 0xc0000005, at a plain
`new double[raw.Length]` in EmitFrame on the receive thread.** A small
allocation failing AT THE ALLOCATOR is the heap/address-space, not the
line it detonated on — and our entire path there is managed and
bounds-checked.

**The evidence chain.** (1) The build is AnyCPU with the
Prefer32Bit default on a net472 SDK-style WinExe — a 32-bit process;
the app's own history already named the "2 GiB rung" (R282ap's stuck
death run grew the staging +0.95 s/s into it). (2) Every death in the
benches' history sat at window >= 2 s — B8b's two session deaths (the
seconds rungs; the 200-500 ms rungs AT 1M = 2-5 s windows), and the
debug crash ~2 s after the 2 s/div knob. (3) That is exactly the
territory where the mirror hits its 4M-sample ceiling (32 MB/line, 64
MB for 2ch) and the render FIFO its 2M-point cap (32 MB/line, 64 MB),
each retarget holding old+new (x2) — beside SciChart's own native
copies of the same data, on a DirectX11 (VisualXccelerator) heap. (4)
FFT was OFF through the whole crash session — the scope path alone
kills. (5) B7 once survived the same rungs — probabilistic, the
fragmentation/churn decides.

**The round WITNESSES (audit-only).** `ProcessMemory` (Core) measures
the process's private bytes and the managed heap; `mem=` rides every
census row (private/managed MB) and every timebase-knob line — the
last act the flush-per-line log keeps when the process dies natively
now carries the wall's own number — and the knob line self-reports
the bitness (`proc=x86/x64`). The next death's log IS the measurement.

**The fix decision waits for the debugger's answer, not taste:** which
module owns the faulting address 0xf63af2d9, the process's bitness at
a glance, `raw.Length` in the Locals, and the memory state at the
crash. If the wall confirms, the standard answer for a 1 MS/s
data-acquisition instrument with 64-128 MB ring buffers on a 32 GB
machine is an x64 process (Prefer32Bit=false) — SciChart's big-data
scenarios document exactly this — with the honest degradation law
already in place for the x86-built FftaNative DLL (SKIPPED, never
faked).

## PART B11 — the rejoin round (his channel-off/on verdict, caught twice)

**The freeze, numbered.** The B10b bench caught the user's «رقابت
کانال‌ها، محور از لبهٔ راست فاصله می‌گیره»: CH2's drawn window sat
FROZEN for 14-20 s at exactly +1000 ms/s (xdrift 618 -> 14139 ms,
xe=0/N — CH2 behind, its data off) while CH1 walked at the live rate.
The heal never fired: its gate read `if (PulledTotal[ch] <= base)
continue;` — a STALLED channel was skipped outright, so the stale
trace walked off the live edge until the re-enable (the heal fired at
t=136 = the re-enable second, the log's own proof).

**The law (landed).** (1) THE STALL LAW: a plateaued channel's frozen
series LEAVES the live view past the sick threshold (0.75 x width, the
heal's own bound) — nothing stale on a live screen; the eye's own law
and the run-start sync restore it. (2) THE INSTANT REJOIN: the stall
ARMS the heal — the first live pull after the plateau rebuilds the
channel in ONE census, aligned to the run's live edge. (3) stall=H/R
rides the census (lines hidden / rejoins healed this second).

**The crash, convicted to its module.** The debug session (the user's
own catch): FatalExecutionEngineError 0xc0000005 INSIDE
SciChart.Charting.dll — 0xf63b1b5e, the same region as the first
death's 0xf63af2d9, detonating in a VerticalLineAnnotation layout
pass. Enf.Ffta.dll is ABSENT (the user's check), the process is x64
at stable memory (B10's own instrument), and SciChart itself warned:
the Intel HD 530's 128 MB VRAM is under the engine's ask. The
corruption is the render engine's own under the churn. THE A/B TEST
(card B24) decides the default: the same crash recipe on the GPU
renderer vs the software renderer — a GPU-only crash convicts
VisualXccelerator on this iGPU class; the numbers, not taste.

## PART B11b — the A/B verdict: the renderer is exonerated

The user ran the crash recipe on BOTH renderers (card B24). The verdict,
from the 571-line log's own lines:

**BOTH DIED.** GPU: two deaths (sessions 1-2). SOFTWARE
(VisualXccelerator disabled by config, the startup line names it): two
deaths (sessions 4 and 6). The debugger caught the same
FatalExecutionEngineError 0xc0000005 at the SAME address 0xf63b1b5e in
both modes, on different threads, detonating at innocent allocations on
the receive thread (`new short[count]`, `new double[raw.Length]`,
PendingFrame construction) and once inside a UI Automation peer. The
renderer theory is DEAD — the corruption is in the path both renderers
share.

**The stable address across restarts and renderer modes** (0xf63b1b5e)
is the signature of a CORRUPTED GC HEAP, not a random overrun: the
fault lands inside the CLR's own allocator/GC code (NGEN'd, fixed
base) when it walks a poisoned structure — any thread's next
allocation can be the detonator, which is why the receive thread (the
highest allocation rate in the process) is the usual victim while the
crime happened elsewhere.

**The audit that cleared us (static, this round):** our entire path is
managed and bounds-checked (no unsafe anywhere in App/Transport/Core
on the stream path); the mirror ring is lock-guarded managed code
written by the drain worker while SciChart series writes are
UI-thread-only (the chart's own law, verified at the source); the only
native-capable assemblies on the path are SciChart's own
(Charting/Data/Drawing — their data series internals), plus the CLR
itself. Enf.Ffta.dll is ABSENT (the user's check). The process is x64
at stable memory (mem= 822-1513 MB through the whole churn).

**The crash-after-knob signature, twice more:** both final deaths have
a TIMEBASE KNOB line as the literal last log line (flush-per-line) —
the corruption window rides the knob's retarget churn (the mirror
grow, the render FIFO's R104c series swap at 2M pts, the span gate
refresh) at the big windows.

**The field proof of B11 (the rejoin law):** six stall=0/2 rows across
the session — every channel toggle healed in one census with xdrift
0-4 ms after the rejoin (the B10b freeze read 14139 ms; the 14-second
class is dead in the field).

**The next instrument (card B25, the industry standard):** PageHeap
via gflags — the process traps AT THE CORRUPTING WRITE with the guilty
stack, turning "detonation site ≠ crime site" into a name. Fallback:
!verifyheap at the FEEE moment documents the first corrupted GC
object. The numbers, not taste.

## PART B12 — the forensic round: the detonation frame is pinned

PageHeap stayed armed (the registry route, card B25) and the next FEEE
came with its stack, at last:

```
EnfDevice.OnDatagram(byte[] dgram) line 1202      (rawChannels[i] = new short[count];)
UdpDatagramSource.ReceiveLoop() line 163          (handler(dgram))
```

**The canary law (the round's finding).** Every FEEE in the whole
history of this hunt detonated at a PLAIN ALLOCATION — new double[],
new short[], PendingFrame, rawChannels — and almost all of them on the
RECEIVE thread inside OnDatagram/EmitFrame (5,600 datagrams/s of
array churn: the highest allocation rate in the process), with two
UI-thread detonations (a VerticalLineAnnotation layout, an Automation
peer) proving the poison is process-global. The receive thread is the
CANARY — the first to touch the poisoned heap — not the criminal.
Line 1202's own code is List<short>.CopyTo into a fresh array: fully
managed, fully bounds-checked.

**Why PageHeap did not trap the write:** /full watches the Win32 heap;
the .NET GC heap is not Win32-heap-backed. The corruption lives in the
GC heap (or in CLR-internal structures), so the allocator still
faults on the poisoned walk — FEEE at 0xf63b1b5e (inside mscorlib's
NGEN'd allocator/GC code; NGEN system images share one base across
processes, which is why the address is stable per boot).

**The elimination table so far.** Our stream path: all managed, no
unsafe, mirror lock-guarded, series writes UI-thread-only — audited.
Enf.Ffta.dll: absent. The renderer: A/B-exonerated. The 2 GiB wall:
x64 at stable memory. Remaining suspects: SciChart's data layer (in
the process in both renderer modes), the CLR itself, WPF's MILCore,
and hardware. THE NEXT INSTRUMENT (card B26): at the FEEE stop,
SOS `!verifyheap` — it walks the managed heap and names the FIRST
corrupted object (its address and method table = the overrun victim's
type = the criminal's neighborhood). If the heap reads VALID at the
stop, the cheap hardware falsifier is Windows Memory Diagnostic —
every software suspect that survived needs RAM to be honest.


## PART B13 — the three-agent heap hunt: the verdicts, FIFO-ONCE, and the census-driven purge

The three agent reports landed (Agent_reports_v4.txt, plus agent 1's
full contract walk in its sandbox). Three stacks, one law: every
detonation sits on a plain allocation, and the receive thread — the
process's highest-rate allocator — is the canary, not the criminal.

**Agent 1 (the SciChart contract).** The "no array P/Invoke in our
source" alibi is DEAD: SciChart.Data.dll itself carries 2,529
DllImport entries into its embedded native module VXccelEngine2D
(100 × ArrayOperations*, 306 × Resampl*), loaded by
Charting2DNativeDllsLoader.InitNativeLibs. The C++ resampling
kernels run in BOTH renderer arms — which is exactly why GPU and
SOFTWARE crashed alike. Two global levers exist for a later rung
(PerformanceHelper.SetEnableExtremeResamplers and
ExtremeResamplersFactory.AccelerationMode). **F-12 (fix-today):**
ApplyStreamDistributionLaw's `ContainsNaN = false` was a LIE —
RenderStreamWindow writes REAL NaN pairs for empty buckets (lines
~770/773), and the native side ships separate NaN and non-NaN paths;
the declaration steers kernel selection. One word, fixed this round.

**Agent 2 (the WinDbg route + the signature correction).**
RetargetRenderFifo is GROWTH-ONLY — and the B12b death's last knob
was a DESCEND (5s → 2s), which requested NO new growth. The "last
knob = fresh swap" signature is therefore WRONG; the B12/B12b
readings are conditional (the killer was an OLDER swap, or the
resampling defect itself on an unchanged series). The definitive
instrument is the WinDbg store route (card B26, already updated):
`winget install --id Microsoft.WinDbg -e` → F6 attach → `.loadby sos
clr` before the crash → `!verifyheap` + `k` after. The full
interpretation matrix lives in the report.

**Agent 3 (the mitigation verdict).** FIFO-ONCE ADOPTED: every run
starts its render series ONCE at the fixed 2,097,152-point ceiling
(~32 MiB per line, ~64 MiB at 2ch — paid once per run against an
observed 1.5 GB peak) and NEVER swaps a series mid-run. This kills
both remaining suspects on our side at once: the R104c swap class
(a fresh XyDataSeries per growing rung while the stateful resampler's
cached geometry — FifoSize, LastFifoStartIndex, RenderableSeriesHash —
outlives the arrays it describes) and the retarget's LOH barrage
(33.5 MB per line per rung, 128× over-allocated for the 16,384 points
the budget law actually appends). SuspendUpdates is batching, not a
resampler sync primitive — rejected as a "fix". Mirror debounce:
REJECTED (delaying a wide-window retention ask can overwrite history
before it is retained). The mirror's own grow-in-place law (R282aj)
is untouched — only the RENDER fifo lost its adaptive law.

**The product patch (r282at_b13_fifo_once.py, 11 steps).**
SimpleLineChart: BeginFixedFifoStream(int fifoCapacity) — the fixed
entry (BeginStream(fifoCapacity, RenderFifoMaxCapacity)); F-12's
`ContainsNaN = true`; the SetLineVisible redundant-write guard (the
B11 re-sync and the run-start sync both landed on IsVisible writes).
OscilloscopeWindow: both run-start sites call BeginFixedFifoStream
(RollingMirrorTarget()); the RetargetRenderFifo call is GONE from
EnsureRollingRetention; the knob print and the run-start print read
`pts fixed` (the bench's readout of the fixed ceiling).

**The census-driven purge (the round's own law bit back — twice).**
With the last caller dead, the R282u/v/w census flagged
RetargetRenderFifo as never-called — so the METHOD died too, and with
it the whole retarget machinery: the `_renderFifoFixed` flag (its only
read was the deleted guard), the `_renderFifoRetarget` per-line swap
flags (EnsureStreamSeries keeps its R104c per-line FALLBACK, now the
plain null branch), and — found by the write-only sweep — `PlotWidth`,
whose last caller was the deleted pixel law
(RollingRenderFifoTarget). No dead machinery stays behind.

**The tool evolution.** static_checks: #211 (the B13 product pins +
the dead-machinery purge assertions) — 211 checks total; the evolved
pins: law-8's BeginStream order (→ BeginFixedFifoStream), the R282aj
slice check (the fixed entry's body, the per-line fallback, the
IsVisible guard), the A2 gate-law list (the dead Volatile carrier
dropped), the B7 span-law callers (the mirror target alone — the fifo
target died), the R251h distribution law (ContainsNaN = true, F-12),
the fifo prints. mirror_r282at: M22 (a–e) + M6 → 211; mirror_r282aj:
J8's tokens (plus TWO zombie tokens found alive outside the battery
since A2 — the bool[]/int[] shape — now fixed); mirror_r282an: the
run-start field pair. The zombie sweep: no other orphan mirror pins
any changed token. numpy reinstalled after the sandbox reset.

**Acceptance (open).** Card B28 — agent 3's bench: 100 churn units ×
3 fresh sessions (GPU, GPU, SOFTWARE), zero deaths → p < 0.0033 per
unit (one-sided 95%). Card B26 stands (!verifyheap at the next FEEE,
whoever dies first). If B28 passes and a death STILL comes later,
agent 1's 7-rung ladder is next: (1) the render thread's stamp in
Chart.Rendered, (2) SetEnableExtremeResamplers(false), (3) the
retarget clamp — steps 1–3 are ~15 lines each and separate "our
lifecycle is wrong" from "SciChart's resampler is broken" from
"neither".


### PART B13 addendum — the bench verdict: the death survived FIFO-ONCE

The bench ran the same night (the user's 945-line log, preserved as
docs/logs/bench-2026-10-09-r282at-B13-fifo-death-945lines.log — a
concatenation of the VS output, WinDbg's attach output including the
full ModLoad map, and the app log). Triage: 4 app starts, 2 rolling
runs, **zero finals, zero clean exits**. The patch was LIVE and
healthy: both run-starts and all 214 knob lines print
`fifo=2.10 Mpts fixed`; memory bounded 431-872 MB; gen2 0-1/s; no LOH
storm; the fixed ceiling did its job.

The deaths:

- **Run 1** (adc=10b) ended ABRUPTLY at t=54s (00:49:37) — last act a
  knob to 2 ms/div, no finals row, no teardown: a hard death (or an
  unflushed close — no log row either way).
- **Run 2** (adc=16b) died at t=171s (00:56:08), mid rapid ladder
  descent (1s -> 10s -> 5s -> 1µs -> 5ms -> 10ms within ~1.7 s), a
  wire-gap burst WARN 0.9 s before the end. The FEEE the user
  reported: 0xc0000005 at 0xf63b1b5e, thread 0x2ce8.

**The new frame, pinned against WPF's own source (dotnet/wpf):**
`MS.Internal.TextFormatting.FullTextState.CountText` — PresentationCore,
MS/internal/TextFormatting/FullTextState.cs line 289,
`foreach (Span span in _store.PlsrunVector)` — the text formatting
engine counting a line's characters while walking the PlsrunVector
span list. Text line formatting is what every axis tick label and
annotation label runs on every relabel — one of the busiest UI-thread
allocation walks during knob churn, and the same street as B11's
VerticalLineAnnotation layout death. The canary law holds: the
detonation sits on a plain walk next to poison.

**The module map (from WinDbg's own ModLoad list in the log):** the
faulting address reads 0x00007ffa`f63b1b5e — INSIDE clr.dll
(base 0x00007ffa`f6320000, RVA ~0x91b5e): the runtime's own code, the
allocation/GC path — not mscorlib.ni, not SciChart, not WPF. The
identical low-32 address across the B12b death and this one = a fixed
code location in clr.dll, an allocator walking poisoned structures.

**Verdict.** FIFO-ONCE is healthy (bounded memory, the swap class
dead, no LOH barrage) but is NOT the cure — the corruption path
survived it. With the swap class now exonerated BY PATCH (no series
swapped mid-run at any point in this bench, and it still died), the
elimination table reads: our stream path (audited, swap-free) ✅;
Enf.Ffta.dll (absent) ✅; the renderer A/B (exonerated) ✅; the 2 GiB
wall (x64, bounded) ✅; the R104c retarget class (dead by patch) ✅.
Remaining: SciChart's native resampling kernels (still active on
every append, both renderers — agent 1's ladder step 2 kills them in
~15 lines), the WPF/CLR text+GC layer, hardware (parked, not
exonerated). The instrument that names the poisoner's neighborhood is
now IN HAND: `C:\OcsFFT-Crash\B13-first-stop.dmp` (~1 GB, /ma) —
card B29: offline interrogation (!verifyheap names the first
corrupted object's TYPE; !analyze -v names the faulting module,
offset, and stack).

Open questions for the bench report: (1) WHICH moment the dump
captured — the 70 s process suspension at 00:51:17-00:52:28 (a manual
break or symbol load, before run 2) or the 00:56:08 FEEE itself
(`.exr -1` in the transcript will tell: an exception record present =
the crash moment; absent = a pre-death snapshot, still useful as a
baseline); (2) whether run 1's abrupt end was also an FEEE; (3) the
renderer stayed GPU all night — the SOFTWARE arm of B28 never ran.


### PART B13 addendum 2 — card B29 executed: the GC names its poisoner's street

The dump interrogated offline (the 886-line transcript, preserved as
docs/logs/bench-2026-10-09-r282at-B13-dump-transcript-886lines.log;
dump taken at 00:59:04, process frozen at the 00:56:08 death, uptime
8:01 — the dump caught THE death itself).

**The complete causal chain (every frame symbolized):**

```
OnDatagram.cs:1205  (rawChannels[i] = new short[count] — the receive thread)
  → clr!JIT_NewArr1 → GCHeap::Alloc → try_allocate_more_space
  → GarbageCollectGeneration → gc1 (an ephemeral GC)
  → clr!WKS::gc_heap::plan_phase+0xf9e   ← DEATH
      mov eax, dword ptr [rdx]   with rdx = 0x4064EAAF1CB89D6A
```

rdx is NOT a heap pointer — the GC heap lives at 0x2cc_xxxxxxxx
(rdi/r14/r15 all carry it); rdx is EIGHT BYTES OF OUR OWN DATA the GC
read as an object's method-table pointer and dereferenced.

**!verifyheap names the victim:** object 0x000002cc188aa008 has an
invalid method table; last good object 0x000002cc188a9df0 — and the
distance is EXACTLY 536 bytes (== one double[66] or one short[264]
object, header included). The corrupted object sits precisely at the
generation-0 start boundary (!eeheap: gen0 starts at 0x2cc188aa008).

**The payload, decoded:** 0x4064EAAF1CB89D6A = 167.334 as a double
(a TIME value — the run died at t~171 s; a sample from a few seconds
into the buffer, or an x-axis anchor a few seconds before the Run
start line) or 3.577 as float32 (a VOLTAGE sample). Either way: our
sample data, planted in the method-table slot. NOT ASCII — which
alone acquits the logger (a string-writer corruptor would plant text
bytes).

**The machine's facts (from the same transcript):** Windows 10 19045
(22H2), 8 logical procs, uptime 3d23h; workstation GC, 1 heap; LOH =
4 segments ~360 MB (the fixed FIFO arrays + mirror — bounded, as
designed); total GC heap 390 MB — matches mem=; no pressure.
NTGLOBALFLAG=0 (PageHeap off in this session). And: CLR version
**4.8.9310.0 = .NET Framework 4.8.1 RTM, Aug 2022** (NET481REL1LAST_C)
— four years of cumulative servicing NOT installed on this machine.

**The three suspicions, tried by number:**

1. **Our logging — ACQUITTED.** The 130-line audit: pure BCL
   (File.AppendAllText under lock(Gate)), zero DllImport/unsafe/
   Marshal/GCHandle — verifiable, bounds-checked code is physically
   incapable of writing a GC object header. No death stack in the
   whole hunt ever ran inside Log.* (six death frames to date:
   two allocations, one native resampler, one annotation layout,
   one text-formatting walk, one GC walk). And the poison payload
   is binary float/time data, not log ASCII. Logging is the canary's
   food, never the poison.
2. **The .NET version — ELEVATED to a fact, demoted as a theory.**
   The machine runs the unserviced 4.8.1 RTM CLR — a real, cheap,
   standard test (install the latest 4.8.1 cumulative, rerun). But
   the signature — our data planted INTO a header slot — is the
   signature of an out-of-bounds WRITER, not of a GC logic bug: a GC
   bug crashes on its own bookkeeping; it does not insert sample
   values into object headers. The CLR is the crime scene, not yet
   the criminal. The decisive version test (a net8 target build —
   SciChart 8 supports it) is a heavy later round.
3. **64-bit library incompatibility — PRIME SUSPECT.** The only
   component in this process that WRITES into our managed arrays
   from native code is SciChart's embedded VXccelEngine2D (2,529
   DllImports; the resampling kernels run in BOTH renderer arms —
   which is exactly why GPU and SOFTWARE died alike) and it is
   busiest exactly during knob churn. An x64-specific overrun in a
   resampling kernel (writing resampled output past a pinned array's
   end) fits every observation: the data payload, the gen0-boundary
   victim, the deaths clustering at allocations and GC walks, and
   the A/B equivalence.

**The differential matrix (card B30):** (a) the dump follow-up —
!dumpobj the last good object (its TYPE + size 536?) and dq the
corruption neighborhood (ascending times = the x column; oscillating
volts = the y column) — names the victim array's owner; (b) the
latest .NET 4.8.1 CU + the same churn bench (if it still dies on a
serviced CLR, suspicion 2 dies as the poisoner); (c) an x86 build of
the same bench (x86 native DLLs ship alongside; if x86 survives
where x64 died, a 64-bit-native overrun is convicted); (d) next
product round: agent 1's ladder step 2, SetEnableExtremeResamplers
(false) — kills the native kernels outright (~15 lines).


## PART B14 — the B30-a followup: the crime scene is inside the automation neighborhood

The dump followup (preserved as docs/logs/bench-2026-10-09-r282at-B30a-
dump-followup-65lines.log) answers with bytes, and two of addendum 2's
readings must be CORRECTED — the numbers changed them.

**The memory at the boundary, decoded:**

```
a9df0: AutomationPeer[64]   MT 00007ffa`ad47d6f0 (CLEAN, unmarked = dead)
       64 peer pointers, all healthy heap refs          -> ends at aa008
aa008: 24 bytes: 00 00 00 00 | 00 00 00 00 | 00 00 00 00
       (an object head whose METHOD TABLE SLOT IS ZERO — verifyheap's
        "invalid method table"; nothing here parses)
aa020: AutomationPeer[128]  MT 00007ffa`ad47d6f1 = ad47d6f0|1 (MARKED
       = live, mid-planning) — and its first elements are THE SAME peer
       pointers as the dead [64]: the children list, GROWN 64->128
```

**Correction 1:** the poison payload (0x4064EAAF1CB89D6A = 167.334 s /
3.577 V) is NOT planted at aa008 — that slot is ZERO. The payload lived
in rdx, a register, at the fault — 3.8 MB past this boundary, deep
inside the receive thread's allocation context (0x2cc1890a7e0..
0x2cc18eb8018; rdi = 0x2cc18c5fae8). The tight story: the GC's
plan_phase walk desynced at the unparseable 24 bytes, then marched
misaligned through the ephemeral segment until it swallowed one of our
sample doubles as a "method table pointer" and dereferenced it.

**Correction 2:** a resampler overrun writes FLOAT VALUES past an
array's end — it does not write ZEROS. The 24 zeroed bytes at the
desync site weaken suspicion 3 AT THIS SITE. What they fit: a
memset-style zeroing writer, or the GC's own plan-phase plug/gap
bookkeeping (!verifyheap itself warns it "may incorrectly complain of
heap consistency errors" mid-plan — and plan_phase is stop-the-world,
so every managed writer was frozen; the bytes were written before the
suspension, or by the collector itself).

**The UIA triple signal.** (1) The B12-era UI-thread detonation ran
inside an Automation peer. (2) UIAutomationCore.dll + UIAutomation
Provider + TSF/MSCTF/tiptsf/textinputframework all loaded in the death
session. (3) The corruption boundary now sits BETWEEN two automation
children arrays — one dead, one live-marked, the same children,
capacity doubled mid-run: a UI Automation client was actively walking
and re-enumerating our UI's children DURING the churn bench. WPF
builds peers only when a client asks; nobody in this repo ever
overrides OnCreateAutomationPeer — the walk found us unguarded.

**A testimony CORRECTED (the record must stay honest):** the earlier
"third leg" — a UIA-capable always-on client present in the crashing
bench — was this agent's MISREADING of the user's answer. What the
user actually said: Visual Studio was open AND ATTACHED during the
crashing bench, and merely open during the offline dump session. The
user explicitly denies any remote-access tool or screen reader ever
running. The UIA evidence is therefore back to the physical legs
alone: the B12-era peer death, the automation DLLs loaded, and the
corruption boundary between the automation children arrays. Who built
the peers is OPEN — the repo itself never references UIA (the only
reference is B14's own override), the self-test harness drives no UIA,
and no client tool was running. The remaining candidates: an OS-side
walk (touch/pen input stack, input services) or the attached
debugger's own tooling (VS's XAML UI tools inject into the target
while attached — and EVERY known death in the whole hunt happened
under an attached debugger: VS for the 00:49 death that popped the
FEEE MDA with the text-engine frame, WinDbg for the 00:56 death the
dump captured). No clean-EXE bench exists in the entire history —
that control was never run.

**The product round (B14):** SimpleLineChart now overrides
OnCreateAutomationPeer — an Interlocked counter logs ask #1/#10/#100/
every 1000th ("the UIA walk detector") and returns null (Framework
Element's own default shape — only Control subclasses fabricate
peers): no peer, no subtree walk, no children arrays. The detector and
the mitigation in one ~15-line override. If the next bench logs ZERO
asks, the walk never reached the chart; if asks > 0 and the deaths
stop, the walk is convicted; if asks > 0 and it still dies, the walk
was present but innocent — and the CU/x86 arms (B30-b/c, the pre-state
recorded: CLR 4.8.9310.0 built by NET481REL1LAST_C, unserviced since
Aug 2022) carry the verdict.


## PART B15 — the user's X-timing testimony: the first live-visible symptom, and the meter gap

Three answers landed: the machine HAS touchscreen/pen (the touch stack
— wisp/penimc/tiptsf — loads every session; it explains those DLLs,
not the UIA peers), the self-test ran clean in the death session, and
the deaths' debugger context is confirmed (VS 00:49, WinDbg 00:56).
The user ran the normal-mode session — and reported the first
LIVE-VISIBLE symptom of the entire hunt:

> Two same-rate channels (50 Hz vs 1 kHz), no toggles: their drawn
> windows have UNEQUAL horizontal extents — CH1 starts earlier, the
> offset CONSTANT while both track the live edge together; the first
> seconds after (re)start are aligned, the divergence appears at ~5-6 s
> and persists; moving CH1's X-position to +100 ms improved the
> alignment. His suspicion: under timebase churn + channel toggles the
> lengths stop equalizing, the timing breaks — and that is where the
> crash lives.

**Prior art, honored:** this street has history — R282ac fixed two
roots of his «بیشتر چنل یک» blink (the sewn feed, the R280 wipe), the
I3 arithmetic showed an equal 16 ms skew whose VISIBILITY differs by
frequency, and R282c's standing rule is the wave's law: no theories
without numbers.

**The wave's first find — the meter gap:** every X-placement census
field is END-based (xe= each channel's drawn END vs the live edge,
xdrift= the spread of the drawn ENDS, xq= the axis right edge vs the
live edge). TryGetDrawnWindow ALREADY returns each line's drawn
spanSeconds — and NO census field prints it. A "same ends, different
STARTS" symptom is invisible to the whole battery by construction —
which reconciles the record: during the crash benches xe=0/0-4 ms and
xdrift=0-4 ms (the ends WERE aligned) while the user's screen shows a
~1 s start offset. Also noted: the B12b pre-death session printed
xq=-992..-111 ms ONCE — the same order of magnitude, meaning unknown.

The wave is armed (docs/agent-prompts-r282at-b15.md): agent 1 the
span audit (the algebra of unequal lengths; the 4.19 M-sample mirror
cap = 4.19 s at 1 MS/s, suspiciously near his 5-6 s onset), agent 2
the forensic numbers (every span proxy in every preserved log; the
xq=-992 verdict; the 5-6 s constant hunt), agent 3 the crash adjacency
(the churn paths' allocation ledger against the dump's dead walk).
Card B32 arms the user's own next observation with the census
snapshot at the moment the offset shows.


### PART B15 addendum — the clean-EXE bench: three verdicts at once

The user ran the never-run control (B31 session 1) plus the B32 rate
A/B, and the log (docs/logs/bench-2026-10-09-r282at-B32-cleanexe-
death-353lines.log) delivers: (1) **debugger-independence PROVEN** —
the clean EXE died mid-ladder at 100 kS/s (t=99 s, last act knob ->
100 ms/div), no freezes, no wire gaps in run 2, a calm-wire death; the
VS/WinDbg tooling theory is dead. (2) **The UIA walk is real** — the
B14 detector counted 5,000 chart peer asks in 220 s (22.7/s sustained,
debugger-free, through idle and both runs); yet the chart is fenced
(null) and it still died — the walk's innocence is now an open
question with a number on it. (3) **The rate A/B confirms the
mirror-cap law** — the ~1 s start-offset shows at 1 MS/s (divergence
~5-6 s vs the 4.19 s cap) and NOT at 100 kS/s (41.9 s cap); agent 1's
prime candidate. New mysteries registered for the wave (D7 in the
prompts file): CH1's 7-9 mirror epochs vs CH2's 1 in the first 10 s
with zero wire WARNs, the ep reset exactly at run 2's first knob turn,
xq= seconds-behind at the rungs where the window exceeds the mirror's
hold, and the 1443/1213 MB memory peak.


## PART B16 — the wave's verdict: S1, the sequential-snapshot skew — one pass, one anchor

The three B15 reports (Agent_reports_v5.txt) converged, and agent 1's
S1 fits EVERY number the user ever gave: each line's window was
anchored to its OWN newest sample at ITS render moment
(SimpleLineChart ~589: right = xNewest − endOffset, xNewest from the
line's own gate snapshot); the lines render one after another (CH1
first, OscilloscopeWindow ~7605), and while CH1's fold ran — median
262.2 ms per both-line pass at 1 MS/s x 500 ms/div, a fit of 28.6 ns
per held sample + ~23.5 ms per pass that held at five other rungs —
the drain kept feeding CH2, so CH2 anchored one CH1-fold later. CH1
drew 100-122 ms behind at BOTH ends: his «یک‌دهم تا یک‌پونزده» offset,
growing ~28 ms/s from start and leveling at the 4.19 s ring cap (his
5-6 s divergence), ~16 ms and invisible at 100 kS/s (his «دریفت خاصی
مشاهده نشده»), and partially cancelled by his own +100 ms X-position
(which then over-corrected ~84 ms at 100 kS/s — why he removed it).

**Why no meter ever saw it:** xe=, xdrift=, xq=, ep=, mir= all read
the MIRROR (the stored samples), never where each drawn trace was
anchored. The mirrors stayed aligned (xe=0/0) while the anchors
skewed — the D2 gap, but deeper than drafted: agent 1 also corrected
D2 itself (TryGetDrawnWindow's span is a sample-count horizon that
ignores holes — a span= meter on it would have read equal and missed
S1 too).

**The law (landed this round): ONE PASS, ONE ANCHOR.**
BeginStreamRenderPass holds every line's leaf gate at once (ascending
— the A2 leaf law forbids inversion) and captures every line's
newest-sample X at a single instant; every RenderStreamWindow in the
pass anchors its right edge to that captured X (the live xNewest
stays the fallback outside a pass — the other hosts' law unchanged);
EndStreamRenderPass (in a finally) latches the xs= meter: the pass's
anchor spread over the visible lines. Before the fix it would read
100-122 ms at the offset setting; now it is ~0 by construction.

**The wave's other verdicts, entered into the record:**

- Agent 2: the B12b xq=-992..-111 outlier was the rewrite cadence
  catching up a 9.8 s deficit (srs=9814ms in the same row) — NOT the
  offset's family. ser/vis are run-level worst-of scalars, not
  per-channel. The 22 rows with xdrift>4 ms all sit at windows that
  exceed the 4.19 M mirror cap — the window-exceeds-mirror law, not a
  placement defect.
- Agent 3: SciChart documents containsNaN=true as the SAFE side (B13's
  F-12 was right); IsSortedAscending=true is the aggressive flag. The
  ep 7→1 drop was ring eviction, not a knob reset. The wire holes on
  the ENF board never reach the epoch table — EnfDevice stamps frames
  with the host's own emitted count (lost datagrams stitched shut,
  3.30% of run 1's samples). The last act before death was a
  timebase-knob line in 4 of 5 deaths (n=5, a lead only).
- Agent 1's dossier corrections: CH1's ep=7-9 was FOUR X-position
  slider steps, each creating 2 epochs through a snapshot race; run
  2's xe=0/100 carryover was CH1's +0.2 div setting; the xq negatives
  are the designed one-division axis freeze; the memory peak was GC
  timing (the +59 MB managed floor matching the 57.9 MB ring growth).

**The second law (registered, NOT landed): the coverage/hole law +
the X-position rebuild.** Agent 3's mechanism, confirmed by agent 1 in
run 2: a hidden channel's plateau leaves a hole inside its ring; its
coverage stretches by the hole length; with the window beyond the
coverage the drawn START clips at the older edge while the END follows
the live edge (CH2 hidden ~9 s started 8.4-9.4 s early at the 100 s
window). The xo= meter (the visible lines' oldest-held-X spread,
StreamOldestX) now names it with a number. And agent 1's dangerous
find, handed to the next round (B17): the X-position rebuild path —
2 epochs per slider step through a snapshot race, a ghost chunk, a
full-trace rebuild that truncates to the 2.097 M render buffer,
allocates ~67 MB per step, writes up to 4.19 M points through native
code, and BREAKS the sorted-data contract we declare
(IsSortedAscending=true — the aggressive flag) — the strongest
crash-adjacent lead the hunt has ever held. B17 takes it with its own
agent pass.


## PART B17 — the B33 bench: S1 is dead, the death domain is named, and the ladder is cut (his call)

The 467-line log (docs/logs/bench-2026-10-09-r282at-B33-two-deaths-
467lines.log) delivers the B16 acceptance and the crash domain:

**S1 IS DEAD.** xs= read 0 ms in 94 of 142 censuses (max 4 ms) across
all three runs — the pass law holds (was 100-122 ms). The offset
session (1 MS/s, 500 ms/div, no toggle, 60 s) did not crash. And the
coverage law measured live: xo=1413 ms at the 1 MS/s 10 s-window
dwell — agent 3's number, printing exactly as designed.

**The death domain, named by repetition.** BOTH 100 kS/s deaths came
during RAPID ladders through the big rungs: death 1 at t=26 s (eight
knob steps 2 ms -> 10 s/div in 186 ms, then an instant drop to
100 ms), death 2 at t~9.5 s of the coverage session (CH2 toggled at
t=3 s — stall=0/2; then the wild bounce 100 s -> 0.5 ms -> 100 s ->
10 s -> 50 µs -> ... -> 2 s in 9 s). At 1 MS/s the same churn lived.
The pattern across the whole hunt now: the over-cap windows (20-100 s
= 2-10 M samples vs the 4.19 M ring) under rapid ladder churn.

**THE LADDER CUT (B18, HIS reversal of R282aj).** His reasoning: the
lowest frequency worth measuring is 1 Hz, and 1 s/div (a 10 s strip)
holds ten 1 Hz cycles — the 2/5/10 s rungs served no measurement. The
evidence agreed (every 100 kS/s death lived there). Landed: the
ladder's top rung is 1.0 s, the slider Maximum=18, the R282aj history
comment replaced by the B18 reversal record (both directions his
call). The over-cap domain is now unreachable below 419 kS/s.

**The open round (B17, registered before the cut): the X-position
rebuild path** — agent 1's dangerous find: 2 epochs per slider step
through a snapshot race, a ghost chunk, a full-trace rebuild that
truncates to the 2.097 M render buffer, allocates ~67 MB per step,
writes up to 4.19 M points through native code, and breaks the
IsSortedAscending contract — and the knob never re-anchors a channel
whose X-position is nonzero. His own lock intuition («مشکل لاک توی
جای ساده») points here: the race window is the drain's publish vs the
UI's epoch mutation. This is the next product round.


## PART B17 closeout — the hunt is PARKED by his order; the record stands

His call, recorded verbatim in spirit: «یک هفته است درگیر این شدیم،
ارورهای الکی... به کار اصلی بریم، از این مباحث عبور کنیم.» The
hunt stops here. The final two deaths (docs/logs/bench-2026-10-09-
r282at-B34-two-more-deaths-253lines.log, the post-B18 build) carry two
NEW canary frames — `_items = new T[capacity]` (List<T> growth) and
`bucket[] newBuckets = new bucket[newsize]` (Hashtable rehash, the WPF
resource/property tables' own collection) — the same fault address
(clr!WKS::gc_heap::plan_phase+0xf9e, the stable NGEN base). Plain BCL
collection growth on a poisoned heap; the canary law held to the last
day. The deaths persisted through every one of our fixes — the
corruption's own writer lives below our code (the unserviced 4.8.1
RTM CLR + the native graph), and the two no-effort levers stay parked
with it: the .NET 4.8.1 cumulative update (B30-b, a one-command
install) and the x86 probe (B30-c).

**What the week bought — all landed, all staying:** the S1 offset fix
(his live-visible X misalignment, dead by measurement: xs= 0ms), the
coverage meter (xo=), FIFO-ONCE (bounded memory, the swap class dead),
the honest ContainsNaN declaration, the peer fence + walk detector
(22.7 asks/s measured), the UIA/TSF identification, the ladder cut
(his own 1 Hz argument), the pass law (one anchor per pass), two new
census meters, and the dump forensics that named the death street
three levels deep (plan_phase -> the desynced walk -> the automation
neighborhood). The B17 registration (the X-position rebuild race)
stands as ORDINARY next work — a correctness item in its own right,
not a hunt card.

Open acceptance cards stay parked with the hunt: B26/B29/B30 (the
dump matrix), B34 (the killer-ladder bench, superseded by events),
B31 session 2. DeepRing, the ARB triangle, and the survive-x10 stay
in the queue as product work.


## PART B19 — the B17 registration lands: THE X-POSITION RIDES THE WINDOW, NOT THE DATA

The B15 wave's dangerous find, killed at its source. The old law
(ReanchorStream, born R267 as a correctness fix for the append-era
"unsorted X" crash class) had become the most expensive control in the
app: EVERY Pos-X slider step ran series.Clear + EVERY epoch's X0 moved
under the gate + a full-series rebuild from the mirror — 67 MB per
step at a full 4.19 M ring (two new double[n] per epoch), truncated to
the 2.1 M render FIFO, through a snapshot race that could append an
un-moved epoch beside the moved ones — breaking the very
IsSortedAscending contract the distribution law declares. The reason
it existed died with R282ac/A3: the render is a full per-pass rewrite
now, so a placement change never touches the data at all.

**The new law:** a position change invalidates the span identity
(_pullSpanOffsetSeconds = NaN); the next render pass places each
line's window at (view − XPosSeconds(ch)) — channels and the math
line alike — and rewrites it budget-bounded like every other placement
change. The render's endOffset clamp is GONE (a window may sit AHEAD
of the live edge: the honest blank, the fold clamps to the data
anyway). A positive position draws the line's window that much NEWER —
the trace shifts right, exactly the old visual, minus the lie of data
pretending to run past "now".

**The correctness win beyond the cost win:** the deskew stays on the
data's own t0 (FeedStreamMirror — the physical correction), so
cross-channel cursor measurements read both channels at the same
DATA-time; the old law baked the display position into the data grid,
displacing every measurement by the position it was curing. The heal
(RebuildStreamFromMirror) needs no offset arithmetic at all now. And
the knob quirk ("a channel with nonzero X-position never re-anchored
on the knob") is gone — there is nothing to re-anchor.

Dead with the class: ReanchorStream, _streamTOffset (all three
remembered-offset writes), and the endOffset clamps. The battery
followed: static #215 (215/215), mirror M25 (25/25), and the evolved
pins in five old rounds (R267's Pos-X battery, A3's display-offset
token, B16's clamped pass anchor, R282y/ab/ah/ai's render-call shapes
— the B17 law changed the call every round since R282y had pinned).

Card B35 is the acceptance bench: the Pos-X sweep (the old death
march — dozens of slider steps mid-run), the relative-alignment check,
and the churn regression.


## PART B20 — the external agents' reports, judged; the verified finds landed

He brought two outside agents' reports for verification («اینها رو مد
نظر قرار بده بررسیشون کن ببینیم صحت داره نداره»). The verdicts,
each by code or by number:

**TRUE (and now fixed):**
1. THE P0 — PartialSlice's stale tail. VERIFIED in code, every link:
   the reused buffer returned slice-length with only `count` fresh
   (OW PartialSlice); `generated = chunk.Length` (ProcessAcquiredChunk);
   `wireStart = EmitWireIndex - chunkLen` (TryGetWireStart) — so every
   hole-capped pull landed (slice-got) samples EARLY, a BACKWARD x0,
   and MirrorAppendLocked opened a backward epoch with NO guard — while
   line 1009 declares IsSortedAscending=true «proven by construction».
   The new log's death run (1 MS/s, ~100 dseq gaps, ep retiring in
   0.13 s) is consistent with the P0 firing throughout it. FIXED: the
   exact trim owns the hole paths (one allocation per hole — the
   steady slice stays zero-alloc), plus the anti-backward guard now
   DROPS and COUNTS backward chunks (bw= in the census) — the law is
   enforced, not just declared.
2. PruneEpochs' force-evict (>64 epochs). VERIFIED by faithful
   simulation: 315 of 320 samples misread — the evict advanced
   start/count without moving HEAD, so every head-based read
   mislabeled by the drop and the next not-full append wrote inside
   the held span. FIXED: the head moves with the window.
3. The mode-return BeginStream. VERIFIED: the X-Y/Persistence → Y-T
   return constructed a FRESH XyDataSeries for every line mid-run
   (despite FIFO-ONCE's «NEVER retarget mid-run»). FIXED:
   RestartStreamKeepingSeries — the points die, the FIFO objects stay.

**TRUE as observation (parked with the hunt, or already our record):**
the crash is a corrupted managed heap (the B13 dump, !verifyheap);
EnfDevice.cs:1205 is a locator; the over-append (the heal walks the
whole ring into the 2.1 M FIFO — by design, the FIFO keeps the
newest); the old log's three sudden deaths with no clean exit (all
windows 20-500 ms, mirrors 131-236 kS — over-cap explains none);
«sub-1 MS/s» is not supported (the 1 M deaths are our own record).

**PARTLY / STALE:** the heal «fires almost every second» — REFUTED by
the new log (3 firings in 97 censuses, all at window changes; the
0.75 threshold itself confirmed); the 33.5 MB/line timebase — the
dead B13 retarget class, not the current build (the knob's cost today
is the window-scaled mirror ring, bounded); the UIA claim — right
that the suppression is per-element and a child Control could still
fabricate a peer via non-tree routes (the B14 comment now says so
honestly), unmeasured whether it happens.

**The new bench log** (docs/logs/bench-2026-10-09-r282at-B35-postB17-
1M-death-207lines.log): the B17 build's killer ladder at 100 kS/s
SURVIVED its full march and stopped clean (the old death march); the
1 MS/s regression died at t=40 s under heavy wire-gap churn — the run
the P0 was plausibly firing in. Card B36 is the acceptance bench.

The battery: static #216 (216 checks), mirror M26 (26/26), the r282ae
mirror wired into the battery after it was found drifted stale (its
B3/B4 pinned the R282ah-era shape — nothing ran it).


## PART B21 — the third outside report (the R282au audit), judged; the verified finds landed

He brought a full from-zero audit embedded in the bench log itself
(docs/logs/bench-2026-10-09-r282au-audit-plus-1M-death-1232lines.log —
lines 202+ ARE the audit). The verdicts, each by code or by number:

**TRUE (and landed this round):**
1. CM-1, the arithmetic death — VERIFIED to the byte: the staging
   ladder's rung after 1<<27 is a double[268,435,456] = 2,147,483,648
   bytes, 57 bytes past the .NET Framework single-array ceiling; the
   code's own R282ao comment recorded the death (13:32:49, buf= past
   133.55 M) and admitted LOG-ONLY. The ceiling branch existed but
   targeted int.MaxValue-1 ELEMENTS — a fantasy the allocation death
   reached first. THE FIX: MaxStagingElements = 1<<27 (the last
   allocatable rung); the ladder stops there; the ceiling branch
   (keep the newest, counted, never silent) finally engages; a
   legal-rung OOM falls back to the current ring. His no-drop law
   holds through the honest 1 GiB depth — the death alternative
   loses EVERYTHING, the anti-law.
2. F-07, the naked threads — VERIFIED: the pump thread and the drain
   worker had no catch at all; any fault was a silent process death.
   Both name themselves now; the drain stops the run ORDERLY through
   the UI's own Stop after 10 straight named faults. A silent death
   is no longer possible from either thread.
3. F-03.2 — the audit found the gap, and it was OUR OWN B17
   incompleteness: the drain still baked XPosSeconds into the DATA
   time (skew + xpos at the feed) while B17 subtracted it from the
   window — the two CANCELLED: the Pos-X slider was a no-op, and
   every change opened a shifted epoch (their knob mechanism, live).
   The feed carries the SKEW ONLY now (the math line: zero — its
   position was never physical). The B17 law is complete: xpos
   exists in exactly one place, the window.

**TRUE as observation (the parked hunt's own record):** CM-2 — the
heap corruption with the UDP thread's allocation as locator only;
their binary work (VXccelEngine2D.dll: 2,528 P/Invokes, 408 pinned
method bodies — the only native writer inside the managed heap,
loaded in the death session's ModLoad) names the same street our
forensics did. Their AVX correction is accepted and recorded: the
extreme resamplers are OPT-IN (grep over our source: zero hits) so
the AVX kernel family may never have run — and an earlier agent's
"global lever" A/B would have been a vacuous no-op.

**The new bench, on the B20 build:** the 100k run stopped clean; the
1M run died at t=23 s mid-ladder under heavy wire-gap churn (2-9
gaps/s) — with bw=0 in ALL 107 censuses: the P0's backward class
never fired; the death is the CM-2 class again, knob-correlated,
small staging. And their GC-rate insight is recorded as a bench law:
the death rate tracks the GC rate, not the corruption rate — any
memory optimization lowers the death rate WITHOUT curing the writer;
a green bench after memory work proves nothing.

**F-06 (the XY/persistence ring race) — verified in reading, real,
knob-triggered, DisplayMode 1/2 only (not this death's path):**
registered as the NEXT round (B22). F-04 judged by-design (the FIFO
keeps the newest; the heal fires rarely — log-verified). F-05/F-08..
F-13 recorded. F-14's corrections accepted — including the record
amendment that the B13 dump was taken with PageHeap OFF (any "PageHeap
did not trap the write" statement is weaker than it looked).

Their zero-code step (run ~*k in the existing B13 dump and look for
any thread inside the VXccel range) stays OPTIONAL, his call only.
Card B37 is the acceptance bench.


## PART B22 — HIS OWN ORDER: the runtime diagnostics system + the fourth report's fixes

He asked for it plainly («یک سیستم دیبای محور روش پیاده کنیم بفهمیم
کراش کجاست ... یک دیباگ حرفی روی تک تک نقاطش ... که کی کجا چه مقدار
چی بوده، مرحله به مرحله ... تحت یک آپشن دیباگ ... خصوصاً جایی که
آرایه‌ها پر میشن خالی میشن سایز میگیرن ... یا جایی که نخ‌های موازی
روی یک چیزی کار میکنن») — and it landed as SCOPEDEG, the runtime
trace:

**The hub** (Core/Diagnostics/ScopeDiag.cs): a preallocated lock-free
ring of 262,144 numeric entries (site + thread + three longs +
timestamp), armed by a volatile gate — OFF costs one volatile read per
site, marking allocates NOTHING (a diagnostics system that pressures
the GC would change the timings it watches). Sixteen watched sites,
his two spotlights first class: the ARRAY sites (the staging ladder's
growth and fallback, the mirror ring's restart and retention grow,
the epoch table's opens, the force-evict, the hole partial's exact
trim, the per-rewrite render census) and the SEAMS (the UI→worker
snapshot swap, the drain tick's heartbeat, the knob's step with its
rung/window/target, the gated overview read). The census carries
`diag=` every second while armed — the trail a SILENT native death
leaves in the log itself; every fault path (the drain tick catch, the
pump catch, the UI dispatcher, the domain handler, the orderly stop)
dumps the ring's tail with site totals. The OPTION is a checkable
Tools-menu item persisted by a marker file beside the exe (diag.trace)
— it stays on across the restarts a hunt needs, exactly his ask.

**The fourth report's verdicts** (two reports embedded in the log —
bench lines 1-146, reports 147+): the bench died at t≈17 s of the 1M
run under the ladder, SILENTLY again — no B21 fault line fired, so
neither the drain nor the pump faulted; the killer sits outside them.
Verified and fixed this round: (1) F1E — the overview envelope read
the mirror scalars with NO gate on a 250 ms UI timer (a torn
multi-field read); the whole walk now rides the line's leaf gate.
(2) F3E — SetXRange/SetYRange's `max <= min` is NaN-blind (every NaN
comparison is false); finite-and-ordered or the honest throw. (3) F1P
(the Persian report's own find, the arithmetic confirmed in
DeviceStreamSource): at a pull that ends on a hole boundary,
AdvanceWire jumps EmitWireIndex across the gap, so the reconstruction
`EmitWireIndex - chunkLen` returned S+G where the truth is S — the
pre-gap chunk landed G late and the hole vanished on screen
(consistent with bw=0 forever: S+G is never backward). The pull's OWN
wireStartIndex rides to the feed now (DrainSlice → the processor's
hint), and when the two disagree the discrepancy — the hole's own
length — lands in the ring as wire-anchor marks. Their other verdicts
accepted as records: no single proven killer; the staging OOM
historical and CLOSED by B21 (their F2 read a pre-B21 snapshot); the
sinc cost conditional and OFF in every bench (sinc=0); the
experiment ladder (E1-E9) parked with the hunt — and their §10's own
ask («log per rewrite (pts, buckets, epochCount, held) on the knob
path») is now a system, not a one-off.

The battery: static #218 (218/218), mirror M28 (28/28), and the THIRD
unwired-mirror hole found and closed (mirror_r282ag had drifted stale
since the A5 census rename — it is wired into its round now, like
r282ae and r282g before it).


## PART B23 — HIS FIRST PRIORITY: the build errors cleared + the V4 master report, judged

He pasted his own Visual Studio Error List into the log (21 errors, 1
warning) and asked for the errors FIRST. The verdict: **ONE real
compile error, everything else cascade.**

- **CS0103 'drop' does not exist** (SimpleLineChart 3229) — MY B22
  slip: the SitePruneEvict mark referenced `drop` one block outside
  its scope. Fixed: the mark sits INSIDE the force-evict branch now,
  and #219 pins it there. (The sandbox cannot compile — his Error
  List is the compiler this round, and it convicted me in one line.)
- **MC3074 ×20** (SimpleLineChart/DigitalLaneChart/ZoomToolbar/
  SimpleHeatmapChart tags missing) — pure cascade: the Charting
  assembly never built, so every XAML referencing it failed. Cleared
  by the one fix.
- **CS0414 LicenseManager._initialised write-only** — against his
  no-dead-code law. Fixed honestly: the field now GUARDS the
  once-contract the doc comment always promised (`if (_initialised)
  return;` — the runtime swap paths own every later change).

**The V4 master report (ARCH-AUDIT-OCSFFT-V4-MASTER), judged
claim-by-claim against the real code:**

| Their claim | Verdict |
|---|---|
| Bug 1: negative modulo on ring start index | **ABSENT** — every ring index is non-negative by construction: heads are ints in [0,cap), starts are monotonic longs ≥ 0, TryGetSample rejects g < start before the modulo, the prune fix adds (head+drop) with drop ≥ 0. No `h − N` pattern exists anywhere. |
| Bug 2: multi-thread race on DataSeries | **The described race ABSENT** (our series are UI-thread-only by the R282y law; the worker feeds the mirror) — but its SuspendUpdates recommendation is REAL and LANDED: every streaming Clear+Append pair (the fold, the heal, the restart, the parametric) now rides `using (series.SuspendUpdates())` — ONE atomic update and ONE invalidation per line per pass, and no render can ever observe the cleared-empty intermediate state. Four sites, the project's whole life paying double. |
| Bug 3: reload data on timebase change; use VisibleRange | **ALREADY OUR LAW** — the rewrite is budget-bounded, the axis rides SetXRange, and the 67 MB-per-step class died in B17. |
| Bug 4: width-based division / NaN in decimation | **ABSENT** — the fold is BUDGET-based (never pixel width); `!(right > left)` and `windowSamples < 2` return on degeneracy; the overview's `ActualWidth <= 0` law is pinned since the R251 era. |
| The timed compacting-GC watchdog | **REJECTED** — a background `GC.Collect(2, compacting: true)` on a timer schedules freezes into a hard-real-time stream and MASKS the very GC-surfaced signature the death hunt reads. Memory is bounded by construction (fixed rings, FIFO ceilings); the census mem= is the meter. |
| SciChart rules (FIFO, no per-point appends, no new series in the loop) | **already our law** (FIFO-ONCE, batch appends, B13/B20); AcceptsUnsortedData is legitimately true only on the parametric (X-Y) series. |
| The roadmap (SCPI server, Roslyn REPL, HAL simulator, phosphor, dual-timebase, plugin decoders, 30-stat measurements) | **PARKED in the queue** as product candidates — noting some of it already exists (the persistence mode, the deep-memory scrollback). Feature rounds, his call, never mixed with a fix round. |

An environment note for the record: numpy vanished from the sandbox
between turns (packages outside the workspace do not persist); the
four red rounds (R274/R277/R278/R279) were that, not code — reinstalled,
green again.


### PART B23a — his question «در رابطه با ایده هاش؟»: the ideas, judged against the codebase

The V4 report's roadmap was written without reading our code. The
verified inventory first (every claim grepped, this round):

**Already built — the report did not know:** the SCPI ENGINE
(Core/Automation/ScpiEngine.cs — parser, command table, the console
window, and ScriptHost driving the SAME engine), the IN-APP SCRIPT
HOST (C# compiled at runtime via the in-box CSharpCodeProvider —
their "Roslyn REPL" exists in the zero-NuGet form our standing rule
demands), SEVEN wire decoders (CAN, CAN-FD, I2C, I2S, DMX, JTAG +
IDecoder), the SIMULATOR (SimulationBackend + StreamSimulator — every
bench we run is already synthetic), the PERSISTENCE display mode
(Stage 4.5: Y-T · X-Y · persistence, with the decay combo), the
MEASUREMENT SUITE (MeasurementSuite/MeasurementMath: rise/fall,
widths, duty, rms, mean, stddev, percentiles, parameterized
thresholds), the RUNT TRIGGER (RuntTrigger + the unified engine + the
UI case + self-tests), the OVERVIEW strip and the DEEP-MEMORY ring.

| Their idea | Verdict |
|---|---|
| HAL simulator w/ fault injection (noise, droop, runt pulses, bad CAN/SPI frames) | **GOOD — the best bench idea.** The simulator exists; the fault-injection KNOBS are the missing 20% and would multiply every future bench (poison the stream on purpose, watch the guards eat it). Queue: 3rd. |
| Zero-copy System.IO.Pipelines + unmanaged memory | **REJECTED (for now).** We are already pooled/rent/capacity-lawed end to end; Pipelines on net472 is a NuGet for a need no profile has named — «بدون عدد نه نظریه». |
| Digital phosphor (persistence w/ hit-frequency color grading) | **HALF EXISTS** (persistence + decay); the warm/cold intensity grading is the real upgrade — a per-pixel accumulation pass. Queue: 4th. |
| Dual-timebase split zoom (deep view + independent zoom) | **GOOD.** The overview strip exists; making it a second interactive timebase maps cleanly onto the fold (two windows, two budgets). Queue: 5th. |
| Runt trigger | **ALREADY BUILT.** |
| Setup & Hold violation trigger | **THE ONE NEW TRIGGER** (zero hits in the tree). Needs the clocked pair the LA mode + decoders already provide. Queue: 2nd. |
| 30-stat live measurements (Mean/Min/Max/StdDev) | **LARGELY BUILT** (MeasurementSuiteWindow); the gap vs their list is a coverage card, not a build. |
| Dynamic plugin decoders (C#/Python, no recompile) | **C#-scriptable decoder = plausible** on the existing ScriptHost rails. Python = a bundled binary — against the standing rule. Queue: 6th. |
| Live packet table & filter | Decoder outputs exist; the filterable table is an upgrade round. Rides with 6th. |
| **SCPI over TCP/IP port 5025** (MATLAB / PyVISA / LabVIEW) | **THE BEST IDEA IN THE REPORT.** The engine, command table and parser all exist — the missing 10% is a TcpListener speaking IEEE 488.2 to the SAME engine. And it composes with OUR discipline: his acceptance benches (B38-class) become SCRIPTABLE from Python. Queue: 1st. |
| Roslyn REPL | **REDUNDANT** (ScriptHost) + the NuGet cascade we forbade. |
| AVX2 / AVX-512 vectorization | **MOOT — the tree targets net472.** The Framework JIT emits at most SSE2; there is no AVX2/512 to ban or to add. (Their "unaligned memory fault" is also wrong on x86 — unaligned vector loads are legal, slow at worst.) The SafeVectorMath SHAPE is correct if we ever move TFM; parked until a profile names a hot scalar loop. |
| GPU TDR / 60 FPS cap | Our render is timer-driven and budget-bounded (and B23 halved the invalidations); SciChart schedules its own loop. No action. |
| The timed compacting-GC watchdog | **REJECTED as designed** (scheduled freezes; masks the GC-surfaced signature the hunt reads). Its one honest kernel LANDED instead: the **census GC meter** — `diag=N ... gc=g0/g1/g2` (per-interval Gen0/1/2 collection deltas, and a GC-only second prints its line too — a silent death inside a Gen2 storm now leaves a number, not silence). |

**The product queue (his call, one at a time, never inside a fix
round): 1) SCPI-over-TCP 5025 · 2) Setup & Hold trigger · 3) the
simulator's fault-injection knobs · 4) phosphor color grading ·
5) dual-timebase zoom · 6) the scriptable decoder + packet filter.**


## PART B24 — his order «هر کدوم که بدرد میخوره پیاده‌اش کن» + «کد مرده ایجاد نشود»

The three features the V4-ideas verdict judged worth building — each
wired END-TO-END (Core engine -> UI surface -> living self-test),
because a feature without its wiring is exactly the dead code he
forbade.

**(1) SCPI over TCP, port 5025** (`Core/Automation/ScpiTcpServer.cs`).
The report's best idea: the ENGINE, parser and command table already
existed — the missing 10% was the IEEE 488.2 transport. A pure pipe:
line in -> the SAME ScpiEngine the console speaks (marshalled to the
UI) -> one response line for queries, nothing for commands. The laws:
LOOPBACK-ONLY (an automation socket, never a LAN service), one named
log line per executed command (the wire-console forensics law), every
client thread background (the server can never keep the process
alive), Stop() deterministic. The Tools toggle persists via the
`scpi.server` marker (the diag.trace law); the first command
MATERIALIZES the scope window if none exists — a cold-started
automation host still finds its instrument. **MATLAB, Python (PyVISA),
LabVIEW — and his own acceptance benches are now scripts.**

**(2) The fault injection** (`Core/Signals/FaultInjection.cs`). The
report's HAL idea reduced to its useful 20%: NoiseSigma (extra
Gaussian σ, on EVERY recipe kind — the recipe's own NoiseRms only
rides the tone-mix kinds), DroopPercentPerSecond (the sagging
supply), RuntEveryNPulses + fraction (the pulse that never fully
crosses — an adaptive-midpoint hysteresis detector, documented for
two-level signals). The chain order is fixed: droop -> runt -> noise
(the physical order). DETERMINISTIC (a seeded LCG; Reset replays) —
a poisoned bench is a REPRODUCIBLE bench. Wired into SignalRecipe
(Create wraps every kind; ToDict/FromDict ride; Validate guards),
the Signal Lab editor (four shared boxes), and three self-test
families (the sigma lands, the droop is linear, every-3rd-pulse is
the runt, chunking invariance, the recipe wrap).

**(3) The Setup & Hold trigger** (`Core/Signals/SetupHoldTrigger.cs`).
The report's ONE genuinely new trigger — zero hits in the tree
before. The trigger channel is the CLOCK, a second data channel is
chosen beside it: a data transition inside (c − setup, c] is a SETUP
violation (fires at the clock sample); inside (c, c + hold] a HOLD
violation (fires at the data sample). One conviction per clock edge;
a new edge supersedes any open window; chunking-invariant. The
capture loop feeds the PAIR (SetData before every clock sample —
the adapter's own contract). Type 11 in the trigger combo, the
family name registered, the file-replay path refuses HONESTLY (a
single-channel replay cannot carry a two-channel trigger). Seven
self-test laws (clean never fires; setup fires at the edge; hold at
the data sample; outside both windows is legal; the adapter; Reset;
the constructor's refusals).

**Not built, with reasons:** phosphor color grading, dual-timebase
zoom, the scriptable decoder + packet table — visual/product rounds
that need HIS eyes and his bench (cards, not code, until he calls
them). The AVX/SIMD chapter stays moot (net472 has no AVX to ban or
add); the timed-GC watchdog stays rejected (the meter landed in
B23a instead).

Battery: static **220/220** (new #220 pins every wire of all three
features), mirror **30/30** (M30 mirrors them).


## PART B25 — his order: the errors cleared + THE DEEP AUDIT («بی‌انسازی انجام داده ولی در مسیر واقعیش قرار نگرفته باشه»)

His Error List: **28 errors, ONE root.** The two CS0117
(`'SignalRecipe' does not contain a definition for 'Create'`,
SelfTestCases 31598/31606) killed the Core build; the six CS0006
(missing Core/Licensing/Transport DLLs) and the twenty MC3074s were
pure cascade — nothing else was wrong.

**The root, and his warning made real:** my B24 test called
`SignalRecipe.Create(...)` — but `Create` lives on **SignalFactory**
(SignalRecipe.cs:1092). The WRAP itself was always on the real path
(every Lab caller rides `SignalFactory.Create`: the play, the pair,
the AO outputs, the sweeps); only the test had the wrong class name.
Fixed — and pinned: #220 now demands `SignalFactory.Create(` in the
test source, so the class drift can never silently return.

**The deep audit — every recent claim walked to its real path:**

| The claim | The real path (verified) | Verdict |
|---|---|---|
| The fault-injection wrap | SignalFactory.Create ← SignalLab 1219/1320/1673/1824; CreatePair → Create ×2 (A and B); BuildChannelB round-trips the imperfection keys through ToDict/FromDict | **ON PATH** |
| IQ + imperfections | CreatePair's IQ special case (the orthonormal law) BYPASSED the wrap — imperfections on an IQ recipe were silently ignored | **WAS A SILENT BYPASS — now REFUSES LOUDLY in Validate** (his silent-skip law) |
| SuspendUpdates ×4 | SetParametricData (Audio/Correlation/Fft/Filter/Fra… 8+ windows); RebuildStreamFromMirror (OW 7611); RenderStreamWindow (OW 7780/7792 — the hot render path); RestartStreamKeepingSeries (OW 9810 — the rolling restart) | **ALL ON PATH** |
| Setup & hold | 12 combo items; no range rejection; the parse block → case 11 → the pair law (SetData at 4058, Feed at 4062 — THE capture loop); file replay refuses honestly | **ON PATH** |
| F1E (the overview gate) | SLC 2637 → 2656 → RedrawOverviewEnvelopeInner 2765; DigitalLane's overview is a DIFFERENT structure (no mirror epochs) — not the same bug class | **ON PATH** |
| F3E (the NaN guards) | SetXRange 1730 / SetYRange 1741 — the finite-and-ordered law | **ON PATH** |
| F1P (the wire anchor) | wireStartHint flows 7336 → 7471-7487 (hint-wins + the SiteWireAnchor mark) | **ON PATH** |
| The GC meter | CensusField on the live census line (OW 9440) | **ON PATH** |
| The SCPI server | ExecuteScpiOnOwner uses OnCopyCensus's own proven idiom (ShowInstrument + \_instrumentWindows) | **ON PATH** |

**An honest boundary, recorded:** the fault injection poisons the
SIGNAL LAB path (its chart, the AO outputs, record-to-capture). The
scope's WIRE ingestion (the board, the pump, the staging ladder) is a
different layer — the bridge from a poisoned lab signal to the scope
is RECORD TO CAPTURE → file replay. Poisoning the WIRE stream itself
would be a StreamSimulator hook (a future card, his call).

Battery: static **220/220** (the #220 audit pins), mirror **30/30**
(M30f).


### PART B25b — the CS1002: the swallowed semicolon

His next Error List: 28 errors, ONE root again — **my own B25 fix
replaced `SignalRecipe.Create(recipe)` with a text ending in a
comment, and the statements' original trailing `;` landed INSIDE the
comment** (`... always here);`). The two lines looked complete and
compiled to nothing — CS1002 at 31598/31606, the Core build dead,
the CS0006/MC3074 cascade behind it. Fixed: the semicolons ride
BEFORE the comments, and #220 + M30g pin the exact statement forms
(`ISampleSource wrapped = SignalFactory.Create(recipe);` and the
clean twin) so a replacement can never swallow a terminator again.
The lesson, recorded: a text replace that ends in a comment EATS
whatever follows on the line — the pin, not the promise, is the
guard.


### PART B25c — his console ran the suite: 2858/4 — the four verdicts

His console executed the living self-test (the loop the no-dead-code
law exists for) and convicted FOUR failures — three test bugs of
mine, and **one REAL product bug my text checks could never see**:

1. **THE WIRE CARRIED A BOM (REAL — his catch):** the *IDN? response
   arrived as `ï»¿ENF,...`. `Encoding.UTF8` carries a BOM preamble
   and StreamWriter writes it before the first line — three garbage
   bytes polluting the FIRST response a real client (PyVISA, MATLAB)
   ever reads. Fixed: the wire is bare UTF-8
   (`WireEncoding = new UTF8Encoding(false)`). The living test earned
   its keep: no grep could have found this.
2. **`RUN` is not a mnemonic** — the engine speaks `ACQuire:RUN`; a
   bare RUN queues -113 (his console proved it with the error text).
   The test now speaks the engine's real language.
3. **The droop probe read d[1900] out of a 1000-sample block** —
   IndexOutOfRange at 31546. Generate(2000): the 1.9 s probe needs
   the samples it reads.
4. **The Reset law fed the WRONG stream** — `data` still held case
   (e)'s VIOLATION stream, so the "leak" was the test's own fault.
   The law re-arms its own legal (d) stream explicitly.

The engines themselves — the transport, the fault injection, the
setup&hold trigger — were all acquitted: 2858 checks passed. Pins:
#220 carries the no-BOM law, the real mnemonic, the droop samples
and the Reset law's own stream; M30h mirrors them. The suite total
now reads 2862.


## PART B26 — his crash log: TWO hard deaths, both at a timebase knob, zero managed trace — and the GC meter's first acquittal

His log (191 lines, archived) carries two sessions and a verdict
bigger than the crash itself:

**SESSION 1** (dial 100k, small windows): the ladder climbed
500 µs -> 10 ms/div; at 22:25:38.011 the knob line for 10 ms/div
printed — and NOTHING followed. No census for t=22 s (due ~0.9 s
later), no FAULT DUMP, no stop, no error. The next line is the new
process 8.5 s later. **SESSION 2** (the full 1M scenario): the run
SURVIVED dial 1M, mirror 2.31 MS/ch, 11+ seconds (the old nemesis
died at t≈17 s — no acquittal yet, but no reproduction either),
wire-gap bursts and fps 6-8 degraded-but-alive — and the log ends
0.3 s after another knob line (10 ms -> 5 ms/div at 1M). Both
deaths: **<=1 s after a timebase knob turn.**

**What the diagnostics he built ACQUITTED (the last census before
death, t=21 s):** gc=**4/0/0** — no GC storm (the B23a meter's first
real verdict), mem=414/153MB (no memory wall), xe=0/0ms, ep=1/1,
lag=0.0s, heal=0, drop=0. Every managed metric pristine. The B22
dump paths never fired (no pump catch, no UI-unhandled, no
domain-unhandled) — a managed exception would have logged. The
census timer itself died with the process.

**The verdict:** a HARD NATIVE death on the render path after a
window change — the DirectX/VisualXccelerator stack the prime
suspect (an AV there kills the process with zero managed trace; the
startup log itself says "GPU (VisualXccelerator) / DirectX 11 /
force-wait for GPU — on"), a stack overflow the understudy. The
in-memory ring dies with the process, so the hunt gets the
**sub-second fence**: the FIRST render at a new window now writes
`render fence: BEGIN` before the fold and `render fence: DONE` after
the axis pin (one pair per knob turn, nothing per steady tick,
flush-per-line) — the next death names its half: inside the
fold/append, or at/after the axis push into the native render pass.

**Card B41** carries the three acts his machine can do that this
sandbox cannot: the Event Viewer's own record of the native death
(Application log, Event ID 1000: the exception code — 0xC0000005 AV
vs 0xC00000FD stack overflow — and the faulting module), the
SOFTWARE-RENDER trial (the setting already exists — if the ladder
survives on the software renderer, the GPU stack is convicted BY
EXPERIMENT), and WER LocalDumps for a real minidump.

Battery: static **221/221** (#221 — the fence + the experiment's
availability), mirror **31/31** (M31).


## PART B27 — his 2 ms/div verdict, the freeze question answered, and the last-round declaration

### (1) «یک دهم سیگنال رو روی چارت می‌بینم» — his own census convicted it

The xq minima in his log: **-55 ms on a 20 ms window** (2.75 windows
ahead) and -61/-186/-422/-449/**-943 ms** on the big rungs — the axis
racing PAST the newest data, the trace a sliver at the left of a
mostly-blank chart. The mechanism: the axis basis is the DRAWN-edge
latch (`_drawnSpanRightSeconds`), refreshed only at rewrites — a
retention retarget mid-ladder (every knob turn resizes the mirror)
left the latch a whole window ahead of the fresh edge. Steady small
windows were healthy (xq=0..3 ms) — the blank bites exactly when he
LIVES, on the knob.

**THE FIX (the DSO's own law):** in a live-follow view the axis
never leads the live edge by more than ONE SAMPLE — the clamp sits
at the pin's `right` computation; the B5 behind-law (never beyond
the pixels) is untouched. **THE METER:** `cov=` in the census — the
filled-bucket fraction of the window per channel (1.0 = full
coverage; his view reads ~0.10). The number that sees what the eyes
see, independent of what the axis believes — the next log names the
thin trace numerically or acquits the series entirely.

### (2) The freeze question — answered from his own log

«قبل از معماری جدید فریز نمی‌شد، چرا الان فریز میشه؟» The log's
answer: **the freezes are NOT in the rolling path.** Rolling at
100k/2ch reads fmax 50-140 ms, g95 ~50-79 ms — healthy. The two
freezes per session sit at: (a) **startup** (~1.9 s, once, before
any run, empty trail — first-frame/theme/GPU-surface init; on a VM
with D3D→Metal translation this is plausibly surface+shader setup),
and (b) **the zoom moment** (~2.2 s) — and both freeze windows
contain `automation peer ask #1/#10` INSIDE them: a UIA walker (the
VM's integration tools — Parallels clipboard/accessibility sync)
crawling the visual tree. The B14 suppressor keeps OUR peer cost
near zero; it cannot stop the walker's own crawl through WPF's UIA
core. Mitigation is environmental: disable the VM's Windows-app
sharing/accessibility sync, or the software-render trial (below)
which shrinks the surface the walker triggers rendering through.

### (3) The Gemini report — judged

RIGHT and useful: the **VM context** (Windows on a MacBook — the
DirectX→Metal translation layer is now the prime suspect for the
B26 native death, and the software-render trial graduates from
"an experiment" to THE decisive experiment); the Event Viewer
recommendation (= card B41); the UIA noise (real, quantified above).
WRONG (his own log refutes): the "SCPI server streaming 100kS/s" —
the SCPI server was IDLE (the log's SCPI lines are the self-test's
own loopback); the data rides the UDP pump (rx≈415 kB/s). The
config.json try/catch — already the law (the WARN lines ARE the
fallback working). SuspendUpdates — landed in B23. Thread
separation — already the architecture (worker feeds the mirror; the
UI renders; the census's tk/yld numbers are the proof).

### (4) His declaration — recorded

«این دیگه آخرین تسته، آخرین دیباگه؛ بعد از این روی معماری جدید از
اول کار می‌کنیم.» RECORDED as the plan of record: this is the last
debug round on this architecture; the next major effort is the
from-scratch rebuild, HIS call. What the rebuild inherits — the
real spec is not the code, it is: the 222-check static battery, the
2866-check self-test, the census (every meter his logs have ever
convicted a bug with: xq, xs, srs, gc, mem, xe, ep, and now cov),
the ScopeDiag ring + fault dumps, the render fence, and
docs/DESIGN_R282AT.md's law ledger. The meters were built for
exactly this handover.

Battery: static **222/222** (#222 — the clamp + the cov= meter),
mirror **32/32** (M32).


## PART B28 — the fence's first verdict + his order: the from-scratch architecture

His new log (633 lines, one session, archived): **cov= works** — 103
census lines at 100/100% (the B27 clamp returned the full trace; a
few 42-89% transients exactly at the rungs' first second), and **THE
FENCE CONVICTED**: every knob turn rode `render fence: BEGIN -> DONE`
(managed fold + append + axis pin survived), and the log ends right
AFTER the third DONE — at 23:28:45.447, following TWO knob turns 8 ms
apart (2 ms then 5 ms). The verdict: the death sits INSIDE the
native render execution that follows our completed UI tick — the
SciChart/VisualXccelerator -> DirectX11 -> (VM) Metal path rendering
back-to-back series rebuilds + axis re-ranges. The rapid-double-turn
is the trigger signature across all three deaths. GC, memory, managed
exceptions, coverage: all acquitted by the meters he now owns. The
decisive acts stay B41-3/4 (Event Viewer ID 1000 + the
software-render trial).

**HIS ORDER** — the from-scratch architecture question («از ورودی تا
نمایشگر… چه معماریی؟… روش‌های استاندارد برای حداکثر پایداری و
دقت») — is answered by **docs/ARCH_NEXTGEN_ANALOG.md**: the ten
decisions (the process triad with an MMF ring so a render death never
kills acquisition; the SPSC lock-free ring with versioned immutable
snapshots; the ingest-time min/max pyramid — the fold dies; gap-aware
LTTB; measurements on RAW data only, the Tektronix law; an
own-software-raster default render with GPU/SciChart as an optional
ISOLATED backend; the command-bus state machine with debounced
timebase application — the rapid-double-turn trigger dies by design;
the sample-count clock; signed byte budgets; host-resident telemetry)
+ the keep-list + the four decision experiments + the five-phase
plan, each on standards (Chromium GPU process, LMAX single-writer,
mip-map/MinMaxLTTB, gp_lttb, Tek display processing). This is the
handover the meters were built for.

Battery: static **223/223** (#223 — the architecture document's law
pins), mirror **33/33** (M33).


## PART B29 — his road-ahead order + the z.ai review, verified and integrated

**The z.ai document (584 lines, archived)** — judged by the standing
law (every external report verified against the code before
acceptance): **its best external review yet, and its top hypothesis
is now a live rival to the B26 GPU verdict.**

- VERIFIED (all four anchors check out verbatim): the B30-a dump
  verdict comment (the corruption boundary INSIDE the automation
  neighborhood — a dead AutomationPeer[64] + 24 zeroed bytes where an
  object header should be + a live MARKED AutomationPeer[128] with
  the same children); the honesty admission that the SURFACE CHILD
  still fabricates peers (element-from-point) while our counter only
  counts the parent; the per-line File.AppendAllText logger (the
  mid-line truncation forensics); the live swap branch in
  RestartStreamKeepingSeries.
- Its H1 (UIA storm + GC heap corruption, ~66 asks/s from a real
  client — on his VM, the integration tools) is the ONLY hypothesis
  with direct dump evidence; its H4 demotion of my GPU verdict is
  fair (our own A/B was a PERFORMANCE instrument, not a crash A/B).
  THE HONEST POSITION: H1 and the GPU/Metal path both stand open;
  the WER dump + Event Viewer (B41/B43) discriminate between them.
- **LANDED NOW (its P0-a and P1-b — cheap, verified, and they serve
  the hunt while the rebuild is designed):** (1) QuietSciChartSurface
  — the child surface's peer is suppressed exactly like the parent's
  (the admitted hole in B14's mitigation is closed; the ask counter
  keeps the effect measurable); (2) the knob SETTLE law — one heavy
  application (retention ask + SiteKnob fence + the log line + the
  record-window publish) per settled gesture, 120 ms after the last
  rung; the window itself still redraws instantly. The
  five-retargets-in-171-ms LOH storm dies by design.

**The .NET target (his suggestion, researched):** .NET 8 AND 9 both
end support November 10, 2026 — one month away; .NET 10 LTS runs to
November 14, 2028. The decision is net10.0-windows (Phase 0), which
also un-moots the SIMD chapter (real AVX2 with scalar fallback on
modern JIT). ARCH_NEXTGEN_ANALOG.md carries the v2.0 addendum: the
debug-from-zero doctrine (no code without a meter, deterministic
replay, edge contracts on day one, structural skepticism, an
acceptance card with numbers for every behavior change), the task
ledger (docs/TASK_LEDGER.md — his own warning that task management
itself was a crash cause, made into an instrument), and the phase
gates -1..4.

Battery: static **224/224** (#224 — the quiet surface + the settle
law + the ledger), mirror **34/34** (M34).


## PART B30 — the CLR death certificate (his B43 evidence run: the breakthrough he hoped for)

**The run** (archived: `docs/logs/bench-2026-10-10-clr-death-verdict-1ms-ladder-1017lines.log`):
standalone, no debugger (the B43 protocol — also the first clean-exe
bench in project history, card B31's session 1), build R282+B29, the
full ladder: 100 kS/s → **1.00 MS/s** (the top of the rate ladder,
first time reached), windows 2 ms → 10 s → a final fast descent
5.5 s → 2.2 s → 1.1 s → 112.5 ms in ~2.7 s, mirror to 4.19 MS/ch,
**13 settled knob gestures — every one survived** (the settle law's
first field data: ONE "Timebase settled" line per gesture; the old
five-retargets-in-171-ms storm is gone), 157 s of streaming, wire
4.05 MB/s, mem 1319/983 MB at the end, gc 10/3/0, gen0 8-10/s.

**The death** — 0.8 s after the last managed landmark (fence DONE,
11:06:18.691; the CLR died 11:06:19.5 local = 07:36:19.5Z):

- `.NET Runtime` event 1023: "internal error in the .NET Runtime at
  IP 00007FFAF642108A (00007FFAF6320000) with **exit code
  80131506**" — **ExecutionEngineException**, the CLR deliberately
  killing itself over corrupted internal state.
- `Application Error` event 1000: faulting module **clr.dll
  4.8.9310.0** (Framework64 v4.0.30319), exception **0xc0000005**
  (access violation), fault offset **0x10108a** — the SAME address
  as the 1023 IP (00007FFAF642108A − 00007FFAF6320000 = 0x10108A):
  one fault, two views.
- WER APPCRASH bucket captured; a WER minidump exists in the
  ReportQueue. Faulting path confirms the standalone exe.

**The verdict — what dies, what survives:**

1. The B26/B28 pure-GPU verdict ("death inside the native render
   path, DX11→Metal") is **retired as the DIRECT cause**: the
   faulting module would have been d3d11/dxgi/driver/Parallels — it
   is the CLR itself.
2. z.ai's H1 exact prediction (c0000374 heap-manager corruption) is
   **not the literal code** — but its CLASS is exactly what
   happened: corrupted CLR/GC state, detonating on the next walk
   (0.8 s after DONE, gc gen0 8-10/s — the next collection hit it).
3. The refined truth: **something planted damage in the CLR heap;
   the CLR detonated later.** Two live planters: (a) the native
   interop boundary — SciChart's VisualXccelerator scanning the
   managed FIFO buffers (2.1 Mpts × 2ch) during rapid window changes
   at 1 MS/s while the GC relocates/pins under 983 MB managed — the
   textbook ExecutionEngineException shape for WPF chart apps; (b)
   the UIA marshaling storm — **still raging in standalone**: the
   parent detector counted asks #1 → #8000 (~51/s sustained), so a
   real UIA client walks the tree on his VM; the B30-a dump (dead
   AutomationPeer[64] + 24 zeroed bytes) was damage in exactly that
   neighborhood. The app survived the storm for 157 s — weaker as
   the immediate trigger, not yet acquitted.
4. The B29 patches' first verdict: the knob storm no longer kills —
   13 settled gestures, zero fence failures (BEGIN/DONE pairs
   intact; the one dangling BEGIN is the 1 MS/s restart re-arm).
   The death MOVED to the extreme corner (max rate × fast window
   descent × max memory × max GC pressure) — the envelope's edge,
   not a gesture any more.

**The consequences (the plan holds, now with hard evidence):**
Phase 0 (net10.0-windows — his standing order) replaces this entire
runtime; the ExecutionEngineException class on Framework 4.8 is moot
on the modern CLR. D5 (software raster default, GPU/SciChart
isolated) removes planter (a) from the default path. The two cheap
controls on the current line: the software-render A/B at the same
1 MS/s descent corner (B44 — if it survives repeatedly, the
interop planting is confirmed), and Windows Update (his clr.dll
4.8.9310.0 vs the latest 4.8.9xxx security build). The full dump —
if C:\OcsFFT-Dumps caught one — names the exact CLR subsystem
(GC vs JIT vs marshaler) and closes the planter question.


## PART B31 — the autopsy: the heap corruption is REAL, named, and narrowed to one active suspect

His local cdb run on the 1.7 GB dump (archived verbatim:
`docs/logs/autopsy-2026-10-10-cdb-18236.md`) closed every open
question of the B30 certificate:

**The death stack (native, thread 22 = the UDP receive loop):**
`OnDatagram → JIT_NewArr1` (an array allocation — most likely the
`before = new int[sessionChannelBytes.Length]` snapshot at the
method's head) `→ GCHeap::Alloc → try_allocate_more_space →
GarbageCollectGeneration → gc1 → mark_phase → GcScanRoots →
EnumGcRefs → GCHeap::Promote → find_first_object → AV (c0000005)`.
Bucket: `INVALID_POINTER_READ_c0000005_clr.dll!
WKS::gc_heap::find_first_object`. `!pe`: ExecutionEngineException,
HResult 80131506 — exactly the B30 event-record verdict, now with
the full stack.

**The planted damage (!verifyheap walked the whole heap):**
a live object at `0000019A58D37BA8` — a root ON the UDP thread's
stack (a local of OnDatagram) — carries the method-table pointer
`4062F6A4F440AF1C`. That is not a pointer; decoded little-endian it
is four int16 values (−20684, −2880, −2460, +16482) — all inside
our 16-bit RAW ADC range (cfg said adc=16b/RAW), or as a float pair
(13.18, −820.7). Signal-like bytes over a managed object header.
Honesty: any native writer's garbage can look like anything — the
value is SUGGESTIVE, not proof. The chain's last good object:
`0000019A58D320C0`.

**The narrowing (the decisive part):**
1. Our entire src tree is **100 % safe-mode C#** — zero `unsafe`
   anywhere, zero `AllowUnsafeBlocks` in any csproj (grep-verified).
   Safe code CANNOT write an object header; the CLR enforces array
   bounds on every access.
2. The complete inventory of native boundaries WE own (grep
   DllImport/GCHandle/Marshal): **WaveOutSpeaker** (winmm + pinned
   buffers — used only by the Signal Lab window; the death run was
   the scope ladder and the log carries ZERO audio lines → dormant),
   **FftaNative** (the native FFT bridge — called ONLY by the
   self-test, which passed 2866/2866 at startup → dormant during
   the run), **Performance.cs** (timing queries → read-only).
3. Therefore the writer of the corruption was native code ACTIVE
   in-process during the run — and exactly one heavy native path
   was active: **the render stack (SciChart v6 VisualXccelerator →
   DX11 → the Parallels Metal translation)**, the only component
   that pins and walks our multi-million-point managed buffers at
   high frequency.

**The verdict, final form:** the B26/B28 family returns — not as
the killer (B30 stands: the CLR detonated), but as the PLANTER.
z.ai's mechanism (planted corruption + GC detonation) is CONFIRMED;
its UIA content is weakened (no automation-neighborhood evidence in
this dump — the victim is a transport local; the storm raged at
~51 asks/s but its writes ride safe marshaling); its literal
c0000374 was wrong (the truth is c0000005 inside find_first_object).

**The decisive experiment is now B44 step 1:** the software-render
A/B ×3 at the same corner. Software rendering keeps the whole draw
path managed/CPU — no DX pinning, no Parallels translation.
Survival ×3 convicts the DX path as the planter; then D5 (software
raster default) graduates from architecture to immediate
mitigation, and T-4 (net10.0-windows + the isolated optional GPU
backend) remains the permanent fix. The cheap controls after it:
Parallels Tools + GPU driver + Windows Update (.NET 4.8).


## PART B32 — the software-render death + his Time-Division ruling: the dwell law

**The A/B he ran** (archived: `docs/logs/bench-2026-10-10-software-render-death-violent-knob-2517lines.log`):
SOFTWARE renderer confirmed in both sessions ("SciChart renderer —
SOFTWARE (VisualXccelerator disabled by config)"), self-test
2866/2866, then:

- Session 1 (13:39–13:43): the full ladder, then the VIOLENTEST
  timebase gesture in project history at only **100 kS/s** — nine
  window changes in ~2.5 s including a down-up-down wiggle
  (11s→5.5s→2.2s→550ms→225ms→**11s**→5.5s→1.1s) — last managed
  landmark: fence DONE 13:43:30.779. The event record: **clr.dll
  c0000005 at 13:43:31** — one second later. **The process died
  WITHOUT the GPU draw path.**
- Session 2 (13:43–13:48): 19 gentler settled gestures, three
  config-change run stops, dial to 1.00 M, windows to 10 s,
  descent — **survived everything and exited cleanly.**

**The verdict shift:** the SciChart-GPU draw path is ACQUITTED as
the NECESSARY planter (death without it). Purity note, honest:
ApplyEngineTuning still restarted the idle Vx engine (D3D11) in
software mode — but no surface attached to it; the DRAW was
managed. The remaining writer candidates: the CLR itself under
the churn (GC/LOH under 5500 datagrams/s — the class the Windows
Update control targets), WPF's own composition (milcore is always
D3D, even for software-drawn content, through the Parallels
display driver), and the still-raging UIA storm. What unifies
EVERY death in history is no longer the rate or the renderer — it
is **the violence of the timebase gesture**: his own hypothesis,
word for word («some fast changes are fine, some fast changes
kill» — because the gesture is the driver, and the writer is a
race that only sometimes connects).

**The dwell law (his proposal, implemented — R282at-B32):** the
APPLIED window may change at most once per **350 ms**. During the
dwell the readout follows his hand live; the chart holds its
window; the LATEST rung lands when the dwell expires; trigger
mode and the stopped scope stay immediate. A meter counts every
absorbed rung and reports it on the settle line
(`dwell=N rungs absorbed`) — his next log PROVES the law worked,
and if the deaths stop while the meter shows absorption, the
driver hypothesis is CONFIRMED with numbers. A bench knob's
detent, by design — his own standard.


## PART B33 — the run-start death, the untested dwell, and the migration order

**His bench** (archived: `docs/logs/bench-2026-10-10-runstart-death-build-uncertain-1655lines.log`):
SOFTWARE renderer on again, self-test 2866/2866, then five runs by
stop/run cycling — 2 ms, 100 ms, 50 ms rolling, one TRIGGERED
(20000S), 200 ms rolling — with **zero mid-run knob gestures**
(that is why the log carries zero settle lines: the dwell law was
never engaged, it remains UNTESTED, not failed). ~1 s after the
last Run start (window 200 ms, first census second), the process
died: the `.NET Runtime` 1023 event carries **IP 00007FFAF642108A
— the byte-identical instruction to the B30 dump's**
(`clr!WKS::gc_heap::find_first_object+0xea`, clr.dll 4.8.9310.0).
The UIA storm was present as always (asks past #5000 in ~3 min).
Build attribution: indeterminate from the log alone (cov= present
= B27+; nothing discriminated B28 from B32) — fixed structurally:
**BuildInfo.Id now bumps every round (R282.33) and the exe version
rides the Event-Viewer records (0.1.33)** — a log line, a census
row and a crash record each name their build from here on.

**His two rulings this round:** (1) his Windows is fully updated —
no updates exist for it — so clr.dll 4.8.9310.0 is the LATEST his
system offers: the "stale CLR" control is closed, and every
remaining suspect (the GC detonation itself, the churn plumbing,
WPF's composition, the UIA marshaling) lives INSIDE the Framework
runtime. (2) His order: **move to the newer .NET now.** That is
exactly T-4 — and B30/B31/B32/B33 together make it not just a
port but the decisive experiment: if the ExecutionEngineException
class dies with the runtime, the runtime was the whole story; if
it survives on .NET 10, the planter is SciChart/WPF-side native
interop and D5/D1 rise to immediate priority.

**The migration kickoff (researched 0-to-100, documented in
`docs/MIGRATION_NET10.md`):** all five projects are ALREADY
SDK-style csproj (the flip is a TFM change, not a format rewrite);
SciChart WPF v8+ officially supports .NET 6/7/8/9/10 and its
net6.0 builds are forward-compatible with .NET 10 (the repo
carries only the net462 DLLs — the net6.0 folder from the same
SDK zip drops in); the audit found exactly three code blockers:
the JavaScriptSerializer read path in Json.cs (5 consumers —
System.Text.Json is IN-BOX on .NET 10, the zero-NuGet law holds),
the ScriptHost's in-box CodeDom compiler (does not exist on .NET
— the Script Lab feature-flags off in stage A), and AppDomain
members (all available on .NET 10 — verified at build). Staged:
his SDK install (B45) -> Core+Transport multi-target pilot ->
Charting+App flip -> the ladder bench on .NET 10.


## PART B34 — his rolling-mode verdict + the Claude report: verified, adopted, and the convergence recorded

**His bench observation** («سلکتور تایم دیویژن روی چارت تغییر خاصی
اعمال نمی‌کرد در مود رولینگ، ولی در سینگل و استاپ کار می‌کرد») —
the mode pattern is EXACTLY the B32 dwell gate's surface: single
(trigger mode) and stopped rungs were exempt from the gate; rolling
rungs were absorbed wholesale. The law worked as designed but felt
dead — the owner's verdict. **B34 refinement:** the LIGHT window
fields (sdiv index, window seconds, follow width, display samples)
follow his hand LIVE again in every mode — the chart answers the
knob instantly — and the dwell law now guards only the HEAVY
application (the retention ask, the fence mark, the record-window
publish — where the LOH storm actually lived), still rate-bounded
at 350 ms with the same `dwell=N rungs absorbed` meter.

**The Claude report** (archived: `docs/logs/external-model-report-
2026-10-10-487lines.log` — read-only static review + log forensics
of the OLD 22:24-22:27 era, confidence-tagged throughout):

- **A CONFIRMED PREDICTION** — the strongest credibility mark: its
  H5 said "Event Viewer would show .NET Runtime 1023/1026 or
  Application Error 1000 with clr.dll as faulting module." That is
  EXACTLY what B30/B31/B33 later proved (1023 + clr.dll c0000005,
  twice at the byte-identical IP).
- Its Phase A/B we had already done and exceeded: A-1 (Event
  Viewer) and A-5 (WER dumps) are the B29b-B31 evidence chain (with
  the exe-name correction it lacked); B-1 (the software-render A/B)
  is the B32 run — which RETIRED its H1 (the SciChart-GPU path as
  the necessary planter): the process died without the GPU draw.
- **ADOPTED NOW:** (1) its D4 finding — the startup identity line:
  `Host identity — Win ... · GPU name · driver · VRAM · GC · SciChart
  build` (HostIdentity.cs via WMI + ChartingBoot.
  DescribeLibraryVersions; failure-tolerant, logged once); (2) the
  B34 live-window refinement above (his own verdict, which the
  report's E5 debounce idea also pointed at).
- **RECORDED AS LEADS (not blind changes):** C1/E1 — the 2.1M-point
  FIFO used as a plain replace-buffer (≤16k points appended per
  pass; the FIFO semantics never used; ~32 MB/line of native-side
  exposure for nothing) — a candidate mitigation for the migration
  era on SciChart v9; H2/C3/E4 — fresh arrays per pass (the reused
  _windowX/_windowY handed to Append); E2 — resampling-mode none;
  E3 — a NaN-free stream variant; E6 — window-level peer null; its
  Phase D — the SCPI knob-stress harness (ledger T-9); C1/C2/C3
  instrumentation — the crash sentinel + the MMF-backed persistent
  trace (matches our ARCH D9); L1 — the orderly stop mislabeled as
  ERROR FAULT DUMP.
- **PART II CONVERGENCE (the design validation):** independently —
  from the same evidence, without seeing ours — it reached our
  architecture almost point for point: two processes with a
  supervisor (D1), SPSC rings + single-writer ingestion (D2), the
  immutable min/max pyramid built at ingest with ~13% overhead
  (D3), measurements on raw chunks (D4/Tektronix), an owned or
  isolated renderer with FIXED-size buffers (D5), the command/epoch
  state machine where the knob is a viewport-only command (D6/D7),
  gaps as first-class citizens, and budgets-as-tests (D10). Its
  technology recommendation (stay .NET: unmanaged slabs + Span +
  SIMD, engine discipline, own renderer later) matches our
  migration path. **New ideas folded into the ARCH:** ETS for
  repetitive RF; digital-phosphor via a GPU histogram texture;
  sub-sample trigger position (trigFraction, TDC); optional
  board-side peak-detect/boxcar default OFF; ±25% hysteresis on
  pyramid level selection; windowed-sinc at the query output when
  samples/pixel < 1; credit-based flow control; capability
  negotiation on connect; the knob/zoom fuzzer as a permanent
  harness.


## PART B37 — the gesture theory retired, with numbers; the migration is the only lever left

**The run** (archived: `docs/logs/bench-2026-10-10-r28236-planphase-death-1612lines.log`):
build **R282.36** (the stamp's first crash — the event record says
`0.1.36.0`, attribution by inference is over). The identity line's
first field data: **Intel HD Graphics 530 · driver 30.0.101.1338 ·
1024 MB VRAM · GC workstation · SciChart 8.0.0.27737** — the
standing question ("which GPU/driver was it?") now answered by the
log itself. The dwell law was ACTIVE ALL SESSION and the meter
proves it worked: `dwell=7 rungs absorbed`, `dwell=9`, `dwell=1` —
twelve settled gestures, every one survived. Peer asks passed
#11000 (the UIA client still walks).

**The death:** the last settled knob gesture was at **17:08:48** —
**2 minutes 50 seconds of knob silence** before the process died
at 17:11:38 (`.NET Runtime` 1023, exit 80131506; `Application
Error` 1000: clr.dll 4.8.9310.0, c0000005, offset 0x91b5e). The
dump he ran locally names the instruction: **`clr!WKS::gc_heap::
plan_phase+0xf9e`** — the SECOND GC-heap walk function to kill the
process (B30: find_first_object inside mark_phase; B37: plan_phase
— the plug-and-gap builder). Same class, new function: the
corrupted-heap walk detonates wherever the GC happens to be.

**The verdict:** his Time-Division theory — the hypothesis we
honored with the settle law (B29) and the dwell law (B32/B34) — is
now RETIRED AS THE NECESSARY TRIGGER, by its own meter: the law
held, the knob was silent for minutes, and the death still came,
18 seconds into a fresh 1 MS/s run at a 20 ms window (fps 5-7,
wire-gap bursts, the host receive path under stall). What survives
as the invariant across every death: **max-rate rolling churn on
this runtime** — exactly the corner the census always showed. Every
mitigation the Framework line supports has now been tried and the
class persists: peer suppression (parent + surface), the settle
law, the dwell law, the software renderer, a fully-updated OS
(his Windows has no updates left). The evidence chain is complete
and one-directional: the remaining lever is the runtime itself —
T-4 (net10.0-windows) and the ARCH rebuild (D1-D10).

**A historical correction, recorded honestly:** the B11-era
conviction ("FEEE 0xc0000005 INSIDE SciChart.Charting.dll at
0xf63b1b5e, a VerticalLineAnnotation layout pass") now looks like
the SAME CLR death misread through a no-symbol session — today's
full-memory dump with Microsoft symbols puts the numerically
identical low address (0xf63b1b5e) in clr!gc_heap::plan_phase.
The last datum that ever "convicted" SciChart is retired; the
record's blame now sits entirely on the runtime/GC boundary.

**Instrumentation honesty (a gap, noted not fixed):** the settle
log has blind corners — a knob turned while STOPPED never logs a
settle line (the tick's `!_running` guard), which is why the final
run's 50 ms → 22.5 ms window changes carry no settle lines. The
dwell law itself is unaffected (the stopped branch is immediate by
design); only the LOG has the corner. Not worth churn on this
runtime — the migration replaces the whole logging era.


## PART B38 — the second autopsy + migration stage A landed (the SDK is in)

**The 8048 autopsy** (archived: `docs/logs/autopsy-2026-10-10-cdb-8048.md`):
the full death stack names the GC-triggering allocation — and it is
the BCL'S OWN CODE: `UdpClient.Receive → Socket.ReceiveFrom →
SnapshotAndSerialize → IPEndPoint.Snapshot → JIT_New → GC →
plan_phase → AV`. Our thread, the framework's allocation. The
victim this time: object `00000291078E3EC8`, MethodTable
`FFFFFFFFFFFFFFA0` (pure garbage — not signal-like this time; B30's
victim carried ADC-range int16s). **The pattern across both dumps:
the corrupted object ALWAYS sits in the neighborhood of the UDP
receive thread's young allocations.** That thread allocates ~5500
byte[]/s + the BCL's snapshots; the corruption lands where it
lives. Also confirmed: this death ran with the SOFTWARE renderer —
the GPU draw path is acquitted TWICE. Every fact now points at the
runtime/GC boundary under max-rate churn; the migration is the
decisive experiment, and his SDK arrived (`10.0.401` alongside
`9.0.300`).

**Migration stage A — LANDED (opt-in by design):**
- Core + Transport now multi-target `net472;net10.0` behind
  `EnableNet10=true` (`dotnet build -p:EnableNet10=true`); the
  everyday VS flow builds net472 ONLY — zero package restores,
  zero risk to his workflow (stage B flips the default).
- Json.cs carries the net10 read path: System.Text.Json (IN-BOX —
  the zero-package law holds), tree shape-for-shape with the
  JavaScriptSerializer path (Dictionary<string,object>, object[],
  string, bool, long/double — never decimal: the round-18 law
  enforced on both runtimes).
- ScriptHost + its self-test case feature-flag off on net10 with
  an HONEST SKIPPED line (the in-box CodeDom compiler does not
  exist on .NET — the Script Lab awaits a Roslyn decision).
- System.Management rides the NuGet package on net10 only (WMI is
  in-box only on Framework; noted in MIGRATION_NET10.md).
- Card B48 is the acceptance meter: his `dotnet build
  -p:EnableNet10=true` for Core and Transport, output sent back.


## PART B39 — stage A completes: the B48 meter ran, the serial package lands

**His B48 run (SDK 10.0.401):** Core net472 GREEN, Core net10.0
GREEN (the whole math/model/automation body compiled clean on the
new runtime — 6 warnings, zero errors), Transport net472 GREEN —
and Transport net10.0 failed with exactly 4x CS1069:
SerialPort/Parity/StopBits/Handshake "forwarded to assembly
System.IO.Ports". That is not a bug — it is the expected seam:
serial lives in-box only on the Framework; on modern .NET it ships
as the System.IO.Ports package (the SDK facade literally points at
it). **Fix: the package (9.0.0) conditioned to net10.0** — the
same law as System.Management. A preflight audit of every member
we touch (ctor, IsOpen, BaudRate, BytesToRead, DtrEnable/RtsEnable,
Read/Write, DiscardInBuffer/DiscardOutBuffer, the three enums,
GetPortNames) confirms all ship in the package unchanged, and no
classic dead API (Thread.Abort / AppDomain / RegisterWaitForSingleObject)
hides anywhere in Transport.

**The 6 warnings, triaged (all stay, all benign):** SYSLIB0051 on
Codec.cs is the legacy serialization ctor the net472 ISerializable
pattern requires — warning-only, both runtimes accept it.
CA1416 x5 on HostIdentity.cs flags WMI as Windows-only — TRUE and
by design (the app is Windows-only); stage B's net10.0-windows
TFM sets SupportedOSPlatform("windows") automatically and the
warnings go quiet on their own.

**Card B49 is the re-run meter: Transport only. Green = stage A
accepted, stage B (Charting + App on net10.0-windows with the
net6.0 SciChart DLLs) is next.**


## PART B40 — stage A accepted (all four targets green); the stage-B changeset lands

**His B49 meter:** Core net472 GREEN, Core net10.0 GREEN,
Transport net472 GREEN, Transport net10.0 GREEN — 12 warnings,
every one from the triaged set (SYSLIB0051 + the WMI CA1416s in
PortEnumerator, exactly as predicted), zero errors. **Stage A is
ACCEPTED** — the whole no-UI body of the app compiles clean on
the new runtime.

**The stage-B preflight audit (static, the whole tree):**
- Licensing: a clean editions/gates library — zero framework
  references beyond Core; flips trivially.
- Charting: a TWO-FILE boundary (ChartingBoot + FpsMeter); every
  SciChart v8 API it touches (VisualXcceleratorEngine,
  VxRenderSettings, DirectXMode) ships identically in the net6.0
  build of the same version.
- App: 54 cs files + 47 XAML; the only AppDomain uses are
  BaseDirectory/UnhandledException (both exist on net10);
  Clipboard is WPF's own; no WinForms, no System.Drawing, no
  Registry, no ConfigurationManager, no WebBrowser anywhere; the
  one P/Invoke (winmm.dll, WaveOutSpeaker in Core) is
  runtime-identical on net10.
- The repo's SciChart Lib carries net462 ONLY — the net6.0 folder
  comes from his zip (card B50 step 1); every net6.0 reference
  and payload entry is TFM-conditioned, so the net472 flow never
  touches it and his everyday VS build stays exactly as today.

**The changeset (all opt-in behind EnableNet10=true, the stage-A
law):** Licensing -> net472;net10.0. Charting ->
net472;net10.0-windows with the SciChart references split per TFM
(net462 for net472, net6.0 for net10). App ->
net472;net10.0-windows with LangVersion 7.3 kept for net472 only
(net10's XAML codegen wants the modern default) and the runtime
payload split per TFM. Building the App with the flag builds the
entire tree both ways — one command, his machine is the meter.

**Card B50:** copy Lib\net6.0 from his SciChart zip + `dotnet
build ...App.csproj -p:EnableNet10=true`. Red output is data
(the proven B48->B49 loop); green means the app itself flips to
.NET 10 next, and then stage C — the death bench on the new
runtime, the decisive experiment.


## PART B41 — the B50 meter: Charting green on net10, the App's 4 errors answered

**His B50 run (the whole tree, one command):** Core net472/net10,
Licensing net472/net10, Transport net472/net10, Charting net472,
and **Charting net10.0-windows GREEN — the net6.0 SciChart DLLs
passed on the first try** (his Lib folder now carries net6.0+net462,
the copy was right). The App's net472 leg built; the net10 leg
failed with exactly 4 errors, all C# (the 47 XAML files passed
the net10 markup compiler):

- **2x CS0104 — 'ThemeMode' ambiguous between
  Enf.OcsFFT.Core.ThemeMode and System.Windows.ThemeMode.** WPF on
  .NET 9/10 grew its own ThemeMode class; our Core enum predates
  it. The codebase already solved this exact collision class twice
  (LicenseManager, ValidationError) with using-aliases — the fix
  follows the house idiom: `using ThemeMode = Enf.OcsFFT.Core.ThemeMode;`
  in MainWindow.xaml.cs, plus the defensive twin in SettingsDialog
  (his build showed only MainWindow, but both files import both
  namespaces — one full-compile surprise is not worth a round-trip).
- **2x CS0246 — ScriptOutcome / IScriptApi missing in
  ScriptLabWindow.xaml.cs:** stage A guarded Core's ScriptHost away
  on net10, and the App's Script Lab window still referenced the
  types. Fix per the stage law: the window becomes an HONEST INERT
  SHELL on net10 — six guards (the _api field, the constructor
  branch, OnRun, OnRunFinished, OnStop's engine lines, the whole
  ScriptApi class); Run answers with "the script engine is OFF on
  the .NET 10 pilot (stage B); the net472 build runs scripts". The
  editor, Open/Save/Example stay. His daily net472 build keeps the
  full engine. A preprocessor simulation (both define-states) keeps
  the file brace-balanced in both modes.

**The win-x86 note:** his CLI summary printed "App net472 win-x86"
— a dotnet-CLI default artifact for a Framework TFM without an
explicit PlatformTarget (no csproj or Directory.Build.props sets
one). The crashing exe he benches (AMD64 dump) comes from his VS
x64 solution platform. The net10.0-windows leg is AnyCPU =
64-bit on his machine — the same bitness as the death bench, so
stage C stays a fair fight.

**Card B51: re-run the one build command; green = run the net10
exe itself (stage B's acceptance) and tell us what you see.**


## PART B42 — his zip examined in full; the pull block diagnosed; B51 gains the unblock step

**The examination he asked for (his uploaded net6.0.zip, now living
at Lib/net6.0 via B41b):** 25 files - 17 DLLs + 8 XML
documentation files (full IntelliSense: Core documents 85 types,
Data 50, Charting 684, Drawing 53 - an ~870-type API surface).
The SharpDX set is byte-for-byte the same file list as net462's,
the version is EXACTLY 8.0.0.27737 (the same version his net472
runtime reports on the identity line), and the repo's extracted
copy checksums identical to his zip. The .NET 10 pilot rides the
very bits his Framework app runs today.

**Why his pull aborted:** his B50 step-1 manual copies sit
UNTRACKED at Lib/net6.0 while B41b now tracks the same paths -
git refuses to overwrite untracked files ("Please move or remove
them before you merge"), so his tree stayed at a10e2ee (B40).
**The 4 errors in his build are therefore STALE ECHOES, not
regressions** - the fixes (the ThemeMode aliases + the Script Lab
shell) live in d214f92, which his pull never reached. The remedy
is a one-time, lossless unblock: delete the local Lib/net6.0
folder (identical bytes return with the pull) and pull again.
Card B51 now carries this as step 0. The log's first line after
the pull must read R282.42 - the stale-tree detector.


## PART B43 — the ThemeMode endgame: WPF grew a Window property, usings lose to inheritance

**His build after the unblock proved both B41 fixes** (the Script
Lab shell compiled clean; the signature CS0104s are gone) — and
exposed the real shape of the collision: **.NET 10 WPF ships an
INSTANCE property `ThemeMode` on Window** (its new native theming,
flagged WPF0001 "for evaluation purposes only"). C# name law:
inside a class deriving from Window, the simple name `ThemeMode`
in an EXPRESSION binds to the inherited member BEFORE any
namespace import — a using-alias cannot shadow an inherited
member. So every `ThemeMode.Dark/Light` expression (his 429/430/
469/470/493 + 79/164) resolved to `this.ThemeMode` -> CS0176
(static member on an instance) + WPF0001 (experimental property),
and the 493 ternary collapsed the Uri overload (CS1503). One
root cause, 17 errors.

**The fix: rename the alias to `AppTheme`** (verified unused
anywhere in the solution) and route EVERY ThemeMode token in
MainWindow + SettingsDialog through it — type contexts AND
expression contexts. `AppTheme` collides with nothing Window can
ever grow; the fix is permanent, compiler-law-proof, and
identical on both runtimes (the net472 leg sees the same code
with zero behavior change - it is only a name). The dotted
mentions (the alias RHS, the history comments) stay untouched.

**Stage B's last known error class is closed.** His next build is
the acceptance: the whole tree both ways, then LAUNCH the net10
exe itself. After that, stage C - the death bench on the new
runtime, same SciChart bits (8.0.0.27737), only the runtime
changes.


## PART B44 — THE APP RUNS ON .NET 10: stage B accepted; the six self-test failures dissected and fixed

**His B51 run is the milestone:** the whole tree built BOTH ways
(11 green targets), he launched the net10 exe, the UI came up,
the self-test window ran — **2839/2845 on the new runtime** (the
stack signatures - SafeFileHandle.CreateFile with preallocationSize
and unixCreateMode - prove the frames were .NET 10 BCL, not 4.8).
**Stage B is ACCEPTED.** The six failures are the migration's
first real runtime findings, and they reduce to TWO root causes,
both in the B38 Json.Read net10 path:

**Root cause 1 — the legacy float literals (5 of 6 failures, the
whole ConfigStore cluster).** Our own writer emits bare NaN /
Infinity / -Infinity for non-finite doubles, and the config model
DEFAULTS to them (Settings.cs: WindowLeft/WindowTop = double.NaN
- the unset-window-position marker). JavaScriptSerializer accepted
those literals; System.Text.Json is strict and THREW - and
ConfigStore.TryRead's catch QUARANTINED a perfectly good
config.json (File.Move away), so Load returned defaults (port "",
baud 115200, button "Command 1") and the second Save found no
_path and took the File.Move branch - no .bak ever existed, and
the test's own ReadAllText(.bak) threw the uncaught
FileNotFoundException. One literal, five failures.

**Root cause 2 — the number shape (the hardening failure).** JSS
returns small integers as INT; the hardening case asserts
`scalarsBack["b"] is int`. The B38 path returned long. The number
case now tries int -> long -> double (the exact JSS shape).

**The fix (all inside the net10 region; the net472 path byte-
identical):** the strict parse stays the fast path; on
JsonException, if a legacy literal is present, the text is
normalized OUTSIDE STRINGS ONLY (escape-aware state machine) into
U+0002-wrapped sentinel strings - collision-proof because
WriteString escapes every char below 0x20, so a raw U+0002 can
never occur in our output - and re-parsed; ElementToTree's string
case converts the sentinels back to double.NaN and +/-Infinity.
The algorithm was ported line-for-line and proven on the exact
config shape: the normalized text passes a STRICT parser, strings
stay untouched (NaN inside a string value stays a string), and
the sentinels round-trip to the exact non-finite doubles.
Genuinely invalid JSON still throws - the same contract the net472
path always had (JsonDict.ReadFile and TryRead catch).

**Card B52: re-launch the net10 exe, run the self-test, expect
2845/2845 (0 FAIL - the Script Lab case is an honest SKIPPED
pass). Then stage C: the death bench on the new runtime.**


## PART B45 — 2858/2858: stage B closed clean; stage C (the death bench) begins

**His B52 run: Passed 2858, Failed 0 — the FULL battery on the
.NET 10 runtime.** (The count arithmetic closes too: the previous
run's 2845 was check-level with the UNCAUGHT ConfigStore abort
swallowing ~13 not-yet-run checks; the repair let them run. The
delta vs the net472 battery is the Script Lab subchecks honestly
collapsed into one SKIPPED.) Stage B is CLOSED: every project
builds both ways, the app runs, and the whole logic body passes
its own proof on the new runtime. Archived at
docs/logs/selftest-net10-R282.44-2858of2858.md.

**Stage C — the decisive experiment (card B53).** Everything is
now controlled: same machine, same config file (both exes read
the same one), same SciChart bits (8.0.0.27737 verified on both
legs), same bench (the rolling max-rate churn that killed the
net472 app in 3-7 minutes every time — B30: mark_phase, B37:
plan_phase, both in the UDP-receive-thread allocation
neighborhood). The ONLY variable left is the runtime. The
prediction is on record since B30: if the death class moves with
the runtime, the CLR 4.8 GC lineage was the killer; if it
survives, the gardener is the interop boundary and D5/D1 go hot.
Both answers are answers. The bench protocol: the net10 exe
(bin/Debug/net10.0-windows - NOT the net472 one), first log line
must read R282.45, the death config exactly as always (2ch /
1 MS/s / 50 ms window, rolling, wire-gap bursts, same renderer
setting as the death runs), and RUN PAST every death he has ever
seen - 20+ minutes is 3x the longest fuse. If it dies: the usual
evidence kit (Event Viewer + dump + log) - a .NET 10 autopsy
would be ultimate data. If it lives: the runtime verdict.


## PART B46 — THE STAGE C VERDICT: the death is runtime-independent; the GC is the messenger

**The bench (his run, the net10 exe, archived at
docs/logs/bench-2026-10-10-r28245-net10-planphase-death.log):**
self-test 2858/2858 at 21:23; light rolling run 21:24:35
(2ch/100k/2ms); the knob ladder with the dwell meter reading
10/0/0/0/4/27 (the B34 instrument alive on net10); the death
config at 21:29:26.687 (2ch/1.00M, window 100ms -> 50ms); the
last census 21:31:54.520 (t=148s, fps 7-9, fgap=371ms - the
death-mode signature); **death at 21:31:55.7** - a ~2.5-minute
fuse on the death config, exactly the net472 fuse length.

**The autopsy (his cdb, embedded in the log):** Event 1023 -
"CoreCLR Version: 10.0.1226.42308 .NET Version: 10.0.12 ... internal
error in the .NET Runtime", exit 0x80131506; Event 1000 - coreclr.dll
c0000005. The faulting frame: **coreclr!WKS::gc_heap::plan_phase+0x164b,
`mov eax, dword ptr [rdx]`** (MethodTable::GetFlag inlined - the plug
walk read an object whose MethodTable pointer is garbage). The
GC-triggering allocation chain: RhpNewVariableSizeObject ->
AllocateSzArray -> try_allocate_more_space -> trigger_gc_for_alloc ->
garbage_collect -> gc1 -> **plan_phase**, called from
EnfDevice.EmitFrame+0x150 <- OnDatagram+0xe45 <-
UdpDatagramSource.ReceiveLoop - OUR UDP receive thread, allocating
a variable-size array, again. verifyheap: "The GC heap is not in a
valid state for traversal" (the dump was taken mid-GC).

**THE VERDICT.** The same death class - an allocation on the UDP
receive thread triggering a GC that walks into a corrupted object
in plan_phase - on CoreCLR 10.0.12 after it was seen on CLR
4.8.9310 (B37/B38: plan_phase; B30: mark_phase/find_first_object).
Two GC implementations separated by six-plus years of evolution do
NOT share a deterministic bug. The GCs are messengers, not
killers: **the managed heap is being corrupted by a third party
that exists identically under both runtimes.** The CLR-4.8-only
theory is dead; the B30 prediction scores as the third case its
matrix underspecified - the death survives the runtime change,
which is the corruptor theory's signature.

**The suspect list (what runs unsafe/native in this process):**
our code is 100% safe C# (bounds-checked; it cannot smash a
MethodTable); coreclr/CLR - exonerated twice by construction;
SharpDX - eliminated (the shared config disables VisualXccelerator;
both legs ran the software raster); winmm (our one P/Invoke) - idle
in the bench (no audio). That leaves **SciChart's native/unsafe
data path (SciChart.Data resamplers + the Charting/Drawing raster -
in the death path every single frame) and WPF's native layer.**
The victims' home - young Gen0 objects in the UDP thread's
allocation neighborhood - fits an overrun landing wherever young
memory is densest, which is exactly the receive thread's arrays.

**The instrument this round lands (the pipeline bisect):**
`OCSFFT_CHART_SINK=off` severs the SciChart DATA path (the stream
render pass + the heals) at the drain boundary while the wire,
staging, drain, render tick and censuses all keep running at full
rate; the instrument names itself in the log, and upd=0/rnd=0 in
every census is its signature. Card B54 runs the death bench with
it: SURVIVE -> the corruptor is the SciChart data path, and the
two-runtime autopsy dossier goes to SciChart support as a textbook
heap-corruption bug report; DIE -> the corruptor is upstream of
the chart (the wire path is pure safe C# - an extraordinary result
pointing at WPF native or the BCL socket path itself). Either way
the suspect pool collapses to one.


## PART B47 — B54's answer: SURVIVED. The corruptor is the SciChart data path; the rate arm lands

**His B54 verdict: «زنده ماند» — the death bench with
OCSFFT_CHART_SINK=off SURVIVED** (the log archive is pending his
next commit; the duration + census lines will pin the details).
The bisect holds: the corruptor lives in the severed path. And
the severed path dissects into exactly three things — the mirror
snapshot under the gate (safe C#), our bucket fold (safe C#),
and ONE SciChart call: series.Clear() + series.Append(x, y)
inside SuspendUpdates (SimpleLineChart.RenderStreamWindow's
tail). Safe C# cannot smash a MethodTable; the corruptor is
SciChart's data ingestion — and only the INGESTION: with the
sink off the surface itself kept rendering (the axis pin still
swept every frame, the graticule drew), so SciChart's draw/raster
machinery survived the same bench that its Append path fails.
The suspects that remain inside ingestion: the native resampler
(SciChart.Data) that Append feeds, the Clear+Append rewrite
pattern at 16-20x/s x 16k pts x 2 lines, or their interaction
with the render loop's concurrent reads.

**The rate arm (this round's instrument): OCSFFT_CHART_SINK=slow**
— the FULL data path stays alive (snapshot + fold + the SciChart
handoff) but the series rewrite is capped at 1x/s (the wire,
drain, fold cadence and censuses untouched; census upd=~1/s is
the signature). The discriminator: SURVIVE = the corruption needs
the sustained high-frequency ingestion (a race inside SciChart
between Append and its own render-loop read - and a practical
mitigation: throttling the rewrite rate may make the app safe
TODAY); DIE = it corrupts even at 1 Hz (accumulating - even
stronger bug evidence). Either bit goes straight into the SciChart
report. Card B55 runs it; the B54 log (duration + the
graticule-sweep witness) rides along.


## PART B48 — the slow arm DIED: rate-independent corruption; the payload arm + the non-finite witness land; his display reports registered

**His B55 run (R282.47, OCSFFT_CHART_SINK=slow, archived at
docs/logs/bench-2026-10-10-r28247-net10-slow-death.log):** self-test
2858/0; the slow signature held (upd=2/s, rwr=2/s - one rewrite +
one heal per second, 10-20x below the death rung's rate); extensive
knob laddering (dwell up to 12); the death config at 22:53:37
(2ch/1M, window 10s -> 1s); **death at 22:53:40.7 - 0.4 s after
the settle to 10 ms/div.** The autopsy: Event 1023 CoreCLR
10.0.1226.42308, exit 80131506, **coreclr!WKS::gc_heap::plan_phase
+0x164b - the IDENTICAL instruction offset as the B46 death**,
MethodTable::GetFlag, the same WatsonLastChance chain.

**The verdict: RATE-INDEPENDENT (the accumulating class).** An
order-of-magnitude reduction of the ingestion rate did not save
it. The honest confound: the slow cap covered the render-pass
rewrites but NOT the heals (upd=2 = 1 rewrite + 1 heal per
second) - still, 2 ingests/s killed at the same instruction. And
the death-timing pattern is now a triple: B37 (0:18 after a fresh
run at the death config), B46-net10 (seconds after a 100->50 ms
window change), B48-net10 (0.4 s after a 1000->100 ms settle) -
**the corruption rides the run/window TRANSITIONS at max wire
rate**, not the steady-state churn. (Run 2 of this very session
survived 126 s at 1M in slow; run 4 died 3.5 s in - the
transition, not the clock.)

**His two display reports, registered (T-11):** (1) the
«خط بی‌نهایت» - a full-height vertical line at the start of an
observation, his suspicion: uncontrolled ADC saturation or
NaN/Inf data. The fold's design writes NaN only for ABSENT
buckets (the honest hole) - and the death config's censuses show
cov=100%, so the death-path payload should be finite; the new
one-shot witness counts any non-finite y at the handoff and logs
it the moment one rides. (2) the fraction-render at LOW timebases
(the trace draws from a random origin covering 1/10..1/2 of the
window; fine at 200 ms/div with 100k) - a real display bug, and
notably it correlates with the SAME window transitions the death
rides. Both queued behind the crash hunt.

**This round's instrument (card B56): OCSFFT_CHART_SINK=drop**
- the WHOLE path at FULL rate (snapshot, fold, Clear+Append+
SuspendUpdates, the transitions), but the series handoff carries
a 2-point stub. Survive -> the PAYLOAD is the corruptor (the
16k-point arrays feeding SciChart's native resampler); die -> the
CALL CHURN / the transition sequence itself, independent of
payload size. Either bit completes the SciChart report's
mechanism section.


## PART B49 — THE HUNT IS CLOSED: the payload is the corruptor; the report is drafted; the safe-mode probe lands

**His B56 run (R282.48, OCSFFT_CHART_SINK=drop, archived at
docs/logs/bench-2026-10-10-r28248-net10-drop-survived.log):**
multiple 1M death-config runs with the full window play, the full
call churn at full rate — **no crash; "OcsFFT exited cleanly"**
(honest note: ~6.5 min total, ~1 min at the death config itself;
the budget bench below carries the full 20-min protocol). His
visual confirmation matches the instrument's design exactly: no
trace in rolling (the 2-point stub), trace present in
single/stopped (the untouched single-frame path).

**THE MECHANISM TABLE IS COMPLETE:**
| Arm | Path | Rate | Payload | Result |
|---|---|---|---|---|
| baseline | full | 16-20/s | 8-16k pts | CRASH (3 autopsies, 2 runtimes) |
| off | severed | 0 | none | SURVIVED |
| slow | full | 2/s | 8-16k pts | CRASH (same instruction) |
| drop | full | 16-20/s | 2 pts | SURVIVED |
The corruptor is the PAYLOAD handed to XyDataSeries.Append - the
large double[] arrays and the native resampler path they feed.
Rate is irrelevant (slow died), call churn is irrelevant (drop
survived), the draw path is exonerated (off survived with the
surface live). T-10 CLOSES with the verdict: SciChart's data
ingestion corrupts the managed heap; the GCs were messengers on
both runtimes.

**The B48 witness lesson (precision, always):** his bench fired
the witness - "2 of 456 y-points NaN/Infinity" - but 2 points is
exactly ONE absent-bucket PAIR: the fold writes NaN for absent
buckets BY DESIGN (the honest hole), and the witness was counting
our own hole markers. Fixed: the witness now counts non-finite
VALUES among FILLED buckets only (holes excluded) - if it fires
again, it is real non-finite data (his «خط بی‌نهایت» as data,
not as holes).

**The deliverables this round:** (1) docs/SCICHART_BUG_REPORT.md
- the support-ready dossier (3 autopsies, the 4-arm matrix, the
exclusions, the repro, the ask); (2) OCSFFT_CHART_SINK=budget:N -
the payload-cap arm: the full path at full rate with the fold's
point budget capped (default 2048) - the threshold probe AND the
safe-mode candidate (the min/max law keeps every extremum
visible; if a visually-fine cap survives the 20-min bench, that
cap IS the interim mitigation while SciChart answers). Card B57
runs it.


## PART B49b — B57 SURVIVED (budget:4096, 12.5 min, clean exit); the safe-mode hole named; his analyzer-mode report under diagnosis

**His B57 run (archived at docs/logs/bench-2026-10-11-r28249-
budget4096-survived.log):** 23:59:18 -> 00:11:56, build R282.49,
budget:4096 active, heavy usage (the FFT pane open for roughly
half the session - 315 censuses with fft=1; the scope chart
hidden for 109), multiple runs including 1M death-config
transitions - **no crash, "OcsFFT exited cleanly"**. The
safe-mode candidate holds.

**The hole in the safe-mode claim, named:** the analyzer family
(FftAnalyzer/Correlation/FilterDesigner/PowerAnalyzer/Scalogram)
each host their OWN SimpleLineChart with LARGER payloads (the R71
law: 16384 buckets ~ 32k points per line) - the budget cap lives
in OscilloscopeWindow only, so the analyzer windows ride the
corruptor path UNAPPED. His fft-open survival (~6 min) is
reassuring but not proof; the honest scoping until the cap
covers (or clears) the analyzers: "the scope's stream path is
capped; the analyzer windows are not".

**His report under diagnosis (asked, not guessed):** «بعضی
منحنی‌های [اسپکتروم؟] و اون حالت‌های دیگه‌ش... ساعتشون تحت
تأثیر» + «پلاگین رو هم بررسی کن». The session's numbers give
the prime physical suspect already: with the FFT pane open at
high rates the UI froze up to 4174 ms (the trails carry the
fft@ms phase), 256 wire-gap bursts - the documented R282ar FFT
tax (the drain/FFT on the UI thread), now felt under .NET 10
too. The clarifying questions went back: WHICH curves/modes,
WHAT "their clock" means precisely, and WHAT "the plugin" names.
No fix lands before the answers.

---

## PART B50 — the X-Y verdict: the pair is now INDEX-TRUE (his hysteresis report, answered)

**His answers decoded:** «منحنی استریزیس» = the
oscilloscope's X-Y display mode (CH1 on CH2 - the
Lissajous/hysteresis loop); «ایسمای» was a typo;
«پلاگین» = the on-scope data options (no external
plugin exists); the problem reproduces WITHOUT the
FFT pane open. So the report is: the live X-Y curve
feels time-corrupted - the loop's phase/timing wobbles.

**The root cause, found in the open:** the X-Y carry
was a pair of PRIVATE per-channel rings (R234's
`_xyRings`) whose pairing law was COUNT-based
tail-alignment - `XyFrame.BuildFromRing` pairs the
newest of X with the newest of Y and walks both
rings by position. That is correct only while both
channels' newest samples are the same instant. A
wire gap on ONE channel (his session: 256 dseq-gap
bursts) leaves that channel's ring behind: every
pair below the gap is skewed by the gap's length,
and the skew persists for the whole window. The
hysteresis loop's X/Y phase relation - its "clock" -
drifts with every gap burst. The private rings
carried no index or epoch information; they COULD
not know.

**The fix (the mirror already solved this):** the
stream mirrors hold index-dense rings (holes padded
with NaN - the "holes honest" law) anchored on the
wire's own absolute grid index, epoch tables
included. R282at-B50:
- The drain's X-Y branch now FEEDS THE MIRROR (the
  same `FeedStreamMirror` call the rolling view
  uses, wireStart hint and all - the R282aa/R282as
  wire-clock laws apply verbatim);
- `SimpleLineChart.TrySnapshotXyPair(xLine, yLine,
  window, budget)` builds the pair UNDER BOTH LEAF
  GATES (fixed line order; the drain's writer takes
  one leaf at a time - no ordering cycle) directly
  from the two mirrors: shared grid index range
  [max(starts), min(totals)), newest-bounded by the
  window, stride for the budget, a NaN seam wherever
  EITHER line has a hole - the curve BREAKS
  honestly instead of lying;
- `RenderXy` reads the pair from the mirrors and
  hands it to the unchanged `SetParametricData`;
  the budget honors the B49 cap (the X-Y handoff is
  now inside the safe-mode too - it was an uncapped
  `ScopeMaxPointsPerRender` path before);
- the private ring machinery (`_xyRings`,
  `_xyRingCap`, `EnsureXyRings`, `AppendXyBuffer`,
  both clear sites) is RETIRED. `XyFrame` (Core)
  stays - the frozen single-shot path still uses
  `XyFrame.Build` on the captured windows.

**The boundary, named honestly:** the FROZEN
single-shot X-Y path still pairs by count (both
channels hold the same contiguous trigger window -
the single-capture law makes that defensible); only
the LIVE path is index-true now. Persistence mode
(2) still does not feed the mirror - switching
persistence -> X-Y mid-run draws one stale window
until the next append (the same staleness the old
rings had; no regression).

**The acceptance card is B58:** hysteresis loop
stable across gap bursts - the loop may BREAK
(an honest NaN seam), never skew or rotate.

---

## PART B51 — the persistence «not responding» report: the heatmap handoff was the bisect family's blind spot

**His report:** persistence mode crashed
- and this time as a NOT RESPONDING (a UI hang,
not the access-violation family). The attached
log turned out to be the STALE B57 file (build
R282.49, ends «exited cleanly», byte-identical
to the committed copy) - the crash run's own
log is a different, still-missing file. Asked
for it with exact commands.

**The dissection (what the code proves on its
own):** the persistence display path ends at
`SimpleHeatmapChart.SetData`, which builds a
FRESH `UniformHeatmapDataSeries` and reassigns
`Heatmap.DataSeries` on EVERY call - the
per-tick series churn R282y retired for the
line path, plus the B49-condemned payload class:
256x200 = 51,200 cells (~409 KB, large-object
heap) per display tick, 10-30x/s in his
sessions, ON the UI thread - in the one display
mode the budget cap forgot (the cap covers the
fold and, since B50, the X-Y handoff only).
Ranked suspect #2, provable but unmeasured: the
persistence drain loop runs one FULL map Decay
(51,200 cells) per completed window - at small
windows/high rates that is hundreds of decays
per display tick (bounded by the ring cap, but
heavy UI-thread work).

**The dead hypothesis, named:** the `_persistRings`
race. The drain (a dedicated worker thread -
`DrainWorkerLoop`) writes `AddRange` while the UI
tick does `CopyHead`/`RemoveHead`, but DeepRing
carries its own leaf gate (R282at A6, "this class
also backs _persistRings") - the ring is
cross-thread SAFE. Cleared by reading, not by
hope.

**The round's law (the instrument completion):**
the bisect family must cover EVERY SciChart
ingestion path. The arms now guard the heatmap
sink itself (`SimpleHeatmapChart.SetData` - so
persistence, spectrogram, scalogram and the eye
diagram all ride the gate): `off` cuts the
handoff (the map, the decay and the drain keep
running - which SEPARATES the two suspects: off
surviving convicts the handoff; off dying
convicts the upstream compute), `slow` hands it
over at most 1x/s, `drop` shows a visible 2x2
stub (the line path's 2-point twin), and
`budget:N` max-pools the payload to at most N
cells (the phosphor MAX law - a pooled cell keeps
the brightest of its cells; peaks never dim, the
min/max fold's extremum guarantee for grids).
The DEFAULT path is untouched - no fix lands
before his verdict (the B46->B49 ladder, again).

**The acceptance card is B59** (the persistence
bisect, with the PowerShell kit and the
zero-install hang dump).

**THE EVIDENCE ARRIVED (his log commit `1c501b0`, two sessions
in one file):** (1) THE EVENING CRASH — build 0.1.47
(R282.47), a ~9-minute session, hung in persistence; his dump
kit's autopsy: `Failure.Bucket
INVALID_POINTER_READ_c0000005_coreclr.dll!WatsonLastChance`,
an ExecutionEngineException 80131506 pending on the UDP
receive thread (`EnfDevice.OnDatagram` <-
`UdpDatagramSource.ReceiveLoop`), and `!verifyheap` refused —
"The GC heap is not in a valid state for traversal". Death #5
of the heap-corruption family, and the first in persistence
mode. (2) THE NIGHT REPRODUCTION — build R282.50 (he pulled
B58 minutes after the push), `OCSFFT_CHART_SINK=budget:4096`
ACTIVE, self-test 2858/0, then the same game: 2ch/100kS/s,
ARB 20 kHz on chA, the scope's line chart HIDDEN (chart=off,
upd=0 — the convicted B49 line-series path never drew), the
FFT pane open, a fast s/div ladder 10ms->1ms (tick= climbing
4->25ms), the freeze WARN at t~274s (1716ms, the trail ending
frame->fft->beat->knob->frame) — then total UI silence, Event
1002 (Application Hang) at 01:28:15. **budget:4096 did NOT
save it** — the cap covers the line fold (+X-Y since B50)
only, and the one uncapped SciChart ingestion that ACTIVATES
on the persistence switch is the heatmap handoff (the switch
itself is unlogged — `OnDisplayModeChanged` writes no line —
but his report plus the 3-second gap fits; the FFT pane rode
uncapped the whole 4.5 minutes and the run lived, so the
switch is the new variable at death time). The decay-tax
suspect stays ranked #2: bounded by the ring cap (~1000
iterations worst case at a 1ms window), it cannot explain a
PERMANENT hang by arithmetic — but a collector that cannot
walk the heap freezes every allocating thread and every lock
an allocating thread holds, which explains the permanence
exactly. NOT A VERDICT — B59's `off` arm cuts precisely the
heatmap handoff; the bisect decides. The honest safe-mode
sentence until then: "the scope's line path is capped; the
heatmap and the analyzer windows are not."

---

## PART B52 — the off-arm acquittal + the livelock arithmetic: the persistence drain was the hang

**His verdict (the run log `9958e87`, four sessions in one
file):** rolling mode with the same aggressive knob
spin and the FFT pane open — NO crash, all render
fences "survived" for ~12 minutes. Then persistence
mode + the knob spin → the freeze again — WITH
`OCSFFT_CHART_SINK=off` ACTIVE (build R282.51,
Event 1002 at 10:15:42, version 0.1.51, the app
killed ~73 s after the last census). **The whole
SciChart ingestion was cut and it still hung: the
chart is ACQUITTED for the hang class.** (The B49
conviction stands for the ROLLING crash family;
this is a different death.)

**The thread evidence:** the census is written by
the UI thread itself (UpdateStatus ->
UpdateGcRates — "a periodic UI-thread guest"); the
censuses stopping = the UI thread froze. The
freeze WARN fired once and never "ended" — a
permanent freeze, not a slow tick.

**The mechanism, in the arithmetic (confirmed by
his night census):** RenderPersistenceRolling's
drain loop consumed one FULL map Decay (51,200
cell multiplies) per completed window with NO
per-tick bound. Windows complete at rate
sampleRate/window: at a 1 ms window (100 samples
@ 100 kS/s) that is 1,000 windows/s demanding
~51M decay-cell-ops/s; his night census shows
tick= climbing 4 -> 25 ms as the window shrank
10 -> 1 ms — the loop's own cost curve, measured.
At ~100 µs windows (10 samples) the demanded
rate passes 5M ops/s and the consumer
mathematically cannot keep up — the loop drains
10 samples per ~60-100 µs iteration while the
producer streams 100 kS/s: the UI thread never
returns from the tick. Both hang deaths sit
exactly there: persistence + a spin into the
small-window rungs. (The permanent-vs-saturated
boundary is thin at the marginal rungs — the GC
load of the spin's ring/scratch/mirror rebuilds
tips it; a hang dump of any RESIDUAL freeze
remains the decisive artifact, card B60.)

**The second bug, found while closing the first
(the two-thread rebuild race):** AppendPersistCarry
(THE DRAIN WORKER) and RenderPersistenceRolling
(THE UI) both called EnsurePersistRings
unsynchronized — the worker could swap
_persistRings/_persistRingCap (and the UI's own
_persistWindowScratch!) mid-render: torn state,
garbage paint, a RemoveHead-vs-count hazard.

**THE LAW (B52):**
- the fade is TIME-based — ONE Decay per display
  tick (the fade speed no longer varies with the
  timebase; at micro-windows the old per-window
  decay would have flashed the phosphor black
  anyway);
- the drain is BOUNDED — at most 16 windows per
  tick;
- when the producer outruns the bounded drain the
  STALE surplus (the oldest, past the 16 painted)
  is dropped in bulk and NAMED — a once-per-second
  WARN with the per-tick and total counts (drops
  are honest, never silent; the newest window
  stays for the next tick);
- the rebuild is GATED (_persistRingGate): the
  worker's append-side ensure and the UI's render-
  side ensure serialize; the ring's own leaf gate
  still guards the data (gate -> leaf, never the
  reverse — no cycle);
- the SCRATCH is UI-only now (the worker never
  reassigns the render loop's buffer);
- the display switch is ON THE RECORD —
  OnDisplayModeChanged logs "Display mode -> ..."
  (in both hang sessions the switch was the one
  unlogged variable; the diagnosis had to infer
  it from his report plus the 3-second gap).

**The acceptance card is B60:** the death game
replayed (persistence + the spin into small
windows) must stay responsive — the drain-cap
WARN may speak at micro windows (honest) — and
any residual freeze takes the hang dump (the
rundll32 recipe, run while the app is frozen)
before the app is killed.

**B60 PASSED (his run, `49a75ec`):** build
R282.52, self-test 2858/0, the switch log live
("Display mode -> X-Y", then persistence), the
death game replayed — and ZERO freezes after the
switch (the only two WARNs are the startup pair
every session carries, both ended; 88 censuses
flowed through the game; the run even walked on
into trigger mode and ended «exited cleanly»).
The honest seam spoke 12 times: at the micro
rungs the producer completed ~14,000 windows/s
and the bounded drain dropped 276,659 stale
windows in ~20 s — which is the OLD code's death
sentence measured: one Decay per window would
have demanded ~1.4 G cell-ops/s on the UI thread.
The hang is CLOSED: responsive in both modes,
drops honest and counted. T-14 done.

---

## PART B53 — his three verdicts: the finite law, the phosphor density, the X-Y knob

**(1) THE FINITE LAW (his order, verbatim: «نباید دادهٔ NaN یا
دادهٔ بینهایت وارد آرایه‌های ما بشه... هر نقطه که دادهٔ
مشوکه باید کنترل بشه... نمونهٔ قبلی رو کپی کن»).** The
«خط بی‌نهایت» (T-11 #1) was born in the open:
ExpressionEvaluator's own header bragged «'/' follows IEEE
rules: 1/0 = +Infinity, 0/0 = NaN (honest, no throw)» — the
math channel's CH2/CH1 fed computed Infinities straight
into the view arrays. THE LAW, three layers:
- AT THE SOURCE (ExpressionEvaluator.SampleChannels): every
  evaluated sample is held to the last good value — a
  division by zero (CH1 before its data arrives), a log of
  a negative, an overflow: the sample takes the PREVIOUS
  good value, 0.0 until the first good one;
- AT THE BOUNDARY (TransformDrain — the one funnel every
  display path drinks from: the mirror, the chart, X-Y,
  the phosphor): Core.Signals.FiniteGuard.HoldLast, the
  per-channel last-good memory riding the chunks; every
  substitution is COUNTED and the once-per-second WARN
  names the count — the law never fails silently;
- AT THE SUSPICIOUS POINTS (his «تقسیمات، ضربای»): the
  transform's (raw-position)/vdiv now carries the vdiv==0
  guard. The B48/B49 witness stays armed downstream as the
  audit net (a witness line now means the law itself
  leaked — a real bug, named).
- THE BOUNDARY WITH HONESTY, NAMED: wire HOLES are a
  different thing. The mirror's NaN seams (R282aa) are
  inserted AFTER the gate, by the mirror itself — absence
  stays an honest break; CORRUPTION never enters the
  arrays. The two must never be conflated.

**(2) THE PHOSPHOR DENSITY (his «کلان چیز نمایش داده
نمیشه»):** the B52 blunt 16-window cap starved the paint at
small windows — 16 windows x 10 samples = 160 samples/tick
against a map that decays every tick = a dark screen. The
real cost driver was never the paint (AddWindow bins each
SAMPLE once — cheap) but the DECAY (51,200 cells/window,
now once per tick). THE DUAL BUDGET: paint up to 256 windows
AND ~131k samples per tick — his own death game needs ~233
windows/tick, so the paint is full-density at his rates and
the work stays bounded (256 iterations + 131k bin-adds,
well under 1 ms). The drop-warn stays for the beyond-budget
tail.

**(3) THE X-Y KNOB (his «تایم دیویژنش ریال تایم اعمال
نمیشه، باید استاپ/استارتش کنم»):** read, not shrugged.
The code is live by construction: the knob's light half
updates _displayWindowSamples immediately (mode-independent),
RenderXy reads it every frame, and the drain snapshot
(including the X/Y pair) refreshes every UI tick
(«freshness <= one tick»). The physics explains the
perception: with a PERIODIC input the Lissajous loop looks
identical at any window length (more cycles of an ellipse
are the same ellipse), while Stop/Run restarts the mirror
epoch — a visible redraw that reads as «now it applied».
NOT dismissed — the acceptance card (B61) carries the
discriminating experiment: an APERIODIC pair (or the sinc
builder) where the window length visibly changes the loop;
if the knob still fails to apply live THERE, it is a real
bug and comes back with his report.

**The acceptance card is B61.**

---

## PART B54 — the witness video verdict (test.mp4 + the 2026-10-06 log, frame-synced)

His 106-second screen recording, read against the log
(t=0 ↔ 11:45:05, the rolling run continuous since 11:42:29,
100 kS/s → 1 MS/s at 11:45:59, build R282.53). Four visible
symptoms, two root causes convicted, one deliberately
instrumented rather than guessed.

**(1) THE EMPTY X-Y (convicted — the axis echo law).**
The interior of the X-Y plot held ZERO trace pixels
(t=30: 9,788 saturated px, all chrome; the rolling frame
before it: 241,391) while the census said ser=400 — the
parametric HELD points the screen never showed. The chain,
deterministic three entries in three (11:43:08, 11:45:29,
11:46:09 — each with «View: frozen (user zoom/pan)» 63-89 ms
after «Display mode -> X-Y»):

- the switch runs ClearAll (the clean-slate law) and then
  SetAxisAutoRange(true, true);
- SciChart's re-fit fires OnXVisibleRangeChanged over a
  chart that has no series and no nav region — IsEchoOfPush
  false (not a SetXRange push), LooksLikeAutoRange false
  (_navX.Span <= 0 after ClearAll);
- the handler classifies ITS OWN re-fit as a user zoom:
  XAxis.AutoRange = Never + RaiseUserViewChanged — the App
  freezes the view (_viewLocked, the badge, the log line);
- the X axis stays pinned at the stale Y-T TIME range (the
  render fence named x [176.412 .. 176.912] s at 11:45:26)
  while the Lissajous's X is CH1 in VOLTS (~±1.4): the
  figure draws five orders of magnitude off-screen.

XY#2's dense yellow block (96,632 px, full width) is the
same race won the other way: the first 79.5k-point pair
landed before the Never, the fit covered it, the freeze
then pinned the FITTED range — visible but frozen (his
«static» read). THE FIX, two layers:

- chart side (the echo law): a range change while AutoRange
  is STILL Always at event time is the engine's own fit —
  a user zoom cannot survive under Always anyway (the
  engine re-fits it away). OnXVisibleRangeChanged now
  returns before the user-zoom classification in that
  state, so the switch's own auto-range survives to fit
  the Lissajous;
- app side (the mode gate): the inspect-freeze branch is
  Y-T ONLY (DisplayMode == 0) — the same law the cursors
  already follow. Even a future echo path cannot freeze an
  X-Y or persistence view.

**(2) THE FROZEN PAIR (instrumented — the honest unknown).**
ser=400 EXACTLY, unchanged for ten seconds (11:45:30 →
11:45:41) while tf=40 (the UI tick ran), mir=100%, ep=1/1,
bw=0 (both mirrors fed and alive), and the knob spun the
window 50 k → 2 k (vis=) with zero effect on the pair — his
B61 «the timebase is not realtime» reproduced on camera.
XY#2: the same shape at 79.5k. An exact port of
FeedStreamMirror + MirrorAppendLocked + TrySnapshotXyPair
driven with the session's own parameters (the restart at
entry, 100 kS/s, 40 ticks/s) yields n = the window at every
step — the frozen 400 is NOT reachable from the symmetric
path, and every static reading of the guards (uniform,
linear, totals, starts, span) is consistent with a draw.
Rather than guess, the round ARMS the census: xyw= (the
window RenderXy used), xyg= (the failing guard as named
bits — 1 same-line, 2 range, 4 not-uniform, 8 linear,
16 total, 32 span, 64 no-ring, 128 drew), xyn= (the points
that landed), xyt=/xyb= (the two lines' grid totals and
ring starts). One session of his bench names the mechanism
on a single log line.

**(3) THE FAINT PHOSPHOR (instrumented).** The persistence
era painted a ghost (8.5-11.5k px ≈ chrome baseline) on the
B53 dual-budget build. The paint loop's own heartbeat joins
the census: pcnt= (windows actually painted this second)
and pdrop= (the stale surplus the bounded drain dropped).
If the loop starves on an asymmetric carry, pcnt=0 says so.

**(4) WHAT THE VIDEO ACQUITS.** The rolling view at both
rates (241k px @100k, 539k px @1M, upd=26-44, cov=100/100,
xe=0/0) — the stream path is healthy; the failure is
specific to the non-rolling display modes. The combos
(X=X-Y#1 vs XY#2 pixel-diffed identical), SetParametricData
(reattaches + batches, read line by line), and the B53
finite law (no WARN fired) all stand.

The acceptance cards are B61 (the knob experiment, now with
xyg= on the line) and B62 (the phosphor's pcnt=).

---

## PART B55 — the frozen pair, convicted (his 14:00 bench, «کماکان مشکلاتش موجوده»)

He built R282.54, ran it, and reported the problems still there.
The log he shipped back (three X-Y entries, one persistence era,
a 1 M re-run — self-test 2858/0) let the B54 arms do their job,
and the mechanism named itself on the census line.

**(1) WHAT THE B54 FIX HELD.** No «View: frozen» after any of the
three X-Y entries (14:01:18, 14:03:12, 14:04:48) — the axis-echo
kill is dead. The switch's auto-range survived; the axes fit.

**(2) THE CONVICTION — xyg=32 everywhere.** Every census second
of every X-Y era carries the span guard (hi-lo < 1), and the
new xyt= arm shows WHY: the X line's total sits a frozen gap
behind the Y line's, the gap far larger than any window:

- entry #1 @100k: gap 12,800 (Y's total at the FIRST successful
  draw) — then 492,800 (14:01:24) — then 1.53M (14:01:34);
- entry #2 @1M: gap 3,200 → ~213k (14:03:15);
- entry #3 @1M: gap 24,576 → ~2.7M (14:04:51);
- the 1 M re-run in X-Y (14:05:19): gap 40,960 at t=1s.

THE MECHANISM (one line of code): SetParametricData ends with

    InvalidateMirror(line);   // parametric: no uniform grid

— but in the scope's X-Y the parametric lives on LINE 0 while
line 0's mirror is the X channel's live stream ring. The first
successful pair KILLED the X mirror; the next CH1 feed restarted
it at total=0; from then on hi = X_total-1 (small) while
lo = Y_total - W (huge) — the common span is negative forever:
the knob-dead frozen Lissajous. The gap's own life is an
oscillator: whenever a window shrink brought W back above the
gap, EXACTLY ONE draw slipped through (ser=3.6k → 7.2k → 25.4k
— the brief flashes he saw), and that draw re-killed the ring
and re-gapped it to Y's current total. His «تایم‌دیویژن ریال
تایم اعمال نمیشه» was this oscillator, not the knob path.

**(3) THE FIX — the parametric is a VIEW, never the owner.**
The handoff now checks the line's grid under the gate: a LIVE
stream grid (uniform && !linear — the drain's truth ring)
SURVIVES; a static or dead grid keeps the old invalidation
(the cursor-readout contract: lookups read «—» on parametric
lines — the analyzer charts' own law, unchanged for them).
_streamPosition rides the same branch: zeroing a live ring's
wire clock would make the next no-hint feed land backward and
drop. Expected on his next bench: xyg=128, xyn≈vis, and the
Lissajous live under the knob — B61's aperiodic experiment can
finally run clean.

**(4) THE PHOSPHOR THIS ROUND: ACQUITTED BY ITS OWN METER.**
pcnt=6-11 windows/s at the 200 ms windows, ~100/s at the small
ones, pdrop=0, no OCSFFT_CHART_SINK env (the heatmap handoffs
live). The paint loop ran healthy the whole era — if the screen
still looked wrong there, that is a NEW witness and needs its
own video; this log holds no persistence convict.

Battery: static #253, mirror M63, stamp R282.55 / 0.1.55.

## PART D-1 — the DIGITAL round: the explicit pin map + the simultaneous decoder stack (his order: «از جاهای سادهٔ دیجیتال شروع کنیم»)

The analog hunt is parked while the cloud-debug prompt (B56)
does its work. His order for the meantime: finish the digital
side itself — «باید من ورودی‌ها رو بهش بدم» (the +1/+2
hard-wiring had to die), «شاید من همزمان چند تا دیکدر رو
خوام اجرا کنم» (several decoders at once), and the Logic
Analyzer's own health. What shipped:

**(1) THE EXPLICIT PIN MAP (the UI was the only liar).** The
Core was already role-based — IDecoder.Pins carries
(role, required) and DecoderConfig.MapPin maps any role to any
lane; the LIMIT was the window's OnDecode, which hard-wired
`SdaPin, lane+1; MosiPin, lane+1…`. Now a WrapPanel builds ONE
lane combo per role (any lane, any order, «—» = unmapped), with
a live hint line naming every role→lane. Defaults on a fresh
type: required roles take consecutive lanes from the marker
lane (the old convention survives as a DEFAULT only), optional
roles start UNMAPPED. DecoderConfig grew UnmapPin (Core, D-1)
so «—» is a real state, not a guess. The old `tx = lane + 1`
CheckBox is deleted; its session key rides the new
`pin.<role>` scalars (the legacy `tx` bool still loads — an
old session maps tx = rx lane + 1 when no pin.tx exists).

**(2) THE DECODER STACK.** `_instances` is a List of
{DecoderIndex, Config}; the EDITOR (decoder combo + pin map +
option panels) edits the SELECTED instance — HarvestEditor is
the single write point, LoadEditor/ApplyOptionsToPanels the
read-back; Add clones the selected instance (pins + the shared
option keys), Remove keeps one alive. Decode runs EVERY
instance, merges the rows TIME-ORDERED (stable — decode order
breaks ties) with a parallel src list: a src column in the
table, a src field in the CSV export, one palette colour per
instance on the inline bands (errors stay red, always), and
RebuildTimeline feeds every instance's rows into the same
event timeline. An instance's error is reported honestly and
the OTHERS still decode.

**(3) THE DEMOS WIRE THEMSELVES.** The demo presets now set
their optional pins explicitly after the decoder selection
builds the map (UART tx=D1; SPI mosi/miso/cs=D1/D2/D3; JTAG
tdi/tdo=D2/D3 — the expected-breakage note in the D-1 plan,
closed). All-required protocols (I²C/PS/2/I²S/SMBus…) ride
the consecutive defaults untouched.

**WHAT THIS IS NOT (the honest boundary, same as the recon):
the wire is still analog-only.** EnfProtocol has no digital
command and ChannelCatalog's D0..D15 claim no wire — the LA
still runs its 19 synthetic demos. Hardware digital input is
the NEXT phase (protocol + firmware work, task T-15's tail).

Battery: static 253/253 (after the BOM repair), mirror M63
(63/63), stamp R282.56 / 0.1.56. His build + a manual decode
on 2-3 protocols with 2+ instances is the acceptance meter.

HOTFIX D-1a (his compiler caught it — 18 errors, both TFMs, ONE
line): the UpdateDecodeHint doc comment's second line lost its
`///` prefix, so the comment text became member-level code —
`'+1/+2'` parsed as a char literal, `</summary>` as tokens
(LogicAnalyzerWindow.cs:1098). The class is now check #254 (the
R271a law, a new face): every line inside a `<summary>` block
keeps a comment prefix, and every summary token lives on a
comment line — self-tested against the broken sample before the
battery ran. Battery: static 254/254, mirror M63 unchanged,
stamp R282.56 / 0.1.56 (the round's meter — his green build —
had not gone green yet, so the fix rides the same round).

## PART D-2 — the LA layout round: the chart owns the window (his verdict: «چارت خیلی ریزه»)

His bench opened the R282.56 LA and the window argued with its
own chart: a capture deck on top, then the WHOLE measurement
block — pin map, instance list, hints, every option panel, two
tables — stacked BETWEEN the deck and a chart left squeezed to
a sliver. His words: the chart is tiny; standard analyzers keep
4-5 signals on screen and scroll the rest; he wants at most
6-7 visible and the menus UNDER THE SCROLL; the opening text
wall («گزارش‌هایی که قبلاً نوشتی») is ridiculous; and the whole
window should turn real-time-centric («وقتی داده دیجیتال اومد»).

**(1) THE FOLD.** The measurement block is now a DATA FOLD that
lives UNDER the chart: GroupBox DecodePanel in the center grid's
third row, COLLAPSED by default (the opening view is deck +
toolbar + a full-height chart + the event timeline), opened by
the top-right «⚙ Decoders + data» toggle. Inside it a
ScrollViewer carries the pin map, the instance list, the hint,
the option panels and both tables — the built-up panels scroll
INSIDE the pane and never push the chart off screen. The pane
is sized by a GridSplitter; the row-cap law puts MaxHeight=420
on the ROW DEFINITION itself, so dragging the splitter shrinks
the pane within the cap and can never break it (no dead space —
a ScrollViewer-side MaxHeight would leave a corpse of empty
pixels past the cap).

**(2) THE CHART TOOLBAR.** The two rows that ACT on the chart
stay always-visible between the deck and the chart: the A/B
marker + lane + Δt readout, and the decoder row (combo, Decode,
instance add/remove). Everything else is fold cargo.

**(3) THE LANE RAIL RIDES AGAIN.** The R238/R239 geometry (8-
unit lanes, view opens on the top four, right-drag pans, the
wheel zooms, the geometric clamp) was already the answer to
«4-5 سیگنال تو صفحه، بقیه اسکرول» — it was the WINDOW that
starved it. One leftover retired: the zoom toolbar still said
VerticalPanEnabled=False, an R66 note («X axis only — lane
geometry is fixed») that predates the rail; the lane pan
buttons are back on.

**(4) THE DECODE RIDES THE CAPTURE (the real-time direction).**
OnDecode became a thin wrapper over RunDecodersCore() — the
callable engine that returns the one-line summary; OnCapture
calls it the moment samples land and appends the summary to the
capture hint. The flow now reads capture-then-results with no
button hunt (the button and the D key stay for re-runs after a
config change). This is the streaming shape: when the digital
wire exists, the same engine re-runs on arriving chunks and the
chart already carries BeginStream/AppendStream for live feeds.

**THE HONEST BOUNDARY (unchanged):** the sources are still the
19 synthetic demos — the real-time conversion lands with the
wire (EnfProtocol digital commands + firmware, the next
phase). The creative decoder-panel round (per-protocol
summaries, a measurements panel worthy of the name) is queued
behind it.

Battery: static 255/255 (new #255 — the chart-owns-the-window
law: the fold's default collapse, the splitter, the row cap,
the lane-pan retirement, the decode riding the capture —
negative-tested against a mutated copy), mirror M63, stamp
R282.57 / 0.1.57.

## PART D-3 — the right dock + the always-on stack (his verdicts: the wall persists; a fold under the page is not standard)

His screenshot convicted D-2's real culprit: the "wall of
reports" he saw on opening was never the decoder panels — it
was HintText carrying **BuildInfo.Tag**, the thousand-word
round-history paragraph that had not been rewritten since R270
(the rounds bump Id, never Tag). NINE windows carried the wall
(the check found a tenth, Spectrogram, in a multiline form).

**(1) THE HINT ID LAW (check #256).** No UI .Text assignment
embeds BuildInfo.Tag, repo-wide; every window hint carries the
round Id ("build R282.58 — …"). The Tag survives where it
belongs: session AppTag provenance, export headers, the
self-test. HintText also moved OUT of the capture deck — an
always-visible status line under it.

**(2) THE RIGHT DOCK (his order: «دیکدر رو بیاریم سمت راست
صفحه که زشت نشه» — the scope's own options-dock pattern).**
The D-2 fold UNDER the chart is replaced: the center grid is
chart | vertical GridSplitter | decoder dock (column 430 px,
300..640, VISIBLE by default — a side panel is the working
view, not a hidden drawer). The dock carries the decoder row
(moved out of the toolbar), the pin map, the instance list,
the option panels, and the two data tables — now TABBED
(Decode rows | Lane stats), each scrolling horizontally in the
narrow column. The toolbar keeps only the marker/readout row.
The top-right toggle collapses the dock; the splitter sizes
it. The chart keeps the full-height lane rail (right-drag
pans, wheel zooms, the toolbar lane-pan on).

**(3) THE ALWAYS-ON STACK (his order: «معماری باید ریال‌تایم
محور باشه … ریل‌تایم بگی کار کن همیشه. یه پروتکل دیگه بیارم
بذارم کنارشون، اونم کنار اون پروتکل کار بکنه»).** The
capture-then-map-pins-then-decode-then-hope workflow is dead.
ScheduleAutoDecode(): any mutation of the stack — decoder
type, a pin combo, any option control (17 wired at the ctor's
end, never in XAML — the R59b law), instance add/remove/
select, the marker lane — re-decodes after a 200 ms debounce
(rapid typing coalesces; _loadingEditor suppresses editor
reloads). OnCapture decodes IMMEDIATELY. You put a protocol on
some inputs and it works, right away, and keeps working; you
add another beside it and it works beside it. The Decode
button survives as a manual re-run only.

Battery: static 256/256 (#255 rewritten for the dock law,
#256 new — both negative-tested), mirror M63, stamp R282.58 /
0.1.58.

## PART D-4 — the Logic-2 channel-panel round (his detailed spec: «این پرانتزی که مال خودم هست رو ریز به ریز مد نظر قرار بده»)

He sat with his Saleae Logic 2 and dictated the target, detail by
detail: the minimal LEFT channel panel (D0..D15 named, ~6 signals
on screen), drag-and-drop channel reordering, per-channel resize,
decoded data ON the channel at any zoom, the decoder name appended
to its channels («هم چنل صفره، هم I2C SCLه»), a hover readout that
names any cycle's timing (how long 1, how long 0, high precision),
relaxed left-side browsing through the stopped signal, and the
right panel as the full settings home. What shipped:

**(1) THE VARIABLE LANE FIELD.** The fixed 16×8 grid is dead.
Each channel owns its PITCH (4..24 units; waveform = the slot's
lower half, the band home its upper half) and its POSITION in the
stack. One mapping source (LaneBaseY / LaneFieldSpan / LaneAmpOf)
owns every consumer — the emit pass, the decoder bands, the
overview's level detection, the pan clamp, the hover hit-test.
RemapLanes() re-emits the RETAINED chunk at the SAME t0 (the
stream clock survives the remap — BeginStream's counter zeroing
is bracketed and restored) and the rail rows follow with star
heights proportional to the pitches. The view opens on the TOP SIX
lanes (his number).

**(2) THE RAIL IS THE CHANNEL PANEL.** Hit-testable at 74 px: drag
a row to REORDER the stack (live — the lane jumps to the target
slot and the field remaps; the mouse capture rides the STABLE rail
border, so the mid-drag rebuild never kills the drag), drag the
row's bottom GRIP to RESIZE that channel (4..24; captures above
200k samples re-emit once on the drop), and the live level badge
stays. The decoder BADGES ride their lanes — every mapped pin of
every instance carries «I2C·SCL» in its channel's colour
(UpdateLaneBadges paints the whole stack, not the selection).

**(3) THE HOVER TIMING READOUT.** Hover anywhere: the cycle under
the cursor reads its lane, level, T₁/T₀ run lengths, period,
frequency, duty and the time from capture start — in a floating
hit-test-inert badge near the cursor (flips at the edges so it
never clips). The mapping is width/height-linear off VisibleRange
— the same law the lane pan and the navigation model already
use; no coordinate calculators, nothing version-fragile. The edge
list rides the emit pass (the transitions were already being
walked).

**(4) RELAXED BROWSING.** LEFT-drag on the chart = TIME PAN (the
content follows the mouse); the rubber-band zoom retired (the
wheel and the toolbar own the zoom); right-drag keeps the lane
pan. Bands and markers handle their own drags first.

**(5) THE RESULTS TABLE reads like Logic's protocol table**:
start / DURATION / kind / src / text (the duration column also
rides the CSV).

QUEUED (his list, honestly open): the measurements panel with its
glass regions, trigger view, stream-to-terminal, the wider decoder
library (SWD, MIDI, MDIO, USB…), and the wire itself — the
hardware digital input remains zero (EnfProtocol has no digital
command; the sources are still the 19 synthetic demos).

Battery: static 257/257 (new #257 the Logic-2 panel law, negative-
tested; R237/R238 AMENDED for the variable field — the rail
method rename and the mapping-owned geometry), mirror M63, stamp
R282.59 / 0.1.59.

## PART D-5 — the marker basis + the cycle arrows + the smart decoder flow (his four-item verdict)

**(1) THE MARKERS ARE BORN IN VIEW (his catch: «یه نقطهٔ دیگه اصلاً
initial می‌شه، من باید دستی برم پیداش کنم»).** The A/B pair placed
at quarters of the WHOLE capture was invisible whenever the view
sat zoomed elsewhere. PlaceMarkersInView(): the pair is born at
30/70 % of the CURRENT visible window (TryGetViewWindow), clamped
into the capture — the R271 cursor-basis law, LA edition. Both
creation sites (OnCapture, OnMarkersChanged) ride it.

**(2) THE CYCLE ARROWS (his spec, verbatim: «یک فلش دو طرفه روی
قسمت یکیشه، یک فلش دو طرفه هم روی قسمت صفرشه ... اگر روی سیکل
مثبت باشم، روی سیکل منفی بعدی»).** Hovering any point now draws
TWO double-headed arrows on that channel, WPF elements on a
hit-test-inert canvas (no SciChart annotation churn per mouse
move): one arrow spans the run UNDER the cursor on its own level
row; the second spans the NEXT opposite run on the opposite row;
each carries its span label («1: 1.20 µs», «0: 0.80 µs»). The
hover box keeps the full numbers (T1/T0/T/f/duty/t); the run
logic moved to current+NEXT (his spec), not current+previous.

**(3) THE SMART DECODER FLOW (his order: «دکمه add decoder بیاد،
بگذاره چه دیکدری میخوای ... یک مینی پنلی باز بشه جلوم که روی
کدوم پینها تنظیمش کنیم ... و دیگه بره تو اونجا خودش مخفی
بشه»).** The dock's top row is now [＋ Add decoder] + the
DECODER LIST; the editor (type combo + pins + options + remove/
done) is a mini panel that opens on Add or on a list click and
hides on Done — the decoder stays attached to its pins and keeps
decoding (the D-3 always-on law unchanged). The old ＋instance/×
toolbar pair is gone.

**(4) AUTO-DETECT IS GONE (his verdict: «وقتی خودم می‌خوام یک چیزی
رو لاجیک کنم، مسلماً می‌دونم برای چه لاجیکی بهش وصل کنم»).**
The button and the window handler are deleted; the Core
ProtocolAutoDetect class stays as a library utility (no UI
caller).

**(5) THE RAIL BREATHES (his verdict: «خیلی کوچیک و کنار هم
چسبیده»):** 92 px wide, padded rows, larger type.

Battery: static 258/258 (new #258, negative-tested; #257's rail
pin and R238's mapping-site count amended for D-5), mirror M63,
stamp R282.60 / 0.1.60.

HOTFIX D-5a (his compiler caught it — MC3024, both TFMs): the D-5
dock splice left the OLD 7-row RowDefinitions block beside the
NEW 5-row one inside the same Grid — valid XML (the parse-based
check was blind), dead XAML. One block removed; a repo-wide sweep
found no sibling. THE LAW: check_xaml_wellformed now walks every
element and fails any property element (Tag.Property) set more
than once under one parent — the MC3024 class, closed. Negative-
tested before the battery ran. Battery: static 258/258, mirror
M63, stamp R282.60 / 0.1.60 (the round's meter — his green
build — still pending, so the fix rides the same round).

## PART D-6 — the measurements panel: the glass regions (his Logic-2 spec: «پنجره شیشه شفاف و مستطیلی روی سیگنالش می‌کشه»)

The largest open item of his Logic-2 dictation ships: the
MEASUREMENTS tab (third tab of the decoder dock).

**(1) THE GLASS.** AddMeasureRegion() on the chart: a translucent
X-span over the WHOLE lane stack (a lane remap re-pins its Y2 to
the new span — remap-safe), editable the way the time markers
are (IsEditable + XyDirection.XDirection — the verified
pattern): drag the box to move it, drag its edges to resize it;
DragEnded normalises X1<X2 and raises MeasureRegionChanged.

**(2) THE CARDS.** One card per region: [▪ measurement | lane
combo | ×] + the readout — f (from full periods), duty, edge
count, T1/T0 totals with min/mean/max. The card re-reads on:
region drag-end, lane change, new capture, decode. The
edge-clipped partial runs count as-is (a region is a WINDOW,
not a capture boundary — honest, documented). Remove kills the
card and the glass together; Clear kills both wholesale.

Battery: static 259/259 (new #259 the measurements law,
negative-tested twice — the first negative test caught the
CHECK's own blind spot: the IsEditable pin must be scoped INSIDE
the glass block, not anywhere in the file), mirror M63, stamp
R282.61 / 0.1.61.

## PART D-7 — the UI-feedback round: the rail tracks the view, the overview retires (his five verdicts: «پنل سمت چپ کامل درست کن، چفتیده به سیگنال نیست» + «علامت می‌افته روش» + «زومش خیلی سخته، نیاز به این پنجره اوورویو دیگه نداریم»)

His bench report on D-6 was five precise UI complaints; each
became a surgical change, no more.

**(1) THE RAIL BECOMES A COLUMN (the marker no longer falls on
it).** The old rail was an overlay canvas floating over the
chart root — his markers drew underneath it and the rail sat
over the plot. The chart root is now a two-column Grid
(Auto + *): the rail owns Column 0 (96 px), the SciChartSurface
lives untouched inside Column 1. No overlay panel exists over
the plot anymore — markers and lanes never compete for pixels.

**(2) THE RAIL TRACKS THE Y VIEW (his core complaint: the panel
was glued to fixed 16-row slots, not to the signal).**
SyncRailToView() rebuilds the rail rows from the LIVE lane
range: only lanes visible in the Y view get a row, each row's
height is its pixel share on screen — slotTop/slotBottom from
the cumulative pitch stack, GridLength((visibleTop -
visibleBottom) * pxPerUnit), zero when the lane is out of view.
Wired to YAxis.VisibleRangeChanged, LaneRail.SizeChanged and
the end of RemapLanes — scroll or zoom the lanes and the rail
scrolls/zooms with them, the way every standard LA behaves.

**(3) THE OVERVIEW RETIRES (his verdict: not needed).** The
overview host/canvas/label are deleted from the XAML forever —
navigation happens on the chart itself now. The seven overview
methods keep their names but guard on
`if (OverviewCanvas == null) return;`; IsOverviewVisible decays
to a passive property (get=false, set empty — grep confirmed no
other window reads it). THE LAW: the overview is never coming
back; navigation lives on the chart.

**(4) CTRL+LEFT-DRAG = DIRECTIONAL ZOOM (his verdict: zooming
was too hard).** Without Ctrl, left-drag stays the time-pan;
right-drag stays ZoomPan. With Ctrl held, left-drag becomes a
directional zoom: X around the anchor (drag right = zoom in,
xFactor=Math.Exp(-dx/260), the time fraction under the cursor
stays pinned) and Y around the anchor lane (drag up = zoom in,
yFactor=Math.Exp(dy/260), clamped LanePitchMin..LaneFieldSpan,
through ApplyLaneRange). One gesture, both axes, in or out by
direction.

**(5) THE FLUSH ARROWS (his report: the D1/T0 markers sat a few
px ahead of their run).** The hover canvas mapped coordinates
across the whole control width — it ignored the axis insets, so
every arrow drifted. New XToPixel() adds PlotLeftInset (the Y
axis ActualWidth) and YToPixel() adds PlotBottomInset (the X
axis ActualHeight); labels centre via Measure/DesiredSize. The
arrows now sit flush on their run — a few-px error was visible
and unacceptable, exactly as he said.

**(6) THE COLUMNAR OPTION PANELS (his verdict: the decoder
editors ate horizontal space).** Eight decoder option panels
(UART, SPI, I2S, Manchester, SMBus, NEC, DMX, CAN FD) switched
from row-wise (label left, control right) to columnar (label
above, control below); JTAG needed no change.

AMENDMENTS: check r237's pin flipped with D-7
(IsHitTestVisible="False" → "True" — the hover canvas must
receive the Ctrl-drag now that the overview is gone); check D-4
(R282.59) re-pinned from the old overlay rail (92 px) to the
new own-column rail (x:Name="LaneRail" Grid.Column="0"
Width="96").

Battery: static 260/260 (new #260 the rail-tracks-the-view law,
negative-tested across three attempts — the final pin anchors on
the unique `return PlotLeftInset() + ...` line so a body
mutation cannot slip past; the amended D-4 negative-tested
twice: Width=92 caught, overlay-style detached from
Grid.Column caught), stamp R282.62 / 0.1.62.

**THE BUILD-FIX ADDENDUM (his first D-7 build: 19 errors — two
classes the battery was blind to).** (1) CS0136: the Ctrl-zoom
branch declared dx/dy while OnTimePanMove's own time-pan scope
declared dx later — the branch locals are now cxDx/cxDy. (2) CS0103
x17: the seven overview guards READ the deleted OverviewCanvas name.
The honest retirement: those guards, the pixel mappers
(XToPx/PxToX/ColOf), the envelope/rect painters, the drag
enum/fields and the three strip input handlers are DELETED, not
stubbed; RedrawOverview decays to a documented no-op (the timer's
dirty path and the Loaded delegate still land there);
UpdateNavRegion stays LIVE (_navX is the X navigation model the
chart still uses); the viewport brushes and their MakeFrozen
factory went with the painters.

THE LAW, twice (a compile-error class gets its static check): R159a
now guards the READ side too — a bare null-comparison or a
UI-typical member read must resolve to the paired XAML's x:Names or
a declaration in the .cs (the declared set now includes property and
method names); validated with 13 probes, negative both directions
(the phantom name is caught, the real x:Name stays silent). The
R163b switch guard grew the GENERAL nested-scope pass: a local's own
block may not sit in another same-name local's ancestor chain, in
either order — the declaration-space law of the C# standard
(dotnet/csharpstandard, basic-concepts: each block/switch
block/catch clause/iteration/using statement creates a NESTED
declaration space, and nested spaces may not share a name); the
model was cross-checked against Roslyn's own NameCollisionTests
semantics (sibling catch parameters legal; a try-block local plus a
later enclosing local = CS0136). R238's third baseY site and the
overview level-detection pin amended with the strip's retirement
(negative-tested: killing one baseY site is caught).

Battery: static 260/260 again, same stamp R282.62 / 0.1.62 (his
green build is the round's meter — the fix rides the round).

## PART E-1a — the second D-7 build report: the doubled brace (MC3074 x2 TFM)

His second build went one project further: Charting now compiled
(19 errors gone) and the App died on the XAML —
LogicAnalyzerWindow.xaml(282,59): MC3074 'The tag '{DynamicResource'
does not exist in XML namespace .../presentation'. The
columnar-options surgery had written SEVEN labels as
Foreground="{{DynamicResource Brush.TextDim}}" — a doubled opening
brace, a python-brace-escape leak. XML-wise the value is a
well-formed attribute (check_xaml_wellformed stood green); the XAML
compiler read the inner '{DynamicResource' as a literal TAG name.

THE FIX: seven sites corrected to the single-brace form (the
pre-existing rows' own pattern; the Brush.TextDim key exists in both
themes). THE LAW (his standing rule — a compile-error class gets its
static check): check_xaml_markup_extensions fails any attribute
value that OPENS with a doubled brace; the {} literal-escape prefix
stays legal. Negative-tested four ways (the exact bug, the same
class on another member/extension, a legal {Binding}, a legal
{}{literal} escape). A one-off deep sweep also verified every
extension-shaped value in every XAML is balanced and well-shaped —
zero suspicious sites.

Battery: static 261/261 (new #261 the double-brace law), stamp
R282.63 / 0.1.63.

## PART E-1 — the first audit round: the teardown lifecycle + the recorder ownership (the Cloud+GPT report's Top-3, items 1+2)

His order: take the reports' findings forward carefully, the
standard way — the report's own agenda puts LIFECYCLE first
("تثبیت lifecycle و دادهٔ معتبر، سپس بهینه‌سازی"). Both reports
converged on the same Top-3; this round closes #1 and #2. Every
claim was re-verified against the live tree before a line moved
(the report's line numbers were exact).

**(1) F-01 — the teardown order (the report's CONFIRMED, with a
local aggravation the report missed).** The old StopRunDevice
disposed the pump, the stages and the taps ON THE UI THREAD —
and StreamPump.Dispose joins its own thread for up to 2 s: a
hidden UI freeze the R255-b law bans, sitting in plain sight.
The teardown's own comment claimed the drain join happened
"BEFORE DetachPump" while the call order was the opposite — the
drain's LAST in-flight tick could read objects the UI had
already disposed (survivable only because PumpedSampleSource's
dispose is cooperative). THE NEW ORDER (the report's lifecycle,
kept UI-free): StopRunDevice FREEZES the pump/stages/taps
(reference swaps + counter harvest — pure gated reads), never
disposes; the disposal bundle rides the background teardown
AFTER the checked drain join: retire the drain, then the pump
(its 2 s join now on the background chain), then the stages,
then the taps, then the device stop. Nothing the drain read
dies before the drain itself is gone.

**(2) F-02 — the join that lied.** `drainThread.Join(2000);
_drainWorker = null;` — the timeout case erased a STILL-LIVE
worker from the field; the next spawn built a second drain
beside the stuck one. The join is CHECKED now: the field clears
only on a VERIFIED exit; a timed-out drain is RETAINED and named
(ScopeDiag.FaultDump + Log.Error), and the spawn's own retiree
join names a still-alive retiree before proceeding (its
generation is dead — its ticks are no-ops, but it is never
silent and never orphaned).

**(3) F-03 — the recorder ownership race.** The drain's catch
re-read the `_recorder` FIELD after a failed Append: after the
UI's FinalizeRecording disarmed it, the catch marshaled
FinalizeRecordingCore(null) — whose SamplesWritten read preceded
any null guard; after a quick re-arm it finalized SOMEONE ELSE'S
new recording. The comment above it even claimed "the captured
recorder is the guard" — the code never captured anything (his
own standing warning: code that claims to apply but doesn't).
NOW: capture ONCE (recCapture) — the check, the Append and the
failure path all see the SAME instance; the disarm lands only
when the field still names that instance (ReferenceEquals); a
handed-over instance's failure is LOGGED, never re-finalized
(the owner closes it); FinalizeRecordingCore is null-safe.

Battery: static 262/262 (new #262 the E-1 lifecycle law; the
part-B worker law and the A6 seam pin amended with the new
shapes; the F-04 false-positive pin followed the captured
Append), negative-tested with six mutations — the field-re-read
Append, the unchecked join, the UI-side tap dispose, the dropped
ReferenceEquals, the bundle-before-join order violation, the
missing null guard — every one caught. Same stamp R282.63 /
0.1.63 (one round, two commits: the XAML unblock + this law).

## PART E-2 — the second audit round: the live STFT session (the reports' Top-3, item 3 + the STFT family)

His standing order: carry the reports' findings forward, the
standard way. The reports' own agenda puts the STFT session
family here (GPT's #3 + Cloud's P0-2/P1-3/P1-5/P1-6); every
claim was re-verified against the live tree first (the reports'
line numbers were exact).

**(1) F-04 — the custom window's own coherent gain (batch).**
StftAnalyzer computed cg from the NAMED window and then
overrode the coefficients with the caller's customWindow —
every batch amplitude rode the two means' ratio, and the
batch-vs-streamer "bit-identical" contract broke the moment a
custom window was set. THE LAW (the streamer's own): the
custom window's coherent gain is the MEAN of its coefficients.
Self-tested both ways: a custom window now streams
BIT-IDENTICAL to the batch (chunk=97), and an on-bin 0.5 tone
reads -6.0 dB +-0.5 (the calibrated-amplitude law survives the
override).

**(2) P0-2/F-05 — a new run is a NEW SESSION.** The old RunId
branch only re-zeroed the cursor: the old run's staged
half-frame sewed onto the new run, the waterfall's time axis
never restarted, and a mid-run RATE change (SetStreamRate swaps
the header without a RunId) kept the old fs on every axis.
RebuildLiveSession(): a fresh streamer at the fresh fs (the
same frozen grid), the rows cleared, BeginStream + axes +
palette re-pinned, the cursor re-zeroed to the ring's now —
fired by RunId change OR fs change.

**(3) F-06/P1-5 — the busy flag can no longer wedge.** The
worker body rides try/catch/finally; the busy release lives in
the finally's dispatcher and ALWAYS runs (an exception in Feed
used to leave _liveBusy true forever — every later tick
returned at the guard; the waterfall froze silently). The fault
is named (Log.Error), never unobserved.

**(4) F-07 — the session generation.** _liveSession (int,
Interlocked — a long tears on win-x86) bumps on start, on stop
and on every rebuild. The task captures it; every delivery and
the cursor write land ONLY when the session still matches — a
stale callback of a dead session never writes, and a dead
task's stale cursor can never re-feed its old samples into the
rebuilt session.

**(5) P1-3 — the honest hole, both sides.** The ring's ReadNew
grew the skip-counting overload (the old clamp was silent);
the live path feeds every skip to StftStreamer.Gap(dropped):
the staged half-frame is DROPPED (a frame is never sewn across
a hole — the same law as the scope's staging ledger),
FramesEmitted advances by dropped/hop so the time axis stays
true, and the hole becomes BLANK rows (double.NaN = "no data",
never a fabricated silence; SciChart renders NaN transparent).
A monster hole (> BlankRowCap = 4096 frames) advances the axis
whole but materializes only the newest cap rows — and the
window clears the segment (pre-hole rows must never render
adjacent to it). LiveRowBatch carries each batch's own GLOBAL
start frame (a hole makes the index jump — the count alone can
no longer derive it).

**(6) P1-6 — the drain loop + the 1-second buffer.** The
buffer holds ONE SECOND now (the 100 ms shape lost ~36k of 50k
samples through a 500 ms stall at 100 kS/s), and the TASK
reads until the ring's Written — a stall's backlog is repaid in
ONE pass, buffer-load by buffer-load. The old keep-the-newest
tick clamp is GONE entirely: the loop never sacrifices, only
the ring's own wrap can lose data (and that hole is honest).

Battery: static 263/263 (new #263 the live-session law; the
R257 cursor pins and the R258 ceiling pins amended with the new
shapes), negative-tested with eight mutations — the named-gain
revert, the always-release drop, the session-guard drop, the
fs-comparison drop, the silent skip, the kept half-frame, the
100 ms buffer, the drain-loop exit — every one caught. New
Core self-tests: the custom-window parity + calibrated
amplitude, the Gap shape/axis/blank laws, the no-sewing
post-gap frame, the staged-drop proof, the monster cap. Stamp
R282.64 / 0.1.64.

## PART E-2b — the second build report's law + PART E-3 — the drain's frozen geometry (R8-1 + R3-2)

**THE E-2 BUILD-FIX LAW (his compiler: CS0128 + CS1061 x3 while
the battery stood green):** the F-04 self-test declared `var tone`
in a method that already owned a LATER `double? tone` (the CellDb
readout) — and R163b's general pass was BLIND to nullable value
types (`double? x` never matched the type pattern). The pattern
carries the nullable marks now; negative-tested three ways (the
exact bug, a nested nullable collision, legal sibling nullables).

**E-3 (the audit's step 3, R8-1 + R3-2 — R3-1 deskew needs its
own round and is deferred with intent).** The worker's
ProcessAcquiredChunk read the RAW _decimFactor/_acquireMode/
_activeSampleRate fields — a mid-tick mode/rate change left one
chunk interpreted with the NEW D and the OLD rate (any mix): the
fake-epoch / backward-drop tearing class (x64 makes each FIELD
read atomic but never the SET coherent). THE LAW: the four
geometry values (rate, decim, mode, sinc) are DrainInputs
members, published with the knobs at run start + every UI tick
head; the chunk interpreter reads ONLY the snapshot (zero raw
geometry reads left in the method — enforced); the tick loop's
SetSampleRate rides the snapshot too (the raw field is the
pre-publish belt only; AutoSweep is UI-thread and keeps its raw
read). R3-2: the wire-start divisions ROUND to the nearest
output slot — truncation biased every post-hole segment up to
one slot LOW (a hole lands the index on any residue mod D);
rounding halves the worst error and keeps the between-pulls
steps exact when the pulls are D-multiples (they are: fixed
slices). Both the main feed and the X-Y twin.

Battery: static 264/264 (new #264 the geometry law; the R270/
R282as/R282aa/A3 pins amended with the di+rounding shapes — the
r282aa mirror followed), negative-tested with six mutations (the
raw rate read, the truncating division, the missing snapshot
member, the raw worker SetSampleRate, the missing publish fill,
the raw mode read — every one caught). Stamp R282.65 / 0.1.65.


## PART E-3b — the third build report's law (CS0841: a local owns its whole block, not the text after its name)

**THE LAW (his compiler: CS0841 x7 while the battery stood
green).** E-3's surgery moved the geometry reads onto the
snapshot local `di` but LEFT the declaration at its old post —
the reads sat ABOVE the name. C# scope law: a local declared in
a block owns the WHOLE block for name lookup; a use above the
declaration statement is CS0841 — and a same-name FIELD does
not save it (CS0844: the local shadows the field for the whole
block). THE FIX: the declaration is hoisted to the method head,
and a BELT local `geo = di ?? new DrainInputs{...}` (built off
the raw fields on the caller's own thread — a same-thread read
between events tears nothing) feeds every geometry read; the
transform section keeps its own null guards (the arrays are
publish-only). CHECK #265 enforces the class repo-wide: a
simple local's lookup scope is its whole block; a
for/foreach/using header local owns only its own statement
(sibling loops may share a name — the standard's declaration
spaces); params of the enclosing method chain are exempt
(CS0136, the R163b domain); a declaration whose enclosing block
is a type body is a FIELD (its uses are legal member bindings).
Negative-tested both ways: the exact E-3b bug (the belt using
`di` above its later re-declaration) CAUGHT at the real site,
and a probe file (a legal field read, legal sibling for-loops,
a legal inner-block local, a param use) silent. The
R232/R270/R282as/R282aa-A3 pins amended to the geo shapes (the
mirror followed). Battery: static 265/265. Stamp
R282.66 / 0.1.66.

## PART R3-1 — the live deskew (the chart's label owns the calibration)

**THE BUG (the audit's R3-1, deferred from E-3 with intent).** The
deskew knob baked its value into each chunk's t0 on the drain thread
(`t0 = wire/rate + skew`). A mid-run change landed the next chunk a
whole DELTA away from the grid the old chunks still carried: a
forward delta opened a SPURIOUS EPOCH (a "hole" that was really a
re-label — the history never re-aligned), and a backward delta hit
the anti-backward guard and DROPPED the chunk (the bw= counter
firing on a calibration knob — the knob could LOSE data). THE LAW:
the deskew is the chart's own per-line LABEL (`_lineSkew`).
`SetLineSkew` moves EVERY epoch's X0 by the delta under the line's
gate — the whole history re-anchors at once, atomically — and the
feed OBEYS THE LABEL, never its tSkewSeconds argument (a fresh line
seeds from the argument, so non-scope hosts keep it; the scope's
labels are set by the snapshot publish BEFORE the worker spawns, so
the first feed never races the knob either). The knob calls it
directly (the whole trace re-anchors on the next pull); the publish
re-asserts it every freeze (a no-op when the knob has not moved).
The readouts (cursors, the drawn window) read the same epochs, so
they follow for free. The honest boundary: the re-anchor lands with
the next PULL — a stopped run's frozen frame moves with the next
run (the UI tick dies with the run; no rewrite machinery was added
for it). Check #266 pins the whole law (the label fields, the
atomic rebase loop, the label-wins feed, the ban on the per-chunk
bake, the knob's direct call, the publish re-assert + the
run-start order); negative-tested five ways (the knob call removed,
the race bake restored, the epoch-shift loop removed, the publish
sync removed, the fresh-seed removed — every one caught; the R267
bare-deskew ban amended to spare the knob's legal call and
re-verified it still catches a bare feed). Battery: static
266/266. Stamp R282.67 / 0.1.67.

## PART E-4 — the STFT's blank rolling waterfall (the B6 sibling his bench caught)

**THE REPORT (his rolling bench, build R282.66): «در حالت رولینگ داده‌ای
روی چارت STFT رسم نمیشه ریل‌تایم»** — the scope rolls and draws, the
STFT window stays empty, no error anywhere. ROOT CAUSE: the
spectrogram's live timer was created with the DEFAULT DispatcherTimer
constructor = **DispatcherPriority.Background**. A WPF dispatcher runs
Background items only when the Render queue EMPTIES; a rolling scope
keeps a render permanently queued (the composition hook fires per
pull), so the tick starved to ZERO fires for whole runs — no reads,
no rows, a blank waterfall while the FFT pane kept drawing. This is
EXACTLY the R282at-B6 class ("the Background default starves under
the render load" — his «ریل تایم کار نمیکرد» / the FFT's five
frames=0 sessions): B6 fixed the scope's three timers and the FFT
analyzer's, and ITS CHECK pinned those — but the SPECTROGRAM was
never in either scope. THE FIX: the timer rides the constructor
overload `DispatcherTimer(DispatcherPriority.Normal)` — above the
Render queue, the same lane as its working siblings; the E-2 drain
loop + the 1-second buffer repay whatever the cadence misses. THE
WITNESS (B6's tf= pattern, this window's own): the tick counts its
own survival (`_liveTickFires`) and its worst observed gap; the first
gap past 3x the 100 ms ask logs ONE named warning ("STFT live tick
starved: … ms — the render queue held the dispatcher"), and Stop's
hint carries the numbers when the cadence was pathological — a
starved waterfall can never be silent again. The B6 check's law now
owns every window that reads the live tap (the spectrogram's Normal
shape + the Background ban + the witness pins); negative-tested
three ways (the default constructor back, the witness removed, a
Background priority smuggled in — every one caught). Battery:
static 266/266. Stamp R282.68 / 0.1.68.

## PART R5-1 — the median crossing-interval frequency (the DMM + the gate math)

**THE AUDIT'S ITEM (the math family, 1 of 3).** The scope's own
RunningMeasurements measures frequency as the MEDIAN of the
up-crossing intervals (its header's own metrology: the median
outvotes stowaways, genuine periods agree to the sample) — but two
siblings still lived on the MEAN period
(k-1)/(t_last-t_first): **DmmAnalysis.FrequencyHz** (the DMM panel +
the SCPI MEASure) and **MeasurementMath.Frequency** (the gate math —
PHASE rides it, so every phase readout inherited the bias). A
dropout's gap or a glitch's extra crossing moved the mean while the
median answered the true pace exactly: 30 flattened pulses of a
250 Hz square read **242.48 Hz** on the mean (968/3.992 — it
borrowed every gap) and **250.0 exactly** on the median; one glitch
double-cross read **250.25** on the mean (999/3.992 — the count
inflated) and **250.0** on the median. THE LAW: both estimators are
now the median of the crossing intervals (the MedianUpInterval
convention: odd = the middle, even = the mean of the two middles —
MeasurementMath reuses its own Median, DmmAnalysis carries the same
convention inline); the DMM's CounterHz/CounterEdges keep the
counter semantics (the COUNTER counts, the METER measures); the
clean-tone goldens are BIT-IDENTICAL (uniform intervals: median ==
mean — d1 1000.0, d2 250.0/999 edges, the NaN cases, the MM sine).
Two new self-test proofs pin both halves of the law (the dropout,
the glitch) — the master count grows by 2 (2871 expected). Check
#267 pins the median shapes + bans both mean-period forms;
negative-tested four ways (each file's median removed, each file's
old mean smuggled back verbatim — every one caught). Battery:
static 267/267. Stamp R282.69 / 0.1.69.

## PART R5-2 — the record-window ceiling (the memory ladder's top + the named clamp)

**THE AUDIT'S ITEM (the math family, 2 of 3 — «سقف 1M»).** The rolling
record window's cap was a stale `RecWindowCap = 1 M` while the
memory-depth ladder offers 100 k / 1 M / 5 M and the timebase ladder
grew to 1 s/div (R282at-B18): a 10-second visible window at 1 MS/s
asks 10 M samples and the record QUIETLY described a 1 M tail — a
TENTH of the span the chart showed, the R275 law (the record describes
the VISIBLE WINDOW) broken silently, Vpp/mean/RMS none the wiser. THE
LAW: the cap rides the ladder's own top (`RecWindowCap = 5 M`, public
— the honest answer key; the segment summaries keep the memory at
~195 KB per channel at the cap, the documented W..W+1023 described
set), and an ask past it is NAMED, never silent: ONE owner
(`ApplyRecordWindow`) applies the window to every channel — run start
and the mid-run timebase change both ride it — and fires ONE honest
log line when the clamp engages (asked N S of the visible window —
the record describes the newest 5 M; the older history stays the
chart's). The mid-run path freezes its own seconds beside the pending
ask (the naming line's unit never tears off the UI's field). The
behavior proof lives in the self-test: a 5.2 MS ask clamps to 5 M and
the newest-5 M window evicts a startup transient (Vpp EXACTLY 1.0; an
unclamped window would read 11 — the transient sits far below the
eviction boundary so the 1024-sample segment granularity cannot
straddle it, mirror-verified). Check #268 pins the whole law (the
public 5 M const, the clamp line, the owner + the guard→log sequence,
both call sites, the raw-loop bypass ban, the stale-1M ban, the
self-test proof); negative-tested four ways (the stale cap back, the
naming neutered, a raw loop bypassing the owner, the unfrozen seconds
— every one caught). Battery: static 268/268. Stamp
R282.70 / 0.1.70.

## PART R7-1 — THD's ratio is ONE law (the estimator the fundamental wears)

**THE AUDIT'S ITEM (the math family, 3 of 3 — «THD با peak خام»).**
`SpectrumAnalyzer.MeasureCore` divided the harmonic sum by the RAW
peak bin (`100·√(Σ A_h²)/peak`) while the readouts carried the
corrected amplitude — two numbers on one screen disagreed about the
same tone, and an off-bin fundamental's scalloped peak shrank the
denominator and INFLATED THD. The bench class (mirror-verified before
a line was written): a 20.45-bin fundamental under Hann reads the
peak bin at 0.876 of the truth while its H2/H3 sit near-bin — the old
ratio read **25.012 % on a 22.361 % truth (+12 % relative)**; at
20.48 (his own R272 mirror bin) it read 25.392 %. THE ADJUDICATION:
the R277 audit had already ruled the raw ratio "scalloping-cancelling,
partially self-compensating" — but the 20.45 case proves the
cancellation only holds when the harmonics share the fundamental's
sub-bin scalloping, which they need not (the harmonics sit at
h·(bin+δ), their own offsets wrap independently). THE LAW: **THD's
ratio is ONE law — every term is estimated the way the FUNDAMENTAL is
estimated.** Under `Parabolic` every harmonic rides the same 3-point
parabola at its OWN sub-bin offset (`ParabolicAmplitude(…,
fundamentalBins·h − bin)`) and the denominator is the
parabola-corrected tone. Under a successful `WindowMatched` fit (the
analyzer's DEFAULT) every term rides the window's own lobe: the
denominator is the fit's scale (`LobeFitAmplitude`, R272 — the tone's
true amplitude), and each harmonic's raw bin divides by the lobe's
own gain at its sub-bin offset (`WindowLobeGain`, the CENTERED kernel
— the R270a sign law; |Lobe(0)| = a₀ = the coherent gain, so the
on-bin reading is untouched by construction). `None`/`Jacobsen`/
`Quinn` refine the frequency only: their ratio stays the raw-bin law,
BIT-IDENTICAL to the R274 era (R277's verdict stands where no
amplitude model exists — the on-bin goldens, the classic-entry THD
tests, and the native-FFTA session comparison all ride it unchanged;
verified by reading every THD test before the edit). A failed
WindowMatched fit leaves `LobeFitAmplitude` 0 and falls back to the
raw ratio (the honest no-fit exit). The behavior proof lives in the
self-test: the 20.45-bin bench reads **22.360 %** with every term on
the lobe (the old denominator read 25.012), and under `None` the THD
is STILL the raw-bin ratio — recomputed from the result's own arrays
bit-identically. Check #269 pins the whole law (the raw-peak
denominator ban, the kernel plumbing, both per-harmonic estimators,
the denominator selection, the helpers' own laws, the self-test
proof); negative-tested four ways (the raw denominator back, the
parabola harmonic removed, the lobe-gain division removed, the
centered-kernel sign law broken — every one caught). Battery: static
269/269. Stamp R282.71 / 0.1.71.

## PART R4-1/R4-2 — the fold's epoch-honest x laws (the sticky bucket + one boundary law)

**THE AUDIT'S ITEM (the fold family — «bucket چسبیده»).** The
RenderStreamWindow fold's sinc branch labeled its dense xs with the
NEWEST epoch's spacing (`foldDx = dxNewest/sincFactor`) while the
dense VALUES interpolate the EPOCH'S OWN samples — and the raw branch
GLUED out-of-window xs into the edge buckets where the sinc branch
SKIPPED them (two laws for one boundary). **R4-1, the real defect
(voted on the code before a line moved):** a rate change mid-run
opens a NEW epoch at the new Dx with the history staying (the R282ac
law — `dx != last.Dx` opens the epoch), and the sinc fold then
time-scaled every older epoch's curve by dxNew/dxOld: its labels ran
PAST its true end and GLUED its values into buckets that belong to
other times — the mirror's bench (Dx 1.0 → 4.0, sinc x4, flat 0.0 V
then flat 10.0 V): the old epoch's 0.0 V painted TWO BUCKETS DEEP
into the new epoch's flat 10.0 V (the seam reads min 0 / max 10 — a
full-height band that is in NO data), and the other direction
compressed the curve while the window guard silently truncated the
tail. The raw branch (sinc off) always walked `ep.Dx` per sample —
the two branches disagreed about the same data, the "two laws" class
this project bans. **THE LAWS:** (1) the dense step is the EPOCH'S
OWN `Dx/sincFactor` (`rdx`) — one x law with the raw branch; (2) ONE
boundary law — an x outside the window is SKIPPED in BOTH branches,
never glued into the edge bucket. The gate pre-clamps iLo/iHi to the
window, so on honest inputs the raw guard changes nothing (the
mirror's epsilon audit: every admitted index recomputes in-window
within the gate's own 1e-9 margin) — the guard is the LAW, the cast's
clamp stays as the FP-epsilon net (the R282ab lesson). The grid
geometry (stride/buckets/span) still anchors on the newest dx BY
DESIGN — the bucket grid is the window's display binning; only the x
LABELS were wrong. **The proof lives in tools/mirrors/mirror_r41.py**
(the fold twin, both branches): M1 the smear reproduced + the
epoch-step law equals the ground-truth fold on EVERY bucket; M2 the
raw branch was always epoch-honest (the smear was the sinc branch's
alone); M3 the boundary probe (the old glue vs the skip); M4 both
regressions (the raw pairs identical with/without the guard; a
single-Dx pool identical under both dense-step laws — the common
case, bit-identical) + the gate's epsilon audit; M5 the code pins.
Check #270 pins the whole law (the rdx declaration + the epoch-step
line, the newest-dx mislabel BAN, the guard in BOTH branches, the
epsilon clamp in both, the raw walk's per-epoch law) and RUNS the
mirror; negative-tested four ways (the newest-dx step back, the raw
guard removed, the rdx declaration gone, the mirror's own verdict
flipped — every one caught, the first three by the mirror's own M5
before the static pins). Battery: static 270/270. Stamp
R282.72 / 0.1.72.

## PART R8-2 — the close path: every timer dies + the wait moves to the app's exit

**THE AUDIT'S ITEM (the close-path family — «OnWindowClosed تایمرهای
settle/dwell/rearm را متوقف نمی‌کند، و _deviceTeardown.Wait(5000) تا ۵
ثانیه UI را قفل می‌کند»).** Two defects, both verified on the live
tree before a line moved. **(1) The orphan timers:** OnWindowClosed
stopped only the stream/status pair (the DMM logger's tick rode
StopDmmLogger), while the settle/dwell/re-arm trio (+ AUTO's sweep
timer and the single's armed watchdog) kept firing on a DEAD window —
rooting it until the next tick and scheduling ghost chains (the dwell
tick re-arms the settle timer; the re-arm tick even calls
RestartAfterTeardown, safe today only by the `_running = false`
side-effect ordering at the bottom of the close handler, never by
law). **(2) The UI-blocking wait:** `_deviceTeardown.Wait(5000)` ran
ON the UI thread inside OnWindowClosed — up to five seconds of frozen
closing UI on EVERY window close (the teardown chain itself only uses
BeginInvoke, so no hard deadlock — but the freeze was real, and the
teardown can legitimately take seconds: the drain join 2 s + the
trigger task 1.5 s + the previous teardown 8 s). THE LAWS: **(1) a
closed window owns NOTHING that ticks** — the close stops the
settle/dwell/re-arm trio + AUTO's sweep + the single's armed watchdog
(null-guarded, like the Stop path's own shape), and the dwell's
pending flag dies with the window (no ghost dwell→settle chain can
even schedule); **(2) the window's close NEVER blocks the UI on the
board's teardown** — the R255-b chain serializes sessions on its own
(a later Run joins the chain — the ticket law; StartTriggered's
one-session refusal names a busy board), and the blind-STOP-before-
exit law ("a leftover session must not outlive the app") lives where
it belongs: **App.OnExit drains a STATIC live-teardown registry**
(every scope window's teardown, completed ones pruned), bounded per
session at the same 5 s, NAMING a stuck teardown (never silent — the
E-1 honest-naming law). The R282m watchdog pin evolved with the law
(the single's watchdog now silences FOUR times: its own tick, the
first capture, the stop, the window's close). Check #271 pins the
whole law (the five stops + the pending-flag clear scoped INSIDE
OnWindowClosed's own body, the UI-wait ban in the window, the
registry trio, the App's exit drain + the honest naming);
negative-tested four ways (the orphan stops removed, the UI-blocking
wait back in the close, the teardown unregistered, the App's drain
gone — every one caught). Battery: static 271/271. Stamp
R282.73 / 0.1.73.

## PART P1-4 — the wire-hole tap: the named hole, the capped block, the gap-aware drain

**THE AUDIT'S ITEM (the tap family — «تپ FFT/STFT از wire hole خبر
ندارد. FeedChunk پیش از منطق hole صدا زده می‌شود؛ mirror شکاف را NaN
می‌کند، تپ نه. اثر: بلوک FFT یا فریم STFT روی hole دوخته می‌شود و
splatter و spur کاذب می‌سازد»).** Verified on the live tree before a
line moved: the drain's ProcessAcquiredChunk fed the tap ring BEFORE
the wire clock was ever consulted, and the ring's own continuity lands
the post-gap chunk contiguously behind the pre-gap tail — an FFT block
(SnapshotLatest) or an STFT frame (the live drain loop) SEWED ACROSS
the device's lost samples, a fabricated phase jump the scope's own
mirror would never draw (it opens an epoch on the same jump). The
0-to-100 read also found a LATENT second defect in the very loop this
round owns: E-2's wrap-skip path advanced the reader's cursor by `got`
alone while ReadNew returns data starting at the CLAMPED oldest — the
same oldest block re-fed on every pass, each pass firing another
Gap(~backlog): duplicated rows and an axis that races whole screens
ahead (reachable only after a multi-second reader stall; E-4's
zero-fire bug used to be its main trigger). **THE LAWS: (1) METADATA
ONLY, never a parallel data path** — the drain NAMES the hole
(ScopeTapHub.NoteGap: a mark at the ring's write frontier,
back-to-back holes merge) BEFORE the post-gap chunk is fed, from ONE
wire anchor hoisted above every consumer (the tap's ledger, the mirror
feed and the XY pair all read the same arithmetic — the tap's holes ARE
the mirror's epoch breaks; the XY branch's duplicate anchor computation
is retired); the per-channel ledger rebases on a rate change (a new
grid never compares against the old one's end). **(2) SnapshotLatest
caps the take at the post-gap tail** — the length since the LAST gap
(every older hole sits before it by construction); with no marks the
whole retained ring is one run (the mirror's own first draft zeroed
this tail — caught by the mirror BEFORE any C# moved); the FFT NAMES
the trim, once per hole (the honest-naming law). **(3) The STFT read
is gap-aware** — ReadNew carries the reader's gap WATERMARK (the holes
it already handed to its streamer's Gap; the session rebuild and every
cursor jump raise it), stops at the first unconsumed mark, and reports
it; the loop feeds the pre-gap run, hands the hole to Gap (the staged
half-frame dies, the hole's duration becomes blank rows, the axis stays
honest — the E-2 P1-3 delivery, factored into DeliverLiveHole), and
raises the watermark to the mark (the cursor does not move: a hole
occupies no fed samples). **The watermark rises to the clamp when the
wrap fires** — the skip's one big Gap subsumes every hole at or below
the oldest retained sample, so nothing fires twice (a mark exactly AT
the frontier still fires: the parked reader has pre-gap samples
staged — that sew is the round's subject). **(4) The wrap-skip
ADVANCES the cursor** (skipped + got — the E-2 re-feed dies; every
retained sample now fed exactly once). The proof lives in
tools/mirrors/mirror_p14.py — 42 proofs: the sew and the re-feed
REPRODUCED on the old laws, the new laws green (the named hole, the
capped tail bit-exact, the parked-reader frontier case, two holes in
one pass, the rebase, the wrap interplay both ways, the merge, the
belt, the no-hole regression bit-identical). Check #272 pins the whole
law (the metadata contract, the cap, the watermark + the clamp law,
the ORDER anchor→NoteGap→FeedChunk inside ProcessAcquiredChunk, the
ONE-anchor count, the retired read shapes banned, the drain loop's
cursor law, the FFT's named trim) and RUNS the mirror; the R257/E-2/E-3
pins were amended with the law (the 2-arg/3-arg reads retired, the
gap-aware call, the XY division twin retired for the one hoisted
anchor); negative-tested six ways (the hole never named, the skip
does not advance, the cap gone, the watermark misses the clamp, the
chunk fed before the ledger, the FFT trim silent — every one caught).
Battery: static 272/272. Stamp R282.74 / 0.1.74.

## PART P1-7 — the X-Y combo clamp: the last valid pick wins

**THE AUDIT'S ITEM (the xyg family — «xyg=1 احتمالاً از clamp کمبو
می‌آید … وقتی SelectedIndex=-1 شود هر دو کمبو ۰ می‌شوند. سقف بالا
فقط روی Y است. راه‌حل: برای <0 آخرین مقدار معتبر برگردد؛ یک helper
مشترک بنویس»).** Verified on the live tree before a line moved: the
X helper clamped `Math.Max(0, SelectedIndex)` and the Y helper
`Math.Max(0, Math.Min(AnalogInputCount-1, …))` — the Min ceiling
caps only the TOP, so a WPF reflow's `SelectedIndex = -1` landed as 0
on BOTH sides, the pair degenerated to (CH1, CH1), the chart's
same-line guard fired (xyg bit 1) and the X-Y view silently refused
to draw — though the user picked CH1 x CH2 (the XAML's own defaults)
and never touched a thing. The Y helper's null-branch also answered a
hard-coded 1 while the X helper's answered 0 — two laws for one
pair. **THE LAW: ONE shared helper, the LAST VALID read wins** — a
valid selection (`0 <= idx <` the combo's OWN item count, not a
foreign ceiling) updates a per-combo memory and returns; anything
else (-1, a transient out-of-range, a null combo during init)
returns the memory, NEVER an invented 0. The memories seed with the
XAML's own SelectedIndex attributes (X=0, Y=1 — the early-init
answers are exactly the old null-branch defaults). A DELIBERATE
same-line pick still fires the guard: the guard is honest, the FEED
of it was the bug. The helpers are the pair's ONLY SelectedIndex
readers (enforced). Proven in tools/mirrors/mirror_p17.py — 18
proofs: the reflow reproduced on the old clamps (the (0,0) pair, the
guard firing), the new law green (the user's pair kept, the draw
proceeds, the published DrainInputs pair stable across the reflow),
the recover-after-reflow, the deliberate same-line preserved, the
out-of-range never inventing a pick, the null-combo regression
bit-identical, the combo's-own-items bound. Check #273 (runs the
mirror; the shared helper + the memories + the valid-read law pinned;
the invented-zero clamps banned; the direct-read ban);
negative-tested four ways (the clamp back, the raw -1 leaking, the
memory frozen, the mirror's law broken — every one caught).
Battery: static 273/273. Stamp R282.75 / 0.1.75.

## PART R6-1 — the cursor kernel: the readout rides the drawn sinc curve

**THE AUDIT'S ITEM (the cursor family — «کرسر همیشه خطی است. شاهد:
SimpleLineChart.xaml.cs:3755. اثر: با sinc روشن، مقدار کرسر روی قلهٔ
بین‌نمونه‌ای با خط رسم‌شده نمی‌خواند. راه‌حل: همان SincReconstruct یا
تغییر نام به «raw (linear)»»).** Verified on the live tree before a
line moved: with the display sinc on, the drawn line is the DENSE
Blackman-windowed sinc curve (SincReconstruct.Resample, factor 2/4/8)
while the cursor readout (TryGetDrawnValueAtLocked) interpolated the
RAW samples linearly (`y0*(1-frac)+y1*frac`) — on a between-sample
peak the number and the pixel trace told two different stories
everywhere the curve bends. **THE LAW (the audit's own first option —
the readout matches the pixels): when the line's display sinc is on,
the cursor evaluates the SAME kernel at the SAME fractional
position** — `SincReconstruct.ValueAt` (the resample kernel factored
out for ONE point, BIT-IDENTICAL to the drawn dense node at t: the
same arithmetic, one value), fed a window extracted from the mirror
under the bounds TryGetSample honors (the epoch + the visible window
— the same clamp the resampler's own edge handling applies;
mid-window, where a cursor lives, bit-identical to the drawn curve).
The factor rides the RENDER: `_lineSincFactor[line]` is recorded at
every RenderStreamWindow gate entry (even a bailed pass — it is the
display setting, not the pass's outcome), so the readout always rides
the factor the LAST render drew. **Sinc off (factor 1, or a line
never stream-rendered — the FFT pane's static traces): the linear
law, UNCHANGED** (the FFT marker readout keeps its linear contract; a
boundary state that cannot gather the window falls back to the linear
blend, never a fabricated sinc value). Proven in
tools/mirrors/mirror_r61.py — 18 proofs: every dense node
bit-identical (505 nodes at factor 8), the linear defect reproduced
on the between-sample peak, the extracted-window law, the edge law
(the readout matches the DRAWN edge, not the raw sample), the
convergence proof (the denser grid converges to the readout's value).
Check #274 (runs the mirror; the kernel-parity pins inside ValueAt's
own body, the render's factor recording, the readout's own sinc
branch scoped inside TryGetDrawnValueAtLocked, the linear law's
survival); negative-tested four ways (the guard neutralized, the
factor never recorded, the kernel drift, the mirror's parity broken —
every one caught). Battery: static 274/274. Stamp R282.76 / 0.1.76.

## PART P2-9 — the STFT frame-cell labels: the centered cell + SciChart's own floor

**THE AUDIT'S ITEM (the STFT cell family — «CellDb با Math.Floor برای bin
به‌جای round؛ مثلاً ۱۹۵۰ Hz با bw=976.56 به bin 1 می‌رود نه 2. زمان فریم
به شروع فریم نگاشت می‌شود؛ داده N/2 بعد از برچسب است»).** TWO HALVES,
OPPOSITE VERDICTS — both voted on the code (and on SciChart's own source)
before a line moved. **(A) The bin rounding: REJECTED WITH EVIDENCE.**
SciChart's own hit-test (getNearestUniformHeatmapPoint, fetched from its
source) maps a hit value to the cell with `Math.floor((v - start) /
step)`, and the uniform heatmap's data range spans `[start, start +
count*step]` — the cells are EDGE-SPANNED: bin j covers [j*bw, (j+1)*bw).
A marker at 1950 Hz with bw 976.56 sits INSIDE cell 1's span
[976.56, 1953.12) — reading bin 1 IS reading the pixel under the marker;
rounding would read the neighbor cell the marker is NOT on (the exact
readout-vs-pixels break the R6-1 round just killed on the scope cursor).
THE LAW: the bin mapping STAYS floor, and the honesty the audit was
really pointing at lands as a NAMED CELL — the new out-cell CellDb
overload (the live LiveCellDb twin) makes the marker readout SAY which
cell it read («-4.4 dB @ 0.977 kHz cell»). **(B) The frame label: REAL,
FIXED.** FrameStartSeconds labeled the WINDOW's start (k*hop/fs) while
the window's data spans [k*hop, k*hop + N) — its center N/2 after the
label; a burst's onset read early by up to (N − hop). THE LAW (scipy's
segment-center convention, drawn honestly): the frame's CELL — one hop
wide — is CENTERED on its window's center, `label = (k*hop +
(N−hop)/2)/fs` (ONE owner: StftAnalyzer.CellStartOffsetSeconds), and the
batch axis (SetData's xStart), the live push (firstTime/lastTime +
PinAxes), the slice, the default markers and BOTH readouts invert the
SAME cell — the worst onset error halves from N/2 to hop/2. N == hop:
the offset is zero and every label is BIT-IDENTICAL to the old law (the
perfect regression). The export's `time_s` column rides the field (the
semantics documented). Proven in tools/mirrors/mirror_p29.py — 15
proofs: the N==hop bit-identity, the midline law (every N/hop), the
inversion with boundaries, the onset worst-case (N/2 → hop/2, swept),
the part-A verdict (the audit's own 1950 Hz numbers + the SciChart
formula equality), the batch/live parity, the boundary honesty ([0,
offset) → null). Check #275 (runs the mirror; the ONE owner + the label
law + both inversions + the named cell + the old start-based shapes
banned); the R259 marker pin amended with the law; 5 negative tests
(the window-start label back, CellDb's offset lost, the named cell
silent, the live axis offsetless, the mirror's center law broken —
every one caught). Self-tests: the 2.75 → 3.125 metadata pin re-pinned
with the law, the CellDb block's time expectations ride the cell, +3
new proofs (the floor verdict with the named cell, the midline law,
the N==hop regression) — the meter expects 2874 (2871 + 3; the 2879 in
the first pass was a static count, corrected by the bench's own run).
The export round-trip self-test (the one that parses the CSV TEXT, not
the field — missed by the round's grep) was re-pinned with the cell law
in P2-9b: frame 0's time_s IS the offset now. Battery: static
275/275. Stamp R282.77 / 0.1.77.

## PART R5-3 — the record reshape: a window change keeps the overlap

**THE AUDIT'S ITEM (the stats family — «تغییر Time/Div وسط ران، تاریخچهٔ
record را پاک می‌کند؛ Vpp/mean/RMS تا W ثانیهٔ بعد صفر/ناقص می‌خوانند»).**
CONFIRMED ON THE TREE: SetRecordWindow (RunningMeasurements.cs) dropped
the whole record shape on every change — ClearWindowedRecord plus a
fresh allocation, the R275 round's own «what a bench scope does»
restart. The knob turn cost SECONDS of knowingly wrong numbers: Vpp
read 0 then a partial window while the stream's own history sat
discarded. No self-test pinned the restart directly (every test in
3138-3270 starts from a fresh instance); the callers were read in full
first — ApplyRecordWindow (App :6108, the R5-2 owner), the pending
seconds (:6337), the three feed paths (:2930/:4021/:8019) — and
RecordAdd/RecordCount/RecordMin/Max/ClearWindowedRecord/
RecordShapeAllocated were read whole before a line moved.

**THE LAW: the record is the stream's own contiguous history, not the
knob's shadow — a window change KEEPS THE OVERLAP.** SetRecordWindow now
reads `_recWindow = w;` (the NEW law first — the reshape's eviction
reads it) then `ReshapeRecordLocked(w)` with four honest corners:

- **exact → exact:** the newest min(held, W2) samples are gathered in
  TIME ORDER (the young tail by Array.Copy; the full ring walked from
  the oldest slot `_recTotal % cap`), the one-pass sums re-anchored on
  the kept set, `_recTotal = keep` — the clock rides the kept count.
  Shrink answers IMMEDIATELY (the newest W2 samples are already
  held); grow keeps everything held and fills forward.
- **exact → segment:** the kept samples fold through RecordAdd's OWN
  arithmetic (`RecordAdd(kept[i])`) — no parallel reimplementation of
  the segment fold, the one law stays the one law.
- **segment → segment:** the per-1024 summaries are W-INDEPENDENT —
  they cross the change whole (copied to the new ring, the ones past
  the new capacity dropped), the OPEN segment and its clock kept, the
  new W's own eviction (`end <= _recTotal - _recWindow`) dropping the
  stale tail on the next fold.
- **segment → exact: the NAMED LOSSY CORNER** — summaries cannot
  become samples; the restart is honest (ClearWindowedRecord +
  AllocateRecordShapeLocked), the refill bounded by ExactWindowMax.
  To/from zero restarts too (the since-Reset clock IS that law); the
  no-op guard survives unchanged (`w == _recWindow &&
  RecordShapeAllocated(w)` → return).

Proven in tools/mirrors/mirror_r53.py — 22 proofs: R1 the defect
(the old law zeroed the history on the change; the new law keeps the
overlap and the window's TRUE Vpp answers immediately), R2 the exact
shrink (the newest W2 bit-identical), R3 grow, R4 exact→segment (the
twin by RecordAdd's own arithmetic), R5 segment→segment (the summaries
kept whole; shrink == fresh), R6 segment→exact (the honest restart),
R7 zero, R8 no-op, R9 reset, R10 the no-change regression. Check #276
(runs the mirror; pins the spine — `_recWindow = w;` BEFORE the
reshape, AllocateRecordShapeLocked/ReshapeRecordLocked's signatures,
the oldest-slot gather, the RecordAdd fold, `_recTotal = keep`, the
segment copy + the new-W eviction — and the BRANCH DISCIPLINE scoped
inside ReshapeRecordLocked's own body: the plain tail clears and
allocates, exact→exact and segment→segment must NOT clear, the old
restart's doc sentence banned); 6 negative tests (the restart back,
the gather's time order lost, the segment reshape clearing, the no-op
guard dead, the fold bypassing RecordAdd, the mirror's keep-law broken
— every one caught). Self-tests: +6 R5-3 proofs (grow keeps count and
Vpp, the fill to capacity, the immediate shrink Vpp ≈ 3.0, the no-op,
segment→segment count in [12000, 13023] with Vpp unchanged,
segment→exact count 0) — the meter expects 2880 (2874 + 6). Battery:
static 276/276. Stamp R282.78 / 0.1.78.

## PART R7-2 — the noise floor: the median core + the exact Rayleigh mean-power correction

**THE AUDIT'S ITEM (the analyzer family — «NoiseFloorDb میانهٔ dB است
(SpectrumAnalyzer.cs:655–661)، حدود ۱٫۶ dB زیر میانگین توان؛ sort هر
فریم»).** TWO FACTS, both true on the tree: the floor was the MEDIAN of
the one-sided dB band (bins 1..N/2−1) — a robust core, but as a POWER
estimate it read LOW (for Gaussian noise the FFT bin power is
EXPONENTIAL, so E[P] = median(P)/ln 2 — the raw median sits
10·log10(1/ln 2) = 1.5917 dB below the MEAN NOISE POWER, the audit's
own 1.6 dB, verified analytically and over 40 trials in the mirror) —
and it Array.Sorted a fresh band copy EVERY FRAME on the live FFT path.

**THE VERDICT, both halves with numbers.** The robust core STAYS THE
MEDIAN: a display floor on an UNKNOWN spectrum cannot take the mean
power — a full-scale stranger tone +90 dB over the grass reads the
band's mean power +54 dB high (10⁹/4096 on a 4096-bin band — the floor
would sit at the tone's skirt, not the grass; the mirror's R4: the
mean chases the tone +58.6 dB, the median moves 0.001 dB). Plain
mean-power was REJECTED with that arithmetic. THE LAW: the reported
floor carries the EXACT Rayleigh correction (+10·log10(1/ln 2), ONE
owner: SpectrumAnalyzer.RayleighMedianToMeanPowerDb) — the floor now
reads the MEAN-POWER ESTIMATE (the DANL convention; for Gaussian noise
it is UNBIASED — the mirror's R2: per-trial |dev| < 0.24 dB, the
trial-mean −0.01 dB) with the median's contamination immunity intact.
The correction rides STATISTICS, never the clamp artifact: at the
display clamp (a numerically empty band) the floor IS the clamp
(DbFloor itself). THE SORT DIES: the median comes from the in-place
Hoare selection (middle-element pivot, expected O(band), graceful on
the clamp's duplicate sea) — the SAME element the sort's middle picked,
bit-identical (the mirror's R5: 584 shapes — every length 1..64, the
clamp seas, sorted/reversed/sawtooth, 200 random lengths to 4096 —
zero mismatches). ONE LAW, THREE SITES: the SNR preset's floor (the
old SNR read 1.59 dB OPTIMISTIC — signal minus a low-biased floor) and
the mask editor's level fit (the fit must not jump 1.59 dB the moment
the editor opens; MedianDb honestly retired) ride the same constant.
The R277 D2 property (the per-bin floor is a window-RELATIVE display
density — the ENBW span, not an integrated power) is INVARIANT under a
constant shift: that honest property survives untouched, and
mirror_r277_audit's own twin was amended with the law. The regression:
new == old + 1.5917 on EVERY spectrum (the median core bit-identical,
the correction a pure add).

Proven in tools/mirrors/mirror_r72.py — 9 proofs: the audit's own
number reproduced on the old law (1.596 dB over 40 trials), the
corrected law unbiased for the mean power, the Rayleigh law exact
(E[P]/median(P) == 1/ln 2 on 8 M exponential draws), the rejection
with numbers (the +92 dB tone: mean +58.6 dB, median 0.001 dB), the
selection bit-identity, the clamp guard, the preset's ride, the
pure-add regression, the window-swing invariance. Check #277 (runs
the mirror; pins the constant's formula, the helper, the selection's
pivot and branches, all three sites, the sort/raw-median/MedianDb
bans); the R266 pins amended with the law; 7 negative tests (the
correction removed, the constant inverted, the sort back, the clamp
guard removed, the preset dropped, the editor fit off the law, the
mirror broken — every one caught). Self-tests: +4 proofs (the floor
reads the mean power within 0.5 dB, the stranger-tone robustness, the
pure-add regression at 1e-12, the empty band at the clamp) + the P2
preset pin re-pinned with the constant — the meter expects 2884
(2874 + 6 R5-3 + 4 R7-2). Battery: static 277/277. Stamp
R282.79 / 0.1.79.

## PART R7-3..R7-5 — the FFTA parity family: the parity-surface verdict + lroundf's exact midpoint law

**THE AUDIT'S ITEM (the dead-code family — «R7-3 تا R7-5 (در مسیر زنده
نیستند): FftPeakDetector.Detect، FftHarmonics.Extract و FftMetrics در
تولید فراخوانی ندارند. حذف قله به ترتیب bin است نه دامنه
(FftPeakDetector.cs:146–156)، قلهٔ Nyquist هرگز local-max نیست (:85)،
هارمونیک بدون گیت نویز است (FftHarmonics.cs:117–131)»).** ALL OF IT
voted on the C sources IN THE REPO (libs/FFT_lib — the ground truth)
before a line moved.

**THE "DEAD CODE" VERDICT: NOT DEAD — THE PARITY SURFACE.** The three
classes are the parity twins the R240/R241 architectural directive
demands («سخت‌افزار رو صرفاً می‌خوام نمونه بهمون بده و FFT رو همین‌جا
محاسبه کنیم»): FFTA_PARITY.md maps FFTA_PeakDetectF32,
FFTA_HarmonicExtractF32 and FFTA_ComputeMetricsF32 to these twins, the
selftest goldens pin them, and the UI rides its own richer EXTRA forms
(SpectrumMarkers, the analyzer's THD, the presets). "No production
caller" is BY DESIGN — their consumer is the parity contract. Retirement
would break the standing directive; the verdict is now pinned in each
file's header so the question never reopens.

**THE THREE "DEFECTS": FFTA'S OWN LAWS, EVERY ONE.** Proven by TWO
INDEPENDENT TWINS in tools/mirrors/mirror_r73.py — one ported from the
C sources, one from the C# sources — held to bit-for-bit agreement on
the audit's own scenarios and randomized sweeps (400 spectra, all four
methods, ties, last-bin tones): (1) the SCAN-ORDER tie-break — within
minDistance the first-seen peak wins even against a stronger later one
(ffta_peak.c's too_close_to_selected → continue; the audit's
«حذف قله به ترتیب bin»); (2) the NYQUIST EDGE — the last bin is never
a local max (ffta_peak.c's is_local_max returns false at
k+1 >= length; the Max method still finds it); (3) the GATELESS EXTRACT
— a search window of pure grass reports Found at the grass bin
(ffta_harmonic.c's h.found = true; the noise gate lives in the CONSUMER
— the metrics' exclusion law). Changing any of them would BREAK
parity: no behavior change.

**THE REAL FIND (the round's own 0-to-100): THE MIDPOINT LAW.** The C
converts frequencies to bins with lroundf = HALF AWAY FROM ZERO; the C#
port rode Math.Round's default HALF TO EVEN — at exactly x.5-bin
targets the two picked DIFFERENT bins, a behaviour-exact break at three
sites (the extractor's search centre, the metrics' fundamental bin, the
metrics' harmonic centres). The extractor's case is brutal at width 0:
a 4.5-bin fundamental searched bin 4 (empty) while the C searched bin 5
(the tone); the metrics' case mis-excluded: the giant bin AT the away
bin counted as the largest spur (SFDR -40 dB) where the C reads the
fundamental itself (SFDR infinite). THE FIX:
MidpointRounding.AwayFromZero at all three sites (one law); the third
site is midpoint-safe by construction in the standard flow (Extract's
reported frequency inverts to the integer bin EXACTLY in IEEE double —
proven over five rate/size grids), the law still guarding hand-built
inputs. The regression is pure: every non-midpoint target bit-identical
(300 random spectra), and at the 499 in-band midpoints the fixed law
matches the C at every one while the old law diverged at exactly the
even floors (249 — half-to-even rounds odd floors up to the bin the C
picks). mirror_r241's twins amended with the same law.

Proven in tools/mirrors/mirror_r73.py — 10 proofs: the three verdicts
on the audit's own scenarios (C twin and C# twin agreeing), the peak
parity sweep, the midpoint defect reproduced (extractor + metrics), the
harmonic-centre round-trip exactness, the regression law, the fixed-law
parity sweep (quarter/half/three-quarter-bin targets included), the
capacity clamps. Check #278 (runs the mirror; pins the three
AwayFromZero sites, bans every bare Math.Round in the twins, pins the
parity verdicts in the three headers, PINS THE C GROUND TRUTH — the
edge law, the too-close line, the gateless found, the three lroundf
conversions, so a library drift re-opens the vote — plus the parity
table's rows, mirror_r241's amended twins, and the selftest proofs);
8 negative tests (both midpoint reverts, the header verdict deleted, the
C ground truth drifted, the parity row removed, the mirror's law broken,
the r241 twin reverted, the selftest proof deleted — every one caught).
Self-tests: +3 proofs (the two C-law pins as FFTA's own + the two
midpoint laws) — the meter expects 2887 (2884 + 3). Battery: static
278/278. Stamp R282.80 / 0.1.80.

## PART F-09 — the marker contract: the peak-refined readout rides the analyzer's own estimator

**THE AUDIT'S ITEM (the P1 design-limit family — «نشانگرهای دستی FFT
خوانش nearest-bin دارند … دو حالت مجزا در UI: Bin و Peak-refined (فقط
وقتی peak detector معتبر و قله در محدودهٔ مناسب وجود دارد). مقدار
refined نباید بی‌صدا جایگزین اندازه‌گیری bin شود»).** THE FACT, voted on
the code: the manual markers (M1..M12) snap to the nearest bin and read
its RAW Db/Amplitude — the API honest about it («nearest bin», SnappedHz
reported, never hidden). The real gap is the TWO-CONTRACTS-ON-ONE-CHART
break: the auto peak chips ride the analyzer's REFINED numbers (R272 —
the interpolated f0 + the lobe-fit amplitude), so a manual marker on
the SAME tone reads DIFFERENT numbers than the chip above it — on the
20.48-bin Hann bench tone (50 Hz at 10 kS/s, N=4096, the R270/R272
class) the marker reads the scalloped raw bin 0.860 V while the panel
reads the fitted 1.000 V: a 1.31 dB gap between two chips about the
same tone (the readout-vs-panel family R6-1 killed on the scope cursor
and R7-1 killed on THD's denominator).

**THE LAW (the audit's own proposal, drawn honestly):** TWO NAMED MODES
in the UI — Bin (the DEFAULT, bit-identical to the old law: the
regression is pure) and Peak-refined (a checkbox in the markers row).
The refined readout (SpectrumMarkers.ReadRefined) rides the SAME
estimator the analyzer's own f0 path rides — the Interp combo's
selection, ONE law, parity by construction (the same
PeakInterpolation functions on the same re/im) — applied to the LOCAL
MAX the marker sits on or is within the estimator's own ±1 window of
(a marker on the tone's skirt still reads the tone). THE AMPLITUDE
CONTRACT follows the analyzer's per-method law: WindowMatched = the
lobe fit's scale (the fit's failure or a parametric window falls back
to Jacobsen's frequency + the RAW bin amplitude — the analyzer's own
fallback); Parabolic = the 3-point parabola's correction;
Jacobsen/Quinn = the frequency refined, the amplitude raw; None = NO
refinement (no estimator exists — the honest bin). THE HONESTY GATE:
no local max in the marker's ±1 window (a slope, a plateau, the DC
bin, the last bin, a peak two bins away) → the plain BIN readout,
Refined = false — a refined value never appears without a peak under
it. THE LABEL NAMES THE CONTRACT: the refined line carries the « ·ref»
mark, the bin line carries none (presence IS the contract — never a
silent substitution); the raw fields (SnappedHz/Db/Amplitude) are
NEVER touched. THE DELTA rides the SHOWN numbers (both ends refined →
the refined delta; any end unrefined → the bin delta), signs
preserved; the marker chip's x stays at the user's own placement.

Proven in tools/mirrors/mirror_f09.py — 10 proofs: the design limit
quantified on the bench tone (0.860 raw vs 1.000 fitted, 1.31 dB), the
parity law bit-for-bit on every estimator (WindowMatched/Parabolic/
Jacobsen/Quinn — the marker's refined numbers == the analyzer's own),
the amplitude contracts, the skirt marker, the honesty gate (five
gate cases), the pure regression + the label law, the delta on the
shown numbers. Check #279 (runs the mirror; pins the Core law — the
signature, the None gate, the local-max window, the estimator
dispatch, the Parabolic contract, the gate return — and the UI branch:
the checkbox, the ReadRefined call, the shown numbers, the « ·ref»
mark, the delta off the SHOWN numbers with the render's bin-only Delta
banned, the chip's anchor); 7 negative tests (the None gate removed,
the honesty gate removed, the Parabolic contract dropped, the render
never refining, the label's mark dropped, the delta off the shown
numbers, the mirror's gate opened — every one caught; the honesty
gate's pin was added after its first negative MISSED). Self-tests: +4
proofs (the parity + the 1.31 dB gap, the contracts + the untouched
raw fields, the gate on the real leakage slope, the skirt marker) —
the meter expects 2891 (2887 + 4). Battery: static 279/279. Stamp
R282.81 / 0.1.81.

## PART R5-4 — the sliding sums: the drift anchor bounds the add/subtract remainder at one wrap

**THE AUDIT'S ITEM (the numeric-remainder family — «مجموع‌های لغزان با
جمع/تفریق (:895–898)؛ باقی‌ماندهٔ گرد کردن بعد از گذار kV حدود µV
(برآورد)»).** THE SITE: the exact sliding window's sums (W ≤
ExactWindowMax = 8192) are maintained by ADD/SUBTRACT per sample
(RunningMeasurements.RecordAdd) — the classic cancellation drift: after
a kV-class transition the subtracted leaving terms and the added new
ones differ by ~6 orders of magnitude, and every op leaves an
~eps·|sum| remainder.

**THE VERDICT, proven with BOTH DIRECTIONS in
tools/mirrors/mirror_r54.py: THE LAW ALREADY IN THE TREE BOUNDS IT —
the R275-era DRIFT ANCHOR.** At every full wrap the sums are
RECOMPUTED from the buffer in one pass (amortized one op/sample, the
R251c hot-path law intact), so the add/subtract rounding is bounded to
a SINGLE WRAP'S WORTH. The honest bench law, learned the hard way (the
first draft's clean 1000.0/±1000.0 benches read EXACTLY zero drift —
integer-valued doubles under 2^53 and identical repeated bursts return
to the same residual instead of accumulating): the benches that show
the truth use a DIFFERENT kV-class non-representable tone per burst.
Without the anchor the remainder ACCUMULATES with run length (30
varying bursts drift 1.91e-6 vs 4.77e-7 at 5 — 4x, riding across
bursts, unbounded in principle; the boundary carries 3.4e-7 of
survivor drift). With the anchor: bounded at the single-wrap class
independent of run length (9.24e-7 over 30 bursts, still the one-wrap
class), at EVERY wrap boundary the sums are the fresh recompute
BIT-FOR-BIT (a scrolled-out kV burst reads Rms EXACTLY 0.0 — never a
phantom), and the worst between-anchors residual is 10.6 µV of phantom
RMS against the 1000 V bursts (1.1e-8 relative) — the audit's own µV
class, sub-display at the bench's scale, erased at the next wrap. THE
SEGMENT SHAPE (W > 8192) is drift-free BY CONSTRUCTION: each closed
1024-segment's summary is a FRESH accumulation from zero, eviction
drops WHOLE summaries, the read sums the live ring at read time — no
cancellation anywhere (100 vs 1000 segments: the same 1.44e-6 read
error, 10x the run, ZERO growth). The anchor's cadence is pinned too:
it fires exactly at wrap boundaries, never mid-wrap; the R5-3 reshape
rides the same bound (its one-pass re-anchor restarts the drift clock
at zero).

Check #280 (runs the mirror; pins the anchor's trigger + the one-pass
recompute + both sums scoped inside RecordAdd's own body, the segment
close's fresh start, RecordSum's read-time ring summation, the BAN on
any sliding subtraction over the segment summaries, the reshape's
one-pass re-anchor, the class header's documented bound); 7 negative
tests (the trigger removed, the recompute hollowed, the segment's
fresh start removed, a sliding segment subtraction introduced, the
reshape riding the drifted carry-over, the mirror's anchor dead, the
selftest proof deleted — every one caught). Self-tests: +3 proofs (the
mid-wrap µV-class bound, the wrap-boundary EXACT zeros after a kV
burst scrolls out, the segment shape's run-length independence) — the
meter expects 2894 (2891 + 3 — the 2893 in the first pass was an arithmetic
slip, corrected in the F-10 round). Battery: static 280/280. Stamp
R282.82 / 0.1.82.

## PART F-10 — the STFT feed allocation: the census + the zero-allocation frame-sink law

**THE AUDIT'S ITEM (the P2 allocation family — «StftStreamer.Feed در هر
فراخوانی و هر فریم allocation دارد … اول شمارش frames/feed, bytes
allocated, Gen0/1/2 و duration را ثبت کنید. سپس API کم‌allocation
پیشنهاد دهید: frame sink/callback, pooled rows… مالکیت بافرها باید
شفاف باشد؛ آرایهٔ pooled نباید پیش از مصرف UI دوباره استفاده شود»).**
THE FACTS: every Feed() call allocates one List and every frame one
double[bins]; the _buf/_re/_im/_lastPhase work buffers were already
reused. THE OWNERSHIP FACT the audit itself warned about: the live
path's rows CROSS THREADS (Feed on the drain worker → LiveRowBatch →
the UI's async consumption) — a row handed to the UI cannot be pooled
by the streamer without risking reuse-before-consumption; the rows ARE
the payload (and the R282ar bench verdict already acquitted GC: gen2
median 0.0/s — the allocator was never the wall).

**THE LAW (the audit's own two steps, drawn honestly).** STEP 1 —
MEASURE: the allocation census ON THE STREAMER (RowsAllocated — the
list law's crossing rows; bytes = rows · bins · 8) and the live run's
STOP names it: the hint carries a compact «F-10 census: N rows → UI,
X MB» fragment and a named Core.Log.Info line (frames, rows, MB — the
audit's own numbers question answered where the bench reads it). STEP
2 — THE LOW-ALLOCATION API, scoped where it is SAFE:
FeedFrames(samples, offset, count, rowBuffer, frameSink) — the
FRAME-SINK law, ZERO streamer allocations in the steady state: the
caller owns the row buffer (exactly Bins long, REUSED every frame),
the callback fires once per frame with the GLOBAL frame index (the
batch grid's k — frame k covers [k·hop, k·hop+N), the same grid the
P2-9 cell labels ride), and the ownership contract is explicit: the
row is valid only INSIDE the callback; a consumer that keeps a row
COPIES it. THE LIVE PATH STAYS ON THE LIST LAW — its rows cross
threads; pooling them before the UI consumes them is the exact hazard
the audit named. ONE LOOP, BOTH LAWS: Feed delegates to the new
FeedCore (rows ≠ null = the list law, a fresh row counted by the
census; rowBuffer ≠ null = the sink law, zero allocations) —
bit-identical by construction, no second copy of the frame numerics
(enforced: exactly one FftEngine.Forward site in the file).

Proven in tools/mirrors/mirror_f10.py — 6 proofs: the scheduler law
(chunk-independent frame grid, 9 adversarial chunkings), the parity
law (the sink's rows bit-identical to the list's, the global index
delivered), the ownership identity law (the sink hands ONE buffer —
reuse; the list's rows are DISTINCT — they cross threads), the census
arithmetic (75 rows = 0.29 MB over the bench; the live cadence's
crossing cost 0.15 MB/s at fs 10 k / hop 256 — real but small against
the gen2-0.0/s verdict), the frame-index law (a tone at the center of
frame 30's window reads its bin in exactly the row index 30), the
honest boundary (the un-copied reference CHANGES underfoot — the
contract's teeth). Check #281 (runs the mirror; pins the census
counter, the FeedFrames signature + validation, both delegations, the
sink's row law, the census bump scoped inside FeedCore's own body, the
ONE-loop law, the stop hint's fragment + the named log line); 8
negative tests (Feed's delegation cut, the census bump removed, the
sink allocating anyway, the validation dropped, a second frame loop,
the hint and the log anonymized, the mirror's sink law broken — every
one caught). Self-tests: +3 proofs (the bit-identical parity + the
global index, the census (list counts, sink zero), the ownership
contract's teeth — the un-copied reference overwritten by the next
frame) — the meter expects 2897 (2894 + 3). Battery: static 281/281.
Stamp R282.83 / 0.1.83.

## PART F-10b — the user's compiler round: CS0127 + the void-return static law

THE EVENT: the user's first build of R282.83 failed — StftStreamer.cs:329,
`return rows;` inside the void FeedCore (CS0127, on BOTH targets — net472
and net10). THE ROOT: the F-10 refactor moved the old Feed body into the
shared void FeedCore and left the old tail behind; the sandbox has no C#
compiler, so the battery could not see it — the mirrors re-implement the
ALGORITHM, not the syntax. THE FIX: the line is gone, and a comment at
the site names the lesson. THE LAW (the standing rule — every error
class gets a static check): check #282 — a void method's OWN body never
carries a value on `return`. SOUND BY CONSTRUCTION: only the method's
own statement level is judged; value-returns inside nested
UNKNOWN-contract scopes are skipped (statement-bodied lambdas `=> {`,
anonymous methods `delegate {`, local functions and ctor/initializer
blocks `Ident(...) {` — there the DELEGATE's return type decides, not
the enclosing void method), while control blocks (if/for/while/using/
lock) stay judged — a value on return there is still CS0127. Proof: 4
negatives all CAUGHT (the exact line back; `return null;` in the
one-line Info style; a value return deep inside if+for control flow; an
App-side event handler) + 2 soundness guards (a legal value-returning
lambda + anonymous method + local function inside a void method stay
SILENT — and the real CS0127 is still CAUGHT when mixed among them).
Also audited honestly: the App-side F-10 diff had NEVER been compiled
(Core failed first, App never started) — every reference verified by
hand (Core.Log.Info already used by OscilloscopeWindow; _liveSession
:59; RowsAllocated/FramesEmitted long; CultureInfo already in that
method). Battery: static 282/282. The meter is UNCHANGED (no new
self-tests): 2897. Stamp R282.84 / 0.1.84.

## PART P2-11 — the real frame rides the packed transform (the audit's ~2x FFT item)

**THE AUDIT'S ITEM:** «RealForward (FftEngine.cs:81) هیچ کالر غیرتستی
ندارد؛ STFT/FFT از Forward با im=0 استفاده می‌کنند (StftAnalyzer.cs:180).
مسیر real-FFT حدود ۲× محاسبه کمتر دارد (ریسک: golden).» THE FACTS: the
STFT frame is REAL by construction, yet both frame loops (the batch
StftAnalyzer and the live StftStreamer.FeedCore) burned a FULL complex
transform on it — half the butterflies multiplied zeros; FftEngine's
packed real path (the R241 surface) had NO non-test caller — verified
dead perf.

**THE LAW (the switch, drawn honestly):** both STFT frame loops ride the
PACKED core TOGETHER — the batch/live bit-parity contract is untouched
(they share the same routine; still ONE loop per side). The packing
buffers are CALLER-OWNED, allocated once OUTSIDE the loops:
FftEngine.RealForward gains the 5-arg allocation-free core (the F-10
sink law's zero-allocation steady state survives; only the public 3-arg
overload allocates, for one-shot callers). THE GOLDEN RISK, answered by
measurement (mirror_p211, 9 proofs): the packed rows are the SAME
spectrum — the drift vs the old complex path is <= 1.1e-7 dB on the
cancellation-heavy family (a kV tone over uV noise plus an off-bin
rider), the two-tone golden gates hold with SIX orders of margin (worst
1.0e-15 vs the 1e-9 limit — the packed path is slightly MORE accurate
there), silence stays BIT-EXACT at the floor (zeros pack to zeros), the
tone phase drifts <= 8.9e-16 rad, and the chunked live twin stays
bit-identical to the batch rows through the packed core. THE HONEST
COMPUTE CLAIM: 1.65-1.76x fewer multiplies over the display sizes
N=256..4096 (the audit's rounded "2x" is the asymptote — the fixup and
the halved butterfly tree keep a slice; the first scratch count said
1.79x off an asymmetric +2n slip, caught and corrected by the mirror's
own gate). THE FROZEN SURFACES STAY FROZEN (the honest boundary):
SpectrumAnalyzer's transform is the spectrum EDITOR's two-sided payload
(SpectrumEditor inverse-transforms the full arrays), and CorrelationMath
/ JitterDecomposition feed complex cross-terms — none of them switched.

Check #283 (runs the mirror; pins both frame-loop switches with the
caller-owned buffers OUTSIDE the loops, the 5-arg core + its validation
+ the 3-arg delegation, the frozen surfaces' exact Forward counts so the
switch cannot leak, the three self-test tokens); check #281's ONE-loop
law moved its token with the switch (RealForward now). 8 negative tests
(the batch loop reverted, the live loop reverted, the allocating 3-arg
overload inside the loop, the buffers moved inside the loop, the leak
into SpectrumAnalyzer, the self-test anonymized, the mirror's bound
broken, the core's validation dropped — every one caught). Self-tests:
+3 (the real-frame law — the COMPLEX path stays inside the test as the
reference, so the golden is measured forever, not assumed; the floor law
— silence bit-exact; the work-buffer law — the 5-arg core bit-identical
to the public one + the live/batch parity through the packed core) —
the meter expects 2900 (2897 + 3). Battery: static 283/283. Stamp
R282.85 / 0.1.85.

## PART P2-11b — the user's runtime round: the two first-draft self-tests, corrected

THE EVENT: the user's first full self-test run of the new rounds read
2898/2900 — two FAILs, both in self-tests that had never executed
anywhere (the sandbox has no C# runtime; the mirrors verify the
ALGORITHM, the user's machine is the tests' first and only executor —
the CS0127 lesson, now at runtime). NEITHER was a product bug:

* **R5-4 the between-anchors bound** — the first draft expected a
  near-zero RMS at the half-evacuation point, but HALF the kV burst is
  still IN the window: the TRUE reading is v/√2 = 707.27 V (the user's
  707.3 was CORRECT; the anchor code was right all along — the
  wrap-boundary leg beside it read EXACTLY 0.0 and PASSED). THE FIX:
  the phantom is the ERROR vs the live window's true content, not the
  reading itself — the test now compares against the analytic
  v/√2 (mirror twin: phantom 9.5e-12 V, the bound 1e-6 — five orders
  of margin; proof R8 in mirror_r54 twins the C# drive exactly).
* **F-10 the ownership contract's teeth** — the first draft's second
  feed rode offset 0 (frame 2 was built from a re-feed of the HEAD,
  not the continuation), its 13-cycle fixture was exactly 256-periodic
  (no frame's row could differ meaningfully), and the differs-leg
  initialised TRUE (asserting nothing). THE FIX: the fixture carries a
  non-integer 29.7-cycle rider (aperiodic — frames 0 and 2 genuinely
  differ), the feed advances honestly ([0,384) then [384,512)), both
  legs initialise at their neutral value (proof F7 in mirror_f10 twins
  the drive: the working buffer holds frame 2 BIT-FOR-BIT, DIFFERENT
  from frame 0).

THE SYSTEMIC LAW (twice now the user's machine has caught what the
sandbox could not): (1) check #284 — a streamer's frame grid ADVANCES;
a later Feed/FeedFrames of the SAME signal on one instance must start
at or past the previous feed's end (literal offsets; a fresh
  `new StftStreamer` assignment resets the grid — a new epoch); 2
negatives caught (the exact offset-0 slip + an overlapping feed), the
fresh-instance guard silent. (2) THE MIRROR-TWIN EXTENSION: the mirrors
now twin the self-tests' own DRIVES (R8, F7), not just the algorithms —
the exact fixture, the exact call sequence, the exact expectation,
ridden by checks #280/#281. The meter is UNCHANGED (tests corrected,
none added): 2900. Battery: static 284/284. Stamp R282.86 / 0.1.86.

## PART R3-3 — the ring append rides the block move (the % loop under the gate)

**THE AUDIT'S ITEM:** «حلقهٔ % زیر gate در SimpleLineChart.xaml.cs:3657.
دو Array.Copy کافی است.» THE SITE (voted on the code before a line
moved; the anchor line drifted to :3749 through the later rounds):
MirrorAppendLocked — the streaming ring's append, under the line's leaf
gate (lock (_mirrorGates[line])). The old law walked the chunk ONE
SAMPLE AT A TIME: per sample a modulo (an integer division), a
full/not-full branch, three field-array loads (_mirrorHead/_mirrorCount/
_mirrorStart are per-LINE arrays), one scalar store — at the live
cadence (fs 10 k, 1024-sample slices) ten thousand modulos and branches
per second per line, all inside the gate the render wants.

**THE LAW (the audit's own claim, proven exact):** the append cursor is
CONTIGUOUS — fill writes walk (head + count) % cap forward, and the
moment the ring fills, the full-ring writes continue AT head (the same
cursor: (head + cap) % cap == head). So the whole chunk is ONE chunked
block move starting at (head + count) % cap: the common streaming
chunk (m <= cap) is ONE or TWO Array.Copy calls — the audit's «دو
Array.Copy کافی است»; an over-cap monster chunk rides the same chunked
law (later chunks overwrite the earlier — the ring keeps the NEWEST cap
samples, exactly as the per-sample loop did); the eviction arithmetic
collapses to O(1): evicted = max(0, count + m − cap); head += evicted
(mod cap); start += evicted; count = min(count + m, cap). The gate, the
data-serial bump, the epoch table and the prune after the append are
untouched — only the walk became a block move.

Proven in tools/mirrors/mirror_r33.py — 11 proofs: the five regimes
bit-exact (pure fill, the fill→full transition MID-CHUNK, the
already-full ring, a wrap cutting the chunk in half, the monster
m ≥ cap — plus exact-fill and the empty chunk), 200 randomized
adversarial trials (caps 8..131072 classes, counts 0..cap including
the force-evict's head-anywhere/count<cap shapes, chunks 1..3cap+5 —
every end state IDENTICAL: ring content, head, count, start), the
copy-count law (mid-ring 1 copy, wrapped 2 — the audit's own claim),
the op-count law (10 k modulos+branches/s/line inside the gate → ≤ 20
memmove-class copies/s), and the drain-side twin (300 varied slices,
both laws agree at EVERY step). Check #285 (runs the mirror; pins the
block law's tokens, forbids the old per-sample modulo loop, and holds
the caller's gate + the prune in place); 6 negative tests (the old
loop back, the wrap reset dropped, the eviction arithmetic gutted, the
count law broken, the gate dropped, the mirror's equivalence broken —
every one caught). No new self-tests (the Charting layer owns no Core
test surface; the mirror + the static check carry the proof) — the
meter is UNCHANGED: 2900. Battery: static 285/285. Stamp R282.87 /
0.1.87.

## PART R4-3 — the window-array LOH churn: the 5-bit ladder + the bucket-scratch capacity law

**THE AUDIT'S ITEM:** «new double[pts] هنگام تغییر pts (:747–752، LOH
برای pts≥۱۰٫۶k). در حالت پایدار قانون اپسیلون جلویش را می‌گیرد.» THE
FACTS, voted on the code before a line moved: the render window's
scratch (RenderStreamWindow) reallocated on EVERY pts change — the x/y
pair (exact-length double[pts], LOH at pts >= 10625 = 85000 B, the
audit's own threshold — verified: 10625*8 = 85000 exactly) plus the
bucket scratch (bMin/bMax/bHas). The steady state is stable (the
audit's own note — windowSamples/foldDx constant, pts never moves);
the churn lives in the INTERACTIONS: a time-window drag moves
windowSamples with every pixel, and every step crossed a bucket
boundary (the mirror's sweep: a 2x drag in the LOH range crossed 1037
distinct pts values — each two fresh LOH arrays).

**THE LAW (two pieces, drawn honestly):** (1) THE LADDER — the bucket
count keeps its 5 most significant bits (the step is a POWER OF TWO
per octave: nested, monotone grids; below 33 buckets no ladder at all
— small arrays are gen0, exactness is free); the budget stays a
CEILING (floor-shifted, never exceeded — worst overshoot 0 over 40000
swept windows), the granularity is < 6.25% (invisible under the min/max
envelope), and the bucket span rides the DOUBLE strideR = ws/buckets —
the window is covered EXACTLY whole (the old int stride's ceil slack
painted buckets past the right edge — a small coverage improvement).
The x/y pair stays EXACT-LENGTH by SciChart's own contract — Append
takes IEnumerable and enumerates the WHOLE array (no count overload in
this build — verified against the shipped SciChart.Charting.xml); a
capacity buffer would hand it a stale tail. THE LADDER IS WHAT KILLS
THE CHURN: the 2x LOH drag now crosses 11 distinct pts values (was
1037 — ~60x less). (2) THE CAPACITY LAW (the R282ae precedent, live
again): the bucket scratch is consumed by count-bounded loops —
capacity with headroom (b + b/4 + 8), never exact length; the two laws
STACK: the drag sweep's bucket-scratch allocations 729 -> 67 (ladder)
-> 9 (capacity).

TWO HONEST CORRECTIONS the mirror's own gates caught mid-round: the
first ladder draft (a moving step = needed>>4) built UNSTABLE grids —
the step itself moved with the count, and the churn reduction collapsed
to 5.8x (179 distinct values); the 5-bit power-of-two step (nested
grids) fixed it to ~60x. And the first monotone expectation was wrong:
at ws = budget the stride's own boundary (1 -> 2) halves the needed
count — a PRE-EXISTING step of the budget law, not the ladder's; the
proof now scopes monotonicity to within each stride band. Proven in
tools/mirrors/mirror_r43.py — 7 proofs (the ceiling/floor/monotone
law, the coverage law over 18 adversarial windows, the R71 envelope
canon — every sample contained in its bucket's min/max, the global
extremes bit-exact, the capacity stack, the steady state, the LOH
arithmetic + the churn count). Check #286 (runs the mirror; pins the
ladder block, the double-stride span + the dead int-stride law, the
exact-length pair + its Append-contract comment, the capacity law
tokens); 8 negative tests, all caught (the ladder removed, the
int-stride span back, the capacity law reverted, the headroom gutted,
the shift broken, the divisor de-laddered, the mirror's gate flipped,
the x/y pair "upgraded" to the stale-tail hazard). No new self-tests
(Charting has no Core test surface — the R3-3 precedent) — the meter
is UNCHANGED: 2900. Battery: static 286/286. Stamp R282.88 / 0.1.88.

## PART R4-4 — the pass-gate verdict: the claim described the pre-B16 shape

**THE AUDIT'S ITEM:** «BeginStreamRenderPass همهٔ gateها را تا پایان فولد
نگه می‌دارد (:550–579، OscilloscopeWindow.xaml.cs:8040–8075) در حالی که
snapshot زیر gate کپی می‌شود. نیاز به بازبینی B16 دارد.» THE VERDICT
(the re-check against B16 the audit itself asked for): the claim
describes the PRE-B16 shape — the audit's own line anchors predate the
rewrite. THE CURRENT LAW, verified on the tree: BeginStreamRenderPass
takes ALL line gates at once (ascending, the A2 leaf law: no writer
ever holds two gates, so no inversion) for the ANCHOR SCALARS ONLY (a
handful of field reads per line — microseconds), releases every gate
in its finally BEFORE any fold runs; each fold (RenderStreamWindow)
takes only ITS OWN line's leaf for the snapshot copy (~0.1-0.3 ms, the
A2 arithmetic — folding under a gate was rejected at ~76 ms) and folds
OUTSIDE the gate; the call site rides Begin -> try { folds } ->
finally { End } — an exception mid-pass cannot leave the anchors valid;
and the B16 anchor keeps the folds honest anyway: a line's snapshot may
be NEWER than the anchor instant (the drain kept feeding between Begin
and the line's render), and the fold's right edge rides the ANCHOR X —
the extra samples land beyond the window and are never drawn.

NO BEHAVIOR CHANGED (the R5-4 precedent: the law was already in the
tree) — the verdict is documented AT THE SITE (the R4-4 comment on
Begin), proven in tools/mirrors/mirror_r44.py (a deterministic
discrete-event schedule twin, 5 proofs): the stall law (the drain
writer's worst stall per pass ~0.21 ms under the current law vs ~31 ms
under the claimed shape — the all-gate hold covers only the anchor
scalars, ~151x), the anchor consistency law (a snapshot 3 ms newer —
3000 extra samples at 1 MS/s — folds to the EXACT same window), the
pass hygiene law (the thrown-pass finally; the live-edge fallback
outside a pass; the fresh re-anchor), the deadlock law (the A2
discipline at every phase of the schedule: a waiter holding nothing
cannot close a cycle), and the skew arithmetic (B16's own numbers: the
adjacent CH1->CH2 pair skews one 119 ms fold — the observed
«یک‌دهم تا یک‌پونزده» 100-122 ms verdict — one instant spreads 0).
TWO OF THE MIRROR'S OWN FIRST-DRAFT BUGS were caught by its own gates
(the anchor X modeled one sample past the newest — the clamp bit
asymmetrically; an uninitialized loop variable) — the twin's teeth,
again. Check #287 (runs the mirror; pins Begin's Enter/Exit shape with
the release BEFORE the flag, the render body's OWN leaf lock — scoped
to the body, the bare token lives at 14 other sites — and its
no-Monitor.Enter law, the anchor-edge token, the call site's exact
finally BLOCK shape); 8 negative tests all caught (the release moved
to End — the claimed shape itself; the flag set before the release;
the render's leaf dropped; the anchor edge reverted; End out of the
finally; the mirror's stall gate flipped; the verdict comment
anonymized; the render 'upgraded' to hold all gates). The meter is
UNCHANGED: 2900. Battery: static 287/287. Stamp R282.89 / 0.1.89.

## PART P2-10 — the window-rebuild debounce: 150 ms after the LAST keystroke

**THE AUDIT'S ITEM:** «UpdateWindow در هر keystroke کل پنجره را روی UI
می‌سازد (SpectrogramWindow.xaml.cs:1134 ← StftStreamer.cs:177–181).
debounce ۱۵۰ms پیشنهاد می‌شود.» THE FACTS, voted on the code before a
line moved: the parametric window boxes (β/σ) fired TextChanged on
EVERY keystroke, each fire calling UpdateWindow -> BuildWindowSet — the
FULL coefficient table (N × WindowFunctions.Value; the parametric
kinds pay a BesselI0 PER SAMPLE, twice — the I0(β√(1−r²))/I0(β) ratio)
on the UI thread. A 3-character retyping of "8.6" paid the table three
times; every intermediate half-typed value was garbage that would
shape at most one frame before being replaced.

**THE LAW (the audit's own 150 ms, drawn honestly):** the TRAILING
DEBOUNCE — each keystroke only RESTARTS a 150 ms DispatcherTimer at
NORMAL priority; the rebuild runs ONCE, 150 ms after the LAST
keystroke, on the FINAL text (the intermediates never touch the
streamer). The R282k law is untouched: the apply still swaps the
coefficients atomically (one volatile reference write; the very next
frame carries the new shaping). The guards re-check at FIRE time — a
stopped session or a mid-typing non-number no-ops (the last good
window keeps running); StopLive kills a pending fire; the XAML-load
TextChanged (no session) never touches the clock.

**THE ROUND'S OWN BATTERY CAUGHT ITS OWN FIRST DRAFT** — the honest
lesson: the debounce timer was first built at DispatcherPriority
.Background, and check R282at-B6 (the priority law, HIS 229-line
bench's verdict) failed the round: a Background timer starves to ZERO
fires under the live render load (the Render queue never empties while
the waterfall draws) — the debounce would have looked exactly like the
dead box it was built to fix (the R282k complaint reborn). NORMAL
priority, the B6 law's own lane; the site comment names the lesson.
Proven in tools/mirrors/mirror_p210.py (a deterministic clock twin, 7
proofs): the burst law (3 keystrokes -> ONE table, at last+150 ms),
the quiet law (400 ms-apart keystrokes each fire — nothing coalesced
away), the final-value law (only the final text applied), the parse
law (a burst ending in "-" fires and no-ops), the stop law (both
paths: the pending fire dies with the session; the fire-time guard),
the cost arithmetic (N=16384 Kaiser: 32768 I0 evals per build; a
k-char burst paid k builds, the debounce pays ONE), the XAML-load law.
Check #288 (runs the mirror; pins the field + the 150 ms const, the
handler's cheap-guards-first + lazily-built timer + the Stop/Start
restart pair, the Tick's one-shot law, the apply's fire-time guards +
the R282k body, StopLive's pending-fire stop); 8 negative tests all
caught (the interval gutted, the trailing edge dead, the fire-time
guards dropped, the tick not one-shot, the debounce bypassed, the
stop removed, the mirror's gate flipped, the timer recreated per
keystroke). The meter is UNCHANGED: 2900. Battery: static 288/288.
Stamp R282.90 / 0.1.90.

## PART R8-3 — the starvation hypothesis: the mechanism real, the magnitude acquitted

**THE AUDIT'S ITEM (its LAST numbered item, marked «فرضیه، اثبات‌نشده» by
the audit itself):** «_streamTimer و تایمر FFT هر دو Normalاند (:1264)؛
می‌توانند رندر را گرسنه کنند.» THE VERDICT, drawn against the tree and
the benches: THE MECHANISM IS REAL — WPF's dispatcher runs Normal(9)
ABOVE Render(7), so every tick preempts queued render work — but THE
MAGNITUDE IS ACQUITTED, twice over: (1) HIS OWN 229-LINE BENCH held a
healthy 49 fps through the very seconds these Normal timers ran — the
same log that caught the Background timers starving to ZERO fires
(utk=0 for 104 straight seconds): BOTH LANES ALIVE is the fix's own
evidence; (2) the starvation SHAPE needs a Normal handler whose cost
approaches its interval, and FOUR LAWS bound this lane: the demand law
(TickIntervalMs = max(16, FrameIntervalMs) — never faster than a
frame), the B6 retirement (the tick's rewrite call is GONE — a full
rewrite per tick was the one 60+/s storm that could have starved
render; the composition hook owns rewrites, coalesced per pass), the
E-2 buffer cap (the FFT tick's backlog is bounded at one second), and
the UI-freeze watchdog (a pathological handler gets NAMED, never a
silent stall). NORMAL IS THE DELIBERATE TRADE: below render
(Background) the timers die under load — his «ریل تایم کار نمیکرد»
verdict; above render (Normal) they preempt briefly and live.

NO BEHAVIOR CHANGED (the R4-4/R5-4 verdict precedent) — the verdict is
documented at the site and proven in tools/mirrors/mirror_r83.py, a
deterministic dispatcher-queue twin (one server, the real priority
order, WPF coalescing — at most one pending tick per timer; the B6
PERMANENT-QUEUE condition: each render pass's append invalidates the
visuals, the next frame queues at once). FIVE PROOFS, and the twin's
numbers land on the benches: V1 the real shape — render holds 52.7 fps
(his bench: 49) with every Normal timer at >= 95% of its cadence; V2
the hypothesis shape — a Normal handler at cost == interval collapses
render to 0.1 fps (the mechanism, reproduced and named honestly); V3
the Background alternative — zero Background fires under the render
load while render holds 66.7 fps (the B6 verdict, reproduced by the
same twin); V4 the demand law over the profile sweep; V5 the occupancy
arithmetic (the Normal lane's steady budget ~21% of the UI thread —
the starvation edge sits at cost == interval, the shipped costs sit at
~19% of it). TWO OF THE TWIN'S OWN FIRST-DRAFT BUGS were caught by its
own gates (the missing permanent-queue condition — without it
Background never starved and the twin contradicted the bench; and a
serve loop that ran time backwards), plus the horizon guard the
starvation shape itself forced. Check #289 (runs the mirror; pins the
verdict comment's three tokens, the demand law's exact getter, the B6
retirement token, the stream/census timers' exact Normal constructions
(a bare count is forgeable — three sites share the shape), the FFT
live timer's fully-qualified construction); 7 negative tests all caught
(the verdict anonymized, the demand law gutted, the retirement comment
gone, the stream/census timers dropped to Background, the FFT timer
dropped, the mirror's V1 gate flipped). The meter is UNCHANGED: 2900.
Battery: static 289/289. Stamp R282.91 / 0.1.91.

## PART F-row — the audit table's final sweep: the sinc skip + the verdicts

**THE TABLE (the audit's 12-row closing table; J/K closed as R3-2/R3-1,
A as R4-1, G/H/I/L unread by the auditor — no claims).** ROW F (the
auditor's hypothesis: «فرضیه؛ وقتی stride≥2 احتمالاً هزینهٔ بی‌فایده
است»): when the fold's stride reaches the sinc FACTOR, every bucket
already holds >= 1 RAW sample — the reconstruction's dense output is
bucketed away while its full cost is paid: (n-1)·factor+1 dense points
x 24 taps, per epoch, per pass (the 1 MS/s bench: 65533 x 24 = 1.57M
tap visits per pass — 4x more fold inputs than data, every pass, all
bucketed away). THE SKIP LAW (the honest boundary): effSinc =
(sincFactor > 1 && stride >= sincFactor) ? 1 : sincFactor — NOT the
audit's blanket stride>=2, because below the factor the blanket skip
opens ABSENT buckets (stride 2 at factor 4 leaves half the buckets
unfilled — honest holes that look like data loss); at the boundary
every bucket keeps >= 1 raw sample. The fold's sinc branch rides
effSinc, and the readout factor rides the EFFECTIVE state — the R6-1
law stays coherent (the cursor's kernel matches the drawn line's own).
THE DISPLAY DELTA, measured honestly with the repo's own kernel: the
skip can only NARROW the envelope (the raw envelope is a subset of the
dense one), and the narrowing is the kernel's ringing ONLY — the
Blackman kernel overshoots a unit step 13.2% under and 13.2% over
(half a sample from the edge; the DC-gain ripple is 0.004% — the 13%
is the true step response). The zoomed-out display today shows spikes
up to 13% beyond the real samples; the skip shows the TRUE sample
extremes — a display-TRUTH improvement, named here.

ROWS B/E (the constants, verdicts): row B — the 8192 bucket cap the
audit confirmed stands; the constants 8 and 10 are the B7 span law's
own W/8 and W/10 (slide = min(W/8, max(lookahead, 48ms, W/10))) —
empirical but SCALE-FREE: they ride the window's own magnitude at
every rung (20 µs .. 10 s, always a fraction of W), and their basis
is his ser=4k/vis=20 bench. Row E — the 350 ms dwell is the B32 law's
constant (the applied window changes at most 2.9 times/s; his bench
drove 5 retargets in 171 ms = 29/s before it); adaptive remains the
audit's own unverified future suggestion. Rows C («درست») and D
(«تجربی ولی نسبی بودنش منطقی») — the audit's own acquittals, seconded.

Proven in tools/mirrors/mirror_ftbl.py — 7 proofs (the absent-bucket
law at the boundary + the blanket's failure, the measured ringing
bound, the cost arithmetic, the below-boundary regression, the readout
coherence, row B's scale-free sweep, row E's dwell arithmetic). Check
#290 (runs the mirror; pins the effSinc declaration, the decision, the
effective-factor readout write, the branch + the Resample + the rdx on
effSinc, the verdict comment, and the old passed-factor branch BANNED
from the render body). THE ROUND'S OWN TEETH: the change tripped THREE
older pins (mirror_r282ac/r282ae/r41 + the R282ae/R4-1 static checks
pinned the passed-factor tokens) — every one amended to the effective
factor, the same evolution amendment P2-11 made to #281; and two of
the round's own first-draft mirror gates were mis-mutated (the
negative tests caught the mutations were still-passing, not that the
check was weak — re-mutated to truly-breaking forms). 8 negative
tests, all caught. No new self-tests (Charting has no Core test
surface) — the meter is UNCHANGED: 2900. Battery: static 290/290.
Stamp R282.92 / 0.1.92.

## PART GPT-F02/F-03 — the transactional parser + the EOS firmware truth (the new GPT report's opening pair)

**THE NEW REPORT (Repot_gptAnd...txt — the GPT half of the mini-prompt
round; Claude's report is still pending). Fifteen numbered findings,
F-01..F-15, over the receive path, the protocol, the sample axis,
FFT/STFT, lifecycles and the SciChart payload. The full verification
sweep confirmed nearly all of them on the tree (F-06 partially closed
by E-1 already, F-13 partially by the budget law, F-09/F-15 are the
report's own measure-first items). This round closes the two the
report itself orders FIRST (its own recommendation: F-02 then F-01;
M1 in its roadmap), plus F-03 which lives in the same parser.**

**F-02 — THE TRANSACTIONAL PARSER.** The old Feed committed as it
walked: a datagram whose valid chunks were followed by a broken tail
left its CTL responses, stats and samples ALREADY in the live lists
when the reject fired — and EnfDevice's call site ignored the false
return (`_parser.Feed(dgram);` — the report's exact catch), so the
half-datagram EMITTED while being counted garbage: contradictory
accounting, torn data on the wire path. THE LAW NOW: staging ->
commit. Every chunk decodes into LOCAL state (stCtl/stStats/stEos/
stFft/stChannels/stFlatSums/stSumsByChannel); nothing shared is
touched until the WHOLE datagram has passed; the commit lands
atomically (AddRange/merge + the dseq accounting) or nothing lands.
MalformedDatagrams names the class (header-valid, chunk-level reject)
beside Garbage. THE DSEQ POLICY (the report asked for a documented
deterministic choice): only an ACCEPTED datagram advances _lastDseq —
a rejected one leaves no trace in the sequence, so its loss is
counted exactly ONCE, at the next accepted datagram. The old shape
silently advanced through a reject and the loss never reached the gap
counter (the mirror's T4b counterfactual: old policy = 0 gaps on the
same series; the new law = 1, at the accept). EnfDevice now CONSUMES
the result: the malformed datagram is named ONCE per session on the
wire (SID/DSEQ ride the parser's counters; the once-per-session law,
reset with the run).

**F-03 — THE EOS FIRMWARE TRUTH.** The firmware writes chunk len 8 =
[u32 produced][u32 sent] (ENF_EmitEndOfSession, enf_stream.c:129-131)
and HW_PROTOCOLS.md §2.2 says the same; the host demanded len==12
with the SID in the body — a host-side invention that never rode the
wire. The real device's END_OF_SESSION was counted GARBAGE (0xFF >
0xFB falls to the unknown-chunk reject), the golden self-test encoded
the invention, and EnfDevice never surfaced EOS at all (grep: zero
readers — the report's "session truth never happens", confirmed).
NOW: len==8 is the law (SID from the datagram header), the retired
len-12 shape is REJECTED, the golden carries the firmware bytes, and
EnfDevice consumes the parser's EOS — a new EndOfSessionReceived event
(pump thread, beside the frames) plus the reconcile wire line
(produced/sent vs the host's own datagrams/malformed/dseqGaps/
samplesEmitted). The stale Completed comment ("EOS is reconciled
inside Stop") — which lied, Stop never read it — now points at the
truth.

Proven in tools/mirrors/mirror_f02.py — 11 proofs (atomicity + zero
partial commit; wrong-length specials; the retired shape rejected +
the firmware shape decoded; the dseq policy with the OLD-policy
counterfactual; the four-chunk single commit; a 500-trial truncation
fuzz — zero-commit or EXACT chunk-prefix, never torn; the enf_stream.c
writer's own bytes byte-exact). Check #291 (runs the mirror; pins the
staging/commit anchors IN ORDER, the len-8 EOS branch, the Malformed
counters, the commit-phase dseq, the consumed Feed result, the
EndOfSessionReceived event + reconcile line, the firmware-shaped
golden; BANS the len==12 branch and the FF0C00 golden bytes). THE
ROUND'S OWN TEETH, honestly: the battery's first run caught TWO
legacy collisions — the edit tool stripped the BOM from the four
Transport files (restored), and mirror_r282g's D4 pin held the
pre-round direct-write token (amended to the commit-pass tokens with
an evolution note, the F-row/P2-11 precedent); and the mirror's own
first draft died on its gates twice (the OldParser counterfactual
double-counted the dseq; the fuzz compared counters instead of the
committed state — and caught a third bug, the mirror creating an
empty sid entry the C# never makes). 10 new self-tests (meter: 2910
= 2900 + 10 — six parser proofs + four end-to-end device proofs:
the broken-tail datagram emits NOTHING, the EOS surfaces with
produced/sent 32/32, malformed and the dseq loss each counted once).
8 negative tests, all caught. F-01 (the contiguous FirstSampleIndex
— the time-compression of lost datagrams) is named in the tests as
the OPEN FRONTIER and is the next round. Battery: static 291/291.
Stamp R282.93 / 0.1.93.

## PART GPT-F01 — the honest sample axis: the sequence ledger + the timestamp-measured continuity

**THE REPORT'S #1 ITEM (its own recommended order put F-02 first, F-01
second; M1+M2 of its roadmap).** The old axis: EnfDevice positioned every
frame at the DELIVERED count (`FirstSampleIndex = _sessionEmitted`) — a
lost datagram time-compressed the stream: the post-gap samples landed in
the lost datagram's slot (the report's exact catch: the 0,1,3 self-test
asserted 0/16/32 and "frozen the time-compression as correct behavior"),
and the downstream — which detects JUMPS, not losses (DeviceStreamSource's
gap ledger, the R282ac segment ledger, the P1-4 wire holes, the FFT/STFT
gap laws — the whole envelope was ALREADY BUILT) — never saw a thing.

**THE SEQUENCE LEDGER (the parser).** Per-SID, serial arithmetic
(wrap-safe): exactly one ahead = contiguous; equal = a DUPLICATE (dropped
whole — re-appending would double-land its samples); behind the head =
OUT-OF-ORDER (dropped whole — its hole was already counted when the head
passed it; committing it now would scramble the order — no reorder buffer
in v1); a forward jump's missing datagrams are counted ONCE, at the
commit of the datagram that revealed the hole (a malformed datagram in
the hole's place never double-counts — the F-02 transactional law and
the F-01 ledger compose). New counters: DuplicateDatagrams,
OutOfOrderDatagrams; DseqGaps is now the MISSING-DATAGRAM count (the
honest unit). The accepted datagram's metadata (EnfDatagramInfo): sid,
dseq, hasData, format, the u64 timestamp, the first data chunk's byte
length, and the hole accumulated since the previous accepted DATA
datagram.

**THE CONTINUITY TRACKER (the device).** THE PRIMARY LAW — the board's
own timestamp (enf_stream.c: tstamp = t0_us + n*1e6/rate, the µs of the
datagram's FIRST sample; HW_PROTOCOLS §2.1: on every data datagram in
v1; the rate is the ECHOED cfg->rate, stored at Configure): expected
start of this datagram = the previous data datagram's timestamp + its
REAL-sample grid advance (the format law: i16 len/2, i8 len, minmax
len/4×K, avg/rms len/2×K, sum len/4×K — the axis conversion doubles the
minmax envelope and divides the aggregates by K). The timestamp
arbitrates BOTH directions a bare dseq counter cannot: a dseq hole whose
missing datagram was STATS/EVENT (the axis is CONTIGUOUS — no fabricated
hole; dseq still counts the datagram) and a dseq-CONTIGUOUS stream whose
BOARD lost samples before packing (its own overrun — invisible to dseq,
caught here). The µs tolerance (1µs + one sample) keeps integer
timestamps from fabricating sub-sample gaps. THE FALLBACK (no usable
timestamp — absent, zero, non-monotonic): the dseq hole's datagrams are
PRESUMED data (the steady packing law) — between fabricating continuity
and showing the hole, the hole is shown; never sewn.

**THE AXIS.** FirstSampleIndex = _sessionWireIndex (emitted + gaps) at
BOTH frame sites (SUM + lockstep); WireGapSamples counts the loss; each
hole is NAMED once on the wire (measured|estimated, the index, "the axis
jumps, nothing is sewn"). The downstream envelope engages on its own —
exactly the report's item 5, through the axis that already existed. The
F-02 proof AMENDED by this law (honest evolution): the broken-tail
reject's samples are now a MEASURED hole (0/32, not the sewn 16).

Proven in tools/mirrors/mirror_f01.py — 14 proofs (the wrap, the
duplicate drop, the late drop, the once-at-accept missing; the measured
hole 0/16/48 — the report's own acceptance number; the STATS-only loss
contiguous; the board-side loss; the fallback presumption; the µs
tolerance; the minmax/avg axis conversions; the per-format grid advance;
the unarmed first datagram; and the OLD-law counterfactual — the same
series sews to 0/16/32, the time compression, the proof the change is
real). Check #292 (runs the mirror; pins the ledger, the metadata, the
tracker, the tolerance, BOTH honest-axis sites, the naming line, the
test tokens; BANS the sewn assignment shape). The battery's own first
draft caught my check bugs (the ban fired on the law's own explanatory
comment — narrowed to the assignment forms; the F-02 pin wanted the old
test text — amended with the evolution note). 9 new self-tests (meter:
2919 = 2910 + 9): the honest axis 0/16/48 + the counted hole, the
STATS-only discriminator, the board-side loss, the fallback presumption,
and the ledger's wrap/duplicate/late/once-at-accept. 8 negative tests,
all caught. Battery: static 292/292. Stamp R282.94 / 0.1.94.

## PART GPT-F07 — the STFT absolute frame grid: the index IS the position

**THE REPORT'S #3 ITEM (its recommended order: F-02, F-01, then F-07;
M3 of its roadmap).** The E-2 Gap law advanced the frame index by
dropped/hop alone. That is only right when the staging front sits
exactly on a grid line: the staged overlap (up to N-hop samples) and the
sub-hop residue were silently lost, and the post-gap frames RESTARTED at
the arrival point under the old index math — the time axis lied by up to
ceil((N-1+dropped)/hop) - floor(dropped/hop) frames. THE REPORT'S OWN
EXAMPLE, now the self-test's: N=4096, hop=512, exactly 4096 fed (frame
0 emitted, 3584 staged), then a ONE-sample hole. The old law: zero
blanks, the index stays 1, the post-gap frame lands at index 1 — while
the first buildable frame's true slot is 9 (its window [1472, 5184) is
the first that neither spans the hole nor sits inside it). An
EIGHT-frame time lie, from a single lost sample.

**THE LAW.** The next valid frame starts at the FIRST GRID SLOT at/after
the hole's end — nextStart = ceil(gapEnd/hop)*hop — and the frame index
IS the grid: FramesEmitted*hop == the next frame's start, ALWAYS (the
invariant, now named in the field's own doc:
FramesEmitted*hop == Max(SamplesConsumed, _gridSkipUntil) - _bufCount).
Every slot from the old front to nextStart is BLANK (NaN — a hole of
even one sample kills the frame whose window covers it); the
materialization stays capped at BlankRowCap while the INDEX advances the
full distance (the E-2 law, preserved); the grid never moves backward
(a sub-grid hole inside a pending discard zone adds no blanks). THE
ALIGNMENT DISCARD: Feed consumes-but-discards the post-gap samples
below the grid front — they belong to blanked partial frames — so a
frame is built only from the exact global aligned start; the discard
rides FeedCore (both laws share it, the P2-11 law). The downstream
(DeliverLiveHole's advanced-count, the ClearFirst signal, the frame-time
axis) rides the same FramesEmitted — unchanged, now honest.

Proven in tools/mirrors/mirror_f07.py — 7 proofs (the report's matrix
1/511/512/1000/1024 -> 9/9/9/10/10; the OLD-law counterfactual — the
eight-frame lie itself; 2000 randomized trials with four oracles —
grid-aligned starts, no window ever spanning a hole, the invariant
after every op, every slot covered exactly once + every sample
accounted; chunking independence — 1-sample vs 97-sample chunks emit
identical rows; the monster hole — 8197 blanks counted, 4096
materialized, the index at 8206 = ceil(525152/64); consecutive
sub-grid holes — no regression; the discard's bookkeeping). Check #293
(runs the mirror; pins the grid spine, the discard INSIDE FeedCore, the
reset, the invariant text, the self-test tokens; BANS the dropped/hop
advance). THE ROUND'S OWN TEETH: the E-2 static pin held the old
advance token — amended to the grid tokens with the evolution note (the
F-02/F-row precedent), and the three E-2 self-tests whose numbers the
grid law moved (10->14 blanks at 224 staged; the bit-identity proof now
rides the 32-sample discard — the fresh streamer is fed from the
aligned offset; the monster 8202->8206) were amended with the math
named in each. 2 new self-tests (meter: 2921 = 2919 + 2 — the report's
matrix + the chunking/discard proof). 8 negative tests, all caught.
Battery: static 293/293. Stamp R282.95 / 0.1.95.

## PART GPT-F08 — the heatmap segment reset: the matrix dies with the view list

**THE REPORT'S #4 ITEM (M3's heatmap half; its recommended order:
F-02, F-01, F-07, F-08).** A monster hole sets ClearFirst — and
AppendLiveRows cleared only the WINDOW's _liveRows. The chart's OWN
matrix (_streamZ) kept the pre-hole columns; the next
PushStreamFrames appended the new rows into the OLD matrix and
rebound the series at the NEW origin — the dead segment's cells
rendered at the new times: a time-shifted GHOST of data that never
existed there, exactly the report's catch.

**THE LAW.** ResetStreamSegment(firstFrameTimeSeconds) in
SimpleHeatmapChart: the matrix is restored to the BeginStream blank —
the R83 -240 dB sentinel (below any display floor, the darkest color;
0 dB is a VALID strong signal value, never the empty marker — the
report's sentinel clause, already the tree's own law since R83, now
riding the reset too), the valid count returns to zero, and the series
REBINDS at the new origin immediately (the old columns die NOW, not
when the next push happens to arrive). The next push lands from column
0. One series allocation per segment reset — the monster-hole path is
rare; the steady-state R83 ring law (grow to capacity, overflow falls
off the left, zero per-frame allocations) is untouched. The call site:
AppendLiveRows fires the reset BETWEEN the view-list clear and the
push, under the ClearFirst flag.

Proven in tools/mirrors/mirror_f08.py — 6 proofs (the OLD-shape
counterfactual — the ghost is real: pre-gap columns survive into the
new-origin series; the law — blank matrix, count 0, origin = the new
firstTime, the push lands at column 0, no pre-gap cell anywhere; the
sentinel law — -240 everywhere, never 0.0; repeated monster gaps — a
second reset restarts clean; the R83 ring rides the reset state — 9
frames into a capacity-4 segment keep the newest 4; the E-2 NaN blank
rows land unchanged through a NORMAL push — the reset path never
touches them). Check #294 (runs the mirror; pins the reset method
body — the sentinel fill with its law comment, the zeroed count, the
immediate rebind — the -240 fill in BOTH BeginStream and the reset,
the call site with its ORDERING: view-list clear < reset < push; the
doc header). THE ROUND'S OWN TEETH: the mirror's first draft failed
its own T4 gate (the tag gradient pushed a cell above the test's own
threshold — the gate was tightened to the actual value), and the
check's first draft demanded the doc token INSIDE the method body
where only the signature-forward slice lives — moved to the
whole-file pin. No new self-tests (Charting has no Core test surface —
the standing verdict): the meter is UNCHANGED at 2921. 8 negative
tests, all caught (including the ordering mutation — the reset moved
after the push). Battery: static 294/294. Stamp R282.96 / 0.1.96.


## PART GPT-F04 — the FFT live session cursor: the run-retired block + the paired rate

**THE REPORT'S FFT ITEM (its recommended order put F-04 after F-08).**
The STFT half of the tap already rebuilt on a RunId/rate change (the
E-2 session law); the FFT half did not. PullLiveSnapshot kept
_liveBlock across a scope-run restart, and RunAnalysis re-read the
hub's rate AT ANALYSIS TIME (`fs = ScopeTapHub.Current.SampleRateHz;`)
— run A's spectrum under run B's header, and on a rate change a 10x
frequency-axis lie (the block's samples paired with a rate they never
had — every bin label wrong by the ratio).

**THE LAW (three pieces).**
(1) THE SESSION CURSOR: PullLiveSnapshot arms (RunId, rate, channel)
at its top — a restart, a rate change, or a channel change never
INHERITS the previous run's block: _liveBlock, _liveRead, the frame
counters, the mask (its bins were the OLD session's), and the state
key all RESET; the hint names the retirement once; the pull re-arms
only when the NEW run's ring actually holds signal (the pull's own
>= 16 law).
(2) THE MID-PULL RECHECK: the tap is fed on the streamer's thread; a
restart landing BETWEEN the pull's header read and its snapshot
DISCARDS the pull whole — a block never mixes two runs' samples, and
a torn pair never lands.
(3) THE PAIR LAW: the block and its rate commit TOGETHER —
`_liveBlockFs = header.SampleRateHz;` closes the pull (after both the
swap and the alloc path), and RunAnalysis reads the PAIR
(`fs = _liveBlockFs;`), never the hub (the report's
immutable-request clause: a restart between the pull and the analysis
would otherwise pair run A's samples with run B's rate). The source
label rides the pair too — when a block exists the label names its
PAIRED rate; during warm-up (nothing analyzed) the hub is the honest
source being waited on. The legacy _liveMaskFs hub read (OnLiveTick)
stays untouched — it is outside the analysis path (the scope
discipline, pinned).

Proven in tools/mirrors/mirror_f04.py — 13 proofs (the same-rate
restart: the block is RETIRED, no analysis fires during the warm-up,
and the first B block re-arms TAGGED B; the OLD-law counterfactual:
the ghost is real — A's block analyzed under B; the rate change: the
law pairs B's rate where the OLD law pairs A's block with B's rate —
a 10x lie, by number; the channel change: no cross-channel block; the
mid-pull restart: the pull discards, no torn pair; the mask retire +
the pair audit — every analyzed (block, fs) carries ONE run tag; the
warm-up threshold: below 16 the pull holds, at 16 the block arms).
Check #295 (runs the mirror; pins the cursor + pair fields, the
cursor block body — the reset ladder pinned as ONE contiguous
sequence, the comment-out blindness class — the mid-pull recheck
AFTER the snapshot read, the pair commit as the pull's LAST line
after both commit paths, RunAnalysis's `fs = _liveBlockFs;` with a
BAN on any hub/header read assigned to fs, the label's pair shape,
and the untouched legacy _liveMaskFs pin). THE ROUND'S OWN TEETH: the
mirror's first draft failed its own gates three times (the
expectations wrote 4096 where the pull caps at the wanted block; the
warm-up feed accumulated past the threshold; the mid-pull flip did
not empty the ring — a real restart re-creates it empty), and the
negative battery's first pass caught the check's own blindness — a
commented-out `_liveBlock = null;` still matched the substring pin,
so the reset ladder became one contiguous-sequence pin (N3/N3b).
No new self-tests (App-level — no Core test surface; the meter is
UNCHANGED at 2921). 11 negative tests, all caught. Battery: static
295/295. Stamp R282.97 / 0.1.97.


## PART GPT-F05 — the acquisition provenance + the ONE spectrum eligibility policy

**THE REPORT'S BIGGEST REMAINING P1 (its own order put provenance after
F-08/F-04).** The wire can carry MINMAX (a [min,max] PAIR per window —
the conventional min-then-max ORDER fabricates a waveform: every pair
rises), AVG (a boxcar low-pass at an effective rate), RMS (a
non-negative block statistic — sign and phase gone), SUM (the window's
energy statistic) and SKIP (decimation with NO anti-alias filter); the
software acquire modes add PeakDetect/Envelope (min/max pairs), HighRes
(a boxcar-2 mean that halves the rate) and the exponential Average; the
low-rate path adds its ÷D averaging decimator. ScopeTapRunHeader
carried NONE of it — the analyzers drew "the spectrum" and emitted
THD/SINAD/ENOB on whatever arrived, unnamed. THE REPORT'S OWN NUMBER,
now a self-test: a PURE SINE through the MINMAX decode comes out with
its dominant tone at 4x the signal frequency (62.5 Hz for a 15.625 Hz
sine — the encoding's own alternation) and 78.19% THD+N, while the raw
block reads 1.7e-12%. Every quality number emitted for that stream
measured the ENCODING, never the signal.

**THE CONTRACT (the report's own shape).**
(1) AcquisitionProvenance — ONE immutable DTO at the Core boundary
(WireFamily, AcquireMode, the decimator, the composite
SampleRepresentation, the ADC bits, requested/effective rates, the
average depth), built ONLY from the ECHOED configure
(board.TransferMode/DecimK — never the UI combo that only requested
them) and the actual processing path; its SIGNATURE covers every fact
that changes what the samples mean.
(2) SpectrumEligibility.Evaluate — the ONE policy every analyzer
consults: RawUniform earns the full law (spectrum AND metrology, the
band = the effective Nyquist); BlockMean/SkipDecimated/
ExponentialMean are NAMED visualizations with the band truth (the
boxcar droop to 2/pi = -3.9 dB at the edge, the skirt's residual alias
0.3045 at 0.75 fs_eff, the unattenuated fold) and the quality numbers
BARRED; MinMax/Peak/RMS envelopes are NAMED visualizations of the
DECODED stream (the scope's own chart draws the same stream) with the
quality numbers BARRED; BlockSum gets NO spectrum at all (the census
Sigma= readout is the energy path).
(3) THE CARRY: the header rides the provenance from sample zero
(RunStarted stamps its own new RunId on it — the caller can never
plant a stale id); mid-run the drain's tick head announces a mode/
decim/depth change BEFORE feeding the first slice of the new
representation (the announce-precedes-the-feed law; the compare is
four field reads when nothing changed — the zero-alloc drain law is
untouched), SetResolution/SetStreamRate rebuild it on their atomic
swaps, and SetProvenance swaps the provenance AND its effective rate
in ONE header (the pair law — a reader never sees the new
representation stamped at the old rate). The .enfcap carry: the
optional "provenance" header key (backward + forward compatible;
pre-F05 files load as AssumedRaw — the file IS a waveform, stated),
and a file that LIES about its representation is REFUSED at load.
(4) THE CURSOR + THE PAIR: the F-04 session cursor gained the
signature arm (a transfer/K/mode/depth/bits change retires the block
AND the mask — the report's acceptance), and the pair became a TRIPLE:
samples + rate + provenance commit together at the pull; RunAnalysis
builds its verdict from the block's OWN provenance (or the capture's
carry), never a fresh hub read. The FFT window: the representation's
NAME rides the source label; the quality presets (IP3/SNR/THD+N/SFDR —
sel 2's -3 dB width is GEOMETRY and stays) and the report's QUALITY
section + THD line are gated with the bar's own reason. The STFT
window: a stream the policy refuses (SUM) never starts a session; the
readout names the representation; the E-2 session key gained the
signature (two representations never share one waterfall).

Proven in tools/mirrors/mirror_f05.py — 13 proofs (the matrix; the
composite classifier's priority laws + the boxcar cascade 8x2x4=64;
the boxcar reference response to machine precision; the AVG residual
alias 0.3045; the SKIP fold at bin 128 with the magnitude PRESERVED;
the OLD-law counterfactual — the fabricated waveform by number; the
signature/cursor retire; the immutable-request pair law; the SUM bar;
the RawUniform regression — today's raw behavior untouched; the
announce-precedes-the-feed law; the carry round-trip + the lying file
refused). Check #296 (runs the mirror; pins the DTO + policy tokens,
the exactly-ONE raw verdict, the hub's RunStarted/SetProvenance/
WithBits/WithRate laws, the scope's echo pins + the tick-head
announce's CONTIGUOUS compare + the frozen-snapshot depth, the FFT
window's cursor arm + the triple + the preset/report gates + the ban
on reading the live header's provenance in RunAnalysis, the STFT
window's refusal + signature + name, the capture carry, the self-test
tokens). THE ROUND'S OWN TEETH: the mirror's numbers were computed
BEFORE the self-tests (the T-24 law); the negative battery's first
pass caught the check's own blindness twice — the lying-file refusal
survived as dead code behind the exception-text pin (the token now
carries its line lead, the comment-out class) and the tick-head
compare survived a dead `false &&` prefix (now one contiguous
sequence); two LEGACY pins needed the evolution amendment (the #295
cursor condition's closing paren; R262's run-start count — the
resolution arg is no longer the last parameter); and the SELF-TEST
APPEND ITSELF was caught by check_braces (the namespace close
swallowed — the class landed outside the namespace). 10 new
self-tests (meter: 2931 = 2921 + 10 — the eligibility matrix, the
classifier, the boxcar reference response, the AVG residual alias,
the SKIP fold, the raw control + the fabricated MINMAX waveform, the
signature law, the carry round-trip + the refused lying file). 18
negative tests, all caught. Battery: static 296/296. Stamp
R282.98 / 0.1.98.


## PART GPT-F06 — the teardown state machine: the announced exits + the park on a timeout

**THE REPORT'S LIFECYCLE ITEM, THE HALF-OPEN HALF (F-06).** The teardown
was a sequence of joins whose TIMEOUTS were logged and then RACED
PAST — the report's own catches: (a) the drain join's 2 s bound
expired, the log named it, and the pump/stages/taps were disposed
UNDER a drain still pulling them (the resource-after-dispose class,
one layer under the UI); (b) the trigger capture task was waited
AFTER the pump disposal — a capture in flight while the pump died
under it; (c) previous.Wait(8000) was swallowed and device.Stop() ran
on a port the previous teardown chain still owned (two teardowns, one
device); (d) a timeout was silently treated as "the worker is dead" —
nothing verified it, nothing resumed on its eventual exit.

**THE MACHINE (Core/Streams/TeardownChain.cs).** An ordered chain of
borrower stages; ChainState = Running -> StopRequested ->
FaultedStopping (THE PARK) -> Completed. Each Stage carries the BOUNDED
wait for its borrower's REAL exit (re-callable; a THROWN wait counts
as exited — a crashed borrower cannot borrow anymore), the action that
runs EXACTLY ONCE after that exit (inside the machine's gate — the
cursor advances under it), and the fault callback for a timeout at
THAT stage. THE LAWS: RequestStop is idempotent and NEVER waits (the
UI thread stays free however stuck the borrower); a bounded wait that
times out PARKS the chain — the fault is named (the callback dumps to
the diagnostics ring, logs, and dispatches the UI line), new runs are
HELD (the run gate reads the chain), and nothing the stuck borrower
still reads is disposed under it; the walk resumes the moment the
borrower actually leaves (the parked stage's WaitExit is re-called —
a timeout is never "the worker is dead"); the state is a volatile
read; the fault stage's name is written BEFORE the volatile state (the
reader's acquire sees it); ONE fault per park however many walks timed
out together; the completion TaskCompletionSource fires exactly once.

**THE WIRING (the App's TeardownDevice, on its background task).**
Five stages in the report's own order: drain (the worker's ANNOUNCED
exit — a TCS the loop's own finally sets; the report's "explicit join
state", not a Thread reference + hope; the announce is created BEFORE
the thread starts and passed IN, so a retiree's finally can never
complete a successor's signal; the 2 s bound parks, the reference is
RETAINED — only the VERIFIED exit nulls _drainWorker, behind the
identity guard) -> trigger (1.5 s; a capture in flight is a borrower
too) -> resources (DisposePumpBundle + the taps die HERE and ONLY
here — nothing the drain or the capture read dies under a live
borrower) -> previous (8 s on the previous chain's REAL completion
task — no swallow-and-continue on a shared port) -> device (null-safe:
a device-less run rides the same machine — Stop, the R256 settle
beat, the finals, Close, Dispose). The park waits are UNBOUNDED on
that background thread (the App's R8-2 exit drain bounds them at 5 s
and names them); the UI never pays a single wait. Stop's own status
line names the close ("Stopping — the session closes in the
background; a new Run waits for it."); the run gate's FAULTED arm
holds new runs with the chain's OWN reason (stuck at '<stage>'),
separate from the merely-slow close's honest fast-fail.

Proven in tools/mirrors/mirror_f06.py — 10 proofs (T1 the healthy
walk — the real exit precedes the action, in order, complete; T2 the
park at the drain — the fault fires BEFORE the borrower's exit,
NOTHING runs while parked, the late exit resumes and the order holds;
T3 the OLD-law counterfactual — the timeout path disposed the bundle
UNDER the still-live borrower, by construction; T4 the
trigger-before-pump order — the pump never dies under a capture in
flight; T5 the previous-chain law — B's device stage never runs while
A is incomplete; T5b the OLD-law counterfactual — the swallowed wait
touched the device on the old shape's own schedule; T6 the
exactly-once law under three concurrent walks; T7 the UI-free stop;
T8 the inhibit — a parked chain is not complete and names its stage,
a crashed borrower counts as exited; T9 one fault per park — four
walks timed out together, the fault fired ONCE, the second park fired
it again). Check #297 (runs the mirror; pins the machine's states,
the Stage contract, the volatile state, the exactly-once comment, the
crashed-borrower law; the App's fields + the spawn's
pass-it-in announce + the loop's finally + the unification's frozen
announce + the 7-arg call + the walk loop + the park arms +
WaitNoThrow/FaultTeardown + the FAULT gate as ONE contiguous
condition — a neutering '&& false'/'||' cannot hide + the Stopping
line + the stage ORDER drain<trigger<resources<previous<device + the
old swallow shapes BANNED + Stop's no-wait law; the self-test
tokens). THE E-1/R282at pins amended with the evolution notes (the
join became the announced exit waited bounded inside the machine's
drain stage — the CHECKED-wait, RETAINED-reference and NAMED-fault
laws carried). THE ROUND'S OWN TEETH: the mirror's T3 first read its
verdict before the borrower's exit reached the log (the join now
precedes the check); the negative battery's N6 survived as
STAY-GREEN — and it was RIGHT: the run gate's FAULT arm had been left
neutered by a dead '&& false' from the killed first battery (two
artifacts in the tree, both caught and cleaned), so the pin became
the full contiguous condition and three neuter variants now fail; the
desk-check (this sandbox has no dotnet — his machine is the compiler)
caught two subtle races in the machine itself BEFORE any build: the
fault stage's name was written AFTER the volatile state (a reader
could see FaultedStopping with an empty name — the order is now
name-first, state-last) and two concurrent timed-out walks could fire
OnFault twice (now ONE fault per park, proven by T9); edit_file
dropped the BOM twice (the BOM check caught it both times). 8 new
self-tests (meter: 2939 = 2931 + 8 — the healthy walk, the park +
resume, the inhibit, the crashed borrower, the exactly-once law, the
previous-chain law, the UI-free stop, the state vocabulary). 11
negative tests, all caught. Battery: static 297/297. Stamp
R282.99 / 0.1.99.


## PART GPT-F13 — the append point cap: the term separation + the ONE Append boundary

**THE REPORT'S POINT-CAP ITEM (its own order put it last before the
architectural redesign: "true SciChart append cap").** budget:N was
never a final point cap. The arm clamped the fold's BUCKET count
(spanBudget) while its startup log said "pts/line" — and the min/max
envelope sends TWO points per bucket, so budget:2048 handed SciChart
up to 4096 points on the rolling path. Worse: the cap covered ONLY
that path — the static, file, trigger and deep-window rewrites
(SetLineData with _profile.ScopeMaxPointsPerRender, up to 1M samples
= 2,000,000 envelope points per Append), the X-Y parametric pairs,
the mirror heal (the ring's whole span, per epoch, 1:1) and the
legacy AppendStream handed SciChart whatever they had, uncapped. A
caller-level ambient cap is not a boundary.

**THE CONTRACT (the report's own fix, made law).** (1) THE TERMS:
MaxAppendPoints — the maximum POINTS handed to a series in ONE
Append; MaxBuckets — the envelope's bucket ceiling = floor(MaxAppend
Points/2), taken INSIDE RenderStreamWindow (the budget param is
points now; the ladder can only floor-shift further, so
pts = 2*buckets <= budget by construction, and the boundary at the
handoff is the assert). The screen's own budget keeps its number:
8192 buckets = 16384 POINTS (the B4 bound, re-expressed in the
payload's unit). (2) THE BOUNDARY: ONE wrapper (AppendCapped) right
before every XyDataSeries.Append in SimpleLineChart — the only
series.Append left in the file; the rolling fold, the static/file/
trigger rewrites, the parametric X-Y, the heal and the legacy append
all route through it. A SORTED over-cap handoff re-folds min/max
(the envelope of an envelope is exact for the display: min-of-min is
the covered span's true min, max-of-max its true max — the R71 canon,
nothing hides); an UNSORTED one (X-Y: the x value is a measurement)
stride-samples with its pairs kept in lockstep; the mirror and the
cursor readouts keep the full-resolution truth (only the SERIES
handoff is capped — the wrapper reassigns its own copies, the
caller's arrays are untouched). (3) THE FLOOR: the envelope's honest
minimum is 4 points (2 buckets x 2 points) — budget:N with N < 4 is
REFUSED at parse (a named log, never a vague clamp), and so is
garbage (the old parse silently fell back to 2048 on a typo). The
grammar lives in Core (AppendPointCap.Parse) — ONE definition the
App's ChartSinkBudgetCap and the chart's MaxAppendPoints share. (4)
THE HEAL: the rebuild owns ONE budget, allocated across its epochs
proportionally to their spans (every epoch at least one pair; the
total never exceeds the cap by more than one pair per epoch) —
unarmed, the heal rebuilds 1:1 exactly as before. (5) THE WITNESS: a
clamped handoff is NAMED once per mode (requested cap, actual,
handed) — the bench reads the cap against what actually landed; the
census's SiteRenderAppend already carries the drawn pts. (6) THE
UNIT MIGRATION, honestly: the pre-F13 arm counted buckets, so its
budget:4096 (the B57 bench's survived arm) is this arm's budget:8192
— the startup log says so in as many words.

The fold math lives in Core (Core/Streams/AppendPointCap.cs: Parse,
FoldEnvelope, StrideSample, HealAllocator) where the self-tests can
reach it; the chart's wrapper is a thin adapter. THE ARM IS AN
INSTRUMENT: unarmed (the default), every method is identity and
every handoff is EXACT — today's behavior untouched.

Proven in tools/mirrors/mirror_f13.py — 10 proofs (P1 the parse's
every verdict; P2 the re-fold's exactness on 200 random shapes —
planted extrema survive, the cap honored, the pair shape, the
left-edge x; P3 the OLD-law counterfactual by number — the
budget-as-buckets arithmetic handed 4032 points under a 2048 cap at
the 1 s rung, the term-separated law hands 1984; P4 the hole law —
an all-NaN bucket stays an honest NaN pair, a lone point survives;
P5 the X-Y stride-sample in lockstep, never folded; P6 the heal's
allocation bounds + proportionality on 100 random shapes; P7 the
boundary itself — every mode's handoff lands under the cap, the
2,000,000-point static clamped, the fitting 500-point file EXACT,
the 2-point stub 1:1; P7b the identity law — the arm OFF is the
exact handoff; P8 the render arithmetic sweep — 2000 random
(budget, window) pairs keep pts <= budget at every shape). Check
#298 (runs the mirror; pins the policy's tokens — the refused
sub-floor and garbage lines WITH their line leads, the comment-out
class; the boundary's tokens + the ONE-handoff law: series.Append(
appears EXACTLY ONCE in SimpleLineChart; the identity guard; the
five routed sites; the heal's allocator; the maxBuckets floor line;
the App's delegation + the 16384 ceiling + the honest log + the
refusal log + the spanBudget unit note; the self-test tokens and
the registration WITH its line lead). THE ROUND'S OWN TEETH: the
negative battery caught the check's own blindness twice — the
garbage-refusal line was unpinned (N3) and the registration pin was
a substring a comment-out could satisfy (N10's first mutation was
harmless — a trailing // is still executing code — the REAL class
is the leading comment, and the pin now carries the line lead; the
same weakness in the F-06 registration pin was strengthened with
it); the B4 check's 8192 pin took the GPT-F13 evolution amendment
(16384 points, the same payload bound); the r282y mirror's A3 hand
off pin took the same amendment (the boundary call); and R177a's
backward scan caught my own test comment ending in the identifier
'split' right before a string literal (a period ends it now). 7 new
self-tests (meter: 2946 = 2939 + 7 — the parse, the re-fold's
extremes, the envelope-of-envelope, the holes, the lockstep, the
heal's allocation, the old-law counterfactual by number). 14
negative tests, all caught. Battery: static 298/298. Stamp
R282.100 / 0.1.100.


## PART GPT-F10 — the finite rate guards: NaN and +Inf are never rates

**THE REPORT'S RATE-GUARD ITEM (P1, size S — the evidence sampled eight
files; the tree answered with the whole class).** Every rate guard
tested only `<= 0` (or `!(x > 0)`): NaN <= 0 is FALSE, so a NaN sample
rate walked straight into the analyzers, the generators and the charts,
where dt = 1/Fs became NaN; +Infinity passed everything the same way
and dt became 0 — identical x coordinates across the whole series. The
`!(x > 0)` half-form (DistortionMetrics, CwtAnalysis, RoomAcoustics,
WavFile, SpectrumPresets) rejected NaN but still admitted +Inf — the
report's exact asymmetry. The class sweep found ~100 rate/frequency
guard sites across ~60 files: the FFT/STFT analyzers and metrics, the
signal generators (sweep, PRBS, IQ, modulated, PWM, pattern, sum), the
triggers (edge, setup-hold, advanced, combo), the capture stores
(buffer, file, session, LA session, history, search-and-mark), the tap
hub's run-rate sites, the drain's points-per-tick laws, the audio
metrics, LoopSeam's fold-frequency family, the export/import paths —
and the compound range checks (`X <= 0 || X >= fs/2`) where NaN slips
past BOTH clauses.

**THE LAW.** NumericGuard (Core/NumericGuard.cs):
PositiveFinite(value, paramName[, message]) and NonNegativeFinite
reject NaN, +Inf and -Inf FIRST, at the public API boundary, before
any allocation or state change, naming the caller's own parameter (the
report's ask). The ArgumentOutOfRangeException sites (~55) call the
helper — preserving each site's own message where it carried one (the
optional third argument); the ArgumentException/InvalidOperationException
family (~40, plus SessionFile's Corrupt path) keeps its exception type
and message — only the CONDITION widens in place to the three-part
finite form (the behavior contract is untouched: every case the old
guard threw, the widened one throws the same type, and the legal set
still passes). The compound range checks keep their range semantics
and gain the helper line ABOVE them (NaN never reaches the clauses).
Charting keeps its own LOCAL copy of the condition (the report's
layering ask — no Core dependency for one condition): four gates, the
three SimpleLineChart handoffs and DigitalLaneChart's AppendStream.
The frequency family rides the same law (frequencyHz, carrierHz,
symbolRateHz, startHz, endHz, markHz, bitRateHz, measuredHz — the
Hz-coherent set); the non-negative fold-frequency sites (LoopSeam)
keep zero legal through NonNegativeFinite. The amplitude/period family
is deliberately NOT blanket-swept: negative amplitudes are legal
inversions in several generators — each needs its own semantics, noted
for the follow-up.

Proven in tools/mirrors/mirror_f10.py — 6 proofs (T1 the truth tables
of both guards; T2 the OLD-law counterfactual by number — '<= 0'
admitted NaN and +Inf, dt=1/Fs then produced all-NaN and all-zero x
coordinates by construction, and the '!(> 0)' half-form's asymmetry;
T3 the ORDER law — every rejection fires before the allocation; T4 the
layering equivalence — the Charting-local predicate and the Core helper
agree on the whole value grid; T5 the exception-contract preservation;
T6 the API-boundary twin — Fs = 0, -1, NaN, +Inf, -Inf each raise the
same specific error before any state exists). Check #299 (runs the
mirror; pins the helper's tokens; THE CLASS SWEEP — re-finds any
surviving old-form rate/frequency guard anywhere under src, with the
helper-line protection that ignores commented-out helpers; the report's
own evidence sites pinned per file — SpectrumAnalyzer x2,
StftAnalyzer x2, StftStreamer, FftMetrics, DistortionMetrics' three
widened conditions, ScopeTapHub's two qualified calls, the four
Charting-local gates, HistoryStore/SessionFile/RubAndBuzz widened,
JitterAnalysis's three compound helpers counted WITH their line leads,
ExpressionEvaluator's widened one-liner, ArbEditorSession's two-channel
compounds; the mass-revert floor of 71 helper calls; the self-test
tokens and the registration with its line lead). THE ROUND'S OWN TEETH:
the first transform pass left the compound guards' throws ORPHANED
(the helper replaced the condition, the throw stayed — an unconditional
throw; rewritten as the insert-above shape) and the two-line throws
left three orphaned message lines (check_braces caught both files); the
helper initially lacked the optional-message overload the sites needed
(the check's own pin caught it); and the negative battery caught the
comment-out class AGAIN — the scanner honored a commented-out helper
line as protection (N5; the pin and the scanner now both require the
line lead). 4 new self-tests (meter: 2950 = 2946 + 4 — the truth
tables, the API boundary on three real analyzers, the old-law
counterfactual by number). 9 negative tests, all caught. Battery:
static 299/299. Stamp R282.101 / 0.1.101.


## PART GPT-F11 — the custom window validation: an error never masquerades as a weak signal

**THE REPORT'S CUSTOM-WINDOW ITEM (P1, size S-M).** The custom STFT
window's coefficients were copied with NO checks, in BOTH halves (the
batch analyzer's Analyze and the live streamer's ctor): an all-zero
window made the coherent gain 0, so amp = mag/0 came out +Inf (which
the old ternary left IN THE ROW — +Inf dB, not even the floor) or NaN
(at mag=0); a NaN coefficient made EVERY amplitude NaN; and the dB
loop's `amp > 0 ? 20*log10(amp) : DbFloor` quietly turned NaN into
the DISPLAY FLOOR — a coefficient/gain error reading as a very weak
signal, the report's exact catch. The mean-zero case is structural,
not a boundary tweak: a high-pass custom kernel has coherent mean 0,
and the ENBW formula's own denominator (the squared sum) is 0 with it
— even the energy normalization must switch semantics
(mean-of-squares) for that kernel.

**THE LAW.** (1) WindowFunctions.ValidateCustomWindow — the ONE
boundary both STFT halves share — rejects: a short array, any
non-finite coefficient (NaN/Inf are not window shapes), a non-finite
sum, and a coherent gain at/below CustomWindowMinCoherentGain = 1e-12
(a mean-zero window cannot carry coherent-gain amplitude metrology —
an energy/ENBW normalization is a DIFFERENT semantics; a non-positive
mean inverts or nulls every amplitude). The floor is honest: 1e-12
sits ten orders below the smallest legitimate shape the family can
express (the Gaussian at its clamped sigma floor of 0.01 reads a mean
of ~0.0125), so nothing dialable or publishable is refused. (2) The
rejection lands BEFORE any window state is built — a refused
construction leaves the previous valid window running (the live
swap's own law). (3) The never-silent counter: both dB loops (the
analyzer's and the streamer's) count a non-finite amplitude into
InvalidAmplitudeCells (StftResult field / streamer property) instead
of silently flooring it — with the validator at the boundary, a
positive count names the DATA itself as non-finite. (4) The mean law
(E-2 F-04) is UNCHANGED — the validator returns the coefficients'
own mean; the batch-vs-streamer parity contract is untouched. (5) The
Kaiser/Gaussian parameter bounds (the report's ask) were verified
ALREADY CLOSED by the R282as Clamp: NaN and out-of-range clamp at
the kernel cache, and +/-Inf fall into the range clamps — pinned as
verified-closed, no change needed.

Proven in tools/mirrors/mirror_f11.py — 7 proofs (T1 the validator's
verdicts on the report's own acceptance list; T2 the OLD-law
counterfactual by number with C# division semantics — cg=0 left +Inf
IN THE ROW and 0/0 NaN went to the floor, cg=NaN floored EVERY cell:
the masquerade reproduced by construction; T3 the high-pass kernel
refused + its ENBW denominator shown to be 0 (the structural reason);
T4 the tolerance boundary — 5e-13 refused / 2e-12 admitted, the
Gaussian-at-the-floor number; T5 the never-silent counter; T6 the
calibration twin — a coherent sine through a custom Hann reads its
true amplitude within 0.1 dB at N = 64/256/1024, numpy rfft running
the C# loop's own math; T7 the survivor law). Check #300 (runs the
mirror; pins the validator's tokens INCLUDING the floor's own
comparison — a '<' drops the all-zero and negative-mean rejections;
both halves' validator calls; the old unchecked shapes BANNED; the
never-silent counters in both dB loops + the old silent ternary
BANNED; the verified-closed parametric clamps; the self-test tokens
and the registration with its line lead). The E-2/F-04 pin amended
with the evolution note (the mean now rides the shared validator —
the law unchanged). THE ROUND'S OWN TEETH: the negative battery
caught the check's own blindness — the floor's COMPARISON was unpinned
(N2 stayed green through a '<' that drops the all-zero and
negative-mean rejections; the pin and two variants now fail); the
mirror's first run died on Python's ZeroDivisionError where C#
yields +Inf (the twin gained cdiv — C# division semantics — the
masquerade is only reproducible with it); and the three BOMs
edit_file dropped were caught by the BOM check. 5 new self-tests
(meter: 2955 = 2950 + 5 — the validator's verdicts, the API
boundary, the survivor law, the never-silent counter, the
calibration regression at three Ns). 10 negative tests, all caught.
Battery: static 300/300. Stamp R282.102 / 0.1.102.


## PART GPT-F12 — the metrics status law: no signal is not a flawless ADC

**THE REPORT'S ENOB ITEM (P1, size S-M).** FftMetrics wrote +∞ into
SNR/SINAD/SNDR/ENOB when signalPower <= 0 — an all-zero input read as
a flawless ADC. THE ARCHAEOLOGY (voted on the repo's own C source,
libs/FFT_lib/src/ffta_metrics.c): the C has NO else on signalPower —
when there is no signal it leaves the four fields UNWRITTEN; the +∞
else was the R241 PORT'S OWN INVENTION, laundered as parity (the
R274 flat-top-sign pattern again: the port diverged and its own
mirror modelled the divergence — mirror_r241's twin carried the +∞
too, so the round's proof never covered the C). The C's own boundary
also refuses (FFTA_ERR_BAD_CONFIG on a zero FFTSize or an empty
spectrum) and its uint32 bin cast WRAPS an out-of-band frequency into
a wrong index — our port clamped the fundamental and cast harmonics
unchecked.

**THE LAW.** (1) The report carries a STATUS — FftMetricsStatus:
Valid / NoFundamental / InvalidSpectrum / OutOfBand / InsufficientBins
/ NoNoiseBins. An absent metric reads NaN and the status names why;
+∞ is written ONLY on the Valid path, and only when a valid
fundamental exists and the measured denominator is genuinely zero (an
ideal tone — the report's one allowed +∞; the existing R7-5 SFDR
midpoint self-test IS this case and survives unchanged). The C's
'the unwritten four' becomes NaN + NoFundamental (closer to the C
than the invented +∞). The C's SFDR ternary (+∞ on no-signal, which
the C DOES write) is voted away by this round: no signal is not an
infinitely clean spectrum. THD keeps the C's exact else (0/0/−∞) on
no-fundamental and reads NaN out of band. (2) The argument boundary,
before any work: fftSize >= 2, even, and CONSISTENT with the one-sided
magnitude (N/2+1); ExclusionBins >= 0; HarmonicCount within the
extractor's capacity (0..16); a finite fundamental frequency (NaN/Inf
throw; finite-but-outside [0, Nyquist] is the OutOfBand STATUS — no
bin represents it); a finite non-negative fundamental amplitude
(NumericGuard.NonNegativeFinite; 0 = NoFundamental, negative throws);
every found harmonic finite (frequency and amplitude). (3) The bin
casts run ONLY in band — the C's uint32 wrap is closed (an
out-of-band harmonic skips its exclusion centre but its amplitude
still feeds the distortion sums). (4) A non-finite magnitude bin is
the DATA's fault, not the caller's: InvalidSpectrum — the noise
family reads NaN, the argument-validated THD family still computes.
(5) NoiseFloor reads NaN when unmeasured (an all-excluded spectrum is
NoNoiseBins — unmeasured is not zero). The UI surface was verified
ALREADY HONEST: FftMetrics has no production caller (the FFTA parity
surface — the R7-3..R7-5 verdict), and the panel/export ride
DistortionMetrics, whose no-signal path throws 'THD+N needs a
signal' — displayed as text, never a number.

Proven in tools/mirrors/mirror_f12.py — 6 proofs (T1 the archaeology:
the old port's +∞, the C's true unwritten-None law and the new
NaN+status, by number; T2 the full status table — every status's
field verdicts; T3 the argument boundary — all nine refusal shapes;
T4 the Valid-path parity — the R241 synthetic reads THD 0.100030 /
SNR 33.1247 / SINAD 19.7910 / ENOB 2.9952 / SFDR 60.000, not one
digit changed; T5 the +∞ discipline — a sweep proving +∞ appears ONLY
in the ideal-tone/Valid row; T6 the one allowed +∞ and the SFDR
divergence). mirror_r241's twin amended to model the C's true no-else
law + a new pin (16/16). Check #301 (runs both mirrors; pins the enum
and the Status field, the boundary tokens, the status law lines, the
NaN-absent family, the NoiseFloor NaN law, the in-band cast guards,
the +∞-masquerade BAN, the broken-arity BAN, the self-test tokens and
the registration) + TWO amendments: check_r241's NoiseFloor pin (the
NaN law) and check_r73's fundamentalBin pin (the declaration split
for the out-of-band guard — the AwayFromZero law unchanged). THE
ROUND'S OWN TEETH: the research found a LATENT COMPILE BREAK in the
F-10 self-test — the metrics boundary probe called FftMetrics.Compute
with FOUR arguments (the signature has eight; the sandbox has no
dotnet, so no compiler ever saw it) — fixed to the real 8-argument
form and BANNED by the check; the first draft of check #301 died on
a Python escape (a \" inside a triple-quoted heredoc string ate the
backslash and produced a NameError at run time — caught by the
targeted runner before the battery); and one archaeology token
spanned a C# comment line break (re-pinned single-line). 6 new
self-tests (meter: 2961 = 2955 + 6 — the report's acceptance list:
all-zero, ideal sine, sinus+noise, harmonic distortion, all-NaN,
one far NaN, inconsistent fftSize, OutOfBand, NoNoiseBins). 10
negative tests, all caught. Battery: static 301/301. Stamp
R282.103 / 0.1.103.


## PART GPT-F14 — the front-end provenance law: the label reads the latch, not the mode string

**THE REPORT'S TRIGGERED-MESSAGE ITEM (P2, size S).** The FFT's live
hint told the user the triggered windows were 'RAW, pre-coupling'
while the trigger path has been coupling every window IN PLACE at
capture time since R260 (BUG-020 closed — ApplyChannelFrontEnd runs
before the history, the display, the measurements and the tap feed);
a stale scope comment ('BUG-020, open: no coupling/probe here yet')
kept the false trail alive for the next audit. The message
contradicted the data's own path — and the data itself proves it (an
AC-coupled tapped window's mean has drained to ~0; a DC-coupled one
carries the probe-recovered tip volts).

**THE LAW.** (1) The provenance is a FIELD, not a mode-string guess:
ChannelFrontEndState (Core/Signals, beside ScopeChannel) — an
immutable snapshot (Applied, Coupling, Probe, Scale, Offset, BwLimit,
Invert, Passthrough, Summary) built ONLY by
ScopeChannel.SnapshotFrontEnd(), which reads the SAME private fields
Process walks (never a parallel truth recomputed from the UI). (2)
The latch rides the FEED: the hub's FeedChunk gained the
provenance-naming third argument (the ScopeChannel instance whose
Process shaped this chunk) and latches its snapshot beside the data —
the silent 2-arg form is GONE, so a feed that does not name its front
end does not compile; null latches the honest RAW verdict
(ChannelFrontEndState.Raw()). All THREE scope feed paths (the AUTO
drain, the triggered windows, ProcessAcquiredChunk) pass _chanCfg[ch]
— the transformer itself. RunStarted clears the latch with the rings
(a new run re-names its state); RunStopped KEEPS it (the last block
stays analyzable with its provenance — the bench habit). (3) The
display law: the analyzer's source label reads FrontEndOf(channel);
the RAW/pre-coupling phrase appears ONLY when Applied is false;
otherwise the applied chain is NAMED (coupling, probe, scale —
'applied · AC · 10X · inverted', and the passthrough note when the
chain is the identity). (4) Remove DC is explained as what it is:
optional ANALYSIS preprocessing — never ADC/coupling compensation,
never proof of rawness (the old text sold it as 'the honest answer'
to a coupling question). (5) The passthrough verdict: the canon-
default chain (DC · 1X · no scale · no offset · no BW · no invert) is
a bit-exact identity, yet Applied stays true — the stage RAN, it is
armed, and a config flip applies to the very next chunk; the RAW
phrase stays reserved for a feed that BYPASSED the stage. (6) The
stale comment is rewritten at the feed site (the R257 text now states
the R260 truth and the GPT-F14 latch law).

Proven in tools/mirrors/mirror_gptf14.py — 6 proofs (T1 the snapshot
law; T2 the passthrough verdict — bit-exact identity yet Applied; T3
the report's own acceptance BY NUMBER: one DC-offset known-gain input
(1.0 V + 0.5 V sine behind a 10:1 probe) through DC coupling keeps
its 1.0000000 V tip mean while AC coupling drains it to 2.4e-16 V,
both carrying the same 0.3533 V-RMS tone, and the two snapshots name
their sides; T4 the RAW verdict + the display-law table — the RAW
phrase appears iff !Applied; T5 the immutability law — a latched
snapshot survives a later Configure; T6 the counterfactual by the
data — the OLD message contradicted the data's own coupling
signature). Check #302 (runs the mirror; pins the Core state and
snapshot tokens; the hub's latch, the 3-arg feed, the accessor and
the RunStarted clear; the BAN on the silent 2-arg FeedChunk; all
three scope feeds passing the transformer; the BAN on the stale
RAW/BUG-020-open comment; the analyzer's latch-read label, the
!Applied gate, the Remove-DC separation and the BAN on the old
message; the self-test tokens and the registration) + ONE amendment
(the P1-4 order pin: the feed now names its front end — the order law
unchanged). THE ROUND'S OWN TEETH: the negative battery caught the
check's own blindness TWICE — the first N4 attack only dropped a
comment while the law held (a non-attack), so the battery was re-aimed
at the REAL lie (a feed passing null — the RAW verdict for coupled
data), which the count pin catches; and the first check draft died on
the heredoc marker escape (the recurring backslash-n class). The
sandbox reset round itself cost a fetch+reset recovery (the branch
was re-fetched from origin) and the numpy reinstall the standing
procedure predicts. 5 new self-tests (meter: 2966 = 2961 + 5 — the
snapshot law, the passthrough verdict, the acceptance pair, the RAW
verdict, the immutability law). 10 negative tests + 2 variants, all
caught. Battery: static 302/302. Stamp R282.104 / 0.1.104.


## PART GPT-F15 — the tap-lock instrument, stage 1: measurement first

**THE REPORT'S TAP-LOCK ITEM (P2, size M–L, STAGE 1).** The big Tap
snapshot (a 2 MiB take at FFT N=262144) runs under the SAME
per-channel gate as the producer's CopyIn — and the report itself
says the redesign is NOT the first move: "instrument lock hold times
p50/p95/p99/max for CopyIn, SnapshotLatest, ReadNew and correlate
them with overflowDropped, GapCount, pull latency" FIRST; the
sequence-stamped shared buffer only if the lock is PROVEN the cause.

**THE LAW (the instrument).** (1) LockMeter (Core, beside
NumericGuard): a fixed 256-sample circular window of hold times plus
running count/total/max, recorded under the CALLER'S gate (the hub's
per-channel lock — the only writer; a meter that took its own lock
would measure itself), snapshotted to an immutable LockMeterReport
with NEAREST-RANK percentiles (r = ceil(p·n), the classic order
statistic — no interpolation: a p99 you can defend on a bench log).
The window is the RECENT shape (what a bench correlates with a
freeze); the totals keep the whole run. (2) The hub instruments its
three gated copies + the producer's WAIT — the correlations, on the
channel's own numbers: CopyInWait is the pull-latency correlation
(the drain blocks on the gate exactly as long as a reader holds it);
_lagSamplesTotal (the summed skippedFromOldest) is the overflow
correlation — the samples the ring wrapped past unread cursors, the
tap's own overflowDropped; GapSeq is the hole count. ReadNew and
SnapshotLatest split into wrapper + Locked core so the hold records
at ONE point (their pinned public signatures unchanged). (3) THE
EVIDENCE SURFACE: ScopeTapLockReport (all four meters + lag + gaps,
Describe() culture-stable); RunStopped logs one line per fed channel
("Tap lock stats CHn: feeds … · wait … · reads … · snapshots … · lag
… smp · gaps …" — the bench's acceptance readout at Fs=1MS/s, FFT
N=262144, STFT live); the FFT's own StopLive logs the session's
evidence beside its frames count (the per-session correlation — and
LockStats's real caller, the dead-code census's own demand); LockStats
stays readable after Stop (the rings do too). RunStarted resets the
meters with the rings (a new run is a new measurement). (4) THE
HONEST SCOPE: this is measurement, not a redesign — the arithmetic
 acquits the current gate of the naive charge (a single 2 MiB take
holds ~210 µs at 10 GB/s; at 1 MS/s the producer accrues ~210 samples
= 0.04 percent of the 524288-sample ring: one big take can never
overflow it); the risk is the REPEATED-hold shape, exactly what the
p99/max + wait + lag meters watch, and the redesign is justified only
by these numbers on a real bench.

Proven in tools/mirrors/mirror_gptf15.py — 6 proofs (T1 the
percentile law on the exact 0..100 ramp — nearest-rank, interpolation
forbidden; T2 the circular window — the last 256 vs the whole-run
totals, by number: p50=871/p95=987/p99=997/max=999, count 1000, total
499500; T3 the headline suspect by number — the 2 MiB take's ~210 µs
hold vs the ring's 0.04% fill margin; T4 the single-gate bound —
every wait is bounded by the concurrent max hold, the two meters
bound each other; T5 the honest verdict — the threshold function:
honest numbers (250 µs worst wait → 0.05% of the ring) ACQUIT, a
pathological 50 ms hold (10% of the ring) CONVICTS — only the bench
can produce the second kind; T6 the evidence line — every key the
report demanded present). Check #303 (runs the mirror; pins the meter
— the ranks line-led so a p95/p99 swap fails — and the hub's four
meters, the instrumented bodies, the wrapper signatures, the report
class, the four Resets, the RunStopped line-led log, the live caller
line-led in StopLive, the self-tests and the registration). THE
ROUND'S OWN TEETH: the dead-code census (R282u/v, his own standing
gate) caught LockStats with no caller — the on-demand read was dead
weight until StopLive's session-evidence log became its real
consumer; the using-census caught the missing 'using Enf.OcsFFT.Core'
(the hub's fully-qualified style dodged it until LockMeterReport
appeared unqualified); the negative battery caught the substring pin
(N6: a commented Log.Info still matched — re-pinned line-lead, twice,
because the first lead was indented 16 where the code sits at 24);
and the round's own brace surgery left an orphaned close-brace from
ReadNew's old lock block (the raw count caught it — 84/85 — before
any check ran). 5 new self-tests (meter: 2971 = 2966 + 5 — the
percentile law, the circular window, the empty meter, the immutable
report, Reset + the conversion law). 10 negative tests + 2 variants +
N11, all caught. Battery: static 303/303. Stamp R282.105 / 0.1.105.


## PART GPT build-fix — CS0136: the multi-declarator tail (his compiler, the round's meter)

**THE BREAK (his build, Core net472 + net10, exactly 2 errors).**
SelfTestCases.cs(32663/32701): CS0136 — a local named 'sum' redeclared
in a nested scope. THE SHAPE: the GPT-F05 method head declares SIX
WireFamily locals in ONE multi-declarator statement ('WireFamily raw =
..., rms = WireFamily.Rms, sum = WireFamily.Sum;') and the boxcar
sections (3)/(4) later open 'double sum = 0' inside their averaging
loops — C# forbids a nested block from redeclaring an enclosing
local (siblings are legal; nesting is not). Latent since the F-05
round: the sandbox has no dotnet, and this exact file had not been
compiled since. THE FIX: the two averaging accumulators are 'acc' now
(the boxcar average's own name); the WireFamily matrix is untouched.

**THE SCANNER'S OWN BLIND SPOT (closed the same round).** The
R282b CS0136 guard — the standing 'a static check for every error
class' law — ran over this very file and stayed GREEN: its declaration
regex registered only the FIRST declarator of a multi-declarator
statement; every name after a comma ('minmax', 'avg', 'skip', 'rms',
'sum') was invisible, so the method frame never owned 'sum' and the
nested declaration never conflicted. THE HARDENING: (1) _multi_declarators
— a depth-aware statement walker that registers every ', name =' /
', name ;' / ', name,' at paren/brace depth zero of the same
statement (lambdas, initializers and array/object literals carry
their commas at depth); the regex tail now accepts ',' too so a
no-initializer first declarator ('Type a, b;') enters the same path;
(2) the frame walker consumes the tail declarators with the same
method-body depth check. A SECOND find while validating: the
comment/string stripper ATE newlines inside multi-line verbatim
strings — every reported line number after one drifted (the user's
compiler said 32663; the old stripper said 32516 — 152 lines eaten by
earlier literals). All blanked regions now preserve newlines; clean
and file line counts are verified EQUAL, and the scanner's hits
report the compiler's own lines (the reconstruction hits 32668/32711
= the user's 32663/32701 + this round's comment lines exactly).

Validated BOTH WAYS (the round's own convention): the hardened
scanner over the fixed repo — CLEAN, zero false positives repo-wide;
over the user's exact reconstructed break — exactly 2 hits at the
true lines; the OLD tail proven blind on the statement itself
(['raw'], 'sum' ABSENT). The negative battery: N1 the user's exact
break, N2 a multi-declarator with initializer, N3 the no-initializer
tail (the first rewrite missed it — the regex had consumed the comma
the walker was waiting for; the `first`-entry fix closes it, caught
at unit level before the battery), N4 the original single-declarator
form (the regression guard) — 4/4 RED, clean tree CLEAN. No new
self-tests (a compile-time class; the scanner is the guard — the
meter stands at 2971). Battery: static 303/303 (check R282b hardened
in place, its registration amended — the class already had its
check; this round closed the check's own blind spot). THE ROUND'S
COSTS: the sandbox reset again (the fetch+reset+numpy recovery, the
standing procedure). Stamp R282.106 / 0.1.106.


## PART GPT build-fix 2 — CS0426: the sibling named through its sibling (his compiler, the round's meter)

**THE BREAK (his build, Transport net472 + net10, exactly 1 error — Core is
clean now, so Transport reached a compiler for the FIRST time).**
EnfDevice.cs(1422,52): CS0426 — 'The type name EnfDatagramInfo does not
exist in the type EnfProtocol'. THE SHAPE: GPT-F01 declared
EnfDatagramInfo as a namespace-level SIBLING of the static class
EnfProtocol (declared beside EnfStreamParser in EnfProtocol.cs), but
EnfDevice referenced it nested-qualified — 'EnfProtocol.EnfDatagramInfo' —
in ContinuityGapAxis's signature (his reported line) AND in the
OnDatagram local (line 1224, the same illegal shape; his compiler named
the signature site only — the class is the class, both sites are fixed).
Latent since the F-01 round: the sandbox has no dotnet and Transport had
never been compiled. THE FIX: both references are the bare sibling
'EnfDatagramInfo' now — exactly how EnfProtocol.cs itself uses it
(LastAccepted's field, the parser's commit).

**THE GUARD (a static check for every error class — check #304).**
check_gpt_cs0426_qualified_sibling scans every .cs file in the solution
in two passes: (1) the repo type index — every namespace block's
top-level class/struct/interface/enum/delegate declarations, with a
body-wide member identifier set per (namespace, type), partial
declarations merged; (2) every qualified pair 'X.Y' (a zero-consumption
regex, so chains A.B.C judge every adjacent pair), resolved against ITS
OWN file's namespace — the enclosing namespace's types shadow every
using, which is exactly the CS0426 resolution order. It fires when X is
a repo type in that namespace, Y is a namespace-level sibling, and Y is
not a member of X. THE ROUND'S OWN BATTERY BROKE THE FIRST DRAFT (the
pattern again): the body-wide member collection counted a token right
after a dot as a member — so a sibling referenced INSIDE its own type
('LockMeter.BuildInfo' inside LockMeter) collected 'BuildInfo' as a
"member" of LockMeter and self-blinded the guard; the dot-qualified
token is a member ACCESS, never a declared name, and is skipped now.
Validated BOTH WAYS: the user's exact tree (git HEAD of the fix) —
exactly 2 hits at 1224 + 1422, the signature line matching his
compiler's own; the fixed repo — CLEAN (zero false positives repo-wide,
INCLUDING the App/Charting projects his compiler has not reached yet);
N2 the self-referential sibling — caught (after the hardening); N3 a
real nested type through its owner (EnfDevice.PendingFrame) — stays
green; N4 the namespace-qualified form — stays green. 4/4.

**THE METER CORRECTION (an honest ledger): R282.106's PART said "the
meter stands at 2971" — digit transposition; the true count is 2270
(SelfTest.Check( in SelfTestCases.cs; R12 2265 -> R13 2270, the five
LockMeterTests; R14 2270, a rename-only round). This round adds no
self-tests either — a compile-time class; the scanner is the guard.
Battery: static 304/304 (the new check is #304). Stamp R282.107 /
0.1.107.


## PART GPT build-fix 3 — CS1729: the ctor invisible across assemblies (his compiler, the round's meter)

**THE BREAK (his build, the App project — Core, Transport, Licensing,
Charting and Core.Tests are all clean now; the App wpftmp compile hit
it).** OscilloscopeWindow.xaml.cs(5625,24): CS1729 — 'AcquisitionProvenance
does not contain a constructor that takes 9 arguments'. NOT an arity
drift: the ctor TAKES exactly those 9 — but it was INTERNAL, and the App
is a separate assembly; an inaccessible ctor is excluded from the
candidate set, so the compiler rightly reported "no constructor that
takes 9 arguments". The App's BuildTapProvenance is the design's OWN
single build site (the WireFamily doc: "the App maps the echoed
EnfProtocol.Tm* byte to this at the ONE build site") — the internal was
an F-05 authoring slip only a cross-assembly compile could catch.
THE FIX: the ctor is public — the honest contract for an immutable
(all-readonly) DTO; no other site needed touching (every other
construction lives inside Core).

**THE GUARD (check #305, the CS1729 class — ctor visibility/arity across
projects).** check_gpt_cs1729_ctor_arity indexes every top-level type's
constructors (accessibility + the optional/params arity shape, partial
declarations merged, structs always keep the implicit parameterless) and
judges every 'new X(' in the solution against it with project-of-file
visibility (public anywhere; everything else only inside its own
project) and namespace resolution (home namespace first, then the
file's using directives, then a unique repo-wide name; qualified names
resolve only through a real namespace path). THE ROUND'S OWN RUNS BROKE
THE FIRST DRAFT FOUR TIMES — the pattern of these rounds, and each fix
is unit-proven: (1) the arg-list and param-list walkers started depth
at 0 although the opening paren was already consumed — the first ')'
drove depth to -1 and never broke, so spans ran away across later code
(1614 phantom findings); depth starts at 1 now — the SAME anchor
arithmetic lesson as R282.106's comma bug. (2) the accessibility parse
used a $-anchored regex search whose first match is the EMPTY match at
position 0 — every ctor read 'private' (155 findings); the trailing
modifier tokens are walked directly now. (3) the comment/string stripper
blanked the QUOTES too, so a string argument looked like an empty
argument list — new StreamPump("") counted zero args (the ValidationError
family); the delimiters survive, only contents are blanked. (4) '<' and
'>' counted as depth in the argument comma counter — a ternary's '>'
ate every later comma (the 9-arg provenance call read 2); angles are
not depth in argument lists, and a generic with a comma inside the
arguments (Dictionary<int, double> in an argument) skips judgment —
indistinguishable from a separator without a real type parser, and
zero false positives outrank coverage. Validated BOTH WAYS: the user's
exact tree — exactly 1 hit at OscilloscopeWindow 5625 with 9 args (his
compiler's own site); the fixed repo — CLEAN; the negative battery 6/6:
N1 the user's tree, N2 an arity drift (10 args), N3 optional params
legal, N4 a params array legal (unbounded), N5 an arity only an
internal ctor covers called cross-project (the first battery draft
tested an arity the public ctor's optional range covered — the battery
was wrong, not the scanner), N6 zero args under the minimum. No new
self-tests (a compile-time class; the scanner is the guard — the meter
stays 2270). Battery: static 305/305 (the new check is #305).
Stamp R282.108 / 0.1.108.


## PART GPT build-fix 4 — his console run: 2965/6, all six are the TESTS' own bugs (his runtime, the round's meter)

**THE REPORT (his machine, the suite's first full run on this tree):
2965 passed, 6 failed.** THE VERDICT, case by case — production code was
RIGHT in all six; every failure was a test-authoring bug that only a
real run could expose (the sandbox cannot execute the suite):
(1) R193 the rack's own refusals — a stale message pin: the ctor says
"The rack sample rate must be positive and finite." (a later NaN/Inf
hardening), the test and the file's own doc header still pinned
"...positive." — pin aligned, both places.
(2) R191 the FRA refusals — the same drift class, same fix ("The
sample rate must be positive and finite."); a repo-wide sweep of every
"must be positive." pin found NO other member of the class.
(3) R248/F-02 the same datagram without the tail — the hand-built
fixture's CTL_RESPONSE chunk length was 0x06; len covers cmd+seq+status
+body = 3+2 = FIVE. The overlong length swallowed the data chunk's
first byte, the walk realigned onto 0x04 (an unknown chunk id) and the
"good" datagram was itself malformed — the reject check passed by
accident, the commit check could never pass. The byte is 0x05 now; a
Python byte-walk proves the fixed fixture parses CLEAN and the broken
tail still rejects (off+3 walks past a 37-byte datagram).
(4) GPT-F06 the park — an UNSATISFIABLE assertion: the order chain
requires four distinct events (drain-fault, borrower-exit,
drain-action, resources-action — his log shows EXACTLY that sequence,
the perfect walk) but the pin said ev2.Count == 3. Count == 4.
(5) GPT-F11 the survivor — the pin said the second feed emits one
frame; the streamer retains its buffer and emits ONE FRAME PER HOP:
feed 1 (256 samples) primes 1 frame, feed 2 leaves 192+256=448
buffered = frames at 64/128/192/256 = FOUR (his after=4 is the correct
arithmetic, reproduced exactly in Python). Pin == 4.
(6) GPT-F12 sinus+noise — the synthetic was OFF-BIN: F0=1000 with
Fs/N=46.875 puts the fundamental at bin 21.33, so Extract
(SearchWidthBins=0) hunted the ROUNDED harmonic bins 43/64/... while
the tones sat at 42/63/... — reproduced to the last digit of his log
(snr=33.1, enob=5.20, THD=0.0026, SFDR=20). Fs=51200 (df=50 Hz) puts
every order exactly on-bin; the mirror computes snr=33.125, enob=2.995,
THD exact to <1e-12, SFDR=60.000000000000. The title's ">60 dB /
>10 bits" was never computable from a 487-bin -60 dBc floor (the
code's own >30/>2.5 always were) — the title now says what the math
says.

**THE METER, CORRECTED HONESTLY (again, and this time both ways):**
his console total is 2965+6 = 2971 — R282.106's "the meter stands at
2971" was RIGHT; R282.107's "correction" to 2270 conflated two
different meters: 2270 is the STATIC count of SelfTest.Check( call
sites in SelfTestCases.cs, 2971 is the RUNTIME case total the console
reports (all files, loop-executed sites). Both are real; the console
total is the meter of record. This round changes no counts — six
assertions repaired in place, no cases added, no cases removed: the
next console run should read 2971 passed / 0 failed.

Validated BOTH WAYS where numbers exist: the F-12 mirror reproduces
his failing run digit-for-digit AND the fixed synthetic's every
conjunct; the F-02 byte-walk proves the fixture clean and the reject
path intact; the survivor's hop arithmetic reproduces before=1/after=4
exactly; his F-06 event log satisfies the fixed assertion verbatim;
both message pins are now byte-equal to the throw sites. Battery:
static 305/305. Stamp R282.109 / 0.1.109.


## PART GPT build-fix 5 — his bench: DAC2 sits flat (the Waveform Editor's channel B — a dead trigger in the port)

**THE REPORT (his bench): sending a waveform to DAC2 from the Waveform
Editor leaves the output flat — «انگار دیتا براش اعمال نمی‌شه» — while
DAC1 works. THE CHAIN AUDITED END TO END (his order: software AND
firmware, both channels): the editor IS structurally two-channel all
the way down — two independent stacks (A/B) with their own Send/Stop,
the wire names the channel in the SET_DAC config TLV AND in every
SET_DAC_DATA chunk header, the device engine (enf_dac.c) is per-channel
tables + per-channel echo, and the port maps ch B to DMA1_Stream3 /
DHR12R2 / its own pacing timer. THE BREAK IS ONE BIT: the port's
awg_cr_bits[1] wrote the channel-B trigger as TSEL 1 with the comment
"TSEL 1 = TIM2" — but on the STM32H7 (ST's own stm32h7xx_hal_dac.h,
fetched and verified this round) TSEL 1 is TIM1 and TIM2 is TSEL 2
(the table: 0 NONE, 1 TIM1, 2 TIM2, 3 TIM4, 4 TIM5, 5 TIM6, 6 TIM7,
7 TIM8, 8 TIM15). Nobody in this port starts TIM1 — so the AWG armed
TIM2, started TIM2, and TIM2's TRGO reached NOTHING: DMA never moved a
code, DOR2 froze, PA5 sat FLAT while the echo said RUNNING (the echo
reports the ENGINE's table, not the pin — the upload genuinely
succeeded). THE FIX: ch B's trigger bits are TSEL1_1 (TIM2) now; the
H7's own table is quoted at the map so the encoding never rides from
memory again (the file's own -p1a lesson, violated by R282m). Why the
boot diag tones still worked on PA5: TestTones paces BOTH channels from
TIM7 (TSEL 6, bench-proven) — only the AWG's ch B was dead.

**THE ROUND'S OWN DISCIPLINE CAUGHT TWO MORE BUGS — the battery ran FOR
REAL (gcc, the R279 law):** (1) the first edit put a DOUBLE BOM on
enf_stm32_port.c (a utf-8 read instead of utf-8-sig — the b35 class,
this time on firmware C): the port stub build died at line 1 before
any test ran. Normalized to the single BOM its siblings carry; the new
check now refuses a double BOM on every firmware source. (2) The port
stub battery itself had pinned the WRONG encoding as fact —
test_port_stub.c built cr_b from TSEL1_0 with the comment "TSEL 1 =
TIM2" (the stub mirrors whatever the port does; a wrong encoding
laundered as a passing test). The stub now builds ch B from TSEL1_1
AND a NEW layout-independent stub check extracts the TSEL FIELD VALUES
themselves (A = 6 = TIM7, B = 2 = TIM2) — a future one-bit slip in
either channel dies in the sandbox, not on his bench with a flat pin.

GUARDS (check #306, check_dacb_dead_trigger_encoding): the corrected
ch B bits pinned; the dead TSEL1_0 shape refused; the pacing map
{ TIM7, TIM2 } pinned (trigger bits and started timer must name the
SAME timer); ENF_DAC_CR_CH (TIM7 = TSEL 6) kept; the H7 table quoted
in the comment; every firmware .c/.h swept for double BOMs. Negative
battery 3/3 RED (the dead trigger back, the map drifted, the double
BOM). THE FIRMWARE BATTERY, RUN FOR REAL IN THE SANDBOX: host 160/160,
FFTA parity 27/27, port stub 115/115 (the new field-value law +1).
THE BOARD NEEDS A REFLASH — the fix is firmware. Battery: static
306/306. Stamp R282.110 / 0.1.110.


## PART R19 — the line-by-line audit round: both external reports vs. the tree (13 fixes, the honest stamp confession)

His order: «همه نکات پروژه رو در حال بررسی است، پس ریز به ریز
برسیش کن» — the two external audit reports (Report_gptAndClaude.txt,
the R282.55-era findings, and ReportClaudeV2.txt, the 13,566-line
line-by-line ledger written at R282.92) against the CURRENT tree
(R282.110). Every finding lands in one of three buckets: already
fixed (with a witness), real (fixed THIS round), or wrong/plan
(rejected with a witness). The critical chronology: V2 predates
T-31..T-48 — its S1-S8 findings were written BEFORE the transactional
parser (GPT-F02), the honest sample axis (GPT-F01), the provenance
work (GPT-F05), the finite-guard sweep (GPT-F10) and the build-fix
rounds; and the first report was already processed by E-1..E-4,
R282.69-72 and T-30. So the audit was re-run finding by finding, not
accepted wholesale.

**FIXED THIS ROUND (the still-open residue, 13 edits across 9 files):**

1. **THE WIRE-GRID RATE LAW (V2's P1, S2-01/S1-10/S5-08).**
   EnfDevice.EmitFrame stamped the frame with the REQUEST rate while
   the frame's own grid is the EFFECTIVE stream (the resolved echo
   rate for RAW, rate/K for AVG/RMS/SUM/SKIP, 2*rate/K for MINMAX —
   EnfProtocol.EffectiveSampleRateHz, the same law the taps'
   provenance header has carried since GPT-F05). Every
   _sources[ch].SampleRateHz reader — EdgeStreamTrigger,
   BuildAdvancedTrigger, the history entries, the session saves,
   SignalLab playback — lied by K (or K/2) in the aggregated modes and
   by the ladder delta off-ladder (110 kHz asked, 109 991 actual).
   The frame now carries the echo-verified property; the ternary falls
   back to the request rate only before any Configure (loopback
   harnesses).

2. **THE NON-FINITE GATEWAY FAMILY (S5-02/S4-01/S8-06/S6-04/S5-07/
   S2-04/S2-10).** double.TryParse happily parses "NaN" and
   "Infinity", and every downstream range check compares with < or > —
   both false for NaN — so the poison walked through as VALID: a NaN
   trigger level meant a "Single — ARMED" that never fired, with no
   message. One gateway per family, all NaN-safe now: the scope Parse
   (25+ boxes; the A-B window keeps its own "inf" shorthand, checked
   BEFORE Parse, and its +Inf fallback), the external offset (the
   scale already rejected NaN — the offset only rejected Inf), the
   deskew knob's range check in negated conjunctive form (NaN falls on
   the same zero the out-of-range values get), MaskLibField (WholeField
   inherits — (int)+Inf was undefined behaviour), ParseScalar
   (non-finite lands on the 0.0 the unparseable text gets), the SCPI
   SetSampleRate (NAMES the illegal value with -224 — Math.Log(NaN)
   used to kill every comparison and the scope silently ran the LOWEST
   ladder rung), AcquisitionRequest.Validate (a NaN rate can no longer
   pass to (uint)Math.Round(NaN)), and the StreamSimulator config (a
   NaN FramesPerSecond used to spin AdvanceTo forever).

3. **THE AVERAGER SURVIVES POISON (S3-03).** The EMA kept a poisoned
   index NaN forever (NaN + alpha*(x - NaN) = NaN; only Reset or a
   length change cured it). The new law skips a non-finite INPUT and
   re-seeds a non-finite ACCUMULATOR; finite streams are untouched
   (the mirror proves bit-equality over 20,000 steps — the guards are
   the only new code).

4. **THE ACQUIRED-STREAM RATE SITES (S7-01).** The deep ring holds the
   ACQUIRED (reshaped) stream — its clock is MeasurementRateHz(), not
   the wire rate. Three consumers stamped it with the wire rate
   (DrawZoom's ring branch, the frozen-rolling redraw, DeepMeasure): in
   HighRes every frequency read 2x and every period halved. Each
   consumer now rides the clock of the data it reads (the file branch
   keeps the header rate; the triggered-window branch keeps the wire
   rate — those windows ride the RAW grid, the R282as law).

5. **THE DECIMATED REFERENCE AXIS (S8-01).** The big-file reference is
   drawn decimated but was stamped with the file's full header rate —
   a stride-500 reference read its tone 500x fast and the triggered
   window asked for 500x its span. _refFs = header.SampleRateHz /
   stride now (stride 1 on the small-file path).

6. **THE TAP HEADER UNDER CAS (S3-07).** The four read-modify-write
   mutators (SetResolution, SetStreamRate, SetProvenance, RunStopped)
   built from a Volatile.Read then wrote — two racing mutators could
   each build from the same snapshot and one swap silently lost the
   other's field (a stop racing an announce resurrected Running=true;
   the FFT/STFT kept spinning on a stopped scope). CAS retry loops
   now; RunStarted keeps its single fresh write (a full replacement
   with no prior fields to lose).

7. **THE SMALL LAWS.** DeepRecorder.Cancel flips _closed/_stream under
   the same gate Append holds (the old unlocked writes could interleave
   into an ObjectDisposedException on the drain thread — S3-05).
   EnfProtocol.ReadF32 calls BitConverter.ToSingle(d, o) directly —
   the per-float scratch buffer was dead weight on the receive thread
   (ToSingle(byte[], int) exists on every TFM we ship; the old comment
   conflated it with Int32BitsToSingle — S1-06).

**THE ROUND'S OWN HONEST CONFESSION — the B33 stamp law was DORMANT
for fourteen rounds.** The docs stamped R282.97 through R282.110, but
BuildInfo.Id still said R282.96 and the App exe version 0.1.96 — a
crash log from any of those builds named the WRONG round (exactly the
attribution-by-guessing the B33 law bans). Both carriers are back on
the every-round law: R282.111 / 0.1.111, with a confession comment at
each site.

**GUARDS (checks #307-#310):** the wire-grid law (pins + the mirror
run); the non-finite gateway sweep (every site's token, the old
poison-permitting shapes banned, the self-test tokens pinned); the
acquired-rate sites (PROXIMITY pins — a raw count was blind to one
site reverting because the R282as export site also carries the call;
the round's own tooth); the small laws (exactly 4 CAS mutators +
exactly one fresh write left, Cancel under the gate, ReadF32's direct
call). The GPT-F05 check's three mutator pins were AMENDED to the CAS
shape (a law evolving, not a drift). THE MIRROR (tools/mirrors/
mirror_r19.py, 15 proofs): the EMA's old forever-NaN reproduced with
numbers, the new law's skip + re-seed, bit-equality over 20,000
finite steps; the per-mode rate table straight from the C# formula;
the 110 kHz pair (div 2182, the echo names 109 991 — integer math,
the C# law); the reference axis 500x (old) vs 1 ms peaks (new) and
the 2 ms window as 4 drawn samples (old: 1.0 s of file time); the
frozen-rolling axis in HighRes (old: 1 ms of empty axis beside a
2 ms record; new: the axis spans exactly the record). THE NEGATIVE
BATTERY: 12/12 RED (every fix caught with the bug reverted; N7 had to
be split into DrawZoom/DeepMeasure after the raw count came back
blind — the third, older MeasurementRateHz site). FIVE NEW
SELF-TESTS (3 Check + 2 CheckThrows — the console meter is expected
at 2976). The firmware was untouched this round (no firmware battery
needed).

**THE REMAINDER (for the next rounds, the biggest first):** S5-01
(the triggered live source reads "dry" as "exhausted" — the P1
candidate, an M-size blocking-adapter round), S3-02 (the recorder's
per-sample Append — block buffering), S3-01 (the periodic header
rewrite), S5-03/04/05 (the auto-sweep stall, DrawZoom's per-sample
indexer, DrawRefA's per-tick arrays), S6-02/S6-03 (the rolling
Average misalignment, the decimation fake gap), S7-02 (the file
trigger scan on the UI thread), S8-02 (the invisible Setup/Hold
clock level), S6-01 (the recorder stitches holes), S5-06 (the
session round-trip is incomplete — already in V2's plan), S4-02
(Ref A keeps no rate). REJECTED/WITH-WITNESS: S1-02 (the strict EOS
shape is pinned to the firmware reference by GPT-F03 — a future
extension dies LOUD as MalformedDatagrams, not silently), P0-1/P1-14
(superseded by the render-budget and crash-anatomy rounds), R6-1 (no
witness — the FRA log decade carries its own geometry), S4-04 (the
two-channel UI is the owner's decision — CH3 documented), P2-9 (the
bin floor — minor, documented). Battery: static 310/310. Stamp
R282.111 / 0.1.111.


## PART R20 — the live-source law: dry is "not yet", never "exhausted" (V2 S5-01, the P1 candidate)

The V2 audit's biggest surviving finding. StartTriggered wires the
sources DIRECTLY (DeviceStreamSource, no pump — the pump is rolling's),
and the ISampleSource live contract says Generate "returns what has
arrived — possibly none". But TriggeredAcquisition read an empty
Generate on the trigger channel as EXHAUSTED: the capture returned
"NO TRIGGER — tail shown (source exhausted or stopped)" while the wire
was flowing, the post-trigger loop broke with an "honest short post"
that was only honest for FINITE sources (the post samples were simply
still on the wire), and the pre-history reset on every UI retry. At a
slow timebase the window was short on EVERY capture — a 200 ms/div
window at 1 MS/s needs ~1 s of wire time for its post. The segmented
mode's pull loop carried the same dry-break class.

THE LAW — ILiveSampleSource (a new marker interface beside
ISampleSource): "a source whose stream is STILL ARRIVING; dry means
not yet, never finished".

  * DeviceStreamSource.WaitForData(timeoutMs): buffered data answers
    true immediately; otherwise Monitor.Wait under the ring's OWN gate
    — the check-then-wait is atomic under the lock, so an append can
    never slip past a waiter. Every append in OnFrame pulses, and
    Dispose pulses (a parked waiter leaves NOW, not at its slice
    timeout).
  * TriggeredAcquisition, all FOUR sites (CaptureMulti and
    CaptureMultiAdvanced, outer loop + post loop each): dry + live ->
    check cancel, wait ONE 20 ms slice (LiveWaitSliceMs), pull again.
    Cancel is re-checked between slices, so a Stop is honoured within
    one slice of the wire's silence and the teardown's 1.5 s trigger
    join always wins. Dry + finite -> the original break: file replay,
    the simulator and the generators do not implement the interface
    and their honest short post / exhausted-tail law is UNTOUCHED (the
    whole existing trigger battery runs on deterministic sources and
    passes unchanged).
  * The segmented pull loop (RunSegmentedCapture) carries the same
    law at its own dry site.

METERS: the mirror (mirror_r20.py, 11 proofs) — the post-completion
law with numbers (OLD 96 of 10,000 post; NEW exactly 10,000 over three
waits = 12.288 ms of the wire's own time, not a hang); the finite twin
keeps 96; the cancel exit bound (one slice past the Stop; the teardown
join always wins); the pre-history law (NEW 1,000 of 1,000 across a
silence; the OLD return-and-retry shape starved it to 900 — a
300-sample hole the history never saw); the slow-timebase bench (OLD
0 of 100 captures full, NEW 100 of 100). SIX new console self-tests
with three scripted sources (live-with-silence: window exactly
pre + post and the wait provably fired; finite twin: 10 + 4 = 14 the
honest short post; chunk=1 bit-for-bit identical ACROSS the wait — the
chunk-continuous law holds; the advanced path the same law; cancel
promptness — a never-delivering wire exits on cancel in a few slices,
never a hang). Console expected 2982. GUARDS (check #311): the
interface tokens, WaitForData's body (buffered-first + the Monitor
wait), EXACTLY two pulses (OnFrame + Dispose), BOTH paths x BOTH
sites pinned individually, the 20 ms slice pinned (a drift to 2 s
breaks the join promise), the bare dry-break shape banned, the
segmented tokens, the self-test tokens, the mirror run. The R251c
pin was AMENDED to the evolved interface list (a law evolving, not a
drift). NEGATIVE BATTERY 7/7 RED. Battery: static 311/311. Firmware
untouched (the law is host-side). Stamp R282.112 / 0.1.112.

## PART R21 — the durable recorder: one Write per 64 KiB block, a checkpoint header every 2 s (V2 S3-02 + S3-01)

Two surviving V2 findings on the deep recorder, one law.

S3-02 (the write storm): DeepRecorder.Append wrote EACH sample with
its own 8-byte _stream.Write — at 3 MS/s that is three million Write
calls per second of recording, each one a syscall boundary. S3-01
(the all-or-nothing header): the header slot (count, checksum,
"finished" flag) was written only in Close — a kill, a crash or a
power loss left a file whose header said ZERO samples: the whole
recording was unreadable, not just the tail. Worst case at a 10-minute
capture: 100 % of the data lost to a 0.333 % event.

THE BLOCK LAW (S3-02): Append stages into a 64 KiB byte block (8 192
samples) through a single long[1] cell + Buffer.BlockCopy — no
per-sample allocation, no per-sample Write — and the block lands with
ONE Write in FlushBlock. The FNV checksum folds the block's bytes
bit-for-bit in the same order the old per-sample law used, so the
on-disk bytes (and the checksum) are IDENTICAL to the old format: the
block law is a syscall discipline, not a format change. Mirror M1
proves it three ways (1-at-a-time, all-at-once, random chunkings ->
byte-identical payloads). Mirror M2: 3 MS/s is now ~366 Write/s — the
8 192 x reduction. The stream opens FileShare.Read with a 64 KiB
buffer: a growing recording is READABLE while it is being written
(pinned; a FileShare.None revert is a negative-battery case).

THE CHECKPOINT LAW (S3-01): a Stopwatch + a byte counter fire
FlushCheckpoint every 2.0 s or 64 MiB (whichever first). The order
INSIDE the checkpoint is law: FlushBlock FIRST (the staged bytes reach
the OS before any header claims them), then stream.Flush, then
WriteHeaderSlot(count, hash, "true") — the "interrupted" flag is the
string "true" while recording — then Flush again, Seek back to the
payload end, reset the clock. Close flushes the partial block and
clears the flag to "false". A zero-sample file (killed before the
first checkpoint) still carries the HONEST placeholder: count 0, the
real FNV offset-basis checksum, flag "true" — it opens as a valid
empty capture instead of a zeroed-header ghost. Worst case of a kill
is now the 2 s since the last checkpoint (0.333 % of a 10-minute
run); the mirror's kill shape: 21 384 samples on disk, 5 000
recovered from the last checkpoint, the post-checkpoint tail honestly
lost.

THE READER LAW (the header is the count's truth): Load/ReadHeader
validate the stored count against the payload length the OTHER way
round — payload SHORTER than the claim is a torn write (Corrupt);
payload LONGER (a post-checkpoint tail the header never counted) is
TOLERATED: the file opens, the checksum guards exactly the claimed
span, the trailing bytes set CaptureData.Interrupted /
CaptureHeaderInfo.Interrupted. The old strict law ("sample_count
mismatch" on any inequality, and the payloadLength % 8 shape) is
BANNED — those tokens are pinned as must-not-exist. The UI carries
the honest readout on BOTH open paths (lazy big-file and full load):
"Opened an INTERRUPTED recording — recovered N samples
(checksum-verified); the tail after the last checkpoint was lost."

KNOWN RESIDUAL RISK (pinned in the code comment): the header slot
rewrite is 1 035 bytes of non-atomic IO — a kill INSIDE that window
can tear the header itself; the checkpoint cadence keeps that window
rare and the flag stays "true" until the clean Close. A future round
could double-buffer the header; the risk is documented, not hidden.

METERS: mirror_r21.py, 14/14 proofs — M1 block identity (three
chunkings byte-identical, FNV order unchanged), M2 the syscall model
(3 M/s -> 366/s), M3 the checkpoint protocol (order, flag lifecycle,
the honest zero-sample placeholder, the torn-header residual), M4 the
reader truth table (torn-short rejected / trailing tail tolerated and
flagged / checksum still guards the claim / ranges clamp to the
claimed span). Self-tests: the block law (both extremes Load clean),
the mid-recording read (the file while the recorder still holds it is
a VALID capture, flagged interrupted — FileShare.Read made law), the
close shape (the finished file clean, flag cleared), the kill shape
(21 384 / 5 000), a flipped bit (still fails the checksum), a torn
write (a closed exact-length file cut 3 bytes — rejected). Check
family 2 840.

GUARDS (check #312): the block constants, the long[1] staging cell,
FlushBlock's one Write, the per-sample Write SHAPE BANNED, the
placeholder with the real FNV basis (a zeroed checksum banned), the
cadence tokens (MaybeCheckpoint call + both bounds), the
flush-block-BEFORE-header order, Close's flag clear, FileShare.Read,
the reader's truth table + both banned tokens, the readout pinned at
count == 2 (one path reverting used to be invisible), the self-test
tokens anchored at each Check's own PREFIX (a tail substring survives
the head being gutted — the first battery run caught that blindspot),
the mirror run. NEGATIVE BATTERY 9/9 RED — the first run was 6/9 and
taught the check its three blindspots (the tail-vs-prefix anchor, the
one-of-two UI paths, the missing cadence pin); the sharpened check
catches all nine. Battery: static 312/312. Firmware untouched. Stamp
R282.113 / 0.1.113.

## PART R22 — the big-file trigger scan leaves the UI thread (V2 S7-02)

The V2 audit's next survivor. The lazy open (a capture over 4 M
samples, header-only) aligned its view by walking the WHOLE payload
on the UI thread: 1 M-sample disk chunks fed sample-by-sample through
the stateful trigger, synchronously inside DisplayLazyCapture. A
500 M-sample file with no fire froze the window for the entire read
— tens of seconds to minutes, no progress, no cancel — and the
vertical re-render paths (the V/div slider, auto-scale) re-walked the
whole file on EVERY tick, because the trigger hit was never cached.

THE ENGINE (Core, new): LazyTriggerScan.Run — pure and caller-driven
(a loader callback the UI wires to CaptureFile.LoadRange), chunked at
ChunkSamples = 1 M (the lazy path's own old cadence, now ONE engine
constant), the cancel checked BETWEEN chunks (a cancel costs at most
one chunk of disk; the trigger state is never torn mid-chunk),
progress at chunk granularity, and the R182 REPORTED-position law:
the return is the position the trigger REPORTS, not the confirming
sample's index. The old lazy loop took t = start + i — for the
delayed-candidate triggers (HF reject, noise reject) that is the
reject width past the crossing, so those windows were misplaced; the
full-load path already carried the reported law, and this round gives
the lazy path the same truth. The engine's result codes are honest:
>= 0 the reported fire; -1 no fire in the whole span; -2 cancelled;
-3 the readable payload dried up (distinct from a silent no-fire).

THE UI LAW (the OnDeepMeasure pattern): StartLazyTriggerScan builds
the trigger ON the UI thread (it reads the boxes), then rides Task.Run
with a generation, a CancellationTokenSource and a 200 ms-throttled
one-line progress hint ("scanning for trigger… N% (Esc cancels)" — at
most 5 refreshes/s, the dispatcher is never flooded). The delivery
lands via Dispatcher.BeginInvoke ONLY if the job still owns the
screen: generation match + still the lazy capture + not running. The
decimated full view renders IMMEDIATELY (bounded strided reads — the
file is usable while the scan runs); the aligned window replaces it
on delivery.

THE CACHE LAW: the job is owned by its IDENTITY — (path, count,
trigger fingerprint) — not by each render. FileTriggerFingerprint
joins every control BuildFileTrigger reads into one comparable string
(the static check EXTRACTS BuildFileTrigger's control list and
requires the fingerprint to cover it — the list evolves with the
method, not by memory; a missing box would serve a stale window). A
re-render with the same identity reuses the cached hit (a bounded
window reload, zero payload walks — the V/div slider never re-reads
the file); a changed fingerprint is a new intent and walks again.

THE CANCEL LAW: Esc (only while a scan is actually in flight — the
PreviewKeyDown branch is gated on _lazyScanCts != null) cancels AND
REMEMBERS: the identity's cache entry becomes hit = -2, so a later
re-render serves the decimated view instead of silently restarting
the walk. Every screen-owning path retires the walk (cancel + take
the generation): Go-to-sample (an explicit jump is a stronger intent
than the pending auto-align), Run, Single, Clear, the window close,
and a fresh full load. The completed cache survives a retire — a
re-render of the same identity still serves instantly.

METERS: mirror_r22.py, 13 proofs — M1 the engine model (the 2.5 M
cadence 1 M + 1 M + 500 K with monotone progress; the cancel at
exactly 2 loads; the dried -3; the negative-count guard; a fire stops
the loads inside the fire chunk and that chunk is not
progress-reported), M2 the R182 law across a chunk boundary (the step
on chunk 1's LAST sample: the engine reports the crossing at
1 048 575, the old shape took the confirming 1 048 624 — misplaced by
the 49-sample reject width; the engine and the full-load law agree),
M3 the UI-ownership model (the 500 M no-fire file: the old freeze is
the whole walk — 477 chunk loads, 4.0 GB on the UI thread before a
pixel; the new UI-thread read is bounded by the RENDER budget —
200 000 strided samples + the 2 M window = 17.6 MB, ~227x less; the
hint refreshes at most 5x/s; an Esc is honoured within one 8 MiB
chunk), M4 the cache identity (the identity table; 10 re-renders: the
old shape 4 770 chunk loads, the new shape 477 + window reloads =
497, ~9.6x less disk; the remembered cancel).

SELF-TESTS (DeepMemoryTests): the null loader/trigger and negative
count rejections; the R182 law with the step on chunk 1's last sample
(confirmed 49 samples into chunk 2 — the engine returns the crossing,
the message carries both numbers); the cadence (3 loads, monotone
progress, no fire -> -1); the cancel between chunks (-2 after exactly
2 loads); the dried loader (-3); the disk-backed wiring (a real
.enfcap walked through LoadRange chunks vs the same samples fed
one-shot in RAM — bit-exact identical fire at 1 100 000, inside
chunk 2). Check family 2 848.

GUARDS (check #313): the engine tokens (the chunk constant, the
cancel-between-chunks shape, the dried -3, the reported-position
return, the progress call, the three argument guards), the UI wiring
(the generation field, the CTS, the six methods, the engine call with
the LoadRange delegate, the delivery guard with all three owners, the
200 ms throttle, the Esc gate, the cache identity branches, the
remembered -2, the honest statuses), the OLD walk shapes BANNED (the
loop-local Chunk constant, t = start + i, the Feed(start + i call),
all seven retire hooks pinned individually, the fingerprint coverage
law (extraction, not enumeration), the eight self-test prefixes, the
mirror run. NEGATIVE BATTERY 10/10 RED on the first run — the R21
lesson (prefix anchors, both-path pins, cadence pins) was applied
BEFORE the battery this time. Battery: static 313/313. Firmware
untouched. Stamp R282.114 / 0.1.114.

## PART R23 — the setup & hold clock surface (V2 S8-02, and the edge twin)

The V2 audit's UX finding: the Setup & Hold trigger's CLOCK LEVEL was
invisible. UpdateTriggerControls showed the shared level row only for
types 0/1/4/5/6; the SetupHoldTrigPanel carries Data, Data level,
Setup, Hold — no clock level; yet BuildAdvancedTrigger case 11 read
the clock level from that same HIDDEN box (rawLevel). The user could
neither see nor change the voltage the clock is sampled against — it
silently rode whatever the last level family left behind.

THE TWIN (this round's own catch, the same disease one control over):
the CLOCK EDGE. Case 11 passes _trigEdge to the engine while the edge
combo was hidden for type 11 too — a stale "Rising" silently blinded
the trigger on a falling-edge clock.

THE LAW (the R171 family catalog, restored — "each family shows
exactly the boxes it reads"): type 11 joins the level families AND
the edge families. The level label swaps to "Clock level:" for type
11 (the row's ROLE is named; every other family keeps "Level:"), the
label carries the clock-threshold tooltip, and the edge combo carries
the clock-edge tooltip. The wiring is untouched and PINNED: the case
11 ctor still takes rawLevel (the visible row's value) and _trigEdge
(the visible combo's) — visibility and wiring name the same two
inputs.

THE ENGINE WITNESS (self-tests h/i, the numbers): a ringing clock
edge that only reaches 0.7 V is a REAL rising edge at the stale 0.5
level (the data move at 19 sits in its setup window (18, 20] — the
trigger FIRES at sample 20 on a clock that never really toggled) and
is correctly ignored at the honest 1.2 level (the real edge at 40
finds the data long settled — never fires). The spurious fire rides a
ring at 58 % of the intended threshold: an invisible level is not a
neutral default, it is a WRONG instrument. The edge twin: a
falling-edge clock is BLIND under a stale Rising (its only priming
edge at index 0 finds no data edge to convict) and convicts at 30
under Falling. FIXTURE LAW (the mirror's catch, before any battery
ran): the engine counts the priming sample as an edge in the
direction of whatever side it starts on — a 0.0-start data line
plants lastDataEdge = 0 and the index-0 window fires; the edge
fixture's data line starts EXACTLY at its level (0.5 — neither above
nor below, nothing armed) so the transition at 29 is the only data
edge.

METERS: mirror_r23.py, 10 proofs — M1 the stale-level disease with
numbers (fires at 20 / never; the 58 % ring), M2 the edge twin (blind
Rising / convicting Falling, one combo position apart), M3 the
visibility matrix (the OLD matrix hid 2 of setup & hold's 7 inputs
while still reading them, every other family already exact; the NEW
matrix reads == shows for every family, row 11 the only change), M4
the label law (one relabel site, no collateral). GUARDS (check #314):
the visibility tokens (both matrix lines, the label swap, both
tooltips), the OLD hidden shapes BANNED (the exact old lines with
their terminating semicolons), the case-11 ctor wiring pinned (the
visible inputs ARE the wired inputs), the self-test prefixes, the
mirror run. NEGATIVE BATTERY 6/6 RED. Battery: static 314/314.
Firmware untouched. Stamp R282.115 / 0.1.115.

## PART R24 — the AUTO sweep handoff leaves the UI thread (V2 S5-03, the needs-stall class)

The V2 audit's finding: OnAutoSweepTimer ran the whole AUTO sweep
handoff ON the UI thread — _stopTriggered = true; task.Wait(250); (up
to 250 ms of UI freeze per sweep, and a DispatcherTimer handler that
long starves its own 120 ms ticks, the census skip class), then,
REGARDLESS of the wait's outcome, AutoSweep() pulled straight from
_sources and a new capture task was armed with the flag cleared.

THE REVIVAL DISEASE (the finding's core): the capture loop's head was
while (!_stopTriggered) with NO generation check. A task that missed
the flag's 250 ms window (a stall — the wire silent just long enough)
was REVIVED by the flag clearing and lived forever: three consumers
(the stalled task, the new task, the sweep) then divided one stream.
The stalled task's share was pure theft — its results were dropped by
the generation guard, but the samples were gone.

THE LAW (three parts):
  1. THE HANDOFF RIDES A WORKER. The tick sets the in-flight gate and
     the stop flag, snapshots the old task and the generation, and
     hands EVERYTHING to Task.Run(RunAutoSweepHandoff). The worker
     waits the old task (the same bounded 250 ms — on the worker now),
     then marshals back: AutoSweep + rearm only if this handoff still
     owns the run (generation + running + autoMode). A task that will
     not exit DEFERS the sweep — the honest outcome, no third
     consumer, no theft — leaves the flag UP (the wedged loop keeps
     seeing it), frees the gate, and the next tick retries (the
     retry period is ~360 ms in the model: the 250 ms handoff plus
     the 120 ms cadence). The UI thread was blocked 0 ms throughout.
  2. THE GENERATION RIDES BOTH LOOP HEADS.
     while (!_stopTriggered && generation == _triggerGeneration) — in
     CollectTriggeredWindows AND the segmented pull loop. A task that
     missed the flag window still exits at its NEXT iteration once a
     newer arm owns the run: the exit needs no flag window at all,
     the generation is the second, independent channel. The revival
     disease is dead by construction.
  3. THE IN-FLIGHT GATE OWNS THE CYCLE. The old tick head
     (if (_stopTriggered) return;) is GONE — it would deadlock the
     retry path (a wedged task keeps the flag up; the tick must still
     be able to retry). The gate is freed on every leave: the
     stale-run leave, the deferred leave, the completed leave.

METERS: mirror_r24.py, 13 proofs — M1 the UI block by scenario (fast
0/0, slow 200/0, wedged 250/0 ms old/new; the 250 ms handler starves
~2 of the timer's own ticks), M2 the three-consumer division with
numbers (30 000 samples: the display path saw 10 000 = 33%, 20 000
stolen; the new shape: 30 000 visible, 0 stolen), M3 the revival law
(the old task that missed the window runs FOREVER; the new task exits
within one iteration of waking, <= wake + the 20 ms live slice; the
exit needs no flag window), M4 the defer protocol (the retry period
360 ms, the hint ~2.8/s, the outcome table: fast/slow -> sweep +
rearm, wedged -> DEFER; the wedged path never arms a new task and
never clears the flag — the old shape did BOTH at 250 ms).

NO NEW SELF-TESTS (an honest note): this round changed APP
orchestration, not a Core engine — there is no console-testable law
in it. The witnesses are the mirror (the protocol model, with
numbers) and the static check (the shapes). The E-1a/R159a precedent:
orchestration rounds are check+mirror rounds.

GUARDS (check #315): the handoff tokens (the gate field, the tick's
gate check, the Task.Run handoff, the worker's bounded wait, the
exited gate, the stale-run guard, the defer hint, the rearm's
three-line sequence), the ORDER law (AutoSweep must come AFTER the
exited gate), the deferred path must NOT clear the flag and MUST free
the gate, BOTH loop-head generation checks pinned individually, the
OLD on-UI shapes BANNED (Task task = _triggerTask; and task.Wait(250)
— the exact old lines), the gate freed on >= 3 leaves, the mirror
run. NEGATIVE BATTERY 8/8 RED (the handoff back on the UI, the exited
gate bypassed, both loop-head checks dropped, the deferred path
clearing the flag, the deferred path keeping the gate, the old
synchronous shape fully restored, the tick's gate removed). Battery:
static 315/315. Firmware untouched. Stamp R282.116 / 0.1.116.

## PART R25 — the render loop's two per-tick diseases (V2 S5-04 + S5-05)

Two findings, one loop — the UI render tick.

S5-04 (the locking-indexer walk): DrawZoom read the deep ring one
sample at a time through the LOCKING INDEXER —
`_zoomScratch[i] = ring[start + i]`, and every indexer hit takes the
ring's leaf gate and a modulo. At the default span (count/8, ~125k
samples of the 1 M ring) that is 125 000 locks per tick — at 60 fps,
~7.5 M locks/s on the UI thread (several ms per tick; up to 25 ms at
large spans). THE FIX: R257's own primitive was already in the tree —
`CopyTail(dest, skipTail, count)`: ONE lock, two memcpys, no
per-sample modulo. The zoom window [start, start+span) ENDS
(fromEnd - span) samples before the newest — exactly CopyTail's
skipTail; the call is the audit's own suggested shape. No new Core
code: the primitive's correctness is already proven by the R257
self-tests (the skipTail windows, the greedy clamps).

S5-05 (the per-tick allocations): DrawRefA allocated window-sized
arrays on EVERY tick — xs (the sample-index axis!), live, xs2, diff,
each up to _displayWindowSamples (over 1 M samples at a slow timebase
= 8 MB each): LOH churn and gen2 pressure, ~1.44 GB/s at 60 fps in
the difference state. THE FIX: three REUSED scratches. The axis is
LENGTH-PURE — rebuilt only when the reference's length changes (21
ticks with one length change: 2 builds, not 21); live/diff are
length-guarded scratches; SetParametricData copies into SciChart's
own series (the R234 one-series law), so reuse cannot alias a later
frame. Steady-state allocation: 0 bytes per tick, in both states.

METERS: mirror_r25.py, 13 proofs — M1 the lock counter (a wrapped 1 M
ring: the old shape took 125 000 gate acquisitions for one default
window, the new shape takes 1; at 60 fps, 7.5 M locks/s -> 60/s, a
125 000x reduction; the cursor window and 200 random clamped windows
agree with the indexer's truth), M2 the seam (a window straddling the
physical capacity boundary reads the logical order through the
physicalStart split — identical values, one lock), M3 the allocation
model (the old overlay state 8 MB/tick, the difference state 24
MB/tick — each array 94x past the 85 kB LOH threshold; the new shape
0 bytes/tick steady-state; the churn 1.44 GB/s -> 0; the axis rebuild
law 21 ticks -> 2 builds), M4 the semantics preserved (the difference
values and the axis are the identity the old code computed — the
scratch swap changed WHO owns the arrays, not one value).

NO NEW SELF-TESTS (the honest note, the R24 precedent): the round
reused an already-tested Core primitive and changed UI ownership of
buffers — the witnesses are the mirror (the ring law reproduced with
the C# modulo math, plus the allocation model) and the static check
(the shapes). Check family stays 2 850.

GUARDS (check #316): the DrawZoom CopyTail call with the skipTail
law, the old locking loop BANNED, the R257 primitive's own tokens
pinned (the signature + the physicalStart seam math — the zoom now
stands on it), the three scratch fields, the length guards, the
CopyTail live pull, BOTH SetParametricData sites named by their
scratches, the four old per-tick allocation lines BANNED (the `var`
shapes — the one legal `new double[_refA.Length]` lives inside the
axis length guard), the axis rebuild must live INSIDE its guard, and
DrawRefA may not allocate beyond the three guarded scratches. NEGATIVE
BATTERY 7/7 RED (the loop back, both states' allocations back, the
guard removed, the per-tick scratch allocation, the live pull through
the locking indexer, the axis/diff swap). Battery: static 316/316.
Firmware untouched. Stamp R282.117 / 0.1.117.


## PART R26 — the S6 cluster: the rolling modes' engines + the anchor's
rounding disease (V2 S6-02 + S6-03)

Two findings, one stream — the ROLLING drain.

S6-02 (the wrong engines): Average and Envelope in ROLLING ran the
ACQUISITION-ALIGNED engines on an unaligned stream. The aligned
Averager mixes sample i of each acquisition window with sample i of
the previous one — but a rolling stream's slices are not acquisitions:
4096-sample slices of a 1 kHz sine at 1 MS/s shift 96 samples per
slice, so the aligned mean IS a sinc-like filter that kept ~20.7% of
the amplitude (the mirror's steady-state number, 0.207 — the audit's
acceptance test: Vpp within 1% of the Sample mode; the old engine was
at 20.7%). The aligned Envelope drew the min/max across whole
acquisitions — on a rolling stream that is the full +/-A band
(0.998 of the sine's span), a band, not an envelope (the stream one
hugs at 0.047). THE KEY DISCOVERY: the Triggered path NEVER used these
engines (its windows are RAW), so the aligned pair was only ever alive
in the unaligned contexts (rolling + AutoSweep) — exactly where it was
wrong. THE FIX: two new Core engines, and the rolling drain rides
them: StreamAverager (the EMA in TIME — the exponential mean
sample-to-sample across the whole LIVE stream, alpha = 2/(N+1), the
noise law 1/sqrt(N) intact, non-finite inputs skipped and the
accumulator reseeded, chunking-invariant bit-identical) and
StreamEnvelope (the sliding min/max of the last N SAMPLES — two points
per pair, the count preserved (the R282as full-rate law), a monotonic
wedge queue, the odd tail carried across chunks so every sample is
seen exactly once). The aligned engines STAY (the Triggered contract
is untouched); the DisplayHint texts now tell the truth about which
law is running (the EMA's corner at fs/(pi*(N-1)), the envelope's
N-sample glitch memory).

S6-03 (the anchor's rounding disease): the output-grid anchor was
ROUNDING-driven — wireStart = (wireStart + D/2)/D after decimation —
but the lossless decimator CARRIES partial groups across chunks, so
the rounded anchor jitters by +/-1 output on a continuous stream. At
D=3 with 64-sample slices the old starts read 0, 21, 43(!), 64
against ends 21, 42, 65 — a FALSE NoteGap(1) every few chunks (333
false gaps AND 333 one-sample overlaps per 1000 chunks in the mirror),
cutting the FFT's ReadNew and jittering the mirror's epochs; the
HighRes twin (the x2 reshape) fired the same disease on every OTHER
odd-length chunk (50/100). THE FIX: the anchor is CONTINUITY-driven.
The verdict rides the RAW grid: on a continuous raw stream the output
start IS the previous output end (the carry's own arithmetic — the
output counter cannot disagree with itself); a gap is declared only
when the RAW grid really jumped, and its size is
ceil(missing/rawPerOutput) (a real 5-raw-sample hole at D=3 reads 2
output samples — never zero, never rounded away). The raw-per-output
ratio (D, x2 for HighRes) is tracked per channel (_tapWireRatio/
_tapRawWireEnd), a rate or ratio change rebases (floor at the raw
start), and the counters are maintained UNCONDITIONALLY (the anchor is
stable whether or not the FFT listens). Five older pins were amended
to the new law (E-3's R3-2 rounding, R282as's wire-clock units,
R282aa's mirror A3, R282at's StreamEnvelope retirement ban — the new
ScopeAcquisition.StreamEnvelope is a different engine; the retired
display-decimation shapes stay banned by their own tokens — and P1-4's
ledger/order law).

METERS: mirror_r26.py, 12 proofs — M1 the false-gap autopsy (the OLD
anchor: 333 gaps + 333 overlaps per 1000 continuous chunks at D=3/64,
every gap exactly 1; the NEW law: zero; the HighRes odd-slice twin
50/100 -> 0), M2 the real holes (ceil: 5->2, 9->3 output samples; the
HighRes twin on odd 63-sample slices), M3 the disease measured (the
aligned averager kept 0.2073 of a 1 kHz sine's Vpp where the stream
one holds 0.9987 — the audit's 1% acceptance PASSES; the aligned
envelope's 0.998 band vs the stream's 0.047 hug), M4 the engine laws
(the 1-sample glitch stays visible exactly N=16 points; the noise law
1/sqrt(N) in time; chunking invariance bit-identical on random splits).

SELF-TESTS: 7 new Checks (2850 -> 2857) — the audit's acceptance
(Vpp within 1% of Sample mode), the disease measured on the aligned
engine, the noise law, the 1-at-a-time vs whole-feed equivalence, the
glitch's N-point memory, the envelope's sine hug, and the
random-split chunking invariance.

GUARDS (check #317): the stream engines' own tokens (the alpha ctor,
the non-finite skip/reseed, the monotonic wedge, the odd-tail carry,
the unordered NaN verdict), the aligned engines must STAY, the UI
wiring (the field types, the constructions, the mode swap, the call
sites' shape), the honest DisplayHint texts, the anchor law's tokens
(rawStart/rawPerOutput/the rate-ratio rebase/the ceil conversion/the
continuous branch/the counter maintenance), the two old rounding
shapes BANNED, and the 7 self-test prefixes. NEGATIVE BATTERY 11/11
RED (the aligned engine back in any of the three wiring sites, both
rounding shapes back, the continuous branch back to rounding, the ceil
degraded to floor, the counters unmaintained, the old false hint, the
carry dropped, a self-test token removed). Battery: static 317/317.
Firmware untouched. Stamp R282.118 / 0.1.118.


## PART R27 — the recording's honest ledger (V2 S6-01)

The old recorder SEWED every hole shut: `recCapture.Append(chunk)`
wrote the samples back-to-back and ignored the wire index entirely, and
the .enfcap format (even after R21) had no hole concept. A recording
with a 1000-sample hole read back as a fabricated continuous waveform —
a phase jump in every later FFT/STFT window (the mirror's number: a
733-sample hole at 1 kHz/1 MS/s puts every post-hole sample 263.88° of
phase away from where a continuous read puts them; max error 1.488 of
the +/-1 amplitude). And the recorded chunk had already been through
decimation/PeakDetect/HighRes/Average, so "a channel recording" in
those modes was never the raw stream — the file said nothing about
what the samples were.

THE LAW (the audit's own shape, on the R26 anchor's shoulders):
* THE FEED: the drain notes every REAL hole BEFORE the Append that
  follows it — `NoteGap(gapOut)`, the R26 anchor's own output-grid
  verdict (one law, one arithmetic with the tap: raw 1000 at D=3 notes
  334 file samples). The rebase branch (rate/ratio change) and the
  ledger-less sources note NOTHING — no fabricated holes; a mid-run
  basis change is S7-03's own finding, not silently folded here.
* THE LEDGER: the header carries `gaps: [[index, missing]...]` in the
  FILE's own sample grid, `gaps_total_missing` (the exact sum of EVERY
  hole), and `gaps_truncated` beyond the 256-entry cap (the FIRST
  entries ride verbatim — the earliest holes stay exact). The count
  law: sample_count + gaps_total_missing = the stream's own produced
  count. A note before any sample was appended is ignored (the hole
  predates the recording); missing <= 0 is the hub's own no-op.
* THE DECLARATION: the run's provenance rides the header (the GPT-F05
  contract the tap header and CaptureFile.Save already carry — the
  acquire mode, the decimator, the average depth) plus the audit's own
  `source_params.acquire_mode` key. An Average recording says
  ExponentialMean N=16, a HighRes one says BlockMean at the halved
  rate, a PeakDetect one says PeakEnvelope — never a raw pose.
* THE SLOT: 1024 -> 20480 bytes. Every reader derives the payload
  offset from the 4-byte length field (verified: Load, ReadHeader,
  LoadRange, LoadDecimated — no hardcoded 1035 anywhere), so old
  readers open the new files and new readers open the old ones; the
  R21 offset arithmetic rides the ReservedHeaderBytes symbol. The
  writer's own indentation arithmetic at the WORST legal ledger (256
  pairs, 19-digit missing, the provenance + every optional key) is
  17 596 bytes — fits with margin; an over-budget header THROWS
  loudly, never a corrupt file.
* THE READERS: the ledger is parsed and VALIDATED on both paths (Load
  and the header-only big-file open) into the typed CaptureGap[] —
  missing <= 0, out-of-span indices, BACKWARDS (non-monotone) entries
  and totals mismatches are CORRUPT (a file that misnames its own
  holes never loads as truth). THE GRID LAW (the mirror's own catch):
  the indices live in the FILE's grid, not the raw grid — the first
  draft enforced a raw-grid overlap rule that would have rejected the
  writer's own (400,1000),(800,733) output as corrupt.
* THE READOUT: both capture-open paths say the holes out loud — one
  line joining the R21 interrupted readout: "Recorded with N holes — M
  samples missing (marked in the header)".

METERS: mirror_r27.py, 14 proofs — M1 the count law (both grids), M1b
the ratio conversion, M2/M2b the sewn seam measured (263.88°), M3 the
truncation law, M4/M4b/M4c the slot budget + the belt, M5/M5c the
offset law both ways, M6/M6c the feed law (one assignment site, the
order anchor -> note -> Append), M7/M7b the validation matrix.

SELF-TESTS: 11 new Checks (2857 -> 2868) — the count law, the
provenance carry, the sewn seam measured, the truncation law, the
no-op laws, NoteGap-after-Close, the mode declarations, the legacy
3-arg shape, crash recovery (the checkpoint keeps the ledger), the
slot belt at 11-digit magnitudes, and the reader's corruption verdict.

GUARDS (check #318): the recorder's tokens (the slot, the cap, the
note's own no-op laws, the ledger fields, the honest keys, the F-05
provenance, the belt), the empty source_params dict BANNED, the
reader's typed ledger on BOTH classes + the full validation matrix
(the monotone condition itself pinned), the drain's feed (one
assignment site — a fabricated rebase gap is structurally banned — and
the anchor -> note -> Append order), the arm site's 4-arg ctor, both
open paths' holes sentence with the R21 readout undisturbed, and the
11 self-test prefixes. NEGATIVE BATTERY 13/13 RED (the note removed,
raw units fed to the file-grid ledger, the note moved after the
Append, a fabricated rebase gap, the provenance-less ctor, the empty
dict back, the mode key removed, the cap removed, a pre-recording hole
recorded, a backwards ledger accepted, the big-file path blinded, the
sentence silenced, a self-test token removed). Battery: static
318/318 (the R177a literal-style check caught a real missing-quote
CS1003 in the round's own parser text before the battery ran).
Firmware untouched. Stamp R282.119 / 0.1.119.


## PART R28 — the COMPLETE session round trip (V2 S5-06)

The .enfsession round trip was incomplete: BuildSessionDocument and
ApplySessionConfig never carried the acquisition front end. Coupling,
probe (x1/10/100/1000), invert, BW, deskew per channel; the acquire
mode and the average count; sinc; the memory depth; the ADC sample
time; the transfer family and K; the trigger coupling and the reject
knob; the display mode — NONE of it rode the file. Opening a session
and re-running silently measured with probe x1 and DC coupling again:
different numbers, no warning. Only the external scale/offset and part
of the trigger family came back.

THE LAW (the audit's own key list, verified against the current tree —
every named control exists and none was in the session):
* 21 new keys ride the config: session_schema (the migration anchor,
  2; a schema-1 file simply lacks the new keys and the
  ContainsKey-guarded restores keep the defaults — the re-save then
  writes them at the default values, the file grows honestly),
  chN.coupling/probe/invert/bw/skew for both channels, acq.mode/
  avgcount/sinc/memdepth, adc.smp, xfer.mode/xfer.k,
  trig.coupling/trig.reject, display.mode.
* The saved values are the EFFECTIVE truths, never the raw text and
  never a stale index: the deskew is _chanSkew*1e9 (the handler's own
  post-clamp truth — NaN and |v|>1e6 ns already became 0), the N is
  _avgCount (the box's own [2,512] clamp — 9999 saves as 512), and K
  is 1 BY LAW on RAW (the run-start path forces it; the disabled
  combo's STALE index — the user's last non-RAW pick — never rides
  the file). The xfer.k restore maps the VALUE back to the combo index
  and only when the mode is non-RAW (the RAW pin already zeroed and
  disabled the combo).
* The ORDER is the law inside Apply: avgcount BEFORE mode (the mode
  event builds the stream engines with the right N), xfer.mode BEFORE
  xfer.k (the RAW pin), trig.coupling BEFORE trig.reject (the reject
  knob's unit rides the coupling).
* The double restores ride the R format (bit-identical re-save across
  locales); the audit's own acceptance holds — twist every knob, save,
  reset to defaults, restore, re-save: the two documents are
  IDENTICAL.

METERS: mirror_r28.py, 9 proofs — M1/M1b the closure per value type
(the R law on nasty doubles incl. the denormal and the max; the clamp
idempotence), M2/M2b the K VALUE law (the stale-index disease an
index-save would carry: K=32's index 4 dies at the RAW pin; the value
save closes all 36 (mode,K) pairs), M3 the order law, M4 the legacy
normalization (schema-1 -> defaults -> stable schema-2), M5 the
audit's acceptance executed on a fully twisted bench, M6/M6b the key
inventory + the effective save laws pinned in the source.

SELF-TESTS: 2 new Checks (2868 -> 2870) — all 21 keys round-trip the
FILE bit-exactly (the JSON layer's own R law, with the nasty doubles
1e-9 / 263.88 / -0.000123456789012345), and save(load(save)) is
bit-identical (the acceptance at the file layer).

GUARDS (check #319): all 21 save keys + all ContainsKey restore sites
(the channel keys through the r28p prefix shape), the schema anchor
value, the three EFFECTIVE save laws, the K value->index restore with
its non-RAW guard, the three order laws, both double restores' R
format, and the 2 self-test prefixes. NEGATIVE BATTERY 12/12 RED (a
channel save key removed, a scalar restore removed, the K index-save
back, the K restore unguarded, the order swapped, both raw-text saves
back, the schema anchor removed, the R format dropped, two more
restores removed, a self-test token removed). Battery: static
319/319. Firmware untouched. Stamp R282.120 / 0.1.120.


## PART R29 — Ref A keeps its own grid (V2 S4-02)

OnRefACycle stored only the raw volts (_refA) and the channel. If the
rate, the decimation or the acquire mode changed after the store,
"live - reference" subtracted two DIFFERENT sample grids index-by-index
and produced a fabricated drift with a straight face — verified on the
current tree (the R25 scratches and the R282as rate laws never touched
the store). The mirror's numbers: an UNCHANGED 1 kHz sine stored at
1 MS/s and read at 500 kS/s swings 1.760 of the 2 V peak-to-peak scale
(a beat once every 1000 samples — the same INDEX names a different TIME
on each grid); the mode arm is worse: PeakDetect pairs vs Sample
singles at the SAME 1 MS/s clock swing 1.900 — a rate-only guard would
wave exactly this through.

THE LAW (the audit's own shape, both arms):
* THE STORE freezes the acquired stream's OWN clock and mode with the
  volts: _refARateHz = MeasurementRateHz() (the R282as clock — the
  per-mode acquired rate: HighRes halves it, the decimator divides it)
  and _refAAcqMode. The old shape kept the volts and nothing else.
* THE GRID GUARD bars the difference when either arm mismatches (the
  clock OR the mode — pairs and singles can share a rate and still
  disagree about what an index IS): line 6 is cleared, the one-line
  hint names both grids and the way back ("cycle Ref A to re-store it
  on this grid"), and the latch fires the hint ONCE per episode —
  never a per-tick rewrite of the shared hint line. A re-match
  unlatches and the difference returns on the next tick.
* The frozen display state (state 1) stays drawable — a static trace
  of volts is always honest; only the DIFFERENCE was ever lying.

METERS: mirror_r29.py, 8 proofs — M1/M1b the disease measured on both
arms (1.760 beat / 1.900 pair-single at the same clock), M2 the
verdict matrix (match draws, rate bars, same-clock mode bars, HighRes
bars on both arms, re-match draws), M3 the clock law per mode, M4 the
latch law (60 mismatching ticks -> ONE hint; the re-match draws all
60), M5a/M5b the source pins.

NO NEW SELF-TESTS (the honest note, the R24/R28 session precedent):
the round is UI orchestration — the store and the guard live in the
Window; the disease's arithmetic and the guard's verdicts are the
mirror's own numbers, and the static check pins the shapes.

GUARDS (check #320): the three fields, the store's three tokens (the
clock, the mode, the latch reset), the guard's condition with BOTH
arms, the guard BEFORE the subtraction, the live clock read, the
mismatch path (the latch condition itself, the clear, the honest hint
text), and the unlatch on the re-match. NEGATIVE BATTERY 9/9 RED (the
store removed, the guard disabled, each arm dropped separately, the
guard hoisted dead above the subtraction, the clear dropped, the latch
removed, the unlatch dropped, the hint text removed). Battery: static
320/320. 
---

## PART R30 — V2 S7-03: the single-rate recorder (the segmented roll + the disabled-channel refusal)

The finding's two halves, both verified on the live tree:

**(a) The arm-time rate freeze.** `OnRecordDisk` built the recorder
with `MeasurementRateHz()` at arm time and the constructor's own
comment confessed: "A mode switch mid-recording is a header-vs-stream
divergence the format cannot express — the recorder is a single-rate
law, like the dial." A mid-run change (Hi-Res halves the rate, the
dial moves, the decimator changes) left the recorder appending to the
same file: ONE sample_rate in the header, TWO grids in the payload.
The mirror's number: a 1 kHz tone recorded across a 1 MS/s -> 500 kS/s
drop reads its whole post-change half as a **500 Hz** tone on replay —
the header re-tunes every sample of the second grid.

**(b) The disabled-channel zero-sample file.** The drain skips a
disabled channel's chunks entirely (`if (_enable[ch].IsChecked !=
true) continue`), so arming on a disabled channel wrote a ZERO-sample
file with a straight face — no warning, no samples, ever.

**The law (the audit's own shape):**

1. **The grid identity** — the recorded grid's own identity (rate,
   acquire mode, decim factor, average depth) is banked at arm time
   (`_recBasePath`, `_recSegment`, `_recSamplesAll`, `_recAcqMode`,
   `_recDecim`, `_recDepth`). A same-rate mode change
   (Sample -> PeakDetect) keeps the clock but changes what an index
   IS — the roll's verdict rides all four arms.
2. **The roll** — on a mismatch in `ProcessAcquiredChunk`, BEFORE the
   Append: the current file finalizes CLEAN on its own grid
   (`_recSamplesAll += recRoll.SamplesWritten; recRoll.Close();`), and
   a fresh segment opens — `-part2`, `-part3`, … hanging off the
   arm-time base name — stamped with the NEW rate and the hub's own
   CURRENT provenance (`ScopeTapHub.Current.Provenance` — the drain
   tick restamps it on every geometry change; exactly what the
   analyzers see). No sample ever lands on the wrong grid; no sample
   is lost (the stop hint reports the whole run's total).
3. **The failure law** — a segment that cannot open (disk full, bad
   path) disarms the recording HONESTLY: the old file finalizes, the
   hint names the reason, and the chunk STILL reaches the tap/chart
   (no return-from-the-middle; the pipeline never dies with the
   recording).
4. **The stop-vs-swap guard** — a stop that lands between the roll's
   read and the swap owns the OLD instance; the fresh segment is
   disposed unopened rather than reviving a stopped recording
   (`ReferenceEquals` — the E-1 ownership pattern).
5. **The stop hint** — the whole run's numbers: every rolled
   segment's count banked at its Close, the last segment's at the
   stop, and the segment count named when the run rolled ("N segments
   — a mid-run rate change rolled the file; every segment is
   single-rate").
6. **The refusal** — arming on a DISABLED channel is refused with the
   explicit one-line error ("CHn is DISABLED — enable it (or pick the
   other channel) before recording."), BEFORE any file is created.

**Meters:** mirror_r30 (8 proofs — the disease's number, the roll
arithmetic, the four-arm verdict matrix, the failure law, the refusal
law, and three source-pin groups) all green; static check #321 (the
arm/roll/stop pins, the no-return failure path, the roll-before-Append
order); E-1/F-03 amended for the post-roll capture read (an evolution,
not drift); negative battery 11/11 RED (the refusal removed, the
identity degraded to rate-only, the roll removed, the hub provenance
lost, the clean Close removed, the stop-vs-swap guard removed, the
capture read dropped, the sample bank removed, the failure path
returning, the stop-hint note removed, the arm-time state reset
removed); full battery static 321/321. No new self-test (an
orchestration round — the R24/R28/R29 precedent; the mirror and the
static check are the witnesses).


---

## PART R31 — V2 S1-04/S1-05/S1-11/S1-12/S1-13/S1-20: the honest exit

The V2 audit's S1 P2s that no round had ever adjudicated — the R19
sweep named only "the biggest leftovers" and these six slipped past
its list. Each was verified on the live tree before the fix:

- **S1-11:** `Stop()` — a command timeout threw past the state fixups;
  the device stayed `Streaming` forever, a live stream already
  abandoned.
- **S1-12:** `FireError` made the instance a grave — `Close` refused
  to leave `Faulted` and `_errorFired` never reset, so ONE consumer
  exception in `DataAvailable` killed the instance FOREVER ("already
  open (Faulted)").
- **S1-13:** `Open()` ran `_stream.Start()` BEFORE the try — a bind
  failure leaked the command port until app exit.
- **S1-20:** `SerialPortTransport.Open()` overwrote `_port` without
  closing the old one; the next Open died on
  `UnauthorizedAccessException` against our own port.
- **S1-05:** the rate ladder's back-off loop iterated up to
  **480,000,000** times on a degenerate cap (cap=0) — seconds of
  freeze on the caller's thread — to answer 0.
- **S1-04:** `EnfFftResults.TryParse` accepted raw board floats with
  no finite guard — a NaN/Inf (the firmware's `wr32f` has none either;
  log10(0), 0/0) rode all the way to the measurements panel.

**The law (the audit's own shape — the honest exit):**

1. A Stop the board never confirmed still ends the HOST session
   honestly: `Idle`, sid dead, the timeout rethrown so the caller
   hears it; the blind STOP at `Close` stays the board-side net.
2. Faulted is not a grave: `Close` always lands `Disconnected` and
   re-arms the one-error-per-CONNECTION latch.
3. A Start that throws reaches the catch's cleanup — nothing leaks
   (`Stop` is safe on a half-started source, its own null guards).
4. A serial re-open closes the old port first (close-then-open — the
   serial law; Loopback refuses doubles, its own law).
5. The ladder solves in CLOSED FORM: `divMin = 2*tim/(2*cap+1) + 1`,
   `div = max(div, divMin)` — BIT-IDENTICAL to the old loop for every
   input (the mirror sweeps 50k+ pairs; the anchors hold: 110k ->
   109 991, 130k -> 130 011, the 3.6M cap rung 3 582 090), with ZERO
   iterations: the degenerate-cap freeze dies.
6. The finite border: all eight `ReadF32` fields of the hardware-FFT
   results are guarded NaN/Infinity at `TryParse` — a poisoned
   measurement dies whole (the F-02 transactional reject counts the
   datagram malformed and the wire names it). The event rides its OWN
   datagram (`ENF_EmitFftResults` packs one chunk, never beside
   data), so no real sample dies with it; F0Hz is u32 mHz — finite by
   construction.

**Adjudicated without a fix (the witnesses):** S1-01/S1-09 were fixed
by the F-02/F-01 rounds (T-31/T-32) — the V2 report was written on
the R282.92 tree, BEFORE those rounds. S1-15's slow consumer is
architecturally gone (the E-1/E-2 drain + the R20 WaitForData law —
the consumer pulls off the UDP thread; OnFrame is an append). S1-14
(the per-datagram allocation A/B arm) is unproven performance work —
deferred, not tied to any proven crash.

**Meters:** mirror_r31 (13 proofs — the ladder's bit-identity and the
freeze's death by number, the four state-machine laws, the finite
border, six source-pin groups) all green; static check #322 (the
catch-scoped Stop pins, the banned grave shape, the try/Start/catch
order, the guard-before-new-port order, divMin + the banned loop, and
the finite chain matched LIVE and CONTIGUOUS whitespace-normalized —
the N10 dead-hoisted-guard blindness forced the hardening, and the
mid-chain/half-field probes N10b/N10c are caught too); negative
battery 14/14 RED; full battery static 322/322. No new self-test (the
existing Transport suites stay green — the ladder is bit-identical
and the border only rejects inputs no test ever fed; the mirror and
the static check are the round's witnesses, the R29/R30 precedent).


---

## PART R32 — V2 S2-02 + S2-03: the StreamPump cluster (the gate-open growth + the stage isolation)

Both S2 P2s verified on the live tree before the fix.

**S2-02 — the growth held the gate.** AppendCore ran `new
double[newCap]` AND the copy of the live contents with `_gate` held.
At the deep rungs (512 Mi -> 1 Gi samples) that is a ~224 ms lock hold
(zero 1 GiB at ~6 GB/s + copy 512 MiB at ~12 GB/s) while the UI's
GenerateInto/BufferedCount queue behind it — and growth only ever
fires while the UI is ALREADY behind (that is why the staging grew);
the growth itself pushes the UI further behind: the audit's
reinforcing loop. At 3 MS/s the drain was denied 671,088 samples/ch
for certain.

THE LAW (the audit's own shape):

1. **The verdict** — the ladder and the ceiling accounting (pure
   bookkeeping) stay under the gate; AppendCore returns the verdict
   and hands the plan to the pump thread.
2. **The protocol** — the allocation and the copy run on the pump
   thread with the gate OPEN. Safe by the single-writer law: only the
   pump thread appends (`_appended` is ours alone); the gate's other
   users only ever advance `_drained` (readers consuming from the
   front). The copied world is frozen; a reader can only SHRINK what
   must be carried, never move it.
3. **The commit** — re-verify under the gate, then:
   - the FAST PATH (no drain slipped in): swap the pre-built ring in,
     rebase, append — no big work under the gate at all (the UI's
     reads waited microseconds, never the 224 ms);
   - the RELIEF EXIT: a drain that caught up during the window
     cancels the growth whole (the gate-open window is a dividend, not
     just an absence of harm);
   - the FALLBACK: a drain slipped in (or the outside allocation
     failed) — the old law, whole, under the gate, reusing the
     pre-built ring when it is exactly the rung the ladder names; the
     B21 OOM net verbatim.
   The R282ao fence composes exactly once (the composer helper — the
   `_growthNotice` count stays 6) and still fires outside the gate.
   Honest note: the pump THREAD is busy either way (it builds the
   ring); the block-ring remains the deeper endgame for that half —
   this round takes the audit's own law: the UI's reads may never
   queue behind the growth.

**S2-03 — one stage's fault killed every channel.** Run() wrapped the
whole loop in ONE try: the first PumpOnce to throw ended the loop for
EVERY stage (all displays froze silently while their taps kept
counting overflows) — and the thread died with `_thread` still set,
so IsRunning lied forever.

THE LAW — the isolation:

1. A per-stage try: the faulted stage is DISARMED (named once; its
   tap's own overflow accounting keeps counting the loss where it
   happens), the other stages keep pumping.
2. The StageFaulted event reaches the UI — the App subscribes at
   AttachPump and the user hears which display froze and why, one
   hint line on the dispatcher (the hint law).
3. The B21 outer catch stays as the LAST RESORT (its tokens
   untouched); a throwing event consumer is named and swallowed.
4. The FINALLY clears the dead thread's own registration
   (ReferenceEquals — the E-1 ownership law): IsRunning can no longer
   lie about a zombie, and a restarted pump's fresh thread is never
   clobbered. A pump with every stage dead exits honestly (the live
   counter) instead of spinning dead.
5. The honest names: DeviceStreamSource exposes its ChannelId; the
   stage carries it.

**Meters:** mirror_r32 (9 proofs — the UI-wait law by number with the
relief dividend; the randomized equivalence: 400 schedules x 220
batches with drains slipping INSIDE the growth windows, delivered
sequence + counters bit-identical to the old law, all three commit
paths exercised; the isolation truth table; the zombie/restart-race
law; four source-pin groups) — the mirror caught a REAL compile error
(AppendCore's signature was still void). Static check #323 (the
allocation ban in the verdict — comment-aware; the verdict -> brace ->
protocol anchor; the three-phase tokens; the bare-stage-call ban; the
finally; the UI wiring). R282ao amended (the fire anchor evolved to
the handoff shape — an evolution, not drift; the notice text and its
6-touch count stand). Negative battery 14/14 RED. Full battery static
323/323. No new self-test (the existing pump battery's laws are
untouched — the mirror proved the equivalence; the R29/R30/R31
precedent).


---

## PART R33 — the compile-fix round: the using-coverage law

His bench build (both TFMs) died on three CS0103s: `Monitor` in
DeviceStreamSource.cs (lines 260/278/436). Git archaeology named the
root: commit f65ddb3 — the R20 wait/pulse law (T-50) — landed
Monitor.Wait/Monitor.PulseAll WITHOUT `using System.Threading;`. The
Core build had been dark for twenty-three rounds (the sandbox has no
compiler; the mirrors and static checks were the meters). The three
reported errors were Core's ONLY errors — the rest of Core (StreamPump
R32 included) is compiler-clean.

**The fix:** the using, with a confession comment at the site.

**The preventive sweep (the permanent law, check #324):** every source
file is scanned for a BARE, unambiguous BCL type token (Monitor,
Interlocked, Volatile, Stopwatch, CultureInfo, StringBuilder,
ConcurrentQueue, IPEndPoint, MemoryStream, ...) — the file must carry
the matching using. Comments and string literals are stripped first
(the R20 law's own comment names Monitor.Wait — the stripper is
load-bearing today); member accesses preceded by a dot and
fully-qualified uses are excluded. The token set is deliberately the
unambiguous family only — the noisy cousins Process/Debug/Trace/
Encoding/Path are project members and stay out. A one-time manual
sweep of all 297 files found ten candidate hits, ALL false positives
(project members), confirming the real gap was exactly the one using.

**Meters:** negative/safety battery 5/5 (the using removed -> CAUGHT;
a bare Monitor injected without the using -> CAUGHT; a bare
Stopwatch -> CAUGHT; a comment + a string literal naming Monitor ->
silent; the fully-qualified form -> silent). Full battery 324/324
(after the environment incident: the fresh sandbox had lost numpy —
ten mirror-driven checks went red until the pypi reinstall; the tree
was never at fault).

The bench warnings (SYSLIB0051 in Codec.cs, CA1416 in HostIdentity.cs)
are the documented B39 legacy — known, accepted, unrelated to this
break.


---

## PART R33b — the App build-fix (the compile-fix round, continued)

The bench build passed Core and died on the App with nine errors (both
TFMs, all in OscilloscopeWindow.xaml.cs):

- **Six CS0029 — the R26 leftovers.** The stream-engine round (T-56)
  moved the field declarations, the element constructions and the fresh
  locals to `StreamAverager`/`StreamEnvelope` but left four sites on
  the OLD types: the two array creations (`new Averager[N]`,
  `new Envelope[N]`), the two pending-swap fields, and the two adopt
  locals. The App build had been dark for seven rounds.
- **Two CS1061 — R30's own gap.** The roll verdict read
  `DeepRecorder.SampleRateHz`, a member that did not exist: the class
  kept the rate only in the private `_sampleRateHz` (set once in the
  constructor).
- **One CS0165.** `r30Fresh` is assigned in the try and the catch
  nulls `recRoll` — the correlation "recRoll != null => assigned" is
  real but invisible to C#'s definite-assignment analysis.

**The fixes:** the `SampleRateHz` read-only property beside `Path`
(the file's own rate — exactly what the header carries; zero behavior
change); the six App sites aligned to the Stream* types; the null seed
(`DeepRecorder r30Fresh = null;` — the compiler's own idiom).

**The sweep:** no old-type array creation, pending field or adopt
local remains; the old `Averager`/`Envelope` types live only in their
own self-test batteries (the old EMA law) with no App consumer; the
member accesses on `_avgers[ch]` already resolved against Stream* in
the failing build (the compiler's error list was complete).

**Meters:** check #324 extended with the R33b pins (seven App tokens,
the DeepRecorder property, four banned old shapes in the App);
negative battery 4/4; mirror_r30 and mirror_r26 green after the fix
(the roll law and the stream-engine laws untouched); full battery
324/324. The CA1416/SYSLIB0051 warnings are the documented B39
legacy.


---

## PART R33c — the first real run of the dark-build era's tests (2989/3)

The bench passed the build and ran the console self-test: 2989 green,
3 red — the first actual execution of every test written since T-50
(the Core build had been dark; the counts were textual estimates).
Three failures, each diagnosed on its own merits:

1. **The IOException in the R21 checkpoint test — a REAL product bug,
   on the reading side.** The mid-recording readout test loaded the
   file while the recorder still held it; `File.ReadAllBytes` opens
   with FileShare.Read alone, which does not permit the recorder's
   write access. THE LAW (the reading half of R21's own law): a
   capture file is readable at ANY stage of its life — the reader
   shares write. The `ReadAllBytesShared` helper in Load, and all
   three probe/range streams in CaptureFile now open
   `FileShare.Read | FileShare.Write`.
2. **The poisoned-seed test — a TEST bug (the witness read too
   late).** `Averager.Process` returns the LIVE accumulator, so the
   first chunk's output and the second's are the same array; the
   `IsNaN(acqSeedOut[0])` condition was read after the second chunk
   had re-seeded it to 0.5. The product's law is exactly right
   (hand-traced: NaN skip, Inf skip, 1 re-seeds, then 0.8/0.68). The
   witness is snapshotted before the mutating call now.
3. **The R26 envelope glitch test — an EXPECTATION bug (a count
   inconsistent with its own predicate).** The 16-sample window is
   evaluated at every PAIR boundary: a 1-sample glitch contaminates
   exactly 8 pair-columns (inputs 100..115) and rides each column's
   MAX — 8 output points >= 4.9, never 16 (every contaminated
   column's min is still 0). The mirror_r26 model builds the same law
   with column counting (8 x 2 = 16 values) and is green — both name
   one law. The test now expects 8 with span-boundary pins
   (out[99]==0, out[101]>=4.9, out[115]>=4.9, out[117]==0).

**Meters:** check #324 extended with the R33c pins (the share helper,
the File.ReadAllBytes ban, the exact three-stream token count — the
first prose-count pin was blind to the helper's own doc comment and
the N2 probe caught it; the seed snapshot; the pair-cadence
expectation); negative battery 5/5; full battery 324/324. The console
expectation after the fixes: **2992/0** — and the bench itself is the
CI runner now (the R279 round's wish, come true by the owner's own
build).


---

## PART R33d — the confession round: the break R33c itself built

The bench pulled R33c and met 33 syntax errors in CaptureFile.cs
(lines 445/528/560 + the cascade).

**The root — R33c's own edit.** The three probe/range stream
replacements ended with ONE closing paren, and the original line's
SECOND paren (closing the `using (`) landed after the injected
comment — a paren imprisoned inside a comment; `using (` never
closed, and the file's structure cascaded apart.

**The second confession — the tooling.** The R33c naive stripper
measured `parens +3` and was RIGHT; a buggy one-pass "true scanner"
(state never reset to code after a line comment — everything after
the first `//` counted as comment) reported balance 0 and overrode
the correct number. THE LESSON: when two scanners disagree, the
disagreement itself is the signal.

**The fix:** all three lines — the comment above the using, both
parens intact. The one-pass scanner repaired (state reset at the
newline) and run over all 297 files: every file balances and ends in
code state.

**The permanent law (check #324 — THE BALANCE LAW):** every .cs
file, every round, one comment/string-aware pass — parens, brackets
and braces must each balance to zero, and the lexer must end in CODE
state. A comment swallowing a paren (the R33c disease), a bare
missing paren, or an unterminated string are all red. This law would
have caught the break at R33c's own commit.

**Meters:** negative battery 3/3 (the disease recreated exactly; a
bare missing paren; an unterminated string — all CAUGHT) + the
untouched-site control silent; full battery 324/324.


---

## PART R33e — the kill-shape read (the Deep memory case, continued)

2993/1 at the bench: the two R33c test fixes went green, the
checkpoint test passed its mid-recording Load (the reader's share law
works), and the case progressed to line 7935 — where the TEST ITSELF
read the raw bytes with File.ReadAllBytes on the kill recorder, which
is deliberately still open (no Close IS the kill shape). R33c had
fixed CaptureFile's four sites, not the test's own direct read.

**The fix:** the ReadAllBytesShared helper promoted private -> internal
(the same law — a capture file is readable at any stage of its life)
and the kill-shape test reads through it.

**The cousins, swept:** every DeepRecorder in the Deep memory case
audited for an unbalanced open — r21krec and r27Crash (the kill and
crash shapes, deliberately open) and cancelRec (harmless: Cancel
disposes the stream itself). The case's finally swallows the
directory-delete IOException (best-effort temp cleanup), so the
deliberate handle leaks are tolerated BY DESIGN and cannot fail the
run.

**The honest note:** everything after line 7935 in this case has
NEVER executed on a real machine (run 1 died at 7889, run 2 at 7935)
— this fix releases the rest of the case (the R27 seam and belt, the
R22 scan wiring, Cancel, the validation refusals) for its first real
run. If anything else lives there, the bench will name it.

**Meters:** the internal-helper pin, the kill-site pin, and the
direct-read ban added to check #324; negative battery 2/2; full
battery 324/324.


---

## PART R34 — the EMC verdict's unit law (V2 audit S14-01, its P1)

The bench report's own biggest product risk, adjudicated LIVE on the
current tree: the verdict compared a dBV-peak spectrum against dBµV
limit lines directly — a ~123 dB slip (the +120 µV step plus the
3.01 dB peak-to-RMS penalty), so a conducted CISPR table could NEVER
fail: the audit's golden example, a 1 mV RMS tone at 1 MHz — 60.0
dBµV, 4 dB OVER the 56 dBµV QP plateau — read as −57 dBV and PASSED
with a +113 dB margin, and the save-on-fail path never once fired.

**The fix — the unit law, in three layers:**
1. Core: the `EmcUnits` class (the `PeakToRmsDb = 10·log10(2)`
   constant + the bridge `DbuVRmsFromDbVPeak(dBV, corr)`) and
   `LimitLine.EvaluateDbuV(freqs, dbVPeak, corr)` — the bridge rides
   every bin BEFORE the margin; the raw Evaluate stays for callers
   that already hold dBµV.
2. UI: the verdict judges through the bridge, a live correction box
   (probe/cable/LISN gain in dB; a bad or empty box reads as 0 — the
   S5-02 NaN-parse family, never a NaN verdict), the
   "pre-compliance (indicative)" label, and the verdict NAMES its own
   bridge (dBVpk→dBµVRMS + corr) so the reader sees which numbers
   were compared.
3. Tests: the audit's golden pair — 1 mV RMS ⇒ 60.0 dBµV ⇒ FAIL,
   margin −4.0 ±0.01; 100 µV RMS ⇒ 40.0 dBµV ⇒ PASS, margin +16.0;
   the +20 dB correction on the PASS case lands exactly on the FAIL
   case's margin (a correction is not cosmetic); the constant is
   10·log10(2) to 1e-12; non-parallel arrays refused. With FAIL now
   reachable, the auto-save-on-fail (the EMC events CSV) wakes up.

**Meters:** the R34 pins in check #324 (the four Core tokens, the
bridged call, the raw-Evaluate ban on the verdict path, the
pre-compliance label, the NaN/Inf-parse rejection, the wired XAML
box, the four golden-pair pins); negative battery 3/3 + the silent
control; full battery 324/324; the console meter: 3000 = 2994 + 6.


---

## PART R35 — the trigger seed laws (V2 audit S12-01 + S12-02)

**S12-01, confirmed live:** SetupHoldTrigger's DetectEdge treated the
UNKNOWN band state (0) as the opposite band — sample zero of both the
clock and the data line registered as "edges", and since every
acquisition begins with Reset(), every capture of a STILL signal
self-convicted at index 0 (the audit's simulation: constant 3.3 V on
both lines fired at 0). The fix is the seed law: state 0 only learns
the side, never fires — the law the other engines already carry.
This round's own find: the old test (i) carried a "FIXTURE LAW" that
PINNED the buggy behavior ("the engine counts the priming sample as
an edge, so the fixture starts AT the level to dodge the index-0
fire") — a prior round had dodged the engine bug in the fixture. The
fixture is natural now (a 0.0 start) and the dodge is retired.

**S12-02, confirmed worse than the audit knew:** the live capture
loop builds a FRESH EdgeStreamTrigger per attempt (the live knobs —
level and window are read per capture), so the AC DC-blocker is
reborn every attempt — and its born state (y=0, prevX=0) makes the
first sample's output a·x: the FULL DC pours in and decays with the
15.9 ms pole. A 1.65 V-offset signal at level 0 crossed nothing for
~80 ms — "the AC trigger almost never fired" (the audit's verdict,
exact). The fix, without breaking the live knobs: the seed INSIDE the
detector — the priming sample charges prevX and outputs zero, so a
constant input couples to EXACTLY 0 from the very first sample. No
warm-up, no 5·tau wait; the array Find rides the same one engine and
healed with it.

**Tests (+4):** still-high/still-low ⇒ zero fires; the audit's
acceptance pair (a data edge 1 µs before the clock edge, setup 2 µs ⇒
exactly one fire at the clock sample); the audit's scenario (1.65 V
DC + a 100 mV 1 kHz sine at level 0 ⇒ fires from the first period —
the born-state blocker held the coupled trace above 1.3 V and never
fired); pure DC ⇒ never (the seed's clean side). The existing R256 AC
pin (Find == 10) was hand-verified under both laws and survives
unchanged. NOTE: that test's comment names tools/mirror_r256_ac.py,
which does not exist in the tree (a stale reference, recorded here).

S12-03/S5-01 (a dry live source read as exhausted — the
LiveSourceAdapter blocking design) is deferred with a documented
verdict: it is its own large round, not a tag-along.

**Meters:** the R35 pins in check #324 (the three seed tokens, the
born-state bans, the AC seed tokens + the exact prevX count, the
natural fixture, the dodge ban, the four test pins); negative battery
4/4 + the silent control; full battery 324/324; the console meter:
3004 = 3000 + 4.


---

## PART R36 — the S10-01 low-rate half (the audit's decimation item)

Adjudicated on the current tree: the report's prescribed law (output-
end continuity + the RAW-grid gap verdict + ceil(missing/D)) was
already implemented by R26 (S6-03) and R282as, and works at fs >= 100
(every slice emits). But the audit's own simulation, rebuilt as
tools/mirrors/mirror_r36_s1001.py, shows the disease SURVIVES in the
D-above-slice-floor regime: at fs=50 (D=74 > the 64-sample slice
floor) roughly every other slice holds only a partial decimator group
and emits NOTHING — and the empty-chunk early return sat BEFORE the
anchor block. The raw end froze; the next non-empty slice read the
frozen end as a REAL RAW HOLE: a false NoteGap on the tap (the FFT's
ReadNew cut), a false recorder gap and a false mirror epoch — 270
false gaps / 271 false epochs per 2000 slices at fs=50 (690/691 at
fs=20; 33/34 at fs=1; the mirror's red table).

**The fix — the anchor block stays exactly in place (every R26/
R282as/P1-4 pin untouched):** both early returns (the decimated-empty
and the mode-emptied) are retired, and ONE early return now sits
BELOW the anchor. An empty slice is continuous work: the anchor
advances, the raw end stays current, and the next non-empty slice
lands CONTIGUOUS. The Averager gains the empty no-op guard (the
Envelope's own convention — without it an empty slice would resize
the accumulator to zero and reset the stream average). PeakDetect,
HighRes, ScopeChannel.Process and both Envelopes were verified
empty-safe; AnnounceAcquiredRate dedupes on its own.

The mirror's green table: zero false gaps / one epoch at every
ladder rate, and an injected REAL 64-sample hole at fs=100 still
opens exactly one gap and one epoch — the fix did not blind the
honest verdict. The named residual: the recorder's gap entry rides
data, so a real hole landing inside a zero-output slice is named on
the tap and the mirror but loses its one recorder-ledger entry
(the fs<=50 regime; recorded, accepted).

**Meters:** the R36 pins in check #324 (the three law comments,
exactly-one empty return BELOW the anchor, the Averager guard, the
mirror's existence AND execution); negative battery 3/3 + the silent
control; full battery 324/324.


---

## PART R37 — the S11 measurement family (the audit's four P2s + guards)

**S11-01 (Delay/Phase's DC sentence):** the raw product sum carried
N_overlap*meanA*meanB, which shrinks with the lag — any offset-biased
pair (a unipolar ADC trace) peaked at lag 0 and Phase inherited the
lie. Mean-centered products, normalized by the overlap count (the
covariance per sample), with the smallest-|lag| tie-break made
explicit (the documented contract; without it the flat-channels test
broke on exact zero ties). NOTE: the report's own 90 deg for its
25 us @ 1 kHz pair was an arithmetic slip (25e-6 * 1000 * 360 = 9 deg)
— the test pins the correct number and says so.

**S11-02 (the raw midpoint rule, two sites):** the static frequency
gate and DeepMeasure's cycle crossings fired on every noise wiggle at
the mid — a 10 Hz sine's crossing slope is 31 uV/sample at 1 MS/s, so
1 mV of noise minted dozens of crossings per true edge and the median
read the NOISE period (tens of kHz). Both sites now ride the live
engine's own R282x law: arm at mid, stamp at mid +/- 5% of Vpp.

**S11-03 (the integer stamps):** the live rings quantized a
100.4-sample period to the median of 100/101 = 100 — 9.960 kHz read
10.000 kHz (+0.4%). The rings are double[] now and the stamp is the
linear interpolation onto the rail between the two bracketing samples
(the R282x arm/stamp decisions untouched — only the precision). The
symmetric rail offsets keep square-wave duty EXACT (analysis + the
existing +/-1e-4 tests), and the R5-1 glitch golden (== 250.0)
survives: a synchronous 4-sample square stamps at a constant offset.

**S11-04:** CursorMath.ValueAt passed NaN through the range check and
indexed with garbage — the non-finite guard returns null.

**The tag-alongs:** S11-05 (GateWindow's double-math clamp — a gate at
3000 s on a 100-sample capture refuses instead of overflowing int and
slicing sample 0), S11-08 (the run instrument's non-finite skip with a
named counter — one NaN used to poison every reading until Reset) and
S11-09 (AddMeasurement refuses infinity too).

**Meters:** two old pins amended explicitly (the integer-stamp pins in
check_r256 -> the fractional tokens; the R5-1 List<int> -> List<double>
+ the rails — the median law itself untouched); the R37 pins in check
#324; negative battery 5/5 + the silent control; full battery
324/324; the console meter: 3010 = 3004 + 6. Documented residuals:
DmmAnalysis still rides the raw crossing detector (the report never
named it — the P3 sweep's queue) and DeepMeasure's cycle bounds stay
integer (the per-cycle slicing needs indices; the live readout carries
the sub-sample stamps).


---

## PART R38 — three verdicts (S12-03 closed at T-50; S13-01 done; S13-02 deferred)

**S12-03/S5-01 (a dry live source read as exhausted) — ALREADY CLOSED,
by the R20 round (T-50).** The adjudication found the full law in the
tree: the ILiveSampleSource.WaitForData interface (20 ms slices, a
cancel checked between them), both capture paths consulting it
(CaptureMulti, CaptureMultiAdvanced, the per-channel site), the
implementation on DeviceStreamSource itself (the wait/pulse law whose
missing using the R33 round later caught), the segmented path asking
too — and the comprehensive tests: the full pre+post window waited
out across the wire's silence, the finite twin keeping the honest
short post, chunk-independence across the wait, the advanced path,
the never-data source. The AC half closed with R35's seed law. The
report's LiveSourceAdapter design was answered by a cleaner shape:
the source itself answers.

**S13-01 (the twiddle item) — DONE THIS ROUND.** RealForward's fixup
evaluated Math.Cos and -Math.Sin for every bin on every transform —
~N trig calls per frame on the STFT's hot loop (~1953 frames/s at
hop 512). THE LAW: one table build per N with the IDENTICAL
expressions — the outputs are bit-identical by construction, pinned
by a round-trip self-test (the hit path and the post-eviction
rebuild both reproduce every bin with ==) — served from a 4-slot
ring under a lock; the published arrays are immutable, so a reader
keeps a valid table even across its eviction. Transform's recursive
twiddle is deliberately untouched (its ~6e-11 drift is documented-
harmless; the frozen numerics of the complex paths stay frozen).
The mirror's verdict: 99.9% of the trig gone at steady state
(8,003,394 -> 4,098 calls over 1953 frames), and the live pair (the
STFT at 4096 and the analyzer at 131072) builds exactly twice in an
hour of alternation.

**S13-02 (the packed switch for SpectrumAnalyzer.Analyze) — DEFERRED
with a documented verdict.** The adjudication found it viable
(MeasureFromSpectrum already accepts the one-sided N/2+1 buffer —
"the editor's domain") and motivated (the per-live-frame
`new double[n]` im is 1 MB of LOH garbage — the remaining half of
the R282aq disease — plus half the butterflies). But it changes
frozen numerics on the project's most-pinned surface (the R241
doctrine; 42 Analyze call sites; the golden family), the sandbox has
no compiler (the R33 lesson), and in the stateless shape the
allocation volume is EQUAL (the win is CPU-only — the GC win needs a
buffer-reuse overload for the live caller, its own design). The
named prerequisites: the live-path buffer overload, the golden
family as the gate, the R241 doctrine amendment.

**Meters:** the R38 pins in check #324 (the seven cache tokens, the
per-bin trig ban, the executed mirror, the round-trip test pin);
negative battery 3/3 + the silent control; full battery 324/324;
the console meter: 3011 = 3010 + 1.

Firmware untouched. Stamp R282.134 / 0.1.134.

## PART R39 — the S14 metrics family (the window's own lobe, ENBW, the datasheet pair)

**S14-03 (the fixed +/-2 lobe guards) — DONE.** The distortion
family's exclusion guards (THD+N/SINAD, SFDR, IMD, SNR's floor scan)
all rode a FIXED +/-2 bins. The cosine-sum windows are exact on a
bin-centered tone — a K-term window's DTFT samples vanish beyond
+/-(K-1) bins — so the true guard is the WINDOW'S main-lobe half-width:
Rect 1, Hann 2, Hamming 2, Blackman 3, BlackmanHarris 4, FlatTop 5
(Kaiser ceil(beta/pi)+1, Gaussian ceil(3*sigma)+1, both off
WindowParams.Default — no duplicated 8.6/0.5 literals, and a beta of 0
degenerates to the Rect width). THE LAW: a new WindowFunctions.
MainLobeHalfWidthBins(kind, wp) feeds every guard; the windowless
overloads delegate with Hann (the historical width, call-compatible);
the App passes its _analysisWindow/_analysisWindowParams at all seven
metric call sites (4 presets + 3 quality views). The audit's table:
an ideal tone read THD+N -27.3 dB (BH) / -13.8 dB (FlatTop) behind the
fixed guard; the self-test now pins <= -180 dB through every cosine-sum
window (the K-term exactness), with the leaked-lobe contrast (the BH
and FlatTop spectra through the Hann-guard overloads) pinned visible.
The :3101 comment ("(|k-qpeak| <= 2) STAYS") was read in full first:
it governs the quality view's OWN peak-picking (the fixed window there
identifies the fundamental on a Hann-shaped spectrum) — untouched; the
metric functions behind it now ride the analysis window, which is the
reconciliation the comment's own rationale (ThdPlusNAnalyze's signal
group) asks for.

**S14-04 (the undivided ENBW) — DONE, opt-in.** By Parseval the
per-bin 0.5*amp^2 sum over non-excluded bins is ENBW*sigma^2, not
sigma^2: the undivided sum over-reported noise by 10*log10(ENBW)
(+1.73 dB Hann, +2.99 dB BH, +5.74 dB FlatTop — the mirror pins the
exact laws at 1.761/3.020/5.764) and under-reported ENOB by up to
0.95 bit. THE LAW: FftMetricsConfig.EnbwBins — the caller NAMES the
window; <= 0 reads as 1.0 and the C-parity surface (the FFTA twin,
R241) keeps its numbers bit-for-bit. The self-test rides the audit's
acceptance: sigma=0.1 + 1 Vpk => SNR 17.0 dB with every window, the
default config sitting exactly 10*log10(ENBW) lower.

**S14-05 (the signal-referred SFDR/ENOB) — DONE, opt-in.** Two new
knobs, both C-parity-safe by default: FftMetricsConfig.FullScaleVolts —
the standard full-scale ENOB ((SINAD - 1.76 + 20log10(FS/A))/6.02; a
-6.02 dBFS tone gains exactly 1.000 bit; <= 0 keeps the
signal-referred C law) — and FftMetricsResult.SfdrTotal, the DATASHEET
SFDR: one more pass excluding ONLY the fundamental's group, so the
worst spur INCLUDING the harmonics is named (Sfdr above stays the
C-twin's non-harmonic number, bit-for-bit; the datasheet number is
almost always a harmonic — the self-test: Sfdr 53.98 dB vs SfdrTotal
40.0 dB on the hand-checked synthetic). DistortionMetrics.SfdrAnalyze
already searched the harmonics (only the fundamental's group excluded)
— now window-guarded and pinned with the 1% third-harmonic case.

**Meters:** the R39 pins in check #324 (the half-width table, the
>=4 guard reads, the three windowed overload signatures, the guard
usage count, the FftMetrics pieces, the window passed at all seven App
call sites, the five test pins, the executed mirror); five old pins
amended in place (R241's ENOB formula, the R267/R269/R281 quality-view
calls, GPT-F12's NaN line) — every amendment names R39; the R177a
string-precedence lesson: a comment ending in an alnum directly above
a string literal trips the raw-text lookback (both new comments end in
a period). Negative battery 3/3 (the fixed +/-2 back, the ENBW
division gone, the mirror's FlatTop guard corrupted) + the silent
control; full battery 324/324; the console meter: 3017 = 3011 + 6.

Firmware untouched. Stamp R282.135 / 0.1.135.

## PART R40 — the S14 family, part 2 (fail-closed masks, linear prominences, the scalogram's three laws)

**S14-02 (the masks fail OPEN on NaN) — DONE.** LimitLine.Evaluate's
margin comparisons are all false for a NaN (a mid-trace NaN was
silently never judged) and -Inf read a +Inf margin — a PASS;
SpectrumZoneMask's bound checks passed a NaN bin. THE LAW: a judged
bin whose reading is not a finite number (NaN, ±Inf — an imported
trace can carry them; the live analyzer floors at -240) is a
VIOLATION: LimitLine fails with FirstViolationHz naming the bin and
the worst margin riding the FINITE bins only (NaN as the first in-span
bin: the worst margin reads NaN, still FAIL); the zone mask counts it
in FailCount with FirstFailHz naming it. A NaN BOUND still means "no
bound on that side" — the user's convention, not the data's. A NaN
OUTSIDE every segment stays counted, never judged (the span law is
untouched). +Inf already failed the old way (margin -Inf) — now via
the same guard, pinned.

**S14-06 (the O(N^2) prominence search) — DONE.** The walk scans each
way until a strictly higher bin; on a descending spectrum (1/f noise,
a low-pass skirt — common in audio and voltage) the right walk never
finds one: O(N) per candidate, and the searches walked EVERY
candidate — ~1e10 comparisons at 262k bins, tens of seconds on the UI
thread (the analyzer's marker auto-search calls HighestPeak there).
THE LAW: SpectrumPeakSearch.AllProminences — the aggregate-stack
table, one pass per side, each stack entry carrying its segment's
minimum; BIT-IDENTICAL to the walk's values (min over the same
ranges, the same Math.Max and subtraction — the equivalence is pinned
per index on the shoulder fixture, a 3000-bin descending 1/f and a
seeded random spectrum), <= 4N stack operations. All three searches
ride the table; the public single-query Prominence stays the walk
(the reference law, its goldens untouched). The 262144-bin 1/f
acceptance: HighestPeak answers in < 200 ms.

**S14-07 (the scalogram) — DONE, three laws.** (a) THE FFT
CORRELATION: W(b) = IFFT(FFT(x)·conj(FFT(psi))) at L = pow2 >=
N + half(kernel) — the SAME sum as the direct dot product (pinned
against an inline direct reference, rel < 1e-9), O(S·L log L) instead
of O(S·N·kernel): the worst legal setting (96 scales x 32768) was
~1.4e10 MACs — tens of seconds ON THE UI THREAD (OnAnalyze was
synchronous); the window now runs the transform in Task.Run with an
analyzing gate, and the transform itself answers the 96x32768 case in
< 6 s even debugged (the C# self-test's own clock; numpy's mirror:
0.25 s). The PAD LAW is exact: L >= N + half keeps every negative-tap
read inside x's zero pad; L == N wraps the kernel's tail onto real
samples (the mirror pins the break, the negative battery corrupts
exactly this). A note the debug run taught us: the conj in X·conj(K)
is magnitude-irrelevant for a REAL signal (the correlation against
psi and conj(psi) are conjugates) — the law keeps it for the
complex-input generality. (b) THE 1/a L1 NORMALIZATION: the Morlet
response to an equal-amplitude tone grows with a — the un-normalized
heat brightened 20·log10(a) dB toward the coarse rows (~6 dB per
octave; the audit's 16x scale ratio = 24 dB). The kernel now carries
1/a; two equal-amplitude tones an octave apart read within 1 dB
(pinned). The R196 ridge/delta/chirp pins ride on (a per-row constant
never moves an argmax); the C2 contrast pin survived with margin
(2.47x / 3.59x against the 2.0x bar — computed in the mirror BEFORE
the C# was touched). (c) THE CONE OF INFLUENCE:
CwtResult.CoiSamples[m] = sqrt(2)·a (the Torrence-Compo e-folding);
the window draws the cone as the below-floor dark wedge (the R83
unwritten-cell law — the palette clamps), widening toward the coarse
rows, and the measure line names it.

**Meters:** the R40 pins in check #324 (the two fail-closed guards,
the AllProminences pieces + the three table rides + the per-candidate
walk ban, the FFT/pad/1/a/COI tokens + the direct-loop ban, the
window's Task.Run gate + COI draw + the synchronous-call ban, the
eight test pins, the executed mirror); negative battery 3/3 (the zone
guard back to fail-open, the O(N^2) walk back in HighestPeak, the
mirror's pad law dropped — the last one a genuine catch: the conj
typo is magnitude-invisible on real signals, the pad law is not) +
the silent control; full battery 324/324; the console meter:
3030 = 3017 + 13.

Firmware untouched. Stamp R282.136 / 0.1.136.

## PART R41 — the chart family (the heal's default ceiling, the static mirror's dx, the heatmap's default budget + the finite guards)

**S9-01 (the heal path had no default payload ceiling) — DONE.** The
env arm (GPT-F13) made budget:N opt-in: unarmed, the heal rebuilt every
mirror epoch 1:1 — up to MirrorMaxCapacity = 4M points in ONE Append,
~2 MB/event of LOH on the UI thread, fired exactly when the series sat
SICK (the state the SciChart payload report lived in; the render
window's own payload ceiling is 8192). THE LAW: the heal's budget
ALWAYS exists now — DefaultHealCapPoints = 8192 (the render window's
own ceiling) when the env arm is off, the armed budget:N when it is on
(the bench's own knob, even looser). The HealAllocator folds each
epoch to its share (the envelope keeps every extremum — the healed
trace is visually the same trace); the mirror pins every Append under
the cap on the disease shapes (one 4M epoch, 100 skewed, 1000 fat).
The GPT-F13 pin amended in place (HealAllocator(healCap, ...)), naming
R41.

**S10-02 (the static mirror doubled the time axis) — DONE.** The
stride>1 handoff builds a (min,max) PAIR per bucket — 2*drawn grid
elements — but the mirror rode dx = stride/fs: _gridTotal = 2*drawn at
the full bucket width, so a static record's span read DOUBLE (JumpEnd
landed at twice the true end — the right half of the nav empty; the
overview envelope compressed into the left half). THE LAW: dx =
stride/(2*fs) when stride > 1 (each pair = two consecutive elements
half a bucket apart — the span identity holds to the half-bucket);
dx = 1/fs when stride == 1 (the raw array, exact). The mirror pins the
1M-record law: the span 2x -> 1x, JumpEnd inside one bucket of the
true end.

**S10b-01 (the heatmap payload uncapped by default) — DONE.** The B51
arms were env-only, and the live waterfall (PushStreamFrames) had NO
gate at all — a fresh UniformHeatmapDataSeries on the WHOLE bins x
capacity array every push (the STFT live grid reaches 2049x4800 =
9.8M cells; the scalogram's one-shot SetData 96x32768 = 3.1M). THE
LAW: a DEFAULT cell budget (1,000,000 cells) with AXIS-EXACT
max-pooling — the pooled steps scale with the pooling factors, so the
pooled span is EXACT (each pooled cell spans a whole block of original
cells; the old env arm kept the original steps and compressed the
display into the top-left corner — that latent bug died with the
default). The common displays are identity: the persistence grid
(256x200 = 51,200) and the STFT's default (513x300 = 154k) sit far
under it. The stream path joins the sink family (off cuts the SciChart
handoff — the matrix ring stays current; slow gates it to 1x/s; drop
shows the 2x2 stub; the budget pools with the scaled steps). The
report's own further recommendations (a push-rate throttle <= 10 Hz +
series reuse via UpdateZValues) need bench experimentation — deferred
with named prerequisites.

**S10b-02 (-Inf/NaN in the frames; the NaN range) — DONE.** -Inf
(log10(0), a zero-power dB) and NaN reached the colour texture raw;
SetColorRange's `maximum <= minimum` is FALSE for NaN, so a NaN range
reached the palette. THE LAW: the palette's own range is the guard —
!(v > floor) -> floor and !(v < ceiling) -> ceiling in the stream copy
loop (visually identical to the palette's own clamping, the texture
stays finite), and !(maximum > minimum) refuses the range (NaN,
Inf-equal, backwards).

**Meters:** the R41 pins in check #324 (the three SimpleLineChart
tokens, the nine SimpleHeatmapChart tokens, the env-only-condition
ban, the executed mirror); the GPT-F13 heal pin amended in place
(healCap), naming R41; negative battery 3/3 (the heal back to
unarmed-unlimited, the dx back to the doubled span, the mirror's dx
law corrupted) + the silent control; full battery 324/324; the console
meter unchanged (a Charting-layer round — no Core self-tests; the
mirror is the meter).

Firmware untouched. Stamp R282.137 / 0.1.137.

## PART R42 — the P3 sweep, batch 1: the non-finite defences (S12-04, S11-07, S10-04, S9-04, S10b-04, S10b-07)

**S12-04 (the older trigger engines validated nothing but `<= 0` /
`>` — all FALSE for NaN) — DONE.** A NaN level/rate/bound passed the
ctor and the engine silently never fired (every crossing comparison
is false for NaN; PulseWidth's `sampleRateHz <= 0`, Window/Runt's
`lower > upper`, EdgeStream's bare assignments). THE LAW: the
ValidateRule pattern — finite at the border — on PulseWidthTrigger
(rate + level + width bounds), WindowTrigger, RuntTrigger (lower/
upper), EdgeStreamTrigger (level) and EdgeTrigger (the level in BOTH
Find overloads + the CoupledEdgeDetector ctor; band and rate join as
positive-finite). SetupHold already rode NumericGuard — untouched.
The tests pin the refusals AND the refusal-of-nothing-legal (negative
levels, zero levels, ordinary bounds all pass — the finite law, not a
positivity law). The self-test meter: 3033 = 3030 + 3.

**S11-07 (AcRms's detour) — DONE.** sqrt(max(0, rms^2 - mean^2)) is
the same quantity on a WORSE path: the catastrophic-cancellation
subtraction (a 1e8 DC against a 1e-4 ripple cancels 24 digits — the
mirror's fixture reads ~0 while the ripple is 1e-4). THE LAW: AcRms =
the two-pass StdDev, one line. Both existing golden pins already
carried the StdDev value (the fixtures have no giant DC) — no pin
moved.

**S10-04 (the overview's NaN column) — DONE.** A NaN sample assigned
into a column poisoned it permanently (NaN < x is false — no later
sample ever corrected colMin/colMax) and the envelope drew a NaN
point. THE LAW: non-finite samples skip in BOTH overview passes (the
per-line extent and the per-column envelope).

**S9-04 (±Inf on the static X-Y path) — DONE.** Only NaN was seamed;
±Inf reached SciChart raw and broke AcceptsUnsortedData's
auto-ranging. THE LAW: any non-finite member of a pair seams BOTH
sides to NaN — SetParametricData builds the seam copy ONLY when a
non-finite value exists (zero cost on clean data), and
TrySnapshotXyPair's existing seam gains the Inf half. The GPT-F13
boundary pin amended in place (sx/sy), naming R42.

**S10b-04 (the heatmap axes accepted a NaN range) — DONE.** `max <=
min` is FALSE for NaN. THE LAW: !(max > min) + finite on
SetFreqRange and both axes of SetAxisRanges (the SetColorRange law,
R41, on the axes).

**S10b-07 (FpsMeter's stale-slot ring) — DONE.** Once full, the write
kept overwriting ONLY the last slot — the percentiles read a stale
window with one fresh sample (visible above ~240 fps, where one
second holds more gaps than the ring). THE LAW: a true rolling ring
(the head advances modularly, the window's reset returns it to slot
0); the reader copies the FULL ring's two segments in TIME ORDER, and
the big-gap count rides the ordered copy (the R282at-A pin amended in
place, naming R42).

**Adjudicated CLOSED on the tree:** S9-03 (the rate guards) — all
three sites already carry the full NaN/Inf/`<= 0` guard. **Deferred
with named prerequisites:** S11-06 (TopBase's percentile-to-histogram
rework — an algorithmic change on a pinned surface; the next
algorithmic round with DmmAnalysis's raw-crossing rework, which the
V2 report never named but the R37 ledger owns), S9-05 (the
SetPointMarkers cap — caller ceilings read in S15/S17), S10-05 (the
overview lock-scope — a reshaping round), S10b-03/05/06 (the heatmap
double-buffer, the XyTrace batches, the TimelineStrip rebuild), the
rest of the S12/S13/S14 P3s.

**A sandbox note for the record:** between R41 and R42 the workspace
was RESET to the base commit (adb46fd) — everything came back whole
from the pushed branch (git reset --hard origin/arena; the full
battery re-ran 324/324 green BEFORE any R42 edit touched the tree;
numpy reinstalled for the r39/r40 mirrors). The pushed branch was
never at risk.

**Meters:** the R42 pins in check #324 (the four ctor-guard tokens,
the bare-comparison bans, the AcRms identity + detour ban, the seam
tokens, the two-pass skip count, the four ring tokens + stale-write
ban, the axis guards, the four test pins, the executed mirror); the
GPT-F13 parametric pin and the R282at-A big-gap pin amended in place,
each naming R42; negative battery 3/3 (the AcRms detour back, the
stale-slot write back, the mirror's ring law corrupted) + the silent
control; full battery 324/324.

Firmware untouched. Stamp R282.138 / 0.1.138.

## PART R43 — the algorithmic round: the DMM's raw crossings + the dual-mode TopBase

**The DMM's frequency/counter (the R37 ledger's own leftover — the V2
report never named it) — DONE.** DmmAnalysis still rode the raw
midpoint rule with INTEGER stamps, the exact diseases S11-02/S11-03
fixed everywhere else in R37: a noisy edge minted dozens of crossings
(the median read the NOISE period — tens of kHz on a 10 Hz sine; the
counter counted the bounces) and a 100.4-sample period quantized to
10000.0 Hz. THE LAW: the R282x Schmitt engine, the same engine as
MeasurementMath.Frequency — arm below mid, stamp at mid + 5% of Vpp,
the stamp INTERPOLATED sub-sample, the median of the stamp spans; the
counter counts the SCHMITT-QUALIFIED edges (a noisy edge is ONE
event). Every existing golden survives BIT-EXACT: the clean square's
250.0/999 (the stamps land at i-0.45, exactly 4 samples apart), the
dropout median's 250.0/969, DC's honest NaN (a flat signal never
arms), the one-edge NaN. The R5-1 pin amended in place (List<int> ->
the double list + band), naming R43.

**S11-06 (TopBase's percentiles read the base as "top") — DONE.** The
whole-window sort with P95/P5: any pulse under 5% duty puts the 95th
percentile AT THE BASE — Overshoot/Preshoot read NaN or nonsense —
and every call cost O(N log N). THE LAW: the dual-mode histogram,
O(N): 256 buckets; the primary mode's own bucket must hold >= n/32
samples (a real LEVEL concentrates — Gaussian noise holds ~1.3% in
the tallest bucket and falls back to the percentile law, a spread not
two levels); the second mode is the tallest bucket at least 8 buckets
(~3% of span) away with >= max(2, n/200) samples (duty down to ~0.5%
still reads; a lone spike's bucket holds 1 and is refused); each
level is refined to the MEAN of its cluster — the contiguous buckets
holding at least a quarter of the mode's population, extension capped
at 4 buckets per side (the noise spread merges, empty gaps stop, the
clusters can never meet). The golden pulse stays EXACT (top 1.0 /
base 0.0 — the cluster holds only exact-1.0 samples and the mean of
identical doubles is exact; Overshoot 20%, Preshoot 10% within
1e-9); flat stays flat (the NaN overshoot); the falling fixture's two
equal modes read 1.0/0.0.

**Meters:** the R43 pins in check #324 (the three DMM Schmitt tokens,
the integer-list ban, the raw-rule ban, the seven TopBase tokens, the
fallback percentile, the six test pins, the executed mirror); the
R5-1 DMM pin amended in place, naming R43; negative battery 3/3 (the
raw midpoint rule back, the pure-percentile TopBase back, the
mirror's concentration law removed) + the silent control; full
battery 324/324; the console meter: 3039 = 3033 + 6.

Firmware untouched. Stamp R282.139 / 0.1.139.

## PART R44 — S15: the FFT analyzer face — the static cursor read (S10-03's consumer)

**The V2 report's S15 section was never written (the report ends at
its own ledger line "بعدی: S15") — the round ran as a direct
adjudication of FftAnalyzerWindow.xaml.cs (4,537 lines) + XAML, with
the two cross-references that point INTO it from earlier sections.**

**S10-03's consumer — DONE (the round's law).** Confirmed on the tree:
`MirrorStaticLocked` (the SetLineData path — the analyzer windows'
own static arm) sets the uniform grid, the linear flag and the count,
then EMPTIES the epoch table («the static mirror is linear — no
epochs», R282ac). But `TryGetDrawnValueAtLocked` refuses the moment
`epochs.Count == 0` — the read walks the table. So every cursor read
on a STATIC chart missed: the FFT analyzer's A/B readout showed the
positions but the dB level columns never filled, on every static
spectrum, forever — while the scope's streamed charts read fine (the
append path mints an epoch per contiguous grid). THE LAW: the static
mirror is linear AND COMPLETE — it publishes ONE whole epoch
`{Start=0, X0=x0, Dx=dx}` (a re-publish replaces it whole; no
stacking). Consumers re-adjudicated before the edit: the scope-only
paths (BeginStreamRenderPass's anchor pass, StreamOldestX) never run
on static charts; the epoch-pool copies early-out on `_gridLinear`;
TryGetSample's linear branch is untouched; MirrorX's walk returns the
same x as the legacy fallback. The read's own doc always said "static
= the decimated trace" — the intent finally has its table.

**S1-04 — adjudicated CLOSED on the tree (the report's own S15
question, "گارد در مصرف‌کننده است یا نه").** The finite border lives
UPSTREAM at the transport: `EnfFftResults.TryParse` (the R31 round)
refuses the whole datagram on any non-finite float — "a poisoned
measurement dies HERE, whole" — and F0Hz is u32 mHz, finite by
construction. The consumer (the parity panel) can never see a
non-finite. The R44 pins now guard all EIGHT metric guards in
TryParse (the round's negative #2 found the first pin draft watched
only one — the pin was hardened to the full set before the battery).

**The rest of the window — adjudicated healthy, no edit:** the live
law (R257 tap + timer + double-buffered snapshot), the R258 freeze
hold, the R260 mask riding, the R269 honest-state line, the GPT-F04/
F05 session cursor + provenance pairing, the R282 close-without-
waiting (the parity disable leaves the UI thread), the analysis
worker (Task.Run + BeginInvoke marshal, the R282aq/as GC diet), the
mask campaign (async-void event shape, stop flag honored, fresh
snapshots per verdict), Closed → StopLive + HwParityStop (tap
disposed, timer stopped, event unsubscribed both arms).

**A sandbox note (the second reset):** the workspace came back from
the base commit again — recovered whole from the pushed branch, the
full battery re-ran 324/324 green BEFORE any R44 edit (the live
`SetLineData` path never overlapped the running battery), numpy
reinstalled. **A tooling lesson for the record:** `edit_file` strips
the UTF-8 BOM — the battery's own BOM check caught it (one FAIL in
the first post-edit run) and the BOM was restored; the battery then
ran 324/324 whole.

**Meters:** the R44 pins in check #324 (the one-epoch publish token,
the empty-table ban, the eight-guard S1-04 transport pin, the
executed mirror); mirror mirror_r44_static_epoch.py (the disease
documented, the read exact at x0/xLast and between samples, the
honest misses, the re-publish law, the consumer's A/B columns
filling, the invalidate law, the streamed hole law, the
static-after-stream replacement, the parametric refusal); negatives
3/3 (the empty table back, the transport guard gutted, the mirror's
consumer law corrupted) + the silent control; full battery 324/324.
No new C# self-tests (Charting has no self-test host — the chart
rounds' law: mirror + pins); the console meter stays 3039.

Firmware untouched. Stamp R282.140 / 0.1.140.

## PART R45 — S16: the STFT/CWT family — the waterfall's per-push shift (S10b-03) + the XY trace's unbounded append (S10b-05)

**The V2 report never wrote its S16 section either (it ends at the S15
ledger line) — the round ran as a direct adjudication of the family:
StftStreamer.cs, CwtAnalysis.cs, SpectrogramWindow (1,726),
ScalogramWindow, SimpleHeatmapChart, XyTraceChart.**

**S10b-03 (P3) — DONE (the round's law, the report's own design).**
Once the waterfall filled, every push shifted the whole matrix left:
bins × capacity per push — 19 MB of memmove at 4096 × 600, and the
STFT live grid reaches 2049 × 4800 = 78 MB per push. THE LAW: the
2×-capacity ring — writes append at the physical front; the
compaction (copy the newest `capacity` columns to the physical head)
runs only when the front reaches the ring's end, ONCE per `capacity`
frames — amortized ~bins doubles per frame; the visible window stays
the newest `capacity` columns (a >capacity batch keeps its newest
frames; a mid-batch compaction loses nothing). The handoff: the ring
WHOLE when it fits the cell budget (xStart = the physical column 0's
time; the caller's pinned axis shows exactly the visible span — a
manual zoom-out may reveal the ring's older half, real data at true
times, never ghosts), and the pooled WINDOW when the ring exceeds the
budget (identity when the window fits — a plain copy, never worse
than the old shift; pooled with axis-exact scaled steps otherwise).
The resident memory doubles (the report's own trade). The R83
sentinel, the S10b-02 cell guards and the GPT-F08 segment reset ride
unchanged (the reset now clears the whole ring and zeroes the ring
cursors).

**S10b-05 (P3) — DONE.** AppendTrail appended ANY size in one call
(a monster play tick handed SciChart one unbounded array) and handed
±Inf raw — ±Inf breaks AcceptsUnsortedData's auto-ranging (the S9-04
family disease). THE LAW: appends ride in batches of ≤ 4096 pairs,
and ±Inf seams to NaN per coordinate on BOTH paths (NaN is the honest
break — a gap in the line; the streaming path never decimates; the
stride stays the static preview's documented contract).

**S10b-06 — stays deferred to S17** (the report's own prerequisite:
the TimelineStrip call-frequency read). **Adjudicated healthy, no
edit:** StftStreamer (the GPT-F07 absolute grid, the F-10
allocation census, the F-11 never-silent counter, the R282h/k live
laws), CwtAnalysis (the R40/S14-07 FFT correlation, the 1/a L1
normalization, the cone of influence), ScalogramWindow (worker +
re-entrancy gate, the +1e-300 log10 guard, the honest COI wedges),
SpectrogramWindow (the E-2/P1-3/P1-4/R258-R261 family, the worker +
marshal, the tap disposed on close).

**Meters:** the R45 pins in check #324 (the six ring tokens, the
shift ban, the four XY tokens, the unbatched-Append ban, the executed
mirror); mirror mirror_r45_stream_ring.py (the ring's window matches
a reference deque EXACTLY over 23 mixed pushes, the amortization
measured >10× better than the old shift on the fixture, warm-up, the
>capacity batch, the mid-batch compaction, both handoff arms, the
segment reset, and the XY batch/seam laws); negatives 3/3 (the shift
back, the unbatched append back, the mirror's amortization
corrupted) + the silent control; full battery 324/324. No new C#
self-tests (Charting has no self-test host — the chart rounds' law:
mirror + pins); the console meter stays 3039.

Firmware untouched. Stamp R282.141 / 0.1.141.

## PART R46 — S17: the decoders + the timeline — the MaxSpan lookback index (S10b-06)

**The V2 report never wrote its S17 section either — the round ran as a
direct adjudication of the family: the 21 decoders (5,799 lines),
EventDatabase, TimelineModel, TimelineStrip, LogicAnalyzerWindow
(3,104).**

**S10b-06 — DONE (the round's law; the report's own prerequisite —
"فراوانی فراخوان را در S17 می‌خوانم" — answered on the tree).** The
frequency verdict: the strip's SetWindow fires per USER VIEW ACTION —
the chart's UserViewChanged (every wheel tick, touch-pinch delta,
pan, jump) plus each decode refresh — NEVER a render frame. But each
re-prepare called EventDatabase.Intersecting, a WHOLE-LIST O(N) walk
+ a result allocation on the UI thread: a long decode session
(100k+ events) paid a full list walk PER ZOOM TICK. THE LAW: the
database is immutable after construction — the longest span (max
over events of end − start, floored at 0; negative spans and NaN
ends only shrink the requirement) is computed ONCE in the ctor.
Intersecting scans [LowerBound(from − maxSpan), UpperBound(to)): an
event starting before the window can only reach it through its span,
and end = start + span ≤ start + maxSpan — every candidate carries
start ≥ from − maxSpan. O(log N + candidates) instead of O(N); the
degenerate case (one span covering everything) degrades honestly to
the full scan, bounded by the data's own truth, never worse. The
predicate is UNCHANGED — the mirror pins exact equality with the old
scan (same events, same order) over 60 randomized databases × 25
windows (mixed points/spans, a spanning-everything region, a
hand-edited negative span, a NaN end), and the C# self-test sweeps
windows against a brute-force twin on the same fixture shapes. The
existing golden pins (the "0x48 'H'" intersecting checks) ride
untouched.

**The 21 decoders — adjudicated healthy, no edit:** the honest-error
rule (DecoderResult.Error, never thrown for data reasons), TryParse
borders everywhere (no double.Parse in the whole family), the
samples-per-bit ≥ 2 guard family (which also protects the fs=0
capture), pin mapping by role with honest unmapped-refusals.

**A sandbox note (the THIRD reset):** the workspace came back from
the base commit again — recovered whole from the pushed branch
(a9b6d11), numpy reinstalled, the pre-round battery re-ran 324/324
green before the round's edits.

**Meters:** the R46 pins in check #324 (the three lookback tokens,
the whole-list-scan ban scoped to Intersecting's body, the two test
pins, the frequency-read comment at the wiring site, the executed
mirror); mirror mirror_r46_event_index.py (the equality property,
the edge windows, the cost law — 11 hits over 50k events touch
~11+log, not 50k — and the honest degenerate case); 2 new C#
self-tests (the console meter: 3041 = 3039 + 2); negatives 3/3 (the
whole-list scan back, the lookback bound gutted, the mirror's
lookback corrupted) + the silent control; full battery 324/324.

Firmware untouched. Stamp R282.142 / 0.1.142.

## PART R47 — S18, part 1: the wrap-up — the small-law sweep of the S14 leftovers

**S14-09 (the exports and the masks) — DONE.** (a) R() rode "R" — the
shortest round-trip on net10 but NOT guaranteed on net472 (the known
Framework hole), so the twin builds' exports parsed to DIFFERENT
doubles. THE LAW: G17 (round-trips on both TFMs). (b) A non-finite
number in a JSON slot wrote BARE NaN/Infinity — every strict parser
rejected the whole file. THE LAW: JN — non-finite writes null (the
honest absent), finite stays round-trippable; the JSON data arrays
ride the same law. (c) A NaN cutoff/band made the mask comparisons
false for every bin — the whole mask read zero, silently. THE LAW:
the finite border on cutoff/transition/low/high (the R42 family).
(d) The MaskShape doc names its true curves: FlatTop is the
smootherstep and Kaiser the cubic smoothstep — the FFTA wire names
kept verbatim for parity (renaming would break the contract).

**S14-10 — items 1, 5, 6, 4 DONE.** (1) The peak detector's
first-scanned-keeps dropped a TALLER close peak silently — THE LAW:
the newcomer evicts the tallest close neighbour (a weaker newcomer
still waits; a cluster collapses to its tallest survivor) — the ONE
deliberate parity deviation the V2 audit ordered, named in the
header (the dead TooClose retired with it). (5) The IM3/IMD products
read the EXACT integer bin 2f1−f2 — up to a bin off for non-coherent
tones, up to 3.9 dB of Rect scalloping, the IM UNDER-reported. THE
LAW: the product's power is the max over the ±2-bin neighbourhood
(PowerDbLocalMax; the windows never reach the tones — the tone gap
is ≥ 8 bins by construction). (6) The SNR preset's line names its
law: "tone-to-floor, per bin" (it is NOT FftMetrics' full-band SNR —
the two differ by ~10·log10(N/2/ENBW)). (4) FftaCapabilities' doc
states the honest scope: the surveyed SPEC, never a runtime probe —
the native DLL's presence rides FftaNative's own load verdict.

**S14-08 — DONE (the label half).** The EMC verdict now names its
RBW: "fs/N — indicative, not CISPR 16-1-1's 9/120 kHz" (the QP
detector's charge constant rides the frame cadence; the verdict was
already "pre-compliance (indicative)"). The Pow(10, db/20) per-bin
cost and the streaming STFT write stay deferred (bench-bound).

**Adjudicated CLOSED on the tree:** S14-10 item 3 (the "Average hold
(dB trace)" label + the R174 power-vs-dB doc) and the advisory
verdict label above. **Deferred with named prerequisites:** S14-10
item 2 (the THD above-Nyquist inconsistency — an aliasing-law design
decision that moves goldens), S14-10 item 4's runtime probe half,
S14-08's detector rework, S14-09's streaming STFT export, S9-05 (the
SetPointMarkers cap), S10-05 (the overview lock scope), S12-05..08
(the trigger family), S1-14 (the UDP A/B arm — bench-bound), F-15
phase 2, the R32 P3 batch and §6ج — the next rounds' map.

**Meters:** the R47 pins in check #324 (the three export tokens + the
"R" ban, the three mask tokens, the three peak tokens + the
silent-drop ban + the dead TooClose gone, the three preset tokens,
the IMD local-max token, the two window labels, the capability doc,
the three test pins, the executed mirror); mirror mirror_r47_wrapup.py
(the G17 round-trip, json.loads ACCEPTING the file the old law
rejected, the tallest-wins law, the weaker-newcomer wait, the cluster
collapse, the ±1-off product found at true power, the smeared
product's tallest bin, the empty neighbourhood); 3 new C# self-tests
(the console meter: 3044 = 3041 + 3; the existing IP3/IMD goldens
survive — the exact-bin fixtures are identity under the local-max
law); negatives 3/3 (the "R"+bare-NaN back, the silent drop back, the
mirror's IM window gutted) + the silent control; full battery
324/324.

Firmware untouched. Stamp R282.143 / 0.1.143.

## PART R48 — S18, part 2: THE GOLDEN METRICS CORPUS

**The S14 summary's own acceptance, delivered: "یک مجموعهٔ golden
برای هر ۵ عدد (SNR، SINAD، THD+N، SFDR، ENOB) با سینوس ایدئال و
سینوس+نویز معلوم برای هر ۴ پنجره."**

**THE CORPUS (deterministic, portable C# ↔ Python):** the noise is a
shared 64-bit LCG (state·6364136223846793005 +
1442695040888963407 mod 2^64; u = ((state>>33)&0x7FFFFFFF)/2^31;
sample = σ(2u−1), uniform ±σ, variance σ²/3) — bit-exact in both
languages. The signal: a 1 Vpk coherent sine at EXACTLY bin 1000 of
N=8192 at 48 kS/s, σ=0.002 → the ANALYTIC SNR =
10·log10(0.5/(σ²/3)) = 55.74 dB. The pipeline is the REAL one —
SpectrumAnalyzer.Analyze → the CG-compensated one-sided peak
amplitudes → FftMetrics.Compute with ExclusionBins=4, the window's
own EnbwBins and FullScaleVolts=1 — over the four classic windows
(Rect, Hann, Hamming, the 3-term Blackman).

**THE GOLDENS:** the ideal sine reads THD EXACTLY 0, SNR/SFDR above
the 240 dB float-leakage floor (the cosine windows' Dirichlet zeros —
only floating-point residue remains, ~314 dB), ENOB above 39 bits,
and the coherent tone's CG-compensated peak EXACTLY 1.0. The
known-noise sine: SNR within 0.5 dB of the window-INDEPENDENT
analytic 55.74 dB on EVERY window (the ENBW law, S14-04's own
evidence now golden on four windows), SINAD = SNR (THD+N with no
harmonic model), ENOB exactly its own formula, and SFDR at the
mirror-computed golden literals — Rect 82.868, Hann 80.225, Hamming
80.688, Blackman 79.522 dB — the LCG's own fingerprint (the max
noise bin; a different seed moves them, which the negative battery
proves). The mirror (numpy) independently runs the same pipeline and
asserts the same bands; the four windows agree within 0.5 dB.

**A build-class lesson caught by the battery:** the first draft's
locals (`peak`, `m`, `r`) collided with nested-scope names elsewhere
in the self-test giant — the battery's own CS0136/D-7 check FAILED
(2 of 324) and the locals were renamed to the g48 prefix before the
full run.

**Meters:** the R48 pins in check #324 (the five corpus tokens — the
two test pins, the LCG constant, the SFDR literal array, the analytic
constant — and the executed mirror); mirror mirror_r48_golden_corpus.py
(the LCG determinism, the ideal-sine floor bounds, the analytic band
on four windows, the ENOB formula, the peak exactness, the
window-agreement law); 5 new C# self-tests (the console meter:
3049 = 3044 + 5); negatives 3/3 (the SFDR literal corrupted — a
different seed's fingerprint, the LCG constant corrupted, the
mirror's ENBW division gutted) + the silent control; full battery
324/324.

## PART R49 — S12: the trigger family — THE STAMP LAW (S12-05), the label law (S12-06), the zone index (S12-07)

**The V2 audit's S12-05: the stream trigger families fired on the
HYSTERESIS BAND crossing — the returned index sat H/slope AFTER the
actual level crossing and SHIFTED WITH amplitude and slope. THE LAW:
arm with the band (the noise-immunity state machine is UNTOUCHED — a
wiggle inside the band still never fires), STAMP at the level: the
returned index is the FIRST SAMPLE AT/AFTER the interpolated level
crossing, with the last sample strictly on the crossing's start side
as the interpolation's other end (clamped to [prev+1, i]; with H = 0
the law is BIT-IDENTICAL to the old one — the H=0 goldens never
move, and the R153 battery at H=0 is the live proof).** The report's
own fixture: H = 0.45 V on level 0, a 0.1 V/us and a 0.3 V/us edge
both cross the level at sample 50; the old band law stamped them 55
vs 52 — a 3-sample amplitude-dependent shift; the level law stamps
BOTH at 50. The WIDTH now runs level-stamp to level-stamp: the
asymmetric fixture (fall 0.2, rise 0.1 V/sample, H = 0.3) reads the
TRUE 25 us where the old band-to-band read 26 — the H/slope bend on
asymmetric edges is dead. The RUNT fires stamp at its closing
LowLevel crossing (56, not the band-exit 57). RiseFallTime and
Timeout KEEP their band anchors by design: the rise-time READING
cancels the band delays to first order (both ends shift by H/slope)
and Timeout's activity IS the band — neither is a stamp surface.
NthEdge rides the same stamp as Edge.

**S12-06 (the label law, UI-side):** the Pulse label in the trigger
panel now names the engine's own convention in a one-line tooltip —
"the width is the pulse that ENDS on the selected edge: a rising edge
measures the LOW pulse that closes on it (a falling edge, the HIGH
pulse)" — the PulseWidthRule wiring (:14397, Rising → negative
polarity) is honest; only the naming was silent.

**S12-07 (the zone index):** ZoneTrigger.FindFirst walked the zone
window for EVERY candidate — up to 4096 candidates × the zone width
(a 1 M-sample zone meant ~4e9 comparisons). THE LAW: one prefix-count
array per zone over the gate; each candidate's window is an O(1)
any-query (prefix[kEnd+1] − prefix[kStart] > 0), the SAME clamped
windows and both-ends-inclusive band as Qualifies. The verdicts are
EXACTLY the brute-force loop's — pinned three ways: the mirror's
randomized equivalence (50 trials × 2 conditions), the C# self-test
(FindFirst vs the still-public brute-force Qualifies on both
conditions + the gate-clipped window + the null case), and the cost
fixture (3 zones × 2100 + 200×3 ≪ brute).

**S12-08 (closed on the tree, no edit):** the triggered windows ride
the GPT-F05 law — RAW samples, decim = 1 (OscilloscopeWindow.xaml.cs
:3824); a decimating trigger path would resample the very edges the
stamps now name. Documented here as the family's boundary.

**The engineering notes:** the trackers advance AFTER the state
machine (TrackStampRefs on every Feed; the seed seeds them too), so a
crossing at i interpolates from the newest entry at or before i−1;
the seed branch's double call is idempotent. The ceiling of the
crossing position always lands on prev+1 (frac ∈ (0,1] by the strict
tracker sides) — the interpolation documents the law, the clamp
enforces it. Reset clears the trackers.

**The pins (check #324):** six test tokens + StampAtLevel + the
double TrackStampRefs + the Edge/Width-Glitch/Runt stamp shapes + the
prefix-count line + the tooltip token + the executed mirror
(mirror_r49_trigger_stamps.py: the two-slope same-stamp, H=0
bit-identity over 40 randomized trials × 5 families, the 25 us width
vs the old 26, the runt 56, the wiggle immunity, the zone equivalence
at a tenth of the brute-force work); 6 new C# self-tests (console
meter: **3055 = 3049+6**); negative battery **3/3** (the Edge family
reverted to the band index; the tooltip removed; the mirror's tracker
taught to count ==level as below — the width read 28 us and the
battery caught it; a floor-vs-ceil mirror corruption was
mathematically INERT under the clamp and correctly did NOT fail —
replaced) + the silent control; full battery 324/324.

## PART R50 — S14-10, the alias item: THE ALIAS LAW for THD's beyond-Nyquist harmonics

**The report's own words: THD took the harmonics above Nyquist
DIFFERENTLY in two places — FftHarmonics.Extract folded them (FFTA's
own FFTA_AliasFrequencyF32 law) while SpectrumAnalyzer.MeasureCore
DROPPED them (the bin >= half guard) — the live measurement path
silently under-read THD whenever a harmonic crossed Nyquist. THE LAW:
ONE fold law everywhere.** MeasureCore folds the harmonic position
into the band — bins: b mod N, mirrored around N/2, the exact
bin-domain image of FftHarmonics.AliasFrequency — and MEASURES the
alias: the sampled record genuinely contains it (the ADC already
folded the analog harmonic into the band; a 49.2 kHz 7th on a
48 kS/s run IS the 1.22 kHz bin). Below Nyquist the fold is the
IDENTITY — every below-Nyquist golden is bit-identical (the R7-1/R274
benches included, and the stale R7-1/R274 pins were re-pointed at the
folded shapes, their intent unchanged). A fold landing at DC (bin 0)
or the Nyquist bin stays honestly unmeasured (indistinguishable from
offset); a fold landing on another tone's bin reads the MERGED bin —
the collision honesty (sampling itself merged the energies; the
mirror's synthetic edge pins it: H5/H6/H7 folding onto H3/H2/f0's own
bins). Extract's EnableAliasing flag stays — the C parity surface,
its honest NOT-FOUND twin unchanged; the two surfaces now agree
(the report's exact complaint is dead).

**The fixtures (the mirror's, computed BEFORE the code):** f0 at bin
600 of N=4096 (fs 48 k), H2/H3 in band, H4..H6 mirror-folded, H7/H8
wrapped past fs — THD climbs from the old drop-law's 22.361 % (H4..H8
silently gone) to the TRUE 28.966 %, H4/H7 read their true 0.15/0.04
at the alias bins; the unification: Extract(aliasing=true) finds the
same aliases with the same amplitudes; bit-identity over 30 randomized
below-Nyquist trials; the edge: f0 at bin 256 puts H8 EXACTLY on the
Nyquist bin — honestly unmeasured, the in-band H2..H7 all read.

**The pins (check #324):** four test tokens + the fold's two law
lines + the law comment + the ban on the old raw-position Round line
+ the Extract twin's alias-flag line + the executed mirror
(mirror_r50_thd_alias.py); 4 new C# self-tests (console meter:
**3059 = 3055+4**); negative battery **3/3** (the fold reverted to
the raw position; the mirror's mod wrap dropped — past-fs harmonics
went negative and the truth check caught the under-read; the golden
test token corrupted) + the silent control; full battery 324/324.

## PART R51 — S14-08, the cost item: THE DETECTOR REARRANGEMENT

**The report's own numbers: Math.Pow(10, db/20) for EVERY bin in
EVERY frame (500k calls on a 1M-point capture) in
SpectrumCisprDetector's dB→linear conversion, plus Log10 in TraceDb
as a fixed per-read cost. THE LAW: THE SAME FUNCTION ON THE CHEAPER
ENGINE, AND NO ROUND-TRIP WHERE THE LINEAR SOURCE ALREADY EXISTS.**

(1) FeedDb's conversion rides Math.Exp(db·(ln10/20)) — an EXACT
identity (10^(db/20) ≡ e^(db·ln10/20); the mirror pins the worst
relative agreement at 5.4e-15 over 285 001 points across the working
range), one multiply + a hardware-accelerated Exp instead of a full
generic Pow; the NaN/+Inf/−Inf semantics are Pow's own (the same
limits). The ulp-scale double-rounding differences damp in the
one-pole detector — the R162 goldens hold to their 1e-12 (the
constant-trace identity re-verified under BOTH engines in the
mirror).

(2) Feed(SpectrumResult) rides the spectrum's OWN linear amplitudes —
ZERO transcendentals per frame on the result path (the old path
round-tripped them through 20·log10 inside Analyze and back through
the per-bin Pow), and a dead bin's state is the TRUE 0: the old path
injected the dB floor's 1e-12 phantom (invisible in dB — 20·log10 of
it IS −240 — a lie in the linear state). A result without a
consistent amplitudes view falls back to the dB path (the defensive
guard).

(3) TraceDb floors a dead state at the analyzer's own display floor
(−240, the house DbFloor convention) — never −Inf on a chart axis;
TraceLinear exposes the linear state directly (a defensive copy, zero
transcendentals) for consumers that can ride linear and skip TraceDb's
per-read Log10s — the dB view's per-read cost is its own nature,
documented.

**The cost shape (the mirror's instrumented replicas):** FeedDb N
Pows/frame → N Exps/frame; Feed(result) N Pows/frame → 0. The
detector state machine itself (the switched charge/discharge one-pole)
is UNTOUCHED — the engines meet in the shared Absorb.

**The pins (check #324):** three test tokens + the Exp-engine line +
the ban on the old Pow line + the runtime's own ln(10)/20 constant +
the amplitudes-clone call + TraceLinear + the DbFloor floor + the
executed mirror (mirror_r51_emc_cost.py: the engine identity over
285k points, the goldens under both engines, the result-path
equivalence with the dead-bin honesty and the phantom witness, the
call counts, the defensive copy, the −Inf import); 3 new C# self-tests
(console meter: **3062 = 3059+3**); negative battery **3/3** (FeedDb
reverted to Pow; the mirror's engine constant corrupted to ln10/10 —
the alive-bin agreement caught it at −40 vs −80; Feed(result) reverted
to the dB round-trip) + the silent control; full battery 324/324 —
the BOM check itself caught the edit-tool BOM swallow mid-round (the
recorded lesson, enforced by the battery).

## PART R52 — S14-09, the streaming half: THE STFT EXPORT NEVER MATERIALIZES THE MATRIX

**The report's own words: the FULL STFT text (frames × bins × ~12
bytes) is built in memory (:134-151) and reaches GB for a large
matrix — stream it out instead. THE LAW: WriteStftCsv(result, writer)
hands the caller's writer ONE ROW PER FRAME, field by field — the
WRITER is the buffer (no row buffer, no matrix buffer), the bytes are
the old one-shot law's EXACTLY: G17 numbers, EXPLICIT CRLF (never
WriteLine — the caller's NewLine setting cannot change the file), the
P2-9 cell-start times, the same validation. The writer is NEVER
disposed there (the caller owns the stream's lifetime). StftToCsv
stays as the convenience wrapper — a StringWriter handed to the
stream, bit-identical to the old one-shot (the existing golden test
passes untouched); the law lives in ONE place. The Spectrogram view's
CSV branch streams a StreamWriter over the file (UTF-8 with the same
preamble as WriteAllText — the file bytes are identical); the JSON
path is metadata-only and unchanged.**

The cost shape (the mirror's instrumented sinks): the streamed path's
peak live bytes stay at header + one row (the 400×129 witness: 3 515
vs the one-shot's 1 023 102 bytes; a 2000×513 matrix streams 2001
rows at the same one-row peak — the header and the first row share
the writer's first buffer window, the honest bound). Byte-identity is
pinned on three shapes, with a hostile NewLine sink proving the CRLF
never leaks, the P2-9 cell law on the frame rows, the G17 round-trips
and the JN null for a NaN cell.

**The pins (check #324):** two test tokens + the WriteStftCsv
signature + the wrapper's delegation call + the ban on the old
one-shot matrix loop + the WriteLine/Dispose bans + the view's
streaming call + the ban on the view's whole-string call + the
executed mirror (mirror_r52_stft_stream.py); 2 new C# self-tests
(console meter: **3064 = 3062+2**); negative battery **3/3** (the
wrapper reverted to its own StringBuilder body; the view reverted to
the whole-text WriteAllText; the mirror's per-row cadence dropped —
the peak-live witness caught 1 023 102 bytes) + the silent control;
full battery 324/324. The round began with the FOURTH sandbox reset
(recovered: the ff-only merge to origin — d59df30 — plus the numpy
reinstall; the battery green before any edit).

## PART R53 — S9-05: THE CHART OWNS THE MARKER CAP

**The report's own words: SetPointMarkers is degree-2 — the lane
allocation is a nested O(count²·lanes) loop and every marker adds TWO
SciChart annotations; tens of thousands of annotations slow SciChart
and freeze the UI. The caller caps were checked on the tree first
(the report's own instruction): the mask path caps at 8, the FFT peak
paths ride MaxPeaks — but the SEARCH path hands the fires of a WHOLE
deep window (thousands on a chatter capture, tens of thousands on a
1M-sample noise window). THE FIX (the report's own): a cap of 200 IN
THE CHART ITSELF + an honest "+N more".**

THE LAW: SetPointMarkers places at most MaxPointMarkers = 200 markers
— the FIRST ones (time order preserved) — plus ONE "+N more" chip
pinned to the top-right corner (fully relative coordinates, never
tied to a data X) in the SAME family group (cleared with the rest).
At or below the cap the behavior is bit-identical to the old law
(every marker, no more-chip; 201 → 200 + "+1 more"). The fallback
X-range scan rides the DRAWN markers too (the hidden ones are not on
the chart). The cap bounds BOTH costs regardless of N: the lane
loop's comparisons (the mirror's witness: 236,964,098 at N=5000 under
the old law vs 102,000 capped — 2,323×) and the annotation count
(≤ 2·200+1 = 401) — the freeze is structurally dead, and every
consumer is covered once, forever (no caller needs to remember a
cap). The R282k lane law itself is UNTOUCHED (its pins pass as-is).

**The pins (check #324):** the cap constant + the hidden counter +
the capped count line + the more-chip text + the family-group add +
the ban on the old uncapped count line + the ban on times.Length
loops in the placement + the executed mirror
(mirror_r53_marker_cap.py: the cap, the first-200 order, the
bit-identity at 0/1/7/199/200, the N-independence of the lane work
and the annotation bound, the family bookkeeping); UI-side law — no
C# self-test (the SciChart surface is not instantiable headless; the
R49-tooltip precedent; the console meter stays 3064); negative
battery **3/3** (the cap removed — count = times.Length again; the
more-chip text corrupted; the mirror's cap set to 1e9 — it collapsed
into the quadratic and crashed without a PASS) + the silent control;
full battery 324/324.

## PART R54 — S10-05: THE OVERVIEW OWNS A SNAPSHOT, NOT THE GATE

**The report's own words: the overview chart holds the mirror lock
for 16k samples × O(epoch) — RedrawOverviewEnvelopeInner under
_mirrorGates[line] calls TryGetSample twice and MirrorX (itself
O(epochs), up to 64) per sample (~16k × 64 ≈ 1M ops every 200 ms),
and the drain thread waits right there for FeedStreamMirror. THE FIX
(the report's own): like RenderStreamWindow — two small copies under
the lock, compute outside.**

THE LAW: under the line's leaf gate ONLY THE SNAPSHOT — the scalars
(first/last/stride, the legacy-grid fallback), the epoch table
deep-copied into the UI-thread scratches (≤ MirrorEpochCap = 64
entries), and the STRIDED sample view (the walk's own stride; the
values WITH their g indices — a missed TryGetSample skips exactly as
the old walk did). One consistent story: the B22 torn-read fix is
INTACT — the gate still orders the snapshot against the drain's
append (the mirror's tearing witness proves a naive unlocked walk
mixes the drain's ring rewrite into its story). OUTSIDE the gate:
pass 1 (the per-line extent) and pass 2 (the per-column envelope,
every sample-to-X mapping on the copied table — OvSnapshotX,
MirrorX's exact law newest-first with the legacy fallback). The
scratch sizing follows the stride LAW, never the hope: stride stays
1 up to a 16383-sample span, so the worst copy is 16384 entries —
_ovSnap/_ovG at 16385.

The cost shape (the mirror's instrumented gate meter): the hold
collapses from 550,044 ops (the old two-pass walk under the gate, 64
epochs) to 8,334 (the strided copy alone) — 66×, and
EPOCH-INDEPENDENT where the old hold grew linearly with the table;
the drain's FeedStreamMirror now waits behind a copy (~µs), never
behind the overview's arithmetic. The envelope is the OLD law's
EXACTLY over 25 randomized grids (NaN cells and mirror-window misses
included) — same stride, same samples, same epochs (copied under the
same hold), same column math. The B22-era pin (the lock within the
method's head) passes as-is; the SiteOverviewRead diagnostic stays
in the gate; the R282h/R282at pins are untouched.

**The pins (check #324):** the law comment + the two copy lines + the
OvSnapshotX helper and its outside call + the scratch sizing + the
exactly-one strided walk under the gate + the ban on a live MirrorX
in the walk + both S10-04 non-finite skips + the executed mirror
(mirror_r54_overview_snapshot.py); UI-side law — no C# self-test
(the WPF chart is not instantiable headless; the R53 precedent; the
console meter stays 3064); negative battery **3/3** (the outside walk
reverted to the LIVE MirrorX — caught by the dead-code census as a
caller-less OvSnapshotX AND the ban; the g-index copy dropped; the
mirror taught to charge MirrorX under the gate — the
epoch-independence check caught 541,710 vs 8,334) + the silent
control; full battery 324/324.

## PART R55 — S1-14: THE PUMP ARM IS ALLOCATION-FREE AT STEADY STATE

**The report's own words: per datagram the receive thread allocates
a byte[] + IPEndPoint from UdpClient.Receive (the same
IPEndPoint.Snapshot the SciChart autopsy saw bordering the damage),
a before int[], rawChannels + short[count] per channel, a
List<PendingFrame>, double[] per channel and DeviceFrame/
DeviceChannelData/EventArgs — ~10-15 objects per datagram at ~5.5k
datagrams/s. NOT the proven crash cause — but the autopsies show the
damage adjacent to this thread's young allocations, so an A/B ARM is
proposed: Socket.ReceiveFrom on a pre-allocated buffer, a fixed
EndPoint, and looped frames; if the time-to-death changes, that is
the direct witness (bench-bound).**

THE DELIVERABLE HALF (the pump arm — the host side of the A/B):
(1) the receive rides Socket.ReceiveFrom into ONE pre-allocated
65507-byte buffer (65535 − 20 IP − 8 UDP: every valid IPv4 UDP
datagram fits by construction; a bigger one is impossible on the
wire — a hostile local jumbogram lands WSAEMSGSIZE, the pump's
existing counted-error law); (2) the remote EndPoint is REUSED
(ReceiveFrom mutates it in place — no IPEndPoint.Snapshot per
datagram); (3) the event carries the LENGTH — (buffer, length) is
exactly UdpClient.Receive's exact-size semantics (the stale tail
never leaks into the parse — 200 random probes + the short-after-long
case); the buffer is valid ONLY during the handler, and the parser
reads by index and copies its payloads out (verified on the tree:
zero field assignments of the array); (4) the before-counts ride a
reusable scratch, reallocated ONLY when the session's channel count
changes. The pump's own storm falls from 3 objects/datagram (16.5k/s
at the report's 5.5k/s) to ~0 at steady state (0.8/s over a 10 s run
with 5 channel changes). The 1-arg Feed stays (delegating — the 31
existing test callers keep their law).

THE BENCH-BOUND HALF (named, not hidden): the parse-side ~12
objects/datagram (frames, per-channel arrays, EventArgs) STAY
per-datagram — they ESCAPE to consumers, their pooling changes
consumer-lifetime semantics, and the time-to-death verdict is the
bench's A/B (the report's own framing: NOT the proven crash cause).
The pump arm is the host side of that experiment: the bench now has
a clean variable to flip.

**The engineering notes:** the event signature change ripples to the
interface, the class, the mock (DirectDatagramSource — the transport
self-test's own source) and OnDatagram — all in the Transport
assembly; the parser gains the (byte[], int) overload with the same
transactional walk (off + 3 > length, off + len > length — the GPT-F02
law on the new boundary). Two stale pins (the RX meter, the consumed
Feed result) were re-pointed at the length shapes, their laws
unchanged.

**The pins (check #324):** the buffer sizing line + the ReceiveFrom
shape + the reused remote + the (buffer, received) raise + the
before-scratch guard + the 2-arg overload + the 1-arg delegation +
the ban on _client.Receive(ref + the event type on both declarations
+ the law comment + two transport test tokens + the executed mirror
(mirror_r55_udp_pump.py: the allocation counts 3/datagram → ~0, the
sizing law incl. the jumbogram path, the length law, the no-retain
probe, the honest ledger — the pump's 3-of-15 share named); 2 new
TRANSPORT self-tests (the reused-buffer identity + the length-is-the-
wall; the Core console meter stays 3064); negative battery **3/3** —
the second negative EXPOSED A PIN GAP first (the scratch's
realloc-only-on-change guard was not pinned; the battery stayed
green — the guard pin was added and the negative re-run, now red) —
(the raise cloned per datagram; the scratch reallocating every
datagram; the mirror handing the buffer length instead of the
received) + the silent control; full battery 324/324.

Firmware untouched. Stamp R282.151 / 0.1.151.

## PART R56 — F-15 PHASE 2: THE REMAINING CENSUS TRUTH (xsa= / kmax=)

**The verdict's own words: the round is worth it for the rewrite cadence
plus three instruments — the UI tick max, the pin timer, the
series-vs-axis field — and the heartbeat priority.** Phase 1 was
adjudicated CLOSED on the tree, no edit: the pull-owned rewrite
generations, the slow-sweep quantum (B7), srs= reading the DRAWN window,
utk=/tf=, pmax=, xe=, the Normal heartbeat, and the xq run-boundary
guard — the B-rounds had already delivered every one. The remainder is
this round:

**xsa= — the DIRECT series-vs-axis field the verdict asked for:** the
axis's right edge minus the drawn span's right edge, RAW — no clamp, no
derivation, max per second. The per-sample identity xsa == xq + srs
holds at every instant (the mirror proves it exact), but xsa is the
bill read as ITSELF: the F-19 t=20s pathology — xq~0 while the honest
gap was 1442 ms — now prints 1442 directly. A negative overhang (the
series ahead of the axis) ships RAW; the srs clamp must not leak into
the direct field. The census line gates xsa= on its sample count — an
unsampled second stays silent, never a fake 0.

**kmax= — the knob's real bill (F-15's second NO-INSTRUMENT: "the
knob's real bill lands in class 2, diluted 10x by the EMA"):** the max
across BOTH halves of the knob's path — the light handler (a
try/finally riding the whole body, so every exit path pays the meter)
and the settle tick's heavy apply (retention, fence, publish). Raw max,
no EMA.

**The GC pause instrument stays DEFERRED-BENCH, named, not hidden:** a
runtime-tier GC API surface is unverifiable without a compiler in the
sandbox — the never-ship-unverifiable-API law. The gen counts (xe=)
already ride the census.

**The mirror (tools/mirrors/mirror_r56_census_truth.py, PASS):** the
per-sample identity xsa == xq + srs raw; the t=20s pathology read
directly (1442 ms); the negative overhang unclamped; the knob storm
→ one settle apply; the phase-1 + defer ledger.

**The pins ride the R33 law block (battery 324 — no new check class;
the console meter stays 3064, the R53/R54 headless-WPF precedent):**
the axisRead hoist + the raw xsa line + the max/sample pair + both knob
meter sites + both census fields + the flush + the sample-count gate +
the ban on an xsa clamp + the executed mirror. Negative battery
**3/3** (the xsa sample site removed — three tokens red at once; the
settle half of the knob meter removed; the mirror verdict flipped) +
the silent control; full battery 324/324.

**A round-log confession:** mid-round a `git checkout` on the window
file — the "restore" after a missed anchor (the wrong indent) ran
against HEAD, not the working tree — wiped the uncommitted phase-2
edits. The rebuild was driven by the pin tokens themselves: the law was
written before the second application, and defined the code. The full
battery and all three negatives were re-taken on the rebuilt tree.

Firmware untouched. Stamp R282.152 / 0.1.152.

## PART R57 — THE COMPILE-FIX ROUND: THE COMPILE-SHADOW LAW

**His bench build (both TFMs) caught 10 CS errors the battery could not
see — the sandbox has no compiler, and the Core build had been dark
since R42's guard chains landed. The compiler log is the round's
meter, his bench the only compiler.** The ten, by class:

**CS0019 x2 — void cannot ride an operator.** R42's NaN-guard sweep
wrote the two guard families as ONE Check per family with the
individual CheckThrows links chained by && — but CheckThrows is VOID.
THE FIX: the boolean twin `SelfTest.Throws<TException>(Action)` —
returns whether the guard threw (the wrong-exception case returns
false too: the twin never swallows a wrong guard); the ten links now
ride it, one Check per family carries the message.

**CS7036 x1 — the lost argument.** The S14-01 arity test's
EvaluateDbuV call lost its correctionDb when the correction round
rewrote the signature — every other call site was updated, this one
was missed. THE FIX: `0.0` supplied.

**CS0103 x6 + CS1501 x1 — the g-prefix rename's residue.** R48's
golden-corpus block renamed its locals to g48-names; seven reads kept
the bare r/m/peak. THE FIX: g48r/g48m/g48peak at all seven sites.

**THE LAW (the permanent sweep, check #325 — the bench compiler's own
shadow until the sandbox grows one):** three scans over the self-test
corpus (the five test files), comments and strings stripped first:
(1) **CheckThrows-is-a-statement** — its occurrence must be preceded
by `;` `{` or `}`, never an operator (the CS0019 class);
(2) **the undeclared-receiver scan** — every lowercase receiver
(x.Member) must be declared in an enclosing block-chain scope (locals
with initializers or not, nullable and array and qualified types,
multi-declarators, outs/refs, loop and lambda and delegate params,
file fields — the CS0103 class); block-scoped, not class-scoped: the
g48 bug lived in a 33k-line method where a file-scope universe would
have hidden it;
(3) **the call-arity scan** — a call whose name is declared in the
solution must match some declared overload's arity (optional params
expand the set, an extension's `this` receiver is not an argument,
variadic `params` are exempt, generic brackets are masked honestly, a
comma inside `Dictionary<int, double>` is not an argument comma; calls
on local/BCL receivers and BCL-collision names like ToString/Contains
are OUT of the law's reach — named, not hidden).

**The tune pass:** the scans were built standalone and iterated to
silence on the clean tree first (62 -> 2 -> 0 receiver hits; 2103 ->
772 -> 75 -> 15 -> 0 arity hits — the void-in-KEYWORDS parse bug, the
generic-comma splits, the primitive receivers, the BCL surface), then
embedded. **Negative battery 3/3** (a chain link reverted to
CheckThrows; the EvaluateDbuV argument dropped again; the bare
g48r/m/peak back) — each caught TWICE (the scan AND the pin), full
battery red 1-of-325 each time + the silent control green. Full
battery **325/325** (the new check rides CHECKS as #325).

**The honest caveats, named:** his bench only compiled Core — the
downstream projects (Transport/App/Charting) surface their own errors
(if any) only after Core is green; the compile-shadow law covers the
self-test corpus, not the whole tree. The expected console meter at
the next bench run: **3064 - 10 = 3054** (the ten guard links now
ride the boolean twin — one registration per family instead of ten;
the last documented number 3064 never actually ran — the file did not
compile). The net10 WARNINGS are not errors and stay named-not-fixed:
SYSLIB0051 (Codec.cs's obsolete serialization ctor) and CA1416
(HostIdentity's WMI calls, Windows-only by design). A sandbox note:
the environment reset again mid-round (the repo back at the base
commit, numpy gone) — restored by fetch + ff-only merge + numpy
reinstall; the first battery run failed 11 mirrors on the missing
numpy alone, green after the install.

Firmware untouched. Stamp R282.153 / 0.1.153.

## PART R58 — THE CONSOLE-DEBT ROUND: 18 FAILURES, 18 ROOTS, ONE MIRROR

**His bench ran the console self-test for the first time since the compile
broke: 2994 passed, 18 failed. Every failure was a debt the never-run
console expectations had accrued — the mirrors verified the math, the
bench verified nothing. This round pays the debt: 7 engine laws, 1 mock
law, 10 test truths — every number proven in mirror_r58_console_debt.py
(36 laws, PASS) BEFORE the code landed. The mirror's own needle
discipline caught five author errors on the way (the old-law
normalization, the triangle's band arithmetic, the linear-feed env, the
mask fixture's indexing, the 45-vs-49 pass count).**

**The engines:**
(1) **The falling edge interpolates** — InterpolatedCrossing's born-broken
`denom <= 0` guard (written for the degenerate bracket, ate EVERY falling
edge since R37): the down stamp was the integer sample, duty read +0.45
samples on a 0/1 square (0.2545/0.7045 on his bench). `denom == 0` only.
(2) **The static gates ride the live engine's R282z law** —
MeasurementMath.Frequency and DeepMeasure started COLD: a signal that
begins at mid going up lost its first rise (Phase read NaN), and a block
whose only low sample before the first rise is sample 0 lost a cycle
(9 read as 8). Armed at rest + the born-high marker at sample 0.
(3) **TraceDb clamps the LOG at the display floor** — R51's rearrangement
floored only the dead state; Feed(result)'s TRUE linear amplitudes
printed -340 dB at sub-floor bins and the Feed/FeedDb agreement was off
by ~100 dB. Never below -240, alive or dead.
(4) **The limit verdict's NaN keeps the FINITE worst** — `margin < NaN`
is always false, so the worst-margin race stopped at the first
non-finite bin. The violation stands; the margin carries NaN only when
no finite in-span bin exists.
(5) **The mask fails closed on the READING** — the old law checked the
NaN BOUND only; an imported NaN/−Inf reading passed both bound checks
and read PASS.
(6) **The test mock delivers SYNCHRONOUSLY** — the DirectDatagramSource's
threadpool hop missed the device's 150 ms command windows under the
console harness's load (4 received, 0 matched, every Open response
late); the deterministic chain itself is mirror-proven whole. The real
pump owns a dedicated thread (R55) — unaffected.

**The test truths (each a fixture or expectation that never ran):** the
S11-01 pair rides the offset SQUARE (the audit's own sine is
mirror-proven unresolvable at a 2-period gate — the honest covariance
answers 38 us; the square keeps every element of the point and answers
25.0 EXACTLY; the old raw law misses it too — 52 us); the triangle
expects the band law's own values (28/128/228, duty 0.50 — rise/fall
0.4 ms survive untouched); the R282i oracle walks the SAME band law
(the equivalence under test is the cursor walk — the old raw-mid oracle
counted 778 cycles against the engine's 77); the weaker newcomer sits
STRICTLY inside the distance (302, not 303 — at exactly MinDistanceBins
both peaks are legal); R7-3 re-pointed at R47's taller-wins deviation
(305 evicts 300 — the pin amended, the deviation named); the 262k
acceptance seeds a +12 dB tone (the bare descending 1/f has NO >= 6 dB
prominent local max — every bin's left neighbour is taller — found = -1
honestly, .NET's own Random draw mirrored); the hostile spans are
HAND-EDITED after legal insertion (the API's validation law stands);
the width rides its own 1 MS/s (25 samples is 25 us only there — at the
section's 100 kS/s the 25.5 us floor fired anyway); the born-high zone
fixture has NINE candidates (the seed owns index 0); and two
expectation slips corrected by the mirror (the finite worst is
12.5474 dB — 56 + 4·log10(2)/log10(6) − 45 — not 11.0; the NaN-mask
fixture passes 49 — it carries no hot bins, not 45).

**The R7-3 pin and the R51 TraceDb pin were amended in place, each
naming R58.** Negative battery **3/3** (the falling-edge guard back; the
mask's fail-closed reading law removed; the mirror's duty law
corrupted) — full battery red 1-of-325 each time + the silent control;
full battery **325/325** (the R58 pins ride the R33 block; the R57
compile-shadow scans passed over every new edit). The expected bench
console meter: **>= 3012 passed, 0 failed** — the two UNCAUGHT sections
now run to completion, so the total rises past the 3012 cases his log
counted.

**The post-script (his bench, the same round): the build caught the round's
own hotfix edit — CS0037 at EmcAnalysis.cs:411, `null` assigned to the
plain `double` WorstFrequencyHz.** Fixed (the non-finite bin's frequency,
the original semantics). The compile-shadow law grew its fourth scan per
the standing rule (a law for every error class): a member whose EVERY
declaration in the tree is a bare primitive never sits on the left of
`= null` — nullable/array/reference-typed namesakes exempt the name (the
assignment may target that declaration), the multi-declarator riders
(`string a = null, op = null;`) classify with their head's type, and the
terminator decides what the tail's comma segments are (an initializer's
expression is never a declarator — `bool idle = _mathTickBuf == null`
must not classify _mathTickBuf as a bool; both tune FPs found and named).
Negative: the bench error reintroduced is caught at the exact line;
silent control; full battery 325/325. The scan is tree-wide now — the
shadow reads names, arities, and (this one class of) types.

Firmware untouched. Stamp R282.154 / 0.1.154.

## PART R59 — THE CONSOLE-DEBT ROUND, PART 2: THE FOUR, THE NRE, THE LAW

**His bench: 3016 passed, 4 failed. Three never-run expectations and one
REAL engine bug — the round's own find, proven root-to-number in
mirror_r59_debt2.py (7 laws, PASS) before any code landed.**

**THE TRANSPORT ROOT (the real bug):** R55's allocation-free pump edit put
the before-counts SIZING outside OnDatagram's liveness guard — during
Open there is no session, sessionChannelBytes is null, and the bare
`sessionChannelBytes.Length` read threw a NullReferenceException on EVERY
datagram: after the received counter, before the matcher. The pump's (and
the mock's) catch swallowed it, so the CTL responses never reached
_pending and every command timed out — his bench's exact numbers ("4
received, 0 garbage, 0 matched"), unchanged by R58's synchronous mock
(the async mock had swallowed the same NRE in its drainer; the sync mock
was right for determinism but treated a symptom). THE FIX: the sizing
rides the `if (live)` guard. THE LAW (a permanent scan): every
sessionChannelBytes use inside OnDatagram — beyond the snapshot read and
the guard's own null test — must sit inside a liveness-guarded block
(scoped to the pump path; the configure path's same-named LOCAL list is
not the snapshot). Negative: the R55 shape back is caught twice (the pin
and the law).

**The three never-run expectations:**
- **The 30% born-high square** reads NINE complete cycles (the band law's
  born-high marker owns sample 0 — ten rises), duty exactly 0.3 on every
  one; the old 8 was the pre-R37 cold-arm count.
- **The 400-sample sine's first cycle** carries the honest NULL rise:
  the band law starts it at sample ~2 and its 10% bracket PREDATES the
  block (prevFalling = 0; the samples down there sit at ~0, never <=
  low10). Cycles 1-2 read 0.2953 ms (the 0.2954*T sine law), duty 0.50,
  1000 Hz.
- **The NaN-as-FIRST-bin verdict** names the FINITE worst — exactly
  6.0 dB at 1 MHz (the QP line's flat 56 segment minus 50) — never the
  frozen bug's NaN the old test had enshrined as a golden (the old race
  froze at the first non-finite bin; R58's law and the mid-trace test's
  own doctrine say the finite worst wins).

Negative battery 3/3 (the R55 sizing shape back — caught twice; the
duty3 count back to 8; the mirror's law corrupted), each full-battery
red 1-of-325 + the silent control; full battery **325/325**. The
expected bench console meter: **3020 passed, 0 failed** (the four).

Firmware untouched. Stamp R282.155 / 0.1.155.

## PART R60 — THE FINITE-TRUTH ROUND: THE SPECTRUM FAMILY'S THREE LIES

**Back to the main queue (the console-debt chain closed green at
3092/0 — the meter's own arithmetic confirmed the R59 root: 3016 + 4
fixed + 72 checks the aborted transport case had silenced behind its
first Open). The audit's S13 family, three roots, mirror-first
(mirror_r60_finite_truth.py, 20 laws) — and one find OF the round:
the audit's own prescribed fix for S13-05 was half a fix.**

**S13-05 — the averager that kept poison forever.** Linear/Rms/EMA
compute (x − NaN)/m = NaN, so one non-finite block owned the bin until
Reset; PeakHold married +Inf; and the alpha guard 'a <= 0 || a > 1' is
FALSE for NaN (every comparison is), so a NaN alpha walked through the
ctor and the live setter. THE ROUND'S FIND: the audit's one-line gate
(`if (!IsFinite(input[i])) continue;`) covered the updates only — the
seed's raw Array.Copy would have re-poisoned block 1, and a NaN state
is then UNGATEABLE (every later finite update computes NaN). THE HONEST
ENGINE: the finite gate owns every state write (the seed too — a
permanent law), each bin counts its own finite history (`_binCount` —
the honest m: a non-finite value never entered, so it never counted; a
NaN block is a block that never happened), and the negated conjunction
!(a > 0 && a <= 1) rejects NaN at both gates. For all-finite data the
recurrences stay FFTA-exact (the existing card (9) untouched — the
mirror's compatibility law proves it number-for-number). This is the
same doctrine the acquisition averager has carried since R19/S3-03 —
one house law ahead, one refinement stronger: the state can never
BECOME non-finite, so the accumulator-heal path is unreachable by
construction.

**S13-06 — the parabola in the wrong domain.** The three points
entered linear while window main lobes are Gaussian-like; the parabola
belongs in ln|X| (the audit's fix, with the 1e-30 floor). THE MEASURED
NUMBERS on the 21.25-bin tone (the audit's '<0.01 bin' was the
continuous-Gaussian hope — the DFT-sampled lobe is Dirichlet*window):
rect 0.2040 → 0.1546, Hann 0.0500 → 0.0155, Gaussian 0.0744 → 0.0278
bins — the direction right, the size honest, the sign flips to a small
overshoot under Hann. ParabolicAmplitude keeps its linear vertex (the
audit scoped the DELTA — the frequency was the biased one); a NaN
magnitude fails the denom guard exactly as before (|NaN| > 1e-30 is
false) and ClampDelta stays the last line of defence.

**S13-03 — the silence that lied.** One NaN sample poisons EVERY bin
of the transform (each bin sums the whole block), 'amp > 0' is false
for NaN, so the whole Db array read the −240 dB floor while peak/THD
zeroed out: broken input passed as SILENCE. THE FIX: the honest
NonFiniteSamples counter rides the dc/rms loop (measured on the given
waveform — the raw block for Analyze, the IFFT frame for editor
re-measures — never invented, never preprocessed away); Db stays
floored (display-safe) and the UI hint now says "N non-finite samples —
the spectrum is INVALID, not silent".

Console: seven new checks (the seed half 2.5/4.0 exactly, the Rms
mid-run sqrt(5), the EMA first-finite seed, the PeakHold +Inf refusal,
the NaN-alpha deaths, the Hann log-parabola inside 0.02 bin, the
counter 2-vs-0 with the floor and the THD zero) and the sub-bin law's
Parabolic bound tightened 0.35 → 0.16. Negative battery 4/4 (the gate
removed — caught twice; the beta point back to linear; the counter
assignment deleted; the mirror's seed law corrupted), each full-battery
red 1-of-326 + the silent control; full battery **326/326**. The
expected bench console meter: **3099 passed, 0 failed** (3092 + 7).

Firmware untouched. Stamp R282.156 / 0.1.156.

## PART R61 — THE WIRE-EDGES ROUND: THE SILENT CUTS, THE PAIRED CALL,
## AND A DISMISSAL WITH NUMBERS

**S1-07 + S13-07, and S13-04 dismissed at adjudication — the queue's
first dismissal proven with numbers, not memory. Mirror-first
(mirror_r61_wire_edges.py, 9 laws — it refused the mirror's own first
draft: the "exact" window-lobe claim was really a ~5e-8 floor, the
negative-frequency image's Hann skirt, and the law now says so).**

**S1-07 — the wire that cut silently.** The payload builders cast at
the wire edge: (ushort)Points, (ushort)Psc, (ushort)Arr,
(byte)Channel, (uint)TargetHz*1000, (byte)ResolutionBits,
(ushort)SampleTimeX10. The measured table: 70000 Points became 4464,
65536 Psc became 0, -1 Arr became 65535, 300 Channel became 44,
-1 MHz became 0xFFFFFC18 — the firmware received a WRONG waveform
length and nothing refused (the same silence class as S13-03). THE
LAW: the builder validates BEFORE the cast (a permanent guard-order
scan: the validation sits before the first TLV), refuses with the
parameter's name; TargetHz — the one DOUBLE — rides the R60 negated
conjunction (NaN-proof); the legal edges (0 and the wire's max) stay
legal, and the byte-exact goldens prove the in-range bytes never
moved. The file itself is mixed line-endings (CRLF head, LF middle)
— the edits rode each region's own ending.

**S13-04 — dismissed, both halves already answered.** The
"harmonics above Nyquist are dropped" complaint died with the
R50/S14-10 alias law: a harmonic beyond Nyquist folds and is
MEASURED at its alias (the 49.2 kHz 7th on a 48 kS/s run IS the
1200 Hz bin — the mirror proves the fold arithmetic). The "no
default interpolation" complaint died with R270: the UI default IS
WindowMatched, and the mirror proves the premise independently — the
lobe gain from PURE WINDOW MATH (a direct sum, no signal) matches the
FFT-measured bin amplitude and the quotient recovers the true 1.0 V,
with the honest ~5e-8 floor named (the negative-frequency image's
skirt at |W(2k+1-0.5)|, not roundoff). The audit's own scalloping
numbers confirmed on the way: Hann k+0.5 = -1.4236 dB, rect =
-3.9036 dB.

**S13-07 — the doubled native call and the storm.** GetSpectrumRe()
and GetSpectrumIm() each ran the FULL FftaCs_GetSpectrum and returned
half the answer — every both-parts consumer (all three self-test
sites) paid the call and the allocation twice. THE FIX: the paired
GetSpectrum(out re, out im) — one call, both arrays; the singles stay
as the documented one-array conveniences (one site keeps exercising
them, with the bit-identity card). And IsAvailable's failure is now
remembered for two seconds — the retry window: a DLL built moments
later is still picked up without an app restart (the feature the old
comment promised, kept), while the per-access DllNotFound
first-chance storm dies; success caches forever.

Console: +9 guaranteed (eight refusals in EnfProtocolSelfTest —
bits/sample-time/channel/points/psc/arr/hz/nan — plus the legal-edges
card) and +1 with Enf.Ffta.dll present (the pair bit-identity card,
inside the DLL-guarded section). Negative battery 4/4 (the Points
guard removed; the retry window stretched to 200 s — the pickup
feature dies exactly as a hard cache would kill it; the paired method
deleted; the mirror's fold law corrupted), each full-battery red
1-of-327 + the silent control; full battery **327/327**. The expected
bench console meter: **3101 passed without the DLL, 3102 with it**
(3092 + 9 [+1]).

Firmware untouched. Stamp R282.157 / 0.1.157.

## PART R62 — THE STRAGGLERS AND THE LAST FREEZE

**S1-17 + S1-16's host half + S5-09 + S4-05, and the S1-08
determination the audit itself deferred to us. Mirror-first
(mirror_r62_stragglers.py, 9 laws — the mirror caught four bugs in
its own first harness before it caught the engine's).**

**S1-17/S1-16 — the mailbox that parked stragglers.** _pending was
cleared only in Start: a late resend twin (the board answered try 1
after try 2 already matched) PARKED in the mailbox, and after 256
commands the byte _seq wraps — a parked twin with the recurring
(CMD,SEQ) could be served to the NEW command with the wrong payload
(the board's own cache may re-emit without executing; enf_ctl.c is
not in the zip, so the HOST side is what we can own). THE THREE LAWS:
THE DOOR (the pump's append admits only the in-flight command's seq —
everything else is dropped and counted in StaleResponsesDropped),
THE SWEEP (a command's finally kills whatever shares its seq), and
FRESHEST-WINS (the matcher scans backward — a re-emitting board's
LAST answer is the current one). The FakeEnfBoard gained
DoubleRespond (a faithful re-emitting board, distinct dseq — the
ledger would eat a true datagram duplicate whole), and two console
cards ride it: the door (a stale response for a completed command is
dropped and counted, close still completes) and the re-emitting board
(open's whole doubled command sequence survives, every twin counted,
close's doubled STOP matches its own answer).

**S5-09 — the last UI freeze.** TryBuildSources waited
_deviceTeardown.Wait(1500) ON THE UI THREAD (both callers are button
paths; even the healthy case froze for the teardown's whole
duration). The fix: ZERO wait — the refusal returns immediately and
both start paths defer off the UI thread on the file's own R282l
ticket law (DeferStartIfTeardownBusy: 10 s background bound, Dispatcher
fire, ONE auto-retry per arming — a pathologically slow board falls
back to the honest one-session refusal, no ping-pong; the FAULTED
chain never defers). Two superseded pins (the R243 transfer round's
and R255-b's Wait(1500) needles) were updated to the new law — the
R62 check now BANS any .Wait( in TryBuildSources.

**S4-05 — the silent rung.** SdivSecondsAtIndex mapped an
out-of-range index to 200 µs silently. The slider is clamped to the
19-rung ladder in XAML (0..18) and the session restore assigns
THROUGH the slider, so a live input is always in range — the fallback
hid bugs. The boundary refuses loudly now (the R61 law).

**S1-08 — DISMISSED, the determination made.** The audit deferred
("does the live path use EnfStreamParser?"): it does
(EnfDevice._parser, the datagram source's thread feeds it) — AND the
flat-memory law already bounds it: the pump clears the parser's
sample buffers at the end of EVERY pass (ClearLiveSamples), emitting
only the fresh frame. The mirror's 100-datagram law proves max held ==
ONE datagram. The unbounded growth cannot happen on the pump's watch.

Negatives 4/4 (the door removed — caught by the battery AND
mirror_r282w's own pump model; the sweep removed; the 1.5 s Wait back
— caught twice; the mirror's wrap law corrupted), each full-battery
red + the silent control; full battery **328/328**. Console: +2
cards. The expected bench console meter: **3103 passed without the
DLL, 3104 with it** (3092 + 7 + 9 + 2 [+1]).

Firmware untouched. Stamp R282.158 / 0.1.158.

## PART R63 — THE ACQUISITION-HONESTY ROUND

**S3-06 + S3-08 + S3-09 + S2-09 (the sandbox reset was recovered with
the standing procedure: fetch + ff-only + numpy). Mirror-first
(mirror_r63_acq_honesty.py, 10 laws).**

**S3-06 — the pair sort that parked NaN in the max slot.** PeakDetect's
'a <= b' (with its else-swap) put NaN in MAX for a NaN-bearing pair,
and Envelope's comparison update kept a poisoned max for up to N
acquisitions — every comparison with NaN is false. THE LAW is the
file's own R19 doctrine, now shared by the Averager and the pair
family: a non-finite sample never enters a min or a max. One finite
sample in a pair is the honest envelope of what was observed (x, x);
none is the honest no-observation (NaN, NaN) — a gap, never a
fabricated value; and a non-finite state re-seeds from the next finite
pair (the Averager's own law, three classes up). Finite data is
bit-identical (the R232 goldens untouched — the mirror's compatibility
laws).

**S3-08 — the window that outlived its run.** ScopeTapHub.Clear() reset
the ring, the written count, the gaps, the lock meters and the lag —
everything EXCEPT _lastChunkLength: the previous run's triggered
WINDOW size lingered until the new run's first feed, and the FFT
analyzer sized its one-window analysis on the OLD run. Clear resets it
to 0 now: a new run starts with NO window.

**S3-09 — the drain that starved on its own overflow.**
PointsPerTick cast BEFORE capping: a perTick past int.MaxValue cast to
a negative int and the FLOOR clamp answered 1000 points where the
ceiling meant MAX (rate 1e12 Hz @ 33 ms -> perTick 9.9e13 -> the old
answer 1000, the new 200000). Both the plain and the Debt twin cap
BEFORE the cast; the legal range is untouched.

**S2-09 — the axis that ran past the data.** SimulationBackend advanced
its frame index by the REQUESTED length while ArbitrarySignal (finite,
non-looping) returns SHORT chunks when its table runs out: a 10-sample
table at 4/frame claimed indexes 0,4,8,12 — a synthetic hole at
10..12, and the empty frames kept racing one frame per spin. THE
LOCKSTEP LAW (EnfDevice's own): the frame's length is the SHORTEST
actual channel; the axis never advances past the data (0,4,8 with
lengths 4,4,2, parked at exactly the delivered 10).

Console: +5 cards (the pair law, the envelope's finite gate + re-seed,
the overflow, the lockstep index). Negative battery 4/4 (the
NaN-parking swap back; the bare pre-cast back; the requested-length
index back; the mirror's lockstep law corrupted — one anchor retry on
the way), each full-battery red 1-of-329 + the silent control; full
battery **329/329** (the battery itself caught the round's own missing
brace before any bench did — the balance law earned its keep). The
expected bench console meter: **3108 passed without the DLL, 3109 with
it** (3092 + 7 + 9 + 2 + 5 [+1]).

Firmware untouched. Stamp R282.159 / 0.1.159.

## PART R64 — THE UNDER-THE-LOCK ROUND

**S3-04 + S2-11 + S1-19 + S2-05 (all four R63 suspensions cleared in
one round). Mirror-first (mirror_r64_lock_family.py, 10 laws).**

**S2-11 — the ring that paid a modulo per sample.** DeviceStreamSource
appended and drained its ring ONE SAMPLE AT A TIME under _gate (a
modulo + an indexed store per sample, on the UDP thread and again on
the pump thread) — at 3.8 MS/s that is ~40 ms/s of gate-hold charged
while the pump waits. THE LAW: two Array.Copy segments per operation
(putPos/putFirst + the wrapped tail for the append; getPos/getFirst +
the wrapped head for the drain), byte-identical by construction — the
mirror proves it over the seam, the overwrite drop and the absurd
frame tail (a frame longer than the ring itself). All four loops ride
the law (Push's append, Generate, and both GenerateInto/
GenerateIntoSegments twins writing the destination buffer with the
same two segments); _appended/_drained advance once per operation,
never per sample.

**S3-04 — ToArray's modulo pass.** DeepRing.ToArray walked the ring
with the same per-sample modulo loop; it now rides CopyHead's own
two-segment law (start = (_head - _count + _capacity) % _capacity
computed once, then two Array.Copy calls). The indexer half resolved
EMPTY: no loop consumer of this[] exists in the tree — the readers
ride CopyHead/CopyTail/ToArray — recorded in the ledger as the honest
empty, not a silent skip.

**S1-19 — the tearable six-field group.** Configure wrote the six echo
fields (transfer mode, decimation K, effective rate, requested rate,
the applied-settings summary, the SMP-not-echoed flag) OUTSIDE _gate
while other threads read them — x64 writes each field atomically but
the GROUP tore (a reader could see the new rate beside the old K).
The whole group plus _boardRateHz now rides the session state's ONE
gate hold; the six getters take the gate; Close resets the backing
fields inside its own lock — every read is a state that actually was.
The static check brace-scans the hold itself: existence pins cannot
see a HOIST (an assignment moved out of the block still exists, the
getters still lock) — the round's own negative proved the hole before
the pin closed it.

**S2-05 — the ceiling that lived only in the panel.** The sample-time
rate ceiling (36 MHz / (smp + N/2 + 0.5), the AN5354 silicon law:
1.5 c -> 3.6 MS/s, 810.5 c -> 43,956 Hz at 16-bit, 44,172 Hz at
8-bit) was enforced only in the SMP combo UI — a direct Configure
(SCPI, a script) could ask 1 MS/s at 810.5 cycles. Configure itself
now refuses above AdcSampleTimeTable.MaxRateHz(smpX10, bits) with an
ArgumentException that names the number — the builder is the last
line of defence, not the panel. The legal band is untouched (40 kS/s
at 810.5 cycles still arms) and the board's own 2 MS/s cap composes
separately.

Console: +3 checks (the seam card — the append and the drain across
the ring's seam byte-identical; the ceiling card — 1 MS/s at 810.5
refused with "43956" in the message, then 40 kS/s at 810.5 arms).
Negative battery 4/4 (a drain twin's per-sample loop back; the
ceiling check cut; the echo group hoisted out of the hold — the first
attempt failed to apply and its green was an unmodified file, the
second proved existence pins alone stay green, and the brace-scan pin
now owns the class; the mirror's ceiling-table row corrupted), each
full-battery red 1-of-330 + the silent control; full battery
**330/330**. The expected bench console meter: **3111 passed without
the DLL, 3112 with it** (3092 + 7 + 9 + 2 + 5 + 3 [+1]).

Firmware untouched. Stamp R282.160 / 0.1.160.

## PART R65 — THE SEAM'S CHILDREN ROUND

**S7-04 + S8-07 (both children of the wire-hole family S1-09/R282ac:
the hole itself was named long ago — the analyses that quietly crossed
it were not). Mirror-first (mirror_r65_seam_children.py, 10 laws).**

**S7-04 — DeepMeasure measured across the seam.** The deep ring sewed
wire holes shut (AddRange put the post-gap samples contiguously behind
the pre-gap tail), and DeepMeasure minted cycles ACROSS the seam: a
fabricated period (the next true crossing sits somewhere past the
gap), a rise-time level sample borrowed from the far side, a phase the
waveform never had. THE LAW (two halves): the app keeps a SEAM LEDGER
— a fed-count position per seam (a wire hole, a grid rebase, ANY
discontinuity the anchor names), pruned to the ring's own window at
every feed (a seam that fell out with the samples it tore is GONE,
not remembered) and hard-capped at 4096 (the safety valve); the
rolling DeepMeasure branch maps the ledger into the snapshot's own
coordinates and hands the breaks to the engine. The engine arms each
epoch exactly like a block start (a born-high epoch marks its OWN
rising anchor — the epoch's first cycle is measured, never lost),
never mints a cycle across a break (the seam's stub is consumed, not
measured), and bounds the rise/fall searches by the epoch (a level
sample on the far side belongs to another epoch's waveform). The
ledger's guard is strict: a break outside (0, n), unsorted or
duplicated is a bug in the LEDGER, refused by name. A seam-free block
is BIT-IDENTICAL to the old law — the two-argument Analyze delegates
with null and every golden rides untouched. The panel names the seams
("N seam(s) — no cycle spans one") so a seamed answer never
masquerades as a contiguous one. The AUTO sweep path advances the fed
total but names NO seam (it carries no wire anchor — the S7-03 class,
never a fabricated hole); the file branch's own gap ledger is named
and deferred.

**S8-07 — the math pipeline married two different instants.** The
pending queues rode per-channel FED counts as their pairing anchor.
On a continuous stream fed == wire — but ONE hole on ONE channel
desynced them FOREVER: CH1's fed sample #f was wire f+gap while CH2's
fed #f was wire f, so every pair past the seam married samples gap
apart in time (CH1−CH2 subtracted two different instants; every
windowed filter — movavg, envmax, the one-pole — filtered a stitched
signal), and the math line's mirror anchor (fed) trailed the channels
(wire) by the gap: the trace walked off its channels and never came
back. THE LAW: the wire clock. The pending queues ride the chunk's
own wire anchor; a named seam CONSUMES the channel's unpaired tail
(those samples can never pair honestly across it — the other
channel's same-time samples arrive before the post-seam chunk and are
consumed as stale by the alignment law's common-start skip, which
resyncs the pair ON the wire); a defensive disagreement check (the
anchor vs the queue's own arithmetic) catches a chunk lost between
the anchor and the feed. The seam verdict itself is ONE law at the
feed site: the chunk's anchor vs the channel's running end — the hole
the anchor named, the grid rebase (a real mid-stream rate change; the
very first anchor is not a seam), and any other disagreement, all one
verdict, read by both children. No-ledger sources keep the fed clock
(a source without an index cannot name a hole — and never fabricates
one). The lag instrument rides the SAME grid now (the lead is the
operands' wire edge with a fed fallback — one unit, always; the old
fed-vs-fed comparison would have read a phantom after every hole, the
R282c impossible class reborn).

Console: +2 cards (the seam's stub — the sewn block minted a
12-sample period across the gap, the ledger consumes it and both
survivors are the real 8; the bounded rise — the 10% level sample is
never borrowed from the far side of a seam, the old law fabricated
16/19 ms between samples the gap tore apart, the epoch-bounded search
answers NULL). Negative battery 4/4 (the cycle-span filter disabled;
the seam never lands in the ledger; the pending anchor back on the
fed clock; the mirror's wire-resync claim corrupted), each
full-battery red 1-of-331 + the silent control; full battery
**331/331**. The expected bench console meter: **3113 passed without
the DLL, 3114 with it** (3092 + 7 + 9 + 2 + 5 + 3 + 2 [+1]).

Firmware untouched. Stamp R282.161 / 0.1.161.

## PART R66 — THE INPUT-HONESTY ROUND

**S7-07's finite half + S6-05 (the half of the audit's capture-header
item the earlier rounds had left open, and the drain budget's own
snapshot law). Mirror-first (mirror_r66_input_honesty.py, 10 laws).**

**S7-07 — the gate that waved NaN and Infinity.** ReadHeader's rate
gate was 'sampleRate <= 0': NaN slips (every comparison with NaN is
false) and +Inf slips — and BOTH are parser-reachable, not
theoretical: the house deserializer round-trips the legacy NaN /
Infinity literals as exact doubles on both TFMs (the R47 JN twin —
the writer never emits them, the reader still accepts them; the B44
sentinel path on net10, JavaScriptSerializer on net472) and '1e999'
overflows to +Inf. A hand-edited (or foreign-written) .enfcap then
built -pre/rate and count/rate into the lazy chart's own
coordinates: Inf collapses the axis to zero width (a dead chart),
NaN poisons the VisibleRange itself. THE LAW: the finite gate —
!(rate > 0) || IsInfinity(rate), refused BY NAME, riding BOTH doors
of the file's rate (ReadHeader AND Load — the round's own check
caught the second door still open), the same verdict Save's own
NumericGuard.PositiveFinite rides: both directions of the file's
rate, one law. Console card: a hand-built header with
"sample_rate": NaN is refused with the name in the message.

**S6-05 — the budget that read a second clock.** RunDrainTick read
the raw _activeSampleRate/_pointsPerTick fields for its BUDGET (the
elapsed-aware box, the slice length, the Generate pull) while the
geometry rode the frozen _drainIn snapshot — a knob turn between two
reads built one tick's budget on the NEW rate and its slices on the
OLD points (a budget no single grid explains), and the math rate's
HighRes halving read a THIRD pair (a mid-tick mode switch put the
math line on a different grid than the channels for that tick — the
2x class, budget-side). THE LAW: one snapshot per tick —
PointsPerTick joins ActiveSampleRate in DrainInputs; the budget
block, the slice target, the Generate pull and the math rate's
halving all ride ONE frozen pair taken at the tick head; the
pre-publish belt falls back to the raw fields (the TransformDrain
convention, budget-side); the census's cap= divides the budget the
pull actually pays. The healthy tick is bit-identical (the mirror
proves it) and the fault-log's diagnostic rate read stays raw (a
fault report wants the live number, not the grid).

Console: +1 card (the finite gate). Negative battery 4/4 (the
ReadHeader door reverted — the first attempt ESCAPED: the ban was
one-line-shaped and the revert multi-line, the R63 lesson again; the
ban now takes the bare condition in ANY layout and the gate must
count exactly two; the Load door reverted; the budget back on the
raw fields — caught by three checks at once; the mirror's gate model
corrupted), each full-battery red 1-of-332 + the silent control;
full battery **332/332**. The expected bench console meter: **3114
passed without the DLL, 3115 with it** (3092 + 7 + 9 + 2 + 5 + 3 +
2 + 1 [+1]).

Firmware untouched. Stamp R282.162 / 0.1.162.


## PART R67 — THE HONEST-IO ROUND

(S8-03 + S8-04 — the export's RAM wall, and the mask-fail write on
the UI thread. One law for both: the caller owns the stream, the disk
never owns the thread.)

The catch, S8-03: ToCsv reserved 32*rows*channels+64 bytes of
StringBuilder BEFORE writing a single row — 320,000,064 bytes at the
2ch x 5M bench, the old code's own number — and ToString() then
doubled it (the mirror measures the peak at ~800 MB, ~9.9x the
payload the file actually needs). ToJson materialised a List per
channel plus the final string; the R53 export thread built the whole
document, then handed one giant string to WriteAllText. And the
window copied the snapshot a SECOND time (an Array.Copy per channel)
although every CollectExportChannels branch hands either a FRESH
array (the ring's ToArray) or a REPLACE-ONLY reference (the loaded
capture, the triggered window — replaced by reference on the next
capture/file, never mutated in place): the copy was pure waste.

The catch, S8-04: SaveMaskFailCapture wrote up to 16 MB of .enfcap
SYNCHRONOUSLY ON THE UI THREAD on every pass->fail verdict
(DisplayTriggered -> DrawMask -> FeedMaskVerdict) — the mask's own
evidence path froze the very thread that draws the mask.

The law, S8-03 — one implementation, two doors: WriteCsv/WriteJson
write row-by-row into the CALLER'S TextWriter (Core still owns no IO;
the string twins ToCsv/ToJson delegate through a StringWriter, so
byte-identity is by construction and the byte-exact CSV goldens ride
the one row loop). WriteJson reproduces the house Json.Write's exact
bytes — 2-space indents, ": " after every key, LFs between members
and samples, the trailing newline — the console card proves it
against the old document-tree door with only the self-stamped
timestamp cut out. The optional Action<long> progress callback fires
every 1 Mi rows (CSV) / samples (JSON). The window writes through a
1 MiB-buffered StreamWriter and the generation-guarded hint line
(the R53 pattern) names the running count; the snapshot rides BY
REFERENCE — fresh-or-replace-only made the defensive copy pure
waste. The exported bytes never moved (the format is pinned by the
identity card), only the RAM did: ~81 MB steady instead of a
~9.9x wall.

The law, S8-04 — the honest queue: the path and the CaptureData are
built on the CALLER (cheap — the window array rides by reference,
safe under replace-by-reference), the WRITE runs on ONE background
worker (a Task.Run drain loop), FIFO in the evidence's own order,
bounded at 4 pending jobs: a flood drops the NEWEST (the earliest
failures are the evidence that matters) and every drop is counted
and named on the hint line; a failed write marshals to the hint BY
NAME and the other jobs still write; the deterministic name means
the log entry and the stop reason carry the path immediately — the
file's identity never depended on the write finishing.

The mirror (mirror_r67_honest_io.py, 10 laws) ran first: the
prealloc wall vs the steady stream, the peak, the ratio; the
StringWriter twin's byte-identity; the JSON round-trip through the
app's own reader; the 1 Mi progress cadence; the replace-only
window read (the worker reads 1,2,3 while the live window reads
9,9,9); the FIFO cap (a flood of 10 writes the earliest 4, drops the
newest 6, counts every drop); the caller that never waits (1000
enqueues in ~0.1 ms); the deterministic name; the failure honesty.

Console: +3 cards (the CSV twin's byte-identity against the golden;
the JSON twin's byte-identity against the OLD tree door — only the
timestamp cut — plus the round-trip; the progress boundary firing
exactly at 1 Mi). Negative battery 4/4 (the defensive copy returned
— red 1-of-333; the synchronous CaptureFile.Save returned — red
1-of-333; WriteAllText returned — red 1-of-333; the mirror's queue
cap corrupted — law 7 broke, red 1-of-333) + the R58-shadow sanity:
the round's own false positive taught the shadow a lesson —
`Action<long> progress = null` was flagged CS0037 because the R58
classifier never saw parameter declarations (a parameter list ends
in ',' or ')', never ';'/'='/'{'), so the name kept a primitive-only
classification from an unrelated local; the R67 amendment teaches
the R58 scan that parameters are declarations too (a non-primitive
parameter exempts its name; parameters never ADD primitives) and a
planted real `double x = null` is still caught. Full battery
**333/333**. The expected bench console meter: **3117 passed without
the DLL, 3118 with it** (3114 + 3 [+1]).

Firmware untouched. Stamp R282.163 / 0.1.163.


## PART R68 — THE PULSE-WIDTH POLARITY ROUND

(S8-05's golden + S12-06's adjudication — the census's own suspicion,
answered with a proof instead of a shrug; S7-06 closed transitively,
certificate below.)

The suspicion (S8-05): PulseWidthRule maps the panel's Rising edge to
WaveformPolarity.Negative and Falling to Positive — it LOOKS inverted.
The adjudication (S12-06, whose tooltip landed in R49): "Edge" in the
pulse-width panel is the TERMINATING edge — the width is the half-pulse
that ENDS on the selected edge, so a rising edge closes a LOW pulse
(Negative) and a falling edge closes a HIGH pulse (Positive). What the
census asked for and never got is the GOLDEN: a pinned proof that the
mapping is not an inversion — that the classic spec engine
(PulseWidthTrigger, the tested reference door) and the live UI door
(PulseWidthRule's mapping into the unified WaveformRuleStream) name the
SAME pulses and fire at the SAME indices.

THE LAW — the two-door agreement: on at-level-free streams, with
Hysteresis = 0 and per-sample feeding, the R49 level-stamp (the ceiling
of the interpolated crossing) IS the raw crossing index, and the mapped
rule fires exactly where the classic does — every edge (rising, falling,
both) x every condition (LessThan, GreaterThan, InRange, OutOfRange),
36 configs in the console card, zero disagreements. The honest head
rides both doors: a pulse whose OPENING edge was never observed never
fires (the classic has no last edge; the rule engine's seed owns index
0 and the first crossing only opens). The named boundary: a sample
sitting EXACTLY on the level diverges by convention (the Schmitt
machine closes at <= level, the classic's pair rule needs strictly
below) — the mirror's L8 pins the divergence itself, both doors
deterministic; the agreement class is at-level-free streams, which is
every practical bench signal. The condition table is honest at its own
bounds: LessThan strict, GreaterThan strict, InRange inclusive,
OutOfRange the strict complement — the UI's Inside/Outside mapping
reproduces the classic table exactly, and the exactly-100-us pulse
fires InRange where LessThan refuses it.

The census's own golden, answered: the 50-us positive train at 1 MS/s,
Rising, < 100 us fires at the RISING edges 150..950 (9 fires, never a
falling edge) and the 120-us-LOW twin stays silent — the measured pulse
is the NEGATIVE one, exactly the ends-on-the-selected-edge convention.

S7-06 (the lazy open's unvalidated header rate) — closed TRANSITIVELY,
no new code: OnOpenCapture's header comes only through
CaptureFile.ReadHeader, which has carried R66's finite gate
(!(rate > 0) || IsInfinity, refused by name) since the input-honesty
round; the lazy branch's `SampleRateHz = header.SampleRateHz` reads a
rate that already passed the gate, and a bad header dies in the
ReadHeader call with the catch's own "Could not open capture" verdict.
The R68 check pins the certificate's three lines (the header source,
the lazy read, the gate).

Console: +3 cards (the census golden; the two-door agreement over 36
configs; Both-is-the-union + the strict/inclusive bounds). Negative
battery 4/4 (the window's mapping inverted — the round's own
suspicion, red 1-of-334; the tooltip sentence gutted; the agreement
card renamed away; the mirror's polarity model inverted — five mirror
laws broke at once) + silent control; full battery **334/334**. The
expected bench console meter: **3120 passed without the DLL, 3121 with
it** (3117 + 3 [+1]).

Firmware untouched. Stamp R282.164 / 0.1.164.


## PART R69 — THE LIMIT-BARS ONE-F0 ROUND

(The R271 inventory's A04, P1, CONFIRMED — the D04 law's last raw
rider on the FFT panel. The V2 census exhausted, the hunt moved to the
R271 inventory; A04 is its first still-live item on the tree.)

The catch: RenderHarmonicLimits drew the harmonic limit bars at
m.FundamentalHz * order — the RAW peak bin — while the measurement
itself reads every harmonic at round((peakBin + delta) * h) (the
INTERPOLATED fundamental's own grid), the HARMONICS table prints the
interpolated f0 * h (the R270 law), the chips ride it (R272) and the
panel's f0 line shows it. Under an off-bin tone the bars sat a GROWING
multiple of the f0 error off their own measured harmonics — on the
20.45-bin bench H2 and H3 each a full bin off the bins the engine
actually read. And the render's own half-width (max of 2% and 2 bins)
masked the sit-off INSIDE the drawn bar: the bar still overlapped its
harmonic, visible as a centre sit-off, never as a miss — the inventory
caught it by reading the numbers, not the pixels. The D04 trust class:
two numbers disagreeing on one screen.

THE LAW — the one-f0 ternary: the bars ride the interpolated f0 with
the raw fallback (interpolated > 0 ? interpolated : FundamentalHz) —
the same ternary every other surface computes. The half-bin ceiling
holds for every sub-bin offset and every order (the interpolated
basis's distance to the measured grid is the rounding's own bound),
where the raw basis breaches it freely (the raw error is the order
TIMES the f0 error, unbounded in h — the mirror's sweep counts 125
breaches over delta 0..1 x orders 2..8, worst 8 bins). The None-method
honesty keeps the fallback: with Interpolation = None every surface
sits on the peak bin, no fabricated precision, agreement preserved.
The verdict text is amplitude-only (measured vs limit) — the fix moves
X positions and never a number; the gate's measured dictionary rides
HarmonicAmplitudes untouched. The fold corner stays the gate's own: an
order beyond Nyquist is measured at its alias (the R50 law) and marked
NotMeasured under both bases.

The mirror (mirror_r69_limit_bars.py, 10 laws) ran first: the
measurement grid, the old bars' growing offset, the honest mask, the
new bars' half-bin bound, the four-surface agreement, the raw
fallback, the property sweep, the amplitude-only gate, the fold
corner, the self-consistent bar (the half-width's max rides the
corrected centre — identical under the 2-bin floor, exactly 2% of the
centre shift where the 2% component dominates).

Console: +1 card (the R7-1 fixture's own bench: the interpolated basis
lands every measured order within half a bin of the bin the engine
actually read — worst 0.35 bins — where the raw bin sits a full bin off
H3). Negative battery 4/4 (the bars reverted to the raw bin — three
problems at once; the R270 table law gutted — two checks caught it,
the R274 pocket pin and this round's; the mirror's bar model corrupted
— three laws broke; the card renamed) + silent control; full battery
**335/335**. The expected bench console meter: **3122 passed without
the DLL, 3123 with it** (3120 + 1 [+1]).

Firmware untouched. Stamp R282.165 / 0.1.165.


## PART R70 — THE AUTO-PEAK SEPARATION ROUND

(The R271 inventory's A38, P2, CONFIRMED — the auto-peak chips' own
rule was a function of the view.)

The catch: RenderSpectrumPointMarkers computed the auto-peak chips'
minimum separation from the VIEW's own span — spanRight / 25 / binHz,
with spanRight the axis span: fs/2 in Full mode, the content-following
fit span (1.25 x the strongest bin, the R260 latch) in Fit mode. The
SAME spectrum chipped DIFFERENT peaks in different span modes: on the
4096-point bench a 41-bin gate in Full against a 2-bin gate in Fit —
the -3 dB tone at bin 40 sat 20 bins from the fundamental, suppressed
by the Full gate and chipped by the Fit gate, two views, two answers.
And in Fit the sep drifted with the loudest tone's position (the same
tone set moved to bin 200 changed the gate from 2 to 10 bins): the
peak rule was a function of the signal's loudest tone, not of the
tones.

THE LAW (the inventory's own verdict): the separation derives from the
ANALYSIS band — Max(2, ceil((fs/2) / 25 / binHz)), a constant of the
analysis grid (fs, the block length); the peak set is invariant under
span-mode switches, fit drift and the user's own zoom, by construction
— the view never enters the sep's inputs. The Full view NEVER moved
(its sep was already fs/2-based — the R258 declutter verdict rides
unchanged; only the Fit and Manual views join the Full view's own
law). The shoulder bins (A21's family) stay out where the fit sep let
them compete for the cap. The DISPLAY geometry keeps its own view-side
law: the axis still rides the span modes and the bars' band still
reads the user's own zoom in Manual (the R259a law) — two jobs, two
laws, display geometry is view-side, the measured set is analysis-side.

The mirror (mirror_r70_peak_separation.py, 10 laws) ran first and
models Core's DominantPeaks exactly (the strict-edge local maxima,
strongest-first greedy, the weaker neighbour always loses, the top-5
cap) plus the two span laws: the view-joined old sep, the drift, the
new analysis-band constant, the Full-view bit-identity, the
every-view-one-set property, the shoulder gate, the greedy oracle, the
two-laws split, the Max(2,) floor on every grid size.

UI-side law, the R53/R54 precedent: no headless console card — the
mirror is the executable spec, the static check pins the window's
lines. The R258 render-law pin was updated to the new separation (the
stale-pin convention). Negative battery 4/4 (the sep reverted to the
view's span — red 2-of-336 at once; the axis law gutted; the bars'
manual band gutted — the FIRST plant ESCAPED: the pin matched the bare
substring, the hardened pin now takes the full condition in any
layout, the R63 lesson again; the mirror's basis corrupted — four laws
broke) + silent control; full battery **336/336**. The expected bench
console meter is UNCHANGED: **3122 passed without the DLL, 3123 with
it** (no console card this round).

Firmware untouched. Stamp R282.166 / 0.1.166.


## PART R71 — THE LOW-RATE BIN SENTENCE ROUND

(The R271 inventory's C34, P2, CONFIRMED — the burned-in block.)

The catch: the scope's low-rate hint burned 4096 into the FFT's bin
sentence — "The FFT's resolution: bin = rate/N (... at a 4096 block)" —
while the analyzer's block is user-selectable over the ladder
{4096, 16384, 65536, 262144} and its DEFAULT IS 65536 (_blockIndex =
2). The sentence lied 16x AT THE DEFAULT — on his 925 S/s low-rate
bench it printed a 0.2258 Hz bin while the analyzer actually resolves
0.0141 Hz — and up to 64x at the top rung: only one rung of four ever
told the truth.

THE LAW: the sentence divides by the analyzer's CURRENT block, carried
over the tap hub — LiveFftBlockSamples, one volatile int, the only
channel (no window-to-window coupling); the analyzer publishes at
construction AND at every selection (the hub never holds a stale
rung); the hub's initial value IS the analyzer's own default (65536 —
one number, two places, pinned together), so the sentence is right
even before the window opens; the N in the text always equals the N in
the division (one sentence, one number); the rate side (the effective
decimated rate, _activeSampleRate — the low-rate branch's own honesty)
and the low-rate gate (decim > 1) ride unchanged — the fix touches N
only.

The mirror (mirror_r71_bin_sentence.py, 10 laws) ran first: the
ladder and its default, the lie quantified at every rung, his bench's
numbers, the identity at every rung, the publish law (ctor + every
selection), the no-analyzer default, one-sentence-one-number, the
unchanged rate side, the unchanged gate, the channel and the sequence
(a block change followed by a hint rebuild reads the NEW N).

UI-side law, the R53/R54/R70 precedent: no headless console card —
the mirror is the executable spec, the static check pins the three
files' lines. Negative battery 4/4 (the burned-in 4096 returned; the
hub initial back to 4096 — wrong before the window opens; the
selection publish dropped — a stale rung; the mirror's identity
corrupted — two laws broke) + silent control; full battery **337/337**.
The expected bench console meter is UNCHANGED: **3122 passed without
the DLL, 3123 with it** (no console card this round).

Firmware untouched. Stamp R282.167 / 0.1.167.


## PART R72 — THE dB-REFERENCE ROUND

(The R271 inventory's A11, P1, CONFIRMED, and the D02 P0 law — "one
dB reference, stated." The census re-run first: C13/C14 and several
A-items were already closed on the tree — A11 was not: three surfaces,
zero references.)

The catch: his CH1 read «فلورمون منفی هشتاد و هشت» while the chip said
1.5 dB — the panel never said dBFS/dBV/dB-relative-to-WHAT, and the Y
axis said only "Level (dB)". The dB number had no anchor.

THE FACTS: the spectrum's dB is 20*log10(A) with A the FFT amplitude
in VOLTS (the samples are volts, the normalize law is 2/N x the
window gain) — the reference, by the formula's own constant, is
1 VOLT: 1 V reads 0.00 dB, 0.1 V reads -20.00 dB, 10 mV reads
-40.00 dB.

THE LAW: one stated reference on each surface's ANCHOR — the axis
title ("Level (dB re 1 V)", both spectrum views: the main chart and
the lower view), the measurement panel's first line ("dB re 1 V —
samples are volts"), the export's analysis block (dbReference "1V",
additive, version-1 readers skip it). The label states what the
number IS, never a convention it is not: not a full-scale claim (no
full-scale exists in the volt domain — the inventory's own "default
is dBFS" guess honestly refused: the label must state the number's
actual basis), not dBV (the convention is RMS; a 1 V peak sine reads
0.00 dB here but -3.01 dBV — the wrong label would lie by 3.01 dB on
every sine). The numbers NEVER move — the round labels, it does not
scale (ToDb's own law untouched); the ratio lines (SNR, THD %) are
reference-free by algebra (the 1 V cancels in every difference of
dBs) and need no label; the CSV needs nothing — its amplitude column
IS the disclosure (db is a monotone function of the volts column) and
its byte-exact goldens stay untouchable; the EMC/limit tables keep
their own µV basis (A29's audit, out of scope).

The mirror (mirror_r72_db_reference.py, 10 laws) ran first: the
catch, the formula's own constant, the refused conventions, the label
on every anchor, the never-moved numbers, the reference-free ratios,
the export's carriage, one-surface-one-anchor, the scope honesty.

Console: +1 card (the export's dbReference + the db column exactly
20log10 of the amplitude column, on the coherent 1 V sine bench —
A=1.0000 V, dB=0.00). Negative battery 4/4 (an axis title reverted
to the bare dB — two problems at once; the panel line dropped; the
export field dropped; the mirror's label corrupted to the refused
convention) + silent control; full battery **338/338**. The expected
bench console meter: **3123 passed without the DLL, 3124 with it**
(3122 + 1 [+1]).

Firmware untouched. Stamp R282.168 / 0.1.168.


## PART R73 — THE VOLT-TICK ROUND

(The R271 inventory's C27, the law's live remainder — "the same law,
the other axis." The census re-run first: A07 was already closed by
R273 — the IEEE power-ratio SNR with the explicit no-ENBW-factor
analysis — and the scope's X-Y mode already turns its Y Si with the
mode, R269. What remained were TWO stragglers.)

The catch: five windows already ride (Si, Si) on volt axes
(ArbWaveEditor, MeasurementSuite, MixedSignal, PowerProfiler,
SignalLab) — but the modulation constellation kept "I (V)"/"Q (V)" on
(Plain, Plain), BOTH volt axes bare (a 16-QAM point at (0.5, -0.25)
read ticks "0.5"/"-0.25", the volt only in the title), and the audio
sweep kept its "Level (V)" axis on Plain while the THD % axis beside
it was honestly Plain.

THE LAW, generalised: a volt-bearing title means a unit-bearing tick
style — every SetAxisStyle axis whose title contains "(V)" must ride
Si; the provider parses the unit from the title's parentheses ("I
(V)" -> "V", the tick reads "500 mV"), riding the console-pinned
EngineeringFormat (no new number formatting: "1" -> "1V", "0" -> "0
V", "500 m" -> "500 mV"). Plain stays HONEST for dB/deg/%/samples/
unitless titles — the enum's own doc — and the R72 dB axes ride the
title, never the ticks. The static check enforces the law over EVERY
call site in the tree, shape-free: the negative battery planted a NEW
volt-bearing Plain axis in an untouched window and the sweep caught
it.

The mirror (mirror_r73_volt_ticks.py, 10 laws) ran first: the pinned
engine, the provider's law, the title parse, the two stragglers, the
fix, the majority precedent, the honest Plain, the untouched dB axes,
the constellation before/after, the generalised detector. (Two of the
mirror's own laws were trued to the ENGINE's real shape on the first
run — "1V" glued, not "1 V": the model must follow the code, never
the aesthetic.)

UI-side law, the R53/R54/R70-R72 precedent: no headless console card.
Negative battery 4/4 (the constellation reverted; the sweep's level
axis reverted; the mirror's unit-append dropped — three laws broke;
a NEW volt-Plain axis planted in the dashboard — the generalised
sweep caught it, the law is not pin-shaped) + silent control; full
battery **339/339**. The expected bench console meter is UNCHANGED:
**3123 passed without the DLL, 3124 with it** (no console card).

Firmware untouched. Stamp R282.169 / 0.1.169.


## PART R74 — THE MATH.POS SCHEMA ROUND

(The R271 inventory's C19 — the unit-ambiguous persistence. The
census re-run first: A29 was already closed — EmcAnalysis carries the
explicit dBµV bridge, dBV + 120 − 20log10(√2), with the "could never
fail" trap fixed.)

The wart (self-admitted in the code's own comment): config
["math.pos"] carried VOLTS while the knob speaks DIVISIONS — the
restore divided by the math V/div, so the value's unit lived in the
WRITER'S code version, not in the file. And under the wart hid a real
failure mode: the restore divided by the slider's CURRENT V/div — a
pre-R261 file (no math.vdiv key) divided by TODAY'S V/div: the
writer's +3 divisions at 2 V/div saved 6.0 volts, restoring at 0.5
V/div gave 12 divisions, clamped to the +5 RAIL. The file's own
number was fine; the conversion's denominator was a guess.

THE LAW: version the schema — the save writes BOTH keys, one block,
never mixed versions: math.pos.div = the slider's own DIVISIONS
(unit-free across app versions, the knob's native language) and
math.pos = the legacy VOLTS (byte-unchanged — an old app reading a
new file finds exactly what it always looked for). The restore
PREFERS .div — a direct clamp, never a conversion, immune to the
denominator by construction; the legacy volts path runs only when
.div is absent (a pre-R74 file), its V/div dependence documented; a
hand-edited disagreement resolves to .div (the newer key is the
writer's intent, the winner named). The round-trip holds at every
writer/reader V/div pair — the position is a property of the user's
knob, not of either session's scale.

The mirror (mirror_r74_mathpos_schema.py, 10 laws) ran first: the
wart, the rail-pinning failure mode, the both-keys save, the direct
restore, the surviving legacy path, the old reader, the named
disagreement winner, the round-trip sweep, the clamp, the generalised
schema law (a persisted position is unambiguous when the key names
its unit or the denominator rides beside the volts — the bare-volts
shape is retired forever).

UI-side law, the R53/R54/R70-R73 precedent: no headless console card.
Negative battery 4/4 — with the round's own pin lesson: the balanced
conversion on the .div path ESCAPED the substring pin (the conversion
appends after the read; the pin must own the WHOLE direct-clamp line
— the R63 lesson in a new coat; the first, malformed plant was caught
by the balance law, but a compiling revert is the class the round's
own pin must own). Full battery **340/340**. The expected bench
console meter is UNCHANGED: **3123 passed without the DLL, 3124 with
it** (no console card).

Firmware untouched. Stamp R282.170 / 0.1.170.


## PART R75 — THE CONSOLE-DEBT ROUND #2 (his bench: 3117/6)

His verdict: 3117 passed, 6 failed — the first real console run
since the .154 era. Every meter in between was a PREDICTION, never a
result; the console cards were DEBT until his bench ran them (the R58
lesson, twice over). Six failures, five roots, three sides.

ENGINE DEBTS (two):
- **DeepMeasure's counter** — CycleCount was set from rising.Count − 1
  BEFORE the cycle loop and never corrected: every seam stub the R65
  law consumed left the counter one ahead of its own Cycles list (the
  sewn square read CycleCount 3 over a 2-cycle list; the bounded-rise
  card died at "cycles 4 -> 4", the [4,8) stub invisible to the
  count). The count now names the MEASURED cycles — Cycles.Count
  after the loop; seam-free blocks are bit-identical (no stub is ever
  consumed there, the list IS the whole rising.Count − 1).
- **ScopeExport.WriteJson's commas** — the R67 streaming rewrite kept
  the comma only inside the two hardcoded head literals (schema,
  version) and dropped the container comma after every other value:
  six WRITER SITES (created_utc, sample_rate, t0_s, source, and each
  channel object's name and full_count — eight missing commas on the
  two-channel bench document). The parser died at the FIRST one (his
  stack: line 4 byte 2, the "sample_rate" quote where a comma
  belonged) and the round-trip card never reached the checks behind
  it. The commas restored, the streamed writer is byte-identical to
  the old document-tree door — the R67 claim, finally true on a real
  parse.

TEST DEBTS (two):
- **The envelope re-seed card** held the engine's own reused output
  buffer across the second Process and read the RE-SEEDED [3,7], not
  the honest gap it was asserting about (IsNaN(3.0) is false — the
  card failed on its own alias, never on the engine). The witness is
  snapshotted before the second call — the acqSeed sibling's own
  doctrine, stated in its own comment three checks up.
- **The lockstep card** waited on the FIRST frame's event and then
  called Stop() while the pump was still three frames from the park —
  a race his bench lost. The wait now rides the CAPTURE: the fourth
  frame IS the park frame (10, 0); once it lands, no schedule can
  stop the pump before the list the card asserts about is complete.

ARITHMETIC DEBT (one): the two-segment card's expects were born wrong
by one — [3],[6],[10] for a drain that reads [4,5,6,7,8,9,10,11] (the
ring held [4,5] at positions 3,4; the append wrote 6,7,8 at 5,6,7 and
wrapped 9,10,11 to 0,1,2; the 8-drain walks 3..7 then 0..2). The
ENGINE was byte-identical to the old per-sample law all along — the
R75 mirror runs both laws on the card's very fixture and they agree
on every byte.

The mirror (mirror_r75_console_debt.py, 10 laws) ran first — the
envelope engine, the crossing/stub engine, the epoch-bounded rise,
the race schedules, both ring laws on the fixture, the broken and
fixed writers against the house Json.Write, the round-trip. Two of
the mirror's own laws were trued on the first run (the inter-object
comma the model forgot — the C# has it; the site count vs the
document count — six sites, eight commas on the bench document): the
model follows the code, never the aesthetic.

No new console cards — the six failing cards ARE the round's cards,
now fixed where their debt lived. Negatives 5/5 (the counter
correction dropped; one comma of the six dropped; the snapshot
dropped; the racy wait returned — each red at its own pin; the
wrong-by-one expects returned — red at BOTH the R64-trued pin and the
R75 pin) + silent control; battery **341/341**. Expected bench:
**3123 passed / 0 failed without the DLL, 3124 with it** — the meter
his bench just measured, now with the six debts paid.

Firmware untouched. Stamp R282.171 / 0.1.171.


## PART R76 — THE CAN STUFFING TRUTH ROUND

(The V2-audit gap inventory's first catch — S17b-01 + S17b4-01 +
S17b2-01, one law, SIX faces on the tree: the classic decoder's
Destuffer.Take, the FD decoder's Take, two demo encoders in the LA
window, and the two console fixture encoders.)

THE BUG (every face, one shape): after consuming or inserting a stuff
bit the code set run = 0 and NEVER took the stuff bit's level. The
stuff bit is a WIRE bit — it joins the run. When the data continues
at the stuff bit's level (a clean five-run met immediately by ≥ 4
opposite bits), the counter sits one behind the wire: the ENCODERS
stuffed one bit late (a six-run on the wire — an error frame on a
real bus), the DECODERS ate the next DATA bit as a stuff bit (every
field past the point shifted one bit).

THE DISEASE IS POSITIONAL, NEVER NUMERICAL: the stuff counts stay
EQUAL (the poison fixture: 13 vs 13) — a count-only audit sees
nothing. And it survived because all six faces colluded: the poison
frame round-tripped seamlessly while the wire was illegal. The
mirror's L9 names it: every mixed pairing fails loudly (the fixed
decoder rejects the old wire's six-run; the old decoder silently
shifts on the true wire) — the old pair was the only "self-consistent"
one, and it was consistent about the wrong wire.

THE LAW: last = stuffLevel, run = 1 — the run count is a property of
the WIRE, never of the destuffed stream. The stuff check (the stuff
must complement the five-run) is untouched; a flipped stuff bit still
throws. The mirror (mirror_r76_can_stuffing.py, 10 laws) models a
REAL transmitter, never the decoder's mirror image — and it caught
its author twice: the first "poison" payloads (F8, F0) were wrong
(F8's five ones join the DLC's one into a six-run — both laws agree
there; F0's four ones are separated from the DLC's one by the DLC's
own zeros); the true discriminator is 0x1F — its own clean five ones
met by the zero flood. The CANalyzer anchor (98 bits / 12 stuffs at
27..93) is poison-free and stands on BOTH sides of the law; five of
the six existing fixtures are byte-identical; the 64-byte DLC
catalogue frame HONESTLY MOVES (its payload 0..63 carries a boundary)
— its card rides self-derived expectations and its fields never move,
so it stays green while its wire becomes legal.

Console +1 card: the poison boundary — std 0x123, payload 1F 00 00 00
00 00 00 00, one OK row. Negatives 4/4 (the classic decoder reverted;
the FD decoder reverted; one fixture encoder reverted — the site-count
pin; the mirror's law corrupted); battery **342/342**. Expected bench:
**3133 passed / 0 failed without the DLL, 3134 with it** (the
Ffta.dll section rides the machine).

Firmware untouched. Stamp R282.172 / 0.1.172.


## PART R77 — THE POWER-HARMONICS ESTIMATOR ROUND

(The V2-audit gap inventory's second catch — S17c2-01 + S17c2-05.)

THE BUG (S17c2-01): the power harmonics rode the RAW law — every
order at the raw integer multiple of the raw peak bin, amplitude
2|X(k)|/N. Under an off-bin fundamental every row carried TWO
diseases: the h-fold position error (the position rounds h·peakBin
while the tone sits at h·(peakBin+δ)) and the Rect scalloping (a
mid-bin read keeps sinc(0.5) = 0.637 of the truth). The mirror's
13.45-bin fixture: THD_V 8.4% on a 30% truth (3.6-fold low), the H3
watts 25-fold low — his report's own words, "several-fold low".

THE LAW: the rows ride the R270 estimator — the VOLTAGE's
window-matched fitted basis (Rect IS the degenerate cosine window,
the fit is exact; catch #32 preserved: the current's own peak-picked
fundamental is never the reference), every order read at the
INTERPOLATED position with the window's own lobe gain undoing the
scalloping — the same law the THD engine has ridden since R274/R7-1.
The phase keeps the difference law: both channels at one bin of one
frequency carry the same sub-bin bias, the DIFFERENCE cancels it —
only the amplitudes and the frequency basis move. The metrology
on-bin guard (peak neighbours below 1e-9 of the peak = on-bin; a
genuine off-bin tone leaks ≥ 0.21 of itself into the immediate
neighbours) keeps the exact-cycle goldens bit-identical,
DETERMINISTICALLY — never roundoff luck; a failed fit falls back to
the raw law whole (the honest exit). The energetics never touch the
spectrum (time domain, the file's own doctrine). The contamination
floor is stated honestly: the fundamental's skirt and the
negative-frequency image rotate the rows a few percent at the
half-bin class — the ENGINE's own floor, shared with the analyzer's
THD; the mirror's sweep bounds it (worst 4 points on 41 positions).

THE GUARD FAMILY (S17c2-05): "finite everywhere" rejected NaN only —
Infinity walked past the message it never made truth of. Three faces,
one law: PowerAnalysis, PolyPhaseAnalysis, PowerProfiler all reject
NaN AND Infinity now.

The mirror (mirror_r77_power_harmonics.py, 10 laws) ran first and
caught its author three times: the first poison fixture (F8) joined
the DLC's one into a six-run both laws agree on; the first
tolerances ignored the contamination floor (the fit is exact for a
tone in isolation, never in a harmonic family); and the exact-cycle
identity needed the metrology relative floor — without it the
identity was roundoff luck. The negative battery taught the round's
own pin lesson a second time: the basis helper's DECIDING line must
be pinned whole (the first plant — the raw basis returned — ESCAPED
the existence pins; the on-bin ternary is one line, the pin owns it).

Console +2 cards: the off-bin twin of C (10.45 cycles/block, 30%
third harmonic — the fitted basis 52.25 Hz against the raw bin's
50.0) and the Infinity refusal. Negatives 4/4 + silent control;
battery **343/343**. Expected bench: **3135 passed / 0 failed without
the DLL, 3136 with it**.

Firmware untouched. Stamp R282.173 / 0.1.173.


## PART R78 — THE CAMPAIGN VERDICT FEED + THE NAN-TRANSPARENCY FAMILY

(The V2-audit gap inventory's third catch — S15-01 + the family
S15-03/S16-05/S17a2-03/S17c-02; S17b3-01 adjudicated CLOSED on the
tree: LogicCapture already rides NumericGuard.PositiveFinite.)

ROOT 1 (S15-01): the mask campaign read _lastMaskResult
SYNCHRONOUSLY right after the fire-and-forget RunAnalysis — but the
verdict lands in the analysis's UI-thread continuation, which cannot
run until the campaign loop YIELDS. The read always saw null and the
campaign broke at iteration 1: it could NEVER record a verdict. THE
LAW: the campaign awaits the verdict it started — a poll-YIELD
(await Task.Delay, never a blocking spin: a blocking wait on the UI
thread would deadlock the very continuation it waits for), bounded
at 10 s, the operator stop honored inside the poll, the timeout
named in the panel ("the analysis never returned a verdict").

ROOT 2 (the family): NumberStyles.Float ACCEPTS "NaN" and "Infinity"
and every numeric guard behind the parsers was NaN-transparent — a
typed NaN rode straight into SetXRange/SetYRange (the STFT crash
class), an Infinity rode into the YAML's rate and assert limit, a
NaN tolerance made every comparison False (the assert silently
"passed" — the S17a2-06 class fed at the source), and EncodeCodes'
unchecked (int)NaN silently played code 0 while the clip counter
said nothing (the ±Inf samples were always clamped and counted; only
NaN was silent). THE LAW: a number from the user (or a file) is
FINITE or refused by name — the analyzer's span/Y (TryParseFiniteBox,
the hint names the class), the spectrogram's floor (BOTH parse paths)
and ceiling (non-finite falls back to AUTO, its own unparsable
semantics), the YAML's rate/limit/tolerance (the NaN limit keeps its
absent-sentinel semantics), and EncodeCodes counting every
non-finite sample as CLIPPED. The mirror's L4 measured the luck: the
-Infinity span case was caught only by the clamp ORDER of its guard
while the Y guard passed it straight through — the crash class was
one reorder away on every face.

The mirror (mirror_r78_nan_transparency.py, 10 laws) ran first and
trued its author twice (the C# cast semantics: Math.Round(NaN) is
NaN and only NaN was the silent one; the guard-luck map). The
negative battery taught the pin lesson a THIRD time: the gutted
TryParseFiniteBox ESCAPED the existence pins — the pin now owns the
helper's deciding line whole.

Console +5 cards (the yaml rate ×2 / limit / tolerance refusals and
the never-silent NaN — 0.5 V → 621, NaN → code 0 COUNTED, both rails
named). Negatives 4/4 + silent control; battery **344/344**.
Expected bench: **3140 passed / 0 failed without the DLL, 3141 with
it**.

Firmware untouched. Stamp R282.174 / 0.1.174.


## PART R79 — THE YAML SCALAR'S HONESTY

(The V2-audit gap inventory — the two P2s that change a real command
or a real verdict: S17a2-01 + S17a2-02.)

ROOT 1 (S17a2-01): Scan cut the line at the FIRST '#' ANYWHERE — not
only a '#' preceded by whitespace (the YAML rule). "LED#1 on" became
"LED": an INCOMPLETE COMMAND sent to the hardware; "AT#SGACT=1,1"
became "AT"; "contains: ID#42" became the LOOSER pattern "ID" (a
false PASS) — all silent. THE LAW: '#' starts a comment only when
preceded by whitespace (or at the line's start); a glued '#' is
content.

ROOT 2 (S17a2-02): ParseScalar typed every numeric token as a bare
double and AsString re-rendered it ("R") — the SOURCE TEXT was lost.
send: text: 007 put "7" on the wire (an amputated address); expect:
contains: 3.30 hunted "3.3" — honestly modeled, a SHORTENED contains
pattern is LOOSER, so "V=3.35" passed it (a false PASS), while the
text-assert equals could never match (a false FAIL); FW 3.10 read as
3.1. THE LAW (his own design): the scalar node keeps BOTH —
{Text, double? Number}; AsString always gives the Text, AsNumber
reads only the Number view (the gate never parses the text — the
parse happened once, in the lexer), RequireNumber rides the same
node. One node, two views, neither lies. The node lives in its own
file (YamlScalar.cs): the readonly-assignment check is name-based
per file and YamlSubset's SourceLine carries the same mutable
Text/Number names.

The R78 family rides the node unchanged: rate: NaN parses to
Number=NaN (the finite-and-positive guard refuses it), limit:
Infinity refused by name, tolerance: NaN refused, the absent limit's
NaN sentinel intact. The coercion gates did not loosen: AsNumber
refuses a word exactly as before.

Mirror-first (mirror_r79_yaml_scalar_honesty.py, 10 laws — it trued
its author once before landing: the C# "R" render of 7.0 is "7", and
the first draft double-registered a law). Console +4 cards (the
comments rule, the node's two truths, the send bytes 30 30 37 — his
own test, the expect verdict pair) and the 4 golden yaml cards
re-based on the node. Negatives 4/4; battery **345/345**.
Expected bench: **3144 passed / 0 failed without the DLL, 3145 with
it**.

Firmware untouched. Stamp R282.175 / 0.1.175.


## PART R80 — THE ATOMIC SESSION SAVE + THE PRE-RING'S COST

(The V2-audit gap inventory — S17a3-01 + S17a3-02, with the S17a4-04
face of the same atomicity law: LaSessionFile's MoveAtomically was
the identical Delete+Move.)

ROOT 1 (S17a3-01): SessionFile.MoveAtomically ran File.Delete(to)
then File.Move(from, to) — ANY interruption between the two (power
loss, antivirus, a file lock, a Move error) left the OLD session
deleted and the NEW one stranded as *.tmp: the user lost BOTH.
CaptureFile already had the right law. THE LAW: the save is ATOMIC or
the old file stays — File.Replace (one swap on the same volume; the
.tmp rides the same directory), a plain Move when the destination
does not exist (nothing to lose, no window to close). Applied to
BOTH stragglers: SessionFile and LaSessionFile.

ROOT 2 (S17a3-02): when the pre-ring was full, SegmentedCollector
moved pre-1 elements with Array.Copy for EVERY sample — O(pre)
memory traffic per sample (pre=10k ⇒ ~80 GB/s at 1 MS/s, beyond
memory bandwidth: the collector lagged the live stream and the
source overflowed), and the gate was taken per sample. THE LAW: the
ring pays O(1) per sample — a head index, never a shift; on fire a
TWO-PART chronological copy from the head (the oldest sample sits at
_head when full; the warm-up ring stays chronological from 0, the
stream-start clamp); and a batch Feed(first, block, count) takes the
gate ONCE for the whole block while the single-sample Feed keeps its
exact contract (True when THIS call completed). The refactor is a
NO-OP on semantics — the mirror ran both rings over six parameter
sets (the goldens' shapes, zero-pre, pre=1, budget truncation,
unlimited segments): identical segments, examined, stop reasons.

Mirror-first (mirror_r80_atomic_save_and_prering.py, 10 laws — it
trued its author twice: the crash model's op order and the move-count
arithmetic; and the first draft double-registered its laws). The pin
lesson applied BEFORE the escape this time: the batch-gate pin (the
lock wrapped around the loop) was planted with the check, and the
gutted per-sample-lock negative could not get past it. Console +5
cards (the head-ring exactness on a value==index stream — fire at
901, the window [851..900] exactly; the batch equivalence over
irregular blocks; the pre=10k/1M-sample volume card with the elapsed
ms in the detail; and the two atomic re-saves — no .tmp left).
Negatives 5/5; battery **346/346**.
Expected bench: **3149 passed / 0 failed without the DLL, 3150 with
it**.

Firmware untouched. Stamp R282.176 / 0.1.176.


## PART R81 — THE ROW'S OWN LANE + VALIDATE BEFORE ALLOCATE

(The V2-audit gap inventory — S17a4-01 + S17a4-02, the report's own
benefit/cost pick after File.Replace and the YAML scalar.)

ROOT 1 (S17a4-01): FromDecoderResult built its laneByStart map keyed
by the EXACT StartSeconds double — first-wins on collision — and
every row's lane came from that map. In full-duplex SPI (and any
two-line protocol) MOSI and MISO bytes decode at the SAME
StartSeconds, so every MISO row collapsed onto the FIRST lane: the
lane axis lied, lane-scoped queries returned both streams under one
lane, and the matcher's verdict named the wrong lane for the MISO
stream. THE LAW (his own design): the row carries its OWN lane —
DecoderRow.Lane (-1 = unassigned; an unassigned row falls back to the
annotation map, the single-lane protocols unchanged) — and SpiDecoder
tags its rows. The honest interleave, trued in the mirror: with the
pattern source left empty the walker's run key breaks at every
MOSI/MISO alternation under BOTH laws (a source switch is a stream
switch, the documented semantics) — the fix's matcher value is the
verdict's own lane and the lane-scoped queries.

ROOT 2 (S17a4-02): LoadUnified Extracted the whole payload (a copy),
then per-channel blocks with `8 * count` an INT multiply (overflowing
past 268M samples: 600M declared ⇒ ~505 MB allocated and only then
the bounds death; 300M ⇒ a negative size) and allocated the sample
arrays BEFORE the length check at the end — a corrupt or malicious
header walked straight into OutOfMemoryException, and the load had no
ceiling at all. THE LAW: VALIDATE BEFORE ALLOCATE — pass 1 walks the
descriptors, accumulates the declared length in LONG arithmetic
(8L/4L) and refuses — the 1 GiB ceiling first, then the mismatch —
BEFORE one sample byte is touched; the actual payload length faces
the same ceiling before the checksum walk; the checksum runs over the
file bytes IN PLACE (the range FNV — the payload copy dies, ~4× ⇒
~2× peak); only then pass 2 extracts from the file bytes.

Mirror-first (mirror_r81_row_lane_and_validate_first.py, 10 laws —
it trued its author three times: the well-formed allocation
arithmetic, the mismatch fixture, the copy-count accounting). The
negative battery taught the pin lesson again in a new dress: the
first NEG C was accidentally a NO-OP (the block moved to where it
already was) and the pin correctly stayed green — trued the PLANT,
and the real break went red. Console +4 cards (the row's own lane on
a full-duplex 41 42/00 00 fixture, the matcher's lane — his test —
and the two validate-before-allocate refusals: 600M samples → the
ceiling, 3-vs-16 → the mismatch). Negatives 4/4; battery **347/347**.
Expected bench: **3153 passed / 0 failed without the DLL, 3154 with
it**.

Firmware untouched. Stamp R282.177 / 0.1.177.


## PART R82 — THE CRASHED RECORDING'S RECOVERY + THE STREAMED LOAD

(The V2-audit gap inventory — S17a-02 + S17a-03.)

ADJUDICATION FIRST (the census rule): S17a-02 was HALF-SETTLED on the
tree — the R21 checkpoints (every 2 s / 64 MiB) already narrow a
crash to the tail since the last checkpoint, and Load reads such a
file as the checkpointed samples, checksum-verified and flagged
Interrupted. THE MISSING HALF: a crash BEFORE the first checkpoint
leaves the PLACEHOLDER header (sample_count 0, the TRUE hash of an
empty payload) — Load read that as an honest ZERO-sample capture
while the payload sat on the disk, invisible. THE LAW: Load(path,
recover: true) engages ONLY on that exact placeholder shape (count 0
AND the empty-payload FNV — a doctored header never rides the door),
takes the count from the FILE (whole samples only, a torn tail
floors), refuses past MaxSamples, and marks the capture Recovered:
the file's own bytes, UNVERIFIED (the placeholder hash covers zero
bytes) — stated, never silently faked. The plain Load keeps its exact
old contract (no behavior change without the opt-in).

S17a-03: Load ran ReadAllBytes (the WHOLE file before any validation
— a mis-selected multi-GB file paid its whole length before
refusing), then Extract (a payload copy), then the doubles: ~3x the
payload at peak. THE LAW: HEADER FIRST (bounded — magic + 4 + the
header slot, never past the 1 MiB header law), then the payload
streams in 64 KiB chunks (the R21 block size — the recorder's own
whole-block rhythm) STRAIGHT into the doubles, hashing on the fly:
peak = the samples + one chunk (his acceptance: 50M samples =
400 MB ⇒ ≤ 450 MB). The R33c share law rides the new path
(FileShare.Read | FileShare.Write — a live recorder coexists); a
short read is the honest torn-write refusal; the S3-01 tail law and
the checksum-over-claimedBytes law are unchanged; the recovered path
skips the hash HONESTLY (the flag says unverified).

Mirror-first (mirror_r82_recover_and_streamed_load.py, 10 laws — it
trued its author once: the checksum compare's case). Two older laws
needed truing to the new tokens, not new truth: the R33c check's
stream count (3 → 4 — Load joined the law) and mirror_r27's M5 (the
offset law's tokens: all → stream/lead — the LAW unchanged). The
negative battery earned its keep twice: NEG B first CRASHED the
ordering pin (an .index on an absent line) — the pin now reports
absence instead of throwing. Console +2 cards (the recovery door on a
real pre-checkpoint DeepRecorder kill riding the share law — 8 192
flushed samples recovered, the 7 still-staged honestly lost; and the
strict engagement + the torn-tail floor). Negatives 4/4; battery
**348/348**. Expected bench: **3155 passed / 0 failed without the
DLL, 3156 with it**.

Firmware untouched. Stamp R282.178 / 0.1.178.


## PART R83 — THE ASCII LANE'S HONEST ERROR + THE COHERENCE'S HONEST AVERAGE

(The V2-audit gap inventory — S17b2-04 + S17c2-02.)

ROOT 1 (S17b2-04): when a Modbus ASCII frame never closed (a new ':'
arrived, or the stream ended before CRLF), the decoder wrote its
error row to the END OF THE WHOLE CAPTURE and RETURNED — every frame
after the first broken one on that lane was silently dropped (one
corrupted byte, one missing CRLF, was enough). THE LAW: the error row
spans ITS OWN frame (to the last byte before the break — the mirror's
L2 measured the old span painting the error over the neighbor's
territory) and the loop CONTINUES from the new ':'. The RTU lane
already owned this law (the R282a stray-byte card: "the frames after
it still decode"); the ASCII lane joins it — one law, both Modbus
modes. The existing stream-end golden needed no re-base: when j lands
on the count, the last byte before the break IS the capture's last
byte.

ROOT 2 (S17c2-02): |ΣSxy|²/(ΣSxx·ΣSyy) with K = 1 frame is EXACTLY 1
for ANY two signals (the identity |X·conj(Y)|² = |X|²·|Y|² — the
mirror verified it numerically on two independent noises: every bin
1.0 to 1e-12) and the positive bias decays only as ~1/K (K = 2 ≈ 0.5,
reproduced). The loop enforced no minimum K and CoherenceResult never
said how many averages it had: a capture shorter than ~1.5 frames
sold "full coherence" as a measurement. THE LAW: at least 4 averaged
frames or a plain refusal (the message says WHY); the Averages field
states the count (the UI stats line carries it: the bias floor ~1/K);
the per-sample window is built ONCE before the frame loop (the dead
Coefficients call dies with it). The estimator's math is UNCHANGED —
only its honesty moved; the existing goldens (self = 1.0 at every
bin, 15 frames) needed no re-base.

Mirror-first (mirror_r83_ascii_lane_and_coherence.py, 10 laws — it
trued its author once: the lane-span arithmetic). The negative
battery taught the SHADOW lesson: a COMMENTED-OUT deciding line
satisfied the substring pin — check #349 now pins code on
comment-stripped text (and message literals on raw text; the stripper
replaces comments with spaces, not nothing — the pin trued to that
too). Console +3 cards (the surviving lane — his test, the averages
field + the honest 1/16 average on 16 frames, and the K=1 refusal).
Negatives 4/4; battery **349/349**. Expected bench: **3158 passed /
0 failed without the DLL, 3159 with it**.

Firmware untouched. Stamp R282.179 / 0.1.179.


## PART R84 — THE BOUNDED STATIC STFT (S16-02)

(His V2 report, adjudicated on the tree: S16-01 — the gap axis —
was ALREADY settled by the GPT-F07 absolute-grid law (the self-test
cards land the frame index ON the grid), and S15-02 — the static
cursor read — by R44's single-epoch MirrorStaticLocked. S16-02 was
the live one.)

ROOT: OnAnalyze called StftAnalyzer.Analyze SYNCHRONOUSLY on the
whole loaded capture, on the UI thread. Analyze materialized one
double[bins] row per frame, Render copied it ALL into a fresh
double[bins, frames], and SetData built a fresh series — three
copies, no cap: for 100M samples at N=4096/hop=N/4 that is ~98k
frames x 2049 bins x 8 B = 1.6 GB for Db AND 1.6 GB for z. OOM or a
multi-minute freeze with a dead UI (his acceptance: responsive UI,
< 200 MB extra).

THE LAW, three halves:

1. THE BOUNDED RESULT. StftAnalyzer.AnalyzePooled feeds the samples
   through the SAME streamer engine (the stage-5.7 bit-parity
   contract — one engine, no second copy of the numerics) in 64k
   chunks, and the sink law pools each row straight into the ONE
   display matrix z[bins, columns]: max-pooled (peaks kept — his own
   words), seeded at the dB floor (silence pools to the floor
   bit-exact, never 0 dB), columns <= MaxPooledColumns (HIS NUMBER,
   4096 — BlankRowCap's twin) AND bins x columns <= PooledCellBudget
   (8 Mi cells = 64 MB, so a big-N window binds by BUDGET before the
   cap). The full frames x bins grid NEVER exists — not even
   transiently. When the frames fit, the result is the IDENTITY: z IS
   the batch matrix (every cell exact), ColumnSeconds == HopSeconds
   bit-exact, and the readout is the old CellDb law's own — the
   existing goldens keep passing untouched. FrameCount always carries
   the TRUE count: pooling shapes the DISPLAY, never the axis or the
   duration.

2. THE ONDEEPMEASURE PATTERN (the R22/V2 S7-02 lazy-scan shape,
   joined): the walk rides Task.Run; cancel is Esc, each button as
   its own cancel arm (Analyze/Export become "Cancel…" while their
   job runs), window close, and live start; every delivery carries
   the generation guard; progress lands on the one-line hint at a
   200 ms throttle. The UI thread never walks the payload — the
   analysis AND the export both.

3. THE HONEST EDGES. The renderer draws the result's OWN two numbers
   (CellOffsetSeconds — P2-9's law — and ColumnSeconds; one owner
   each) and the marker readout + the slice invert the DRAWN cell
   (floor law) — the same numbers by construction. The measure line
   NAMES the pooling ("frames 97,657 -> 4,096 columns (max-pool)") —
   never silent. The CSV export streams FULL frame resolution FROM
   THE SOURCE through SpectrumExport.WriteStftCsvStreaming (the
   streamer again; byte-identical to the old writer on the same data
   — the R52 law's endgame: the matrix never exists, not even in the
   writer, and a pooled display never degrades the file); the pooled
   JSON names its shape (frames, pooledColumns, pooled).

Mirror-first: mirror_r84_static_stft_bounded.py, 10 laws (the
identity bridge, the cap, the budget, the block law = PoolGrid's own
shape, the exact span, the readout inversion, peaks-kept, the seed,
the no-matrix cost shape, the export byte-bridge). Console +5 cards.
The compiler-shadow gates earned their keep again: the D-7 nested-
scope law caught a local 'c' colliding with the chirp card's, and
three older pins (P2-9, GPT-F10's guard count, R52's view token)
were TRUED to the new tokens — the same laws, new shapes. Negatives
4/4 (the UI-thread walk returns; the cap dies; the peaks die; the
mirror's seed dies). Battery **350/350**. Expected bench: **3164
passed / 0 failed without the DLL, 3165 with it** (+5 cards).

Firmware untouched. Stamp R282.180 / 0.1.180.


## PART R85 — THE HONEST LANE FIFO + THE PIXEL-BOUNDED PAYLOAD (S17b5-01 + S17b5-02)

(The LA family, from his V2 line-by-line report.)

ROOT 1 (S17b5-01): the window built the series with
BeginStream(max(100000, depth + 16)) — the FIFO holds DEPTH + 16
POINTS, but a dense lane (a counter on D0, a ~50 % duty random)
earns 2 + 2×edges ≈ 2×depth POINTS. At depth 100k that is ~200,000
points against a 100,016-point FIFO: SciChart evicted the OLDEST
points and only the second half of the time was drawn while the
axis showed the whole capture — his test: the counter at depth 100k
must span ≥ 99.9 % of the time. The default 10k depth was safe,
which is why it hid.

ROOT 2 (S17b5-02): series.Append handed SciChart up to ~200k points
in ONE call × 16 lanes (his own SciChart finding: ≥ 8k–16k per call
already hurts), and BeginStream built 16 FRESH XyDataSeries per
capture/remap — the series-swap disease the scope's live path shed
in S9.

THE LAW, four halves — the finite capture stops borrowing the
rolling stream's shape:

1. THE PIXEL BUDGET (his own threshold: «وقتی لبه‌ها بیش از ۲× پهنای
   چارت باشند»): a lane's window payload never exceeds
   PixelPayloadFactor × widthPx (factor 2). The exact geometry when
   it fits — the IDENTITY: sparse captures and deep-zoom windows
   draw exactly the old law's points. Integer min/max blocks when it
   does not (PoolGrid's own shape — a mixed block draws BOTH levels,
   the dense-activity bar, the digital edition of the analog min/max
   decimation; the end anchor keeps the view edge honest).
2. THE HONEST SPAN: the flank anchors keep the drawn span exactly
   [x0, x(N−1)] at EVERY zoom — his 99.9 % test passes at 100 %.
3. THE VIEW RE-DERIVATION: a genuine X-view change (and a resize —
   the budget grows with the width) re-derives from the retained
   words (D-4) at the 120 ms coalescing cadence the decoder bands
   already ride (R80), into the SAME series (Clear + Append).
4. THE BUDGET FIFO + THE SERIES REUSE: capacity = max(1024,
   2×widthPx + 16) — N-INDEPENDENT (a 50M-word document costs the
   same display memory as a 10k capture), and since the payload is
   bounded by the same budget, EVICTION IS IMPOSSIBLE BY
   CONSTRUCTION. The series are reused (grow-only); the LA rides the
   ShowCapture facade while the rolling AppendStream path (the
   digital scope's live windows) keeps its exact old contract.

The transition list (_laneEdges — the hover readout and the marker
snapping) stays EXACT under pooling: the readouts read the DATA,
never the pixels. The two-pass count guard (R237) rides the new
emitter too. UI-side round: no console cards (the standing law); the
6b series-reuse bench for the LA is bench-pending.

Mirror-first (mirror_r85_lane_fifo_and_pixel_budget.py, 10 laws —
the head loss reproduced with his own numbers: the old FIFO keeps
50.008 % of a dense 100k capture, the law draws 100 %). The
negative battery taught its own lesson twice: the deciding line
(`bool pooled = pointCount > budget;`) needed its OWN pin (NEG B
first walked past an existence-only check), and R238's mapping pin
was TRUED to the third consumer (the same law, new shape). Negatives
4/4 (the depth-sized FIFO returns; the budget decision dies; the
series swap returns; the mirror's block law breaks). Battery
**351/351**. Expected bench: **3165 passed / 0 failed without the
DLL, 3166 with it** (+1 check, no new cards).

Firmware untouched. Stamp R282.181 / 0.1.181.


## PART R86 — THE UDP SENDER PIN + THE SCOPED FIREWALL RULE (S17d-01)

(The security half of his V2 report's S17d family.)

ROOT 1: ReceiveLoop handed every datagram to DatagramReceived
without ever comparing the sender with the board's address — the
socket listens on every NIC, and the parser only checks
magic/version/sid (his own catch: a guessable sid is enough). His
test: a datagram with the RIGHT sid from a SECOND computer must NOT
reach ParseDatagram.

ROOT 2: the firewall rule the app created was Inbound/Allow/UDP on
the port with Profiles = 0x7FFFFFFF (EVERY profile, Public included)
and NO ApplicationName and NO RemoteAddresses — any program on any
reachable host could send to that port.

THE LAW, two walls and an honest counter:

1. WALL 1 — THE SENDER PIN (the pump-side law, by ADDRESS):
   UdpDatagramSource is constructed WITH the board's address (the
   documented bench wiring: the PC at 192.168.137.1, the device at
   192.168.137.2 — Settings' new source_ip, default 192.168.137.2,
   round-trips like dest_ip) and FAIL-CLOSED: a source without a pin
   is an open listener — never born (null/blank or non-IPv4 refuses
   at the ctor). The pump drops every datagram whose sender ADDRESS
   is not the pin, BEFORE the parser, one compare per datagram — the
   R55 allocation-free shape is untouched. The pin is address-only:
   the firmware's source port is its own business, and a firmware
   port change never breaks the stream.
2. THE HONEST COUNTER: foreign datagrams are counted
   (ForeignDatagrams — an interface member now, beside ReceiveErrors;
   the third census caught the write-only property and was RIGHT) and
   named, never silently dropped: a flood is VISIBLE in the
   diagnostics and never reaches the handler.
3. WALL 2 — THE FIREWALL RULE: ApplicationName = this exe (only our
   binary rides it) and RemoteAddresses = the board's address (only
   the board's host) — the surface cut his report asked for. Profiles
   STAY all-profiles WITH the documented reason: the bench's ICS
   adapter 192.168.137.x is classified PUBLIC by Windows, so a
   Private|Domain-only rule would cut the real stream — the sender
   pin is the wall, not the profile. The elevated helper carries the
   board IP in its args (--add-enf-firewall-rule port ip); a
   missing/invalid IP REFUSES — never an any-host rule again — and
   the success message names the scoping.

The command plane is untouched: SET_NET still aims the board AT the
PC (DestIp = 192.168.137.1). The sid check stays as the
protocol-level filter it always was — the pin is what drops the
spoofer.

Mirror-first (mirror_r86_udp_sender_pin.py, 10 laws — the open door
reproduced: the spoofed sid PASSES the parser; the pin drops it).
No console cards (the transport plane has no headless harness — the
standing law). The battery earned its keep three times: the third
census caught the write-only counter (the interface fix), R282i's
tokens were TRUED to the new signatures, and my own literal pins
were moved to raw text (the R83 lesson, applied to myself).
Negatives 4/4 (the pump pin dies; fail-closed dies; the rule's scope
dies; the mirror's pin dies). Battery **352/352**. Expected bench:
**3165 passed / 0 failed without the DLL, 3166 with it** (no new
cards).

Firmware untouched. Stamp R282.182 / 0.1.182.

## PART R87 — THE LIN LENGTH + CHECKSUM DOOR (S17b4-02)

His V2 line-by-line report's catch, verified on the tree before a line
changed: the LIN DECODER has owned three options since the protocol
landed (BaudOption, LengthOption, ChecksumOption) but BuildPanelConfig's
LIN branch put only the baud on the config — LengthOption and
ChecksumOption appear nowhere in LogicAnalyzerWindow (the grep he ran,
re-run here: zero hits). Every decode therefore ran length = 2,
checksum = classic, the decoder's own defaults: a REAL LIN frame with 4
or 8 data bytes answered "extra byte(s) beyond the expected length -
check the 'length' option" — an error pointing the user at an option
THE UI DOES NOT HAVE — and a LIN 2.x bus (the enhanced checksum that
folds the PID in) could never be decoded at all. The report's own fix
is the law: under AUTO the length the frame itself carries is the law
(auto = frameBytes.Count - 3, his arithmetic — break+sync+PID are the
three).

THE LAW, three halves:

1. THE DECODER'S AUTO LENGTH. The length option accepts "auto" beside
   0..8 (any case; the refusal now names its vocabulary: "must be 0..8
   or auto"). Per frame, frameLength = frameBytes.Count - 3 clamped to
   0..8: a window past 8 takes 8 and reports the honest extra-bytes
   error (the old message, verbatim); under 3 bytes after the break the
   incomplete error stands; the body, the checksum position and the row
   head ("N data bytes") all read the PER-FRAME length. The fixed 0..8
   law is bit-identical to the old one — including the trap the option
   lifts: with a fixed length on a longer frame the checksum reads at
   the WRONG position, so the frame errors twice (the checksum error +
   the extra error); the mirror's first L4 expected the old "frame row
   + extra" pair and was TRUED to the honest double error — the mirror
   learns the code's truth, never the wish.
2. THE UI DOOR OPENS. LinOptionsPanel (the D-7 column pattern, no
   handlers — the R59b rule) grows a length box (default "auto") and a
   checksum combo (classic (1.x) / enhanced (2.x), default classic);
   the panel owns decoder index 7's visibility beside its siblings;
   BuildPanelConfig's LIN branch carries ALL THREE options;
   ApplyOptionsToPanels restores both (a missing key keeps the panel's
   current value — the LoadEditor law); the instance Add copies both;
   the demo (a 2-data-byte frame) survives auto untouched — identical
   rows under auto and the old fixed default.
3. AUTO'S HONEST EDGE. Auto never silently mis-decodes: a swallowed
   noise byte changes the length the frame carries, so the checksum
   fails BY CONSTRUCTION and the verdict NAMES ITS MODE ("classic
   checksum error (want, got)" / enhanced) — a wrong-length guess can
   never pass silently the way a wrong fixed length could.

Mirror-first (mirror_r87_lin_length_and_checksum.py, 10 laws: the
pinned golden {FF FF, id 0x06} classic -> 0x00; the parse; the 4- and
8-byte frames; the old fixed law; the cap past 8; the incomplete;
the mode cross; the noise edge; the panel config; the demo). Console
+1 card ("R87 the auto length (his catch)"): the 4-data-byte frame
DECODES under auto, the old fixed-2 law on the same wire errors twice,
a classic frame under enhanced fails by construction, '9' still
refuses. Static check #353 pins the decoder law (the auto parse, the
per-frame arithmetic, the clamps, the vocabulary, the per-frame body/
head), the panel and its two controls in the XAML, all five window
sites (guard, visibility, the three-option harvest, the restore, the
copy), and runs the mirror. The check's own birth repeated the R83
lesson twice: literal pins must sit on RAW text, never the
comment-stripped scan (three pins burned on it before the truing).
Negatives 4/4 (the auto law dies; the parse door dies; the UI door
dies; the mirror's law dies — the fourth needed its CONDITION broken,
a label swap changed nothing and the check rightly stayed green).
Battery **353/353**. Expected bench: **3166 passed / 0 failed without
the DLL, 3167 with it** (+1 console card).

Firmware untouched. Stamp R282.183 / 0.1.183.

## PART R88 — THE WIREDEVICE HONESTY QUARTET (S1-21 + S1-22 + S1-23 + S1-24)

The S1 family sits at the head of his V2GAP table. The adjudication
split it cleanly: S1-03 and S1-18 are already seated on the tree (the
dseq ledger counts the honest magnitude — missing = seqDiff - 1, once,
at the revealing accept — and drops a late datagram WHOLE before the
commit so LastDseq never rewinds and a reorder can never double-count;
GPT-F01's own cards pin both faces: "jump 1->5 -> 3" and "late 4 ->
gaps stay 3". The Completed comment now tells the truth: never raised,
the board's EOS rides EndOfSessionReceived with the reconcile line,
GPT-F03). Both rows heal with citations. The LIVE half is the WireDevice
quartet — the CI rehearsal of the 2.6 H7 wire, four lies in one file:

1. THE ETERNAL SILENCE (S1-21). SerialPortTransport.BytesAvailable
   swallowed the dead port's IOException into 0, so WireDevice's pump
   idled FOREVER at "no data" — an eternal silence no counter ever
   named — while EnfDevice's timeout message said "0 byte(s) waiting
   on serial RX" with the cable PULLED. THE LAW: a dead link is an
   ERROR. The swallow dies; the throw rides to the pump's outer catch
   (Faulted + the Error event); the command path already catches and
   now tells the truth ("serial RX unreadable"); the ITransport
   contract says so.
2. THE STALE LEDGER (S1-22). Start() never cleared _expectedIndex nor
   the honesty counters. A second Start on the same instance, with the
   device restarting from index 0, had 19 of 20 frames counted
   DUPLICATES and the last one SEWEN onto the stale head — the mirror's
   own catch: the replay is not just dropped, one frame lands at 304
   as if continuous (the time-compression lie again). THE LAW: a new
   run starts with a FRESH ledger — Start clears the expected indexes
   and GapCount/GapSamples/DuplicateFramesSkipped (per-run accounting,
   EnfProtocol.Reset's own law).
3. THE POSITIONAL LIE (S1-23). ChannelIdFor mapped the WIRE channel
   index into request.Channels[index] — a request only worked as a
   PREFIX of the caps order. Requesting CH2 alone on a CH1+CH2 wire
   wanted null for wire 1 and NOTHING ever arrived. THE LAW: a channel
   is chosen by its NAME — the pump builds the requested-id set once
   (validation guarantees every id exists in caps), any order, any
   subset; ChannelIdFor dies.
4. THE KILLED PUMP (S1-24). A consumer exception inside the pump's one
   big try faulted the device as "Wire read failed" — one throwing
   handler killed the stream for every other consumer — and Stop's
   unbounded pump.Join() deadlocked against a consumer blocked on the
   UI thread (Dispatcher.Invoke): Stop ON the UI thread waited for the
   pump while the pump waited for the UI thread. THE LAW (EnfDevice's
   own shapes, the report's own citation): the DataAvailable raise is
   isolated — "DataAvailable consumer failed: ..." is fired, the pump
   LIVES — and Stop's Join is bounded at 500 ms (EnfDevice's own
   number; a zombie pump is background and exits once the invoke
   completes).

Mirror-first (mirror_r88_wire_device_honesty.py, 10 laws: the restart
ledger with the SEWN-frame catch, the CH2-alone and reversed-order
gates, the consumer isolation, the bounded Stop, the dead link, the
command-path message, the seated S1-03 citation, the state-machine
rails, the scenario-B/D regression). Console +4 cards (the restart
ledger; the channel is its NAME; the consumer's exception; a dead
link is an ERROR — with DeadLinkTransport, the harness shape for a
pulled cable). Static check #354 pins the swallow's death (structural
pin on the comment-stripped body — the law's own comment may say
"catch"; literal pins on raw), the Start clear, the NAME gate and
ChannelIdFor's death, the isolated raise (both the message AND the
decision line — the R85 pin lesson, relearned at NEG C: a dead string
in an `if (false)` block kept the literal pin green), and the bounded
Join. Negatives 4/4. Battery **354/354**. Expected bench: **3170
passed / 0 failed without the DLL, 3171 with it** (+4 console cards).

Firmware untouched. Stamp R282.184 / 0.1.184.

## PART R89 — ONE PREPROCESS, BOTH SITES (S15-04)

His V2 report's catch, confirmed live on the tree: the preset row
(IP3/SNR/THD+N/SFDR/IMD) fed the RAW editor bins to the quality
engines while the Measurements text measured a CLEANED copy (the
R269/R270/R274/R278 laws, sixty lines inline) — an ideal sine half a
bin off read THD+N ~ -33 dB under Hann on the preset row (the window's
own skirt counted as noise) and ~ -47.5 dB on the panel: two numbers
for one signal, two places in one UI. His own fix is the law: the
presets use the SAME preprocess the measurement text uses.

THE LAW: the clean is ONE code path in Core —
SpectrumQualityPreprocess.Clean(re, im, enbwBins), the pinned laws
carried with their comments (the one-sided peak search of R274, the
window's own DC pocket of R274/R270 capped so it can never eat the
fundamental, the +/-2 core that survives of R278, the skirt beyond it
zeroed to the window's guard of R270, clones never mutating the
caller's arrays). The Measurements text and the preset row both clean
through it — one spectrum, one number, by construction. The -3 dB
width preset stays on the RAW arrays: it is the DRAWN shape's own
geometry, and the clean bends geometry (the mirror's L8: a lobe whose
-3 dB crossing sits beyond the +/-2 group walks 8 bins raw but 6 on
the cleaned copy). The eligibility gate is untouched — the clean is
not a laundering machine for aggregate sources.

The extraction was the R86 truing discipline again, seven pins deep:
six checks (R267/R269/R270/R273/R274/R278) pinned the inline lines in
the window; every pin followed its law into the Core file (the site
pins now name the Clean call, the law pins read
SpectrumQualityPreprocess.cs with the enbwBins signature).

Adjudicated beside it: S15-08 heals with a citation —
SpectrumMarkers.AllProminences is the S14-06 monotonic-stack table
(<= 4N stack operations; its own comment documents the O(N^2) walk it
replaced, "tens of seconds at 262k bins"), so the Peak/->/<- clicks
the report worried about are already O(N).

Mirror-first (mirror_r89_one_preprocess.py, 10 laws: the catch with
the report's own number class — raw -32.96 dB vs cleaned -47.51 dB,
14.5 dB of honest signal recovered; the bit-identical agreement; the
pocket law with the bin-2 cap; the skirt law with the surviving
neighbour tone; the one-sided peak; the clone law; the editor truth —
a hand-set bin survives the clean; the geometry law; the gate; the
guard sweep to the 24 cap). Console +4 cards (the catch through the
REAL engine with the mirror's own numbers; the clean's decisions; the
pocket cap at a bin-2 tone; the bit-identical agreement). Static
check #355 pins the Core law line by line, both window sites, the
engine sides (the five cleaned, the width raw), the said-aloud
exclusion note, the four cards, and runs the mirror. Negatives 4/4
(the preset site reverts to raw; the width rides the cleaned copy;
the +/-2 core dies; the mirror's catch-law dies). Battery **355/355**.
Expected bench: **3174 passed / 0 failed without the DLL, 3175 with
it** (+4 console cards).

Firmware untouched. Stamp R282.185 / 0.1.185.

## PART R90 — THE REAL STEP + THE RMS BRIDGE + THE OFF-UI WRITE (S15-05 + S15-06 + S15-07)

The S15 wave's three live items, one round:

1. THE REAL STEP (S15-05). The QP/Average detectors' one-pole steps
   rode the BLOCK duration (m.Length/_analysisFs, e.g. 65 ms) while
   live analyses arrive on a 250..1000 ms timer, discontinuous — the
   discharge between feeds was 4..15x undermodeled and an intermittent
   burst read tens of dB high (the mirror's catch: a burst then four
   quiet frames 500 ms apart still read -14 dB after two seconds of
   silence; the real step decays past -100 dB — the honest 94 dB the
   old shape never modeled). THE LAW: FeedDb/Feed gain the REAL-step
   overloads (the wall-clock seconds since the previous feed);
   the single-argument shapes keep the block period BIT-IDENTICAL (the
   R162 goldens hold untouched); a dead dt (0/negative/NaN/infinite)
   refuses by name; the window rides RealDetectorStepSeconds at both
   live sites and every newborn detector has no previous feed.
2. THE RMS BRIDGE (S15-06). The harmonic gate compared PEAK amplitudes
   against the IEC 61000-3-2 RMS table — 3.01 dB (10·log10(2)) harsher,
   a false FAIL on every compliant device that sat in the last 3 dB
   under the line (H3 at 2.60 A peak is 1.838 A rms: raw FAIL, bridged
   PASS). THE LAW: EmcUnits.RmsFromPeakAmplitude (peak ÷ √2) bridges at
   the measured[] fill; the verdict tail says INDICATIVE and names the
   non-emulated formal apparatus (IEC 61000-4-7's 200 ms windows and
   5 Hz groups); the bridge never launders a real violation (3.50 A
   peak = 2.475 A rms still FAILS).
3. THE OFF-UI WRITE (S15-07). The export and the EMC autosave built
   the whole CSV string and wrote it ON THE UI THREAD — a PASS->FAIL
   transition froze the verdict build, and with S14-01 fixed the
   freezes repeat. THE LAW: both leave the UI thread — the UI pays
   only the SnapshotForExport memcpy (a memberwise copy with every
   array cloned, microseconds), the worker builds and writes from the
   SNAPSHOT (a later editor mutation can never tear the file), and the
   verdict says "saving <path>" — the write is in flight, never
   claimed done before it is.

Mirror-first (mirror_r90_real_step_rms_bridge_off_ui.py, 10 laws: the
catch with the one-pole law's own numbers; the bit-identical
compatibility; the dead-dt refusal; the precharge convention; the
false-FAIL kill; the no-laundering guard; the label's two halves; the
UI-time arithmetic — 30 ms old vs 0.3 ms new; the saving-not-saved
honesty; the torn-read guard). Console +2 cards (the real step with
the mirror's own numbers + its dead-dt guard; the RMS bridge both
directions). Static check #356 pins the Core overloads and their
validation message, the bridge helper, the snapshot, both live sites,
all four tick resets, the fill-site bridge, the indicative tail, both
Task.Run DECISION lines (the R85 pin lesson, relearned at NEG C: the
first draft pinned the body and a synchronous `if (true)` slipped
through green), the saving-not-saved text, the XAML comment, the two
cards, and runs the mirror. The R51 pin was TRUED to the dt-carrying
Absorb signature (the law stands, the shape gains its parameter).
Negatives 4/4 (the real step dropped; the bridge dies; the export back
on the UI; the mirror's catch-law dies). Battery **356/356**. Expected
bench: **3178 passed / 0 failed without the DLL, 3179 with it** (+2
console cards).

Firmware untouched. Stamp R282.186 / 0.1.186.

## PART R91 — THE ONE TIME-AXIS ORIGIN + THE HOLE ROW (S16-03 + S16-06)

The S16 wave's two honesty items, one round (S16-04 — the live
worker's frame budget — is adjudicated to its own round: the grid
arithmetic deserves one):

1. THE ONE ORIGIN (S16-03). The heatmap's first drawn cell starts at
   CellStartOffsetSeconds = (N-hop)/(2fs) — the window's half-overhang
   — but the STATIC axis pinned [0, F*hop]: the last (N-hop)/(2fs) of
   the data sat off-screen (4096/512 @ 1 MS/s: 1.792 ms of every
   512 ms row). Worse, THREE contracts coexisted: the initial go-live
   and the live scroll pinned from the offset, while RebuildLiveSession,
   OnSpanFit (both branches) and OnDepthChange pinned from zero — one
   axis, three origins. THE LAW (his own fix): every time-axis pin
   rides the cell law — PinAxes(offset, offset + span). The static
   pooled result pins [r.CellOffsetSeconds, r.CellOffsetSeconds +
   F*hop]; the rebuild, the span fit and the depth change add the
   same CellStartOffsetSeconds to their live pins. N == hop is the
   bit-identical degenerate (offset 0). No site pins from zero
   anymore.
2. THE HOLE ROW (S16-06). A NaN sample read as SILENCE: the dB loop's
   `amp > 0` is false for NaN (every cell floored at -240 dB) and
   removeDc's NaN mean poisoned the whole frame into the same silent
   floor — corrupt data masquerading as a real quiet signal (the
   S13-03 class). THE LAW: a frame whose WINDOWED values are
   non-finite is BROKEN, not silence. The row is ALL NaN (the Gap
   hole rendering); the frame-level counter NonFiniteFrames names the
   class — on the streamer (reset with the run), on StftResult and on
   PooledStft (carried across the streamer boundary); the FFT is
   SKIPPED (the detection is fused into the windowing pass — zero
   extra passes); the hop bookkeeping is exactly a clean frame's (the
   next frame is clean — the axis never shifts); and the cell-level
   overflow class (finite samples, non-finite mag2) keeps its own
   GPT-F11 counter — the two classes never merge. The static status
   line names the counter ("N non-finite frame(s) — hole row(s),
   never silence").

Mirror-first (mirror_r91_axis_origin_and_hole_row.py, 10 laws: the
static cut with his own 4096/512 numbers; the axis-pair law as a
table; the N==hop bit-identity; the hole row's shape; the removeDc
whole-frame poison; the cell-level class kept separate; the hop
bookkeeping survival — 3 feeds of 25 @ hop 64 = 9 frames, poisoned or
clean; the batch-hole arithmetic; the pooled carry; the offset
recovery). Console: the GPT-F11 card TRUED to the hole-row law (the
floor shape WAS the bug) + 2 new cards (the removeDc whole-frame
poison with the surviving stream; the batch hole row + the pooled
carry). Static check #357 pins the analyzer's five structural tokens
(the counter, the carry, the fused detection, the hole row, the
increment), the streamer's seven, ALL FIVE window pin sites by their
decision lines (the R85 lesson), the no-zero-pin negative space, the
status-line text, the three card markers, the death of the floor
shape, and runs the mirror. Negatives 4/4 (the static pin back to
zero; the span-fit static branch back to zero; the batch hole row
dropped; the streamer counter dropped). Battery **357/357**. Expected
bench: **3180 passed / 0 failed without the DLL, 3181 with it** (+2
console cards, the trued card keeps its place).

Firmware untouched. Stamp R282.187 / 0.1.187.

## PART R92 — THE LIVE WORKER'S FRAME BUDGET (S16-04)

Adjudicated to its own round at R91 (the grid arithmetic deserved
one). THE CATCH (his own numbers): the live worker computed EVERY
frame of a repaid backlog — at 1 MS/s, N=4096, hop=N/8 that is ~1953
frames/s x 16 KB of row = ~32 MB/s of allocation and ~1953 FFT/s —
even though the display ring keeps only the last `capacity` frames
(300..4800) and evicts the rest with RemoveAt(0) UNSEEN (one render
pass shows at most the ring). At N=256/hop=32 the stream produces
~31k frames/s: a 100 ms tick brings 3125 frames into a 300-deep ring
— 90% of the FFTs burned for rows that never survive a render.

THE LAW (his own fix): per drain pass at most `capacity` frames are
BUILT. When the staged + incoming samples would produce more, the
EXCESS OLDEST frames are FAST-FORWARDED — their samples pass through
WITHOUT the FFT (Gap-like: the grid front advances the full distance,
the FastForwardedFrames counter names the skip, no row is allocated)
and only the newest budget frames are computed. The fast-forward
rides Gap's own machinery (zero new mechanics): the staged samples
below the new front die (a frame is never built across a skip) and
the incoming head below the front is consumed by the alignment
discard (_gridSkipUntil) — the next computed frame is the TRUE global
frame at its TRUE window position; the axis law (FramesEmitted x hop
== the next frame's start) never bends. When the backlog fits the
budget the call is BIT-IDENTICAL to Feed (the steady state never
skips); every skipped sample is still consumed (a display-budget
decision, never data loss — the ring-wrap class keeps its own dropped
accounting); maxFrames == 0 is the pure fast-forward and a negative
budget refuses by name.

THE LANDING LAW (the UI side): a mid-list batch whose StartFrame
lands ahead of the retained tail advances the origin by exactly the
difference — the rows land at their TRUE global slots, never a silent
time-shift; the batch start is read from the engine's own grid
(FramesEmitted - Count), never assumed contiguous. The empty/cleared
list keeps E-2's explicit start (the monster-hole segment restart —
the capped blanks are the newest of the advance, contiguous with the
post-hole rows).

THE ADJUDICATION (the FeedFrames/shared-buffer half of his fix, on
the tree): the live rows ARE the cross-thread payload (the retained
history + the chart push) — the sink law's ownership contract requires
a copy for any consumer that keeps a row, so the LIST law's
allocation IS the payload copy. The budget removes the never-seen
allocation; RowsAllocated proves it (every allocated row survives to
the ring). The R258 ceiling now rides the BUILT rows only — invisible
data never dims the visible picture.

Mirror-first (mirror_r92_live_frame_budget.py, 10 laws: the waste
with his own numbers; the producible law with the pending discard;
the skip and the true front; the bit-identity when it fits; the
budgeted twin; the 31k regime with the ring parity; the landing law;
the counters' honesty; the Gap+budget composition; the ceiling rides
the built) — the model TRUED its author twice (L2's expected count;
L7's landing arithmetic — the capped hole lands via the explicit
start, the mid-list jump is the budget's own class). Console +2
cards (the budget twin — bit-identical rows at the true global
windows; the edges — a fitting budget is bit-identical, maxFrames 0
is the pure fast-forward, a negative budget refuses). Static check
#358 pins the overload and its refusal, the producible decision line,
FastForwardCore's staged shift and counter, the Reset ledger, the
worker's budget local and budgeted call (decision lines), the
after-capture batch start, the landing law, the explicit-start
survivor, the two cards, and runs the mirror. Negatives 4/4 (the
worker's budget dropped; the landing advance dropped; the
fast-forward call dropped; the mirror's catch-law dies). Battery
**358/358**. Expected bench: **3182 passed / 0 failed without the
DLL, 3183 with it** (+2 console cards).

Firmware untouched. Stamp R282.188 / 0.1.188.

## PART R93 — THE SCPI SERVER'S HONEST BOUNDARY (S17a-05 + S17a-06)

Two items, one subsystem (the wire-facing SCPI plane):

1. THE DC LAW (S17a-06). MEAS:VOLT:AC? answered 9.91E+307 (the NR3
   NaN) for a pure DC input: `variance > 0 ? sqrt : NaN` with variance
   EXACTLY 0 (the RMS of a constant IS its mean) or a hair negative
   from rounding — an honest 0 V read as "not measurable". THE LAW:
   variance <= 0 answers 0.0 (the TRUE AC content of a constant is
   zero); a real AC signal keeps the exact old law untouched.
2. THE 488.2 FAMILY (S17a-06). *RST, *OPC, *ESR?, *STB?,
   SYST:ERR:COUN?, SYST:ERR:ALL? were unregistered — a standard VISA
   bench (NI-MAX after *CLS) ate -113s on the STATUS queries
   themselves. THE LAW: the family registers WITH the event model —
   *OPC sets the OPC bit (bit 0) and answers nothing; *ESR?
   reads-and-clears (command errors -1xx set CME=32, execution -2xx
   EXE=16, device/queue -3xx DDE=8); *STB? is the live summary (EAV=4
   while the queue holds errors, ESB=16 while any event bit stands —
   clears nothing); *CLS and *RST clear the register with the queue
   (*RST also reaches the instrument's advisory Clear);
   SYST:ERR:COUN? answers the count; SYST:ERR:ALL? drains the whole
   queue FIFO in one ;-joined answer ("0,No error" when empty).
3. THE FOUR WALLS (S17a-05). The loopback server had no
   cross-protocol wall: any web page can fetch http://127.0.0.1:5025
   (port 5025 is not in the browsers' blocked list) — the request line
   ate a -113 but the BODY LINES EXECUTED (his test: curl -d
   'ACQ:RUN'). ReadLine was unbounded (a 2 GB line = 2 GB of memory),
   a thread per connection had no cap, and the full raw line went
   into the log (log forging). THE LAW: (1) the CROSS-PROTOCOL GATE —
   the first non-blank line shaped like HTTP (a method token + space,
   or Host:/Origin:) closes the connection BEFORE any execution; (2)
   the LINE CAP — 64 KiB, on a BOUNDED char-at-a-time read (the
   command never executes, the memory never grows); (3) the CLIENT
   CAP — 8 concurrent clients, the 9th refused and the 8 stay alive;
   (4) the LOG BOUND — every logged line clamps at 256 chars (253 +
   "..."), and the queued error MESSAGE clamps too (the queue is a
   log-like surface: SYST:ERR:ALL? stays bounded under a 64 KiB junk
   header echo).
4. THE BOUNDARY ADJUDICATION: loopback-only bind + default-off (the
   scpi.server marker + the menu Toggle, S17d2-01's adjudication) +
   the four walls ARE the boundary; the optional SYST:AUTH token (his
   own word: optional) is deferred with the citation — a
   loopback-only, default-off server behind the four walls needs no
   per-connection auth state to stay honest.

Mirror-first (mirror_r93_scpi_honest_boundary.py, 10 laws: the DC law
with the rounding clamp; the ESR bit map; the read-and-clear + STB
summary semantics; the *OPC pair; the VISA bench shape with the FIFO
drain; *RST/*CLS coverage; the cross-protocol gate table with the curl
acceptance; the two caps; the log bound on both surfaces; the boundary
adjudication) — green on the first run. Console +2 cards (the DC law
with two new fake channels — pure DC and the rounding artifact; the
VISA bench + the event model, ESR 48-then-0, STB 4, ALL? draining
FIFO whole, *RST reaching the instrument). The SERVER itself keeps the
standing law: the transport plane has no headless harness — no console
card, the mirror owns its walls. Static check #359 pins the engine's
sixteen tokens (the constants, the DC law, the family registrations,
the bit law, the *CLS/*RST clears, the queue clamp), the server's ten
(the caps, the bounded read, the gate decision line, the sniff, the
log-bound call sites, the ReadLine ban), the three card markers, and
runs the mirror. Negatives 4/4 (the NaN shape back; the HTTP gate
dead; the bounded read swapped for ReadLine; the mirror's DC golden
dies). Battery **359/359**. Expected bench: **3184 passed / 0 failed
without the DLL, 3185 with it** (+2 console cards).

Firmware untouched. Stamp R282.189 / 0.1.189.

## PART R94 — THE NaN HONESTY FAMILY'S LAST TWO (S17a3-03 + S17a4-03)

1. THE NULL LAW (S17a3-03, chained with S11-08). A session holding ONE
   NaN result was not saved AT ALL: ResultsToList threw
   ArgumentException("Session result value must be finite") while
   BuildSessionDocument added Vpp/mean/rms unfiltered — one poisoned
   RunningMeasurements killed the WHOLE session file, every capture in
   it. THE LAW (his fix, the S17a-01 null law): the row is never
   dropped and the save never dies — a non-finite value is WRITTEN AS
   null (the only standard-JSON spelling of "not measurable") and the
   reader maps a null/absent numeric to NaN: finite stays finite,
   not-measurable stays not-measurable, the file always lands.
2. THE NEGATED CONJUNCTION (S17a4-03). A NaN time in an annotation was
   ACCEPTED: Validate and FromDict used `t < 0` (and `t > duration`),
   both FALSE for NaN, and +Inf where no ordering guarded — the NaN
   entered EventDatabase and invalidated LowerBound/UpperBound (the
   S17a3-06 chain). THE LAW: a time is valid only if `t >= 0 AND t <=
   duration` (NaN fails every comparison, so the conjunction is false
   and the negation rejects it; +/-Inf fail a bound each; the boundary
   stays inclusive), and FromDict rejects every non-finite at BIRTH —
   a foreign file can no longer smuggle one into the event database.

With these two the NaN-honesty family CLOSES: S15-03/S16-05 (R78),
S17a2-03/S17c-02 (R78), S17b3-01 (on the tree,
NumericGuard.PositiveFinite), and this round's two — every member
answers the same law: NaN is NAMED (a counter, a null, a refusal),
never silently floored, never silently passed, and never allowed to
kill honest data.

Mirror-first (mirror_r94_session_and_annotation_nan.py, 10 laws: the
catch; the null write; the null read round trip; the file always
lands; the point validator old vs new; the region conjunction; the
point birth filter; the region birth filter; the event-database chain
with the ordering invariant; the family closure) — green on the first
run. Console +2 cards (the poisoned bench saves — the null row rides
the file, the reload maps it to NaN; the NaN/Inf annotation times
rejected by Validate and never born from FromDict, the honest entries
surviving). Static check #360 pins the writer's null shape and the
death of the kill token, the reader's null->NaN, all three validator
conjunctions, both birth filters, the NaN-blind shape ban, the two
card markers, and runs the mirror. Negatives 4/4 (the kill shape
back; the NaN-blind comparison back; the birth filter dead; the
mirror's DC golden dies). Battery **360/360**. Expected bench:
**3186 passed / 0 failed without the DLL, 3187 with it** (+2 console
cards).

Firmware untouched. Stamp R282.190 / 0.1.190.

## PART R95 — THE AUTOMATION BENCH'S HONESTY/HARDENING TRIO (S17a2-06 + S17a2-07 + S17a2-09)

1. THE FAIL-CLOSED ASSERT (S17a2-06). `assert op: "!="` on a NaN
   measurement PASSED — NaN != limit is TRUE (every comparison with
   NaN is false, so != is the ONE operator that inverted the
   fail-closed law; the other six — <, <=, >, >=, ==, ~= — already
   failed closed). A bench measuring a dead channel auto-PASSED a
   "!= 0" assert: a lying verdict with no human in sight. THE LAW
   (his fix): != is fail-closed like the rest (!IsNaN && !=), and a
   FAILING NaN verdict is NAMED "NOT MEASURABLE", never "OUT OF
   LIMITS" (the R94 family law — a dead channel is not out of
   limits, it is not measurable at all).
2. THE NESTING CAP (S17a2-07). YamlSubset's nesting had NO bound on
   TWO recursion paths: the block pair (ParseBlock -> ParseMapping ->
   ParseBlock, one line per level) and the flow pair
   (ParseFlowOrScalar -> ParseFlowMap -> ParseFlowOrScalar —
   `a: {{{...}}}` nests on ONE line): a hostile or corrupt file with
   a few thousand levels killed the process with an UNCATCHABLE
   StackOverflow (a crash, not an error). THE LAW (his number): the
   cap is 64 — an order of magnitude above any honest sequence shape
   (a real step nests ~4 levels) — and BOTH paths refuse by name (a
   catchable ArgumentException with the offending line) before the
   stack grows. The block gate rides the cursor (one counter, every
   recursive path passes the ParseBlock hub); the flow chain carries
   its own depth (outermost 0, +1 at the inner call — the truing
   caught an off-by-one in the first threading).
3. THE SDK FALLBACK (S17a2-09). The Python notebook's fallback hint
   leaked the DEVELOPER'S OWN PATH (D:/Projech_OcsFFT/git3/sdk/python)
   into the user's notebook — wrong on every other machine and a
   tell of where the developer works. THE LAW (the method's own doc:
   "never a guessed path"): the TODO keeps its shape with a
   PLACEHOLDER — actionable without pretending to know the user's
   disk; the found-SDK case still emits the machine's own true path.

ADJUDICATED: S17a2-04 (the report step's absolute/UNC write) is
deferred — his own fix ends "or with user confirmation", a UX
decision a Core round cannot take alone; S17a2-05 (acquire is
synthetic) is a capability gap, not a bug; S17a2-08 (ScriptHost) is
net472-only surface with thread-abort semantics — its own round if
ever.

Mirror-first (mirror_r95_automation_honesty.py, 10 laws: the catch;
the fail-closed truth table; NaN named; the block cap; the flow cap;
honest shapes; the named refusal; the leak; the actionable fallback;
the adjudication) — green on the first run. Console +3 cards (the
operator table on the REAL ResolveAssert — made internal for
same-assembly visibility, the StftWindowValidationTests precedent;
64/65 on BOTH recursion paths; the notebook placeholder). Static
check #361 pins the fail-closed operator, the NOT MEASURABLE suffix,
the internal visibility, the cap constant, the cursor gate, the
ParseBlockCore hub, both flow gates, the +1 threading, the
placeholder, and the comment-stripped leak ban (the law's own
comment cites the old path — the standing pin lesson), and runs the
mirror. Negatives 4/4 (the operator back; the gate defanged; the
placeholder swapped for the dev path; the mirror's catch-law dies).
Battery **361/361**. Expected bench: **3189 passed / 0 failed
without the DLL, 3190 with it** (+3 console cards).

Firmware untouched. Stamp R282.191 / 0.1.191.

## PART R96 — THE SEARCH/DECODE PLANE'S HONESTY (S17a4-05 + S17a4-06)

1. THE TEMPORAL WALL (S17a4-05). ProtocolMatcher glued bytes of
   SEPARATE frames: the fill loop reset only on an unknown byte or a
   source/lane change — NO time bound. The pattern `02 03` matched
   frame A's last byte to frame B's first across a whole frame-gap
   (0.5 s of idle in the card's fixture): a protocol trigger fired on
   a sequence that never existed on the wire. THE LAW (his fix): a
   run is consecutive bytes of one (source, lane) WITH bounded gaps —
   the gap measures from the previous byte's END, the wall is
   ADAPTIVE by default (20x the previous inter-byte interval, his
   number — a frame's bytes sit at the byte period, idle sits far
   above; no signature change, every existing caller gets the law),
   and an explicit maxGapSeconds pins it for wire-aware callers
   (finite >= 0, refused by name otherwise). The first pair of a run
   defines the baseline (nothing to compare against yet), a break
   re-baselines (the new frame's first pair re-arms), a within-frame
   jitter up to 20x never breaks, and the pre-existing walls (unknown
   byte, source change, lane change) stay — the temporal wall is a
   FOURTH wall, not a replacement.
2. THE NAMED TRUNCATION (S17a4-06). SearchAndMark silently truncated
   at 4096 hits: WaveformRules.FindAll capped and Run added only what
   came back — a 10 000-hit chatter capture earned 4096 marks and the
   user believed "all of them" (904 vanished without a word). THE
   LAW: the truncation is NAMED — out bool truncated on FindAll and
   on Run (the honest-cap overloads; the old signatures delegate).
   The CAP ITSELF STAYS: 4096 is the timeline's memory-honesty
   convention (a 10M-sample chatter capture must not flood the event
   list) — the fix names the cut, it never removes the budget. No UI
   caller exists today (only the E4.7 harness): the flag is the Core
   law, the future caller's one-liner hint rides it.

Mirror-first (mirror_r96_search_decode_honesty.py, 10 laws: the
catch; the adaptive wall; the explicit override both ways; the
baseline law with the 20x jitter boundary; the re-baseline; the old
walls stay; the silent cut; the named truncation; the cap stays; the
adjudication) — green on the first run (the model's first draft was
dropped in truing: one interval ledger, not two). Console +2 cards
(the two-frame fixture with the explicit pin and the jitter run; the
chatter capture with truncated=true against a below-cap false). Check
#362 pins the wall's decision line, the gap ledger and its
run-break deaths, the explicit-pin refusal, the unknown-byte wall's
survival, the honest-cap overloads and their decision lines, the two
card markers, and runs the mirror. Negatives 4/4 (the wall dead; the
gap ledger dead; the truncation flag pinned false; the mirror's
catch-law dies). Battery **362/362**. Expected bench: **3191 passed
/ 0 failed without the DLL, 3192 with it** (+2 console cards).

Firmware untouched. Stamp R282.192 / 0.1.192.

## PART R97 — THE LA SESSION'S BIRTH TIME + THE CAPTURE RING'S CONSTANT (S17a4-04's two open faces + S17a4-07)

The atomic face settled at R80; this round closes S17a4 whole:

1. THE BIRTH TIME (S17a4-04). Save wrote created_utc but Load hard-set
   CreatedUtc = DateTime.UtcNow — the session's birth time was
   REWRITTEN on every load, and a load->save cycle DRIFTED the file.
   THE LAW: the stored "o"-format instant parses back (RoundtripKind,
   invariant) and the document keeps its OWN birth time; a pre-law
   file without the key (or an unparseable one) falls back to now —
   compat, honest, never thrown. The cycle is a fixpoint now.
2. THE BATCH COPY (S17a4-04). Save built the payload one word at a
   time (BitConverter.GetBytes per word — 50M words = 50M short-lived
   4-byte arrays per save). THE LAW (his fix): Buffer.BlockCopy, one
   call, byte-identical (the words ARE little-endian 4-byte groups on
   every supported platform).
3. THE RING CONSTANT (S17a4-07). CaptureBuffer's Append and Snapshot
   ran SINGLE-SAMPLE loops with % under the lock — a 50M-sample
   Snapshot held the lock for 0.2-0.4 s and shut Append out. THE LAW
   (his fix): two Array.Copy segments per phase, the semantics
   BIT-IDENTICAL — the mirror runs both rings over randomized
   sequences (both policies, filling, wrap, chunks longer than the
   ring): the tail's head overwrote itself in the old loop, so the
   survivors land at the TRUE start slot (head + rest − n) and the
   head advances by the FULL rest (the mirror's own truing caught
   both laws — a naive two-segment patch would have shipped them as
   bugs). The old StopWhenFull early-return's un-counted _appended
   was the old code's own inconsistency (DropOldest counts dropped
   samples as appended — the concurrent card's 100000/99000/1000):
   trued to count every handed-in sample.
4. THE RECORDER ADJUDICATION (S17a4-07). An empty tail chunk reads as
   "source exhausted" — CORRECT for every finite source, and
   ISampleSource carries no liveness signal (every user today is
   finite or a simulator, his own note). The S5-01 class (a live
   source's momentary empty tail ending the recording early) is
   NAMED in the code; a live source needs its own signal — its own
   round if ever.

With this round S17a4 CLOSES: 01/02 (R81), 03 (R94), 05/06 (R96),
04/07 (R97). Mirror-first (mirror_r97_la_session_and_capture_ring.py,
10 laws: the catch; the round-trip fixpoint; the fallback; the
byte-identity; the DropOldest identity over 40 randomized trials; the
StopWhenFull identity; the oversized chunk; the two-segment snapshot;
the recorder contract; the family closure) — the mirror TRUED its
author twice (the true-start-slot law; the skip-count law). Console
+2 cards (the birth-time fixpoint with the byte-identical re-save;
the 60-trial ring identity with the oversized both-policies golden
and the old loop as the inline oracle). Check #363 pins the parse
chain, the BlockCopy, the two helpers and their deciding lines, the
per-sample-loop ban, the S5-01 citation, the two card markers, and
runs the mirror. Negatives 4/4 (the parse dead; the true-start-slot
dead; the snapshot loop back; the mirror's oversized golden dies).
Battery **363/363**. Expected bench: **3193 passed / 0 failed without
the DLL, 3194 with it** (+2 console cards).

Firmware untouched. Stamp R282.193 / 0.1.193.

## PART R98 — THE SESSION CONTAINER'S ONE-COPY PEAK + THE HISTORY RING'S BYTE BUDGET (S17a3-04 + S17a3-05)

1. THE CONTAINER'S PEAK (S17a3-04). Save allocated TWO full copies of
   the payload beyond the document — every channel was copied into a
   RETAINED chunks list (ToLittleEndianBytes) and then the chunks were
   assembled into one giant payload array (400 MB + 400 MB at the
   50M-sample ceiling). Load held THREE at once: File.ReadAllBytes
   pulled the whole file, the payload was copied out of it for the
   checksum, and the channels were carved on top — 1.2 GB alive for a
   400 MB file. THE LAW: one 64 KB slice (8192 doubles, under the LOH
   threshold). Save = two passes over the document the caller already
   owns (pass 1 hashes the slices — the checksum must be known before
   the header is written; pass 2 writes them), byte-identical to the
   old assembler's output (the mirror proves it; the D8BF golden and
   every existing layout card still pass). Load streams the 8-byte
   magic, the length, the header, then every channel straight through
   the slice into its final array, the checksum riding the same slices
   and verified once the LAST slice is read — strict load keeps its
   exact contract: any inconsistency throws InvalidDataException,
   nothing partial ever escapes. The per-channel copier and the
   whole-array FNV die with their callers.
2. THE RING'S BUDGET (S17a3-05). HistoryStore bounded COUNT
   (1..10000 captures), never MEMORY — 10000 x 50M samples was a
   legal OOM. THE LAW: a byte budget on the retained sample payload
   (default 2 GiB; the App's plain ring rides it). The count cap runs
   first, then the budget evicts the OLDEST past it; the ONE live
   capture that alone busts it stays (the caller already owns its
   arrays — the ring never keeps PAST captures alive beyond the
   budget; DroppedCount and the new RetainedBytes tell the story).
   Strings and headers are not counted (the count cap already bounds
   them); each entry's bytes count independently — a shared array is
   the caller's business, the bound stays conservative.

Mirror-first (mirror_r98_session_peak_and_history_budget.py, 10 laws:
the ledger-proven peak — old save 2x, old load 2x+ beyond the
document vs ONE slice now; byte identity with the old assembler; the
in-flight checksum identity at random boundaries; the bit-exact round
trip with the R94 null law riding; truncation (multiple and
non-multiple of 8); the flipped byte; the counts sum both ways; the
60-trial randomized ring against a brute-force oracle; the live
giant; shared/default/refused with the R105 count-cap goldens). The
mirror trued its author once (the old load's ledger claim was
overstated — the header is never duplicated; the honest claim is the
whole file PLUS a full payload copy). Console +2 cards (the one-copy
container: a 100k-sample capture rides 13 slices both ways and
reloads bit-exact, the save deterministic; the byte budget: 40 bytes
over seven 8-byte adds keeps five, the live giant stays, the default
2 GiB, the refusal, the conservative shared count). Check #364 pins
the slice constant, both passes' deciding lines, the streaming open,
the budget loop and its giant guard (`> 1`), EntryBytes, the card
markers, bans the assembler shapes, and runs the mirror. Negatives
4/4. Battery **364/364**. Expected bench: **3199 passed / 0 failed
without the DLL, 3200 with it** (+6 console checks: 1 + 5).

Firmware untouched. Stamp R282.194 / 0.1.194.

## PART R98b — THE COMPILE-SHADOW ROUND II (his build caught three CS errors the battery had blessed)

No mirror: ZERO behavior change — the compiler is the oracle, check
#365 is the pin. The three errors and their shipping rounds:

1. CS1540 (SpectrumExport.cs:61, shipped by R90). A STATIC class
   called `r.MemberwiseClone()` — the member is PROTECTED on object
   and a qualifier of another type is illegal. THE LAW: the
   memberwise half of the export snapshot is minted INSIDE the type
   it copies — `SpectrumResult.MemberwiseCloneForExport()` — and
   SpectrumExport calls the mint, cloning the arrays on top. The R90
   static-check pin that locked the broken call was TRUED to the mint
   (cards trued, never deleted).
2. CS0266 (ModbusDecoder.cs:429, shipped by R83). `long errorEnd =
   items[j - 1].EndSample` — UartByte.EndSample is a DOUBLE
   (StartSample is the long); the ASCII error row's span end rides
   the same type now. CanBit.EndSample (the LONG twin) was never this
   law.
3. CS0165 (LinDecoder.cs:178, shipped by R87). `int length;` — the
   out-assign rode a SHORT-CIRCUITED condition and the AUTO fallback
   sat in a later if: the definite-assignment analysis cannot merge
   the paths. THE LAW: the initializer IS the fallback
   (`int length = 2;`) — under AUTO the per-frame law overrides it
   anyway, under a number TryParse overwrites it; semantics
   untouched.

The battery then caught TWO MORE stale pins locking the broken
shapes: R83's `long errorEnd` spelling (the span law is the pin, the
long was the bug's own type) and R87's later-if fallback (the
initializer is the fallback now) — both TRUED.

Check #365 bans the three shapes repo-wide: every explicit-receiver
`.MemberwiseClone()` except `base.` (the CS1540 class); every
integral local assigned from `.EndSample` in a UartByte-riding
decoder (the CS0266 class — UartByte.EndSample must stay the double
it is); the bare `int length;` and the later-if fallback in
LinDecoder (the CS0165 class). Negatives 4/4. Battery **365/365**.

THE HONEST METER: R83/R87/R90 shipped un-compilable code and every
bench expectation since rode on it — the user's build was the first
real compile. With the build green the meter stands where the rounds
left it (R98's 3199/3200, no test count changed); the App layer
compiles next and owns its own shadow if it has one.

Firmware untouched. Stamp R282.195 / 0.1.195.

## PART R98c — THE COMPILE-SHADOW ROUND III (the CS7036 class)

His next build peeled the next layer: CS7036 at YamlSubset.cs:211
and :219 — R95's flow gate (S17a2-07) added the `flowDepth` parameter
to ParseFlowOrScalar and updated the flow-chain call sites and the
mapping-value site, but the TWO list-item sites (`- {a: …}` and the
plain scalar in a list) kept the two-argument call: no argument given
for the required `flowDepth`. THE LAW: the flow chain STARTS at a
fresh top-level site — depth 0, the same fresh start as the
mapping-value site (`ParseFlowOrScalar(rest, line.Number, 0)`); the
gate then counts nesting inside the chain exactly as R95 designed.
Zero behavior change (the broken calls never compiled, never ran);
the compiler is the oracle.

Law 4 joined the compile-shadow check (#365): the two list-item
sites are pinned at the fresh-start literal, and any
ParseFlowOrScalar call without the flowDepth argument (2-arg shape)
is banned file-wide. Negatives 4/4 (each site independently, the
mapping-value site, the depth literal). Battery **365/365**.

THE HONEST METER: unchanged — no test count moved (R98's 3199/3200
expectation stands; the Core build is one peel closer to green).

Firmware untouched. Stamp R282.196 / 0.1.196.

## PART R98d — THE COMPILE-SHADOW ROUND IV (Core green; Transport + Charting peel)

Core now builds on BOTH TFMs (the first green Core since R83). The
next layers peel:

1. CS0535 (WireSelfTest.cs:361). R88 made `ITransport : IDisposable`
   and updated the test doubles it knew (EnfDeviceSelfTest's
   FakeEnfBoard, LoopbackTransport) but missed `DeadLinkTransport` in
   WireSelfTest — the Transport project had not compiled since. THE
   LAW: the double owns `public void Dispose() { Close(); }` (the
   family law: Dispose closes).
2. CS1503 (DigitalLaneChart.xaml.cs:665). SciChart ships
   `FifoCapacity` as NULLABLE (`int?`) — `Math.Max(1024, current !=
   null ? current.FifoCapacity : 0)` fed a nullable into Math.Max:
   no overload, dead. THE LAW: the grow arithmetic coalesces
   (`current.FifoCapacity ?? 0`) — the repo's own ScopeDemoWindow
   idiom; the lifted comparison above stays honest (null -> grow).

Law 5 joined the compile-shadow check (#365): every ITransport
implementer owns a Dispose — PER CLASS, on comment/string-stripped
text with REAL brace matching (the first flat-block cut false-REDded
LoopbackTransport: a nested class ended its parent's block); and the
nullable FifoCapacity must coalesce inside arithmetic. Negatives 4/4
(each transport double independently — FakeEnfBoard's Dispose gone
while its sibling keeps one — plus the Charting ternary).
Battery **365/365**.

SESSION NOTE: the workspace sandbox was rebuilt mid-session (the tree
returned to the initial upload); the full round chain was recovered
from the pushed branch (`git fetch` + reset to `92e40cc`) — the
push-every-round discipline is what saved the session.

THE HONEST METER: unchanged (R98's 3199/3200; no test count moved).

Firmware untouched. Stamp R282.197 / 0.1.197.

## PART R98e — THE COMPILE-SHADOW ROUND V (the CS0136 class; Charting green)

Charting builds on both TFMs (the CS1503 fix held). Transport's next
layer peeled: CS0136 at WireSelfTest.cs:180 — R88's S1-23 card
declared `foreach (DeviceFrame frame in frames)` inside a test block
while the method-scope FrameCodec golden `byte[] frame` (line 36)
owns the name: a local redeclared in a nested scope. THE FIX: the
foreach variable is `chFrame` (the elder keeps the name).

Law 6 joined the compile-shadow check (#365): in the four
Transport/Licensing test files, a name declared in a scope is never
redeclared in a nested scope. Building the scope model took FIVE
truings, each caught by the healthy-tree run or the negative run
(the detector is its own mini-compiler):

1. foreach/for/using/catch headers belong to their OWN statement
   scope, never the enclosing block — else sibling loops false-RED.
2. Object-initializer property writes (`SampleRateHz = 100000.0`)
   are not declarations — the decl patterns demand a type or var
   head, and `Type name = new` for news.
3. A block-header param parser needs an identifier-initial type
   token — `<` (comparisons) is not a type, or `while (x < deadline)`
   parses 'deadline' as a param.
4. A brace inside parens (array initializer, argument delegate) owns
   NO statement start — its backward `;`-walk runs through foreign
   parens, oscillates, and once blanked a whole method head
   (`new[] { 0.7, ... }` swallowed byte[] frame's region).
5. Blanked ranges grow to their statement start and then MERGE —
   an initializer blanked mid-header once stranded
   `using (EnfDevice device = new ...` in the method's direct text
   and every sibling using false-REDded.

The final model: real braces (paren depth 0) own scopes and their
statement headers; paren-nested braces are blanked from the parent
but own nothing; method-like params ride the header. Negatives 4/4
(the real bug back; a plain nested block; the var form in an if; a
delegate param — plus an accidental honest control: a DISTINCT name
in a nested scope stays green). Battery **365/365**.

THE HONEST METER: unchanged (R98's 3199/3200; no test count moved).

Firmware untouched. Stamp R282.198 / 0.1.198.

## PART R98f — THE COMPILE-SHADOW ROUND VI (the App layer peels: CS0103 + CS0029)

Transport, Licensing, Charting and even the Core.Tests harness all
build on both TFMs now. The App layer compiled for the FIRST time
since the round chain began — two errors peeled:

1. CS0103 (SpectrogramWindow.xaml.cs:1254). The live marker readout
   passed `out cellFrame` — a phantom from before R84; the R84
   pooled-cell law declared `cellColumn` (the readout names the
   DRAWN column) and updated the pooled branch but the live branch
   kept the dead name. THE FIX: `out cellColumn`.
2. CS0029 (FftAnalyzerWindow.xaml.cs:3037). The off-UI export
   (R90's S15-07) captured `string exportWindow =
   _lastMeasure.Window;` — but Window is the WindowKind ENUM. THE
   FIX: the enum spells its own display name
   (`_lastMeasure.Window.ToString()` — the identifiers are the
   names: Hann, FlatTop, ...), the completion hint reads it.

Law 7 joined the compile-shadow check (#365): both deciding lines
pinned, both broken spellings banned (the phantom argument; the
bare enum-to-string assignment). The battery then caught ONE more
stale pin — P2-9 had locked the phantom spelling itself (the law is
the readout naming the drawn cell; the phantom was the bug's own
name) — TRUED. Negatives 4/4. Battery **365/365**.

THE HONEST METER: unchanged (R98's 3199/3200; no test count moved).

Firmware untouched. Stamp R282.199 / 0.1.199.

## PART R99 — THE FIRST REAL BENCH (the reckoning of the un-compilable era)

The App layer built and the self-test RAN for the first time since
the round chain began: **3192 passed / 7 failed of 3199** — the
meter's predicted total was exact (3199 without the SciChart DLL).
The 7 failures are the debt of the R83–R98 era: cards written blind
against code that could not compile, and behavior changes that no
bench ever verified. All seven were adjudicated this round — six
blind goldens TRUED, one real law fix:

1. R94 +Inf (a REAL code fix): ResultsToList nulled ±Inf alongside
   NaN — the reload read NaN where +Inf had been. THE LAW: NaN —
   "not measurable" — rides as null (standard JSON); ±Inf are
   MEASURABLE infinities (a railed signal) and ride the repo Json's
   OWN non-standard literals (Infinity / -Infinity, round-tripped by
   the reader's sentinel bridge). The R94 static pin and the R94
   mirror's L2/L3 laws were trued with it.
2. The pre-R94 "NaN result refused" card — the refusal WAS the old
   law; R94 removed it. TRUED: the NaN save completes, the row rides
   as null, the reload reads NaN.
3. R91 hole row: the blind golden expected the next feed all-clean,
   but the 192 STAGED samples still carry the NaN — frame 2's window
   [64..319] genuinely contains it (the hop overlap). TRUED: two
   honest holes, frames 3..5 clean, the streamer survives.
4. R77 off-bin f0: the blind golden said 52.25 ± 0.25; the mirror's
   own estimator on the card's exact fixture (bin 10.45, 30 % H3 both
   channels) lands at 51.9987 — the contaminated lobe fit reads a
   quarter bin low. The C# matches the mirror to the digit. TRUED to
   51.999 ± 0.05; THD/phi tolerances already held.
5. R80 head ring: the blind golden counted 56 samples (pre + trigger
   + 5 post); the family's own passing law (the post=1 card: 11
   samples; the 30-sample cards: pre+post) counts the trigger as the
   FIRST of the post block. TRUED: 55 samples, [851..905].
6-7. R82 recovery door + torn tail: the blind golden hardcoded 8192
   recovered — but the recorder's 64 KiB FileStream buffer holds back
   whatever it holds (on the bench: the 20 480-byte reserved header
   slot + the block's tail; only 45 045 payload bytes were on disk =
   5630 whole samples; the torn +5 bytes read 5631 — the arithmetic
   confirmed the mechanism exactly). A kill never flushes; the honest
   recovered count is whatever the FILE holds. TRUED the R21 way: the
   golden is DERIVED from the file's own bytes (machine-independent),
   the values assert by index, the door law unchanged.

THE METER, HONEST AT LAST: the first real bench of the era is
recorded — 3192/3199. After this round: **3199 passed / 0 failed
expected (3200 with the SciChart DLL)**. No new checks this round
(the trued pins ride their own rounds); battery 365/365.

Firmware untouched. Stamp R282.200 / 0.1.200.

## PART R100 — THE ONE-SESSION GATE (the first bench day driving the App)

The bench was 3199/0 — the meter's exact total, the un-compilable
era's debt paid in full. And then he DROVE the scope: the first Run
worked, he pressed Stop, pressed Run again — and no run ever came
back. The hint said "The previous session is still closing the board
(one session at a time) — the run restarts itself the moment it is
free." It never did. In Rolling, in Triggered, across app restarts.
The board itself was fine (the telemetry kept answering) — the GATE
was lying, three ways at once:

1. THE SELF-RACE (the root, R62's own DNA): TryBuildSources gated on
   _deviceTeardown IMMEDIATELY after its OWN StopRunDevice had
   replaced the field with a task born incomplete BY CONSTRUCTION.
   The check runs at +delta, the newborn chain completes at +eps —
   a photo-finish the gate must never flip: on his box every
   post-stop press had delta < eps (the pool was busy closing the
   real chain), so every Run after the first refused while the board
   was already closed. THE LAW: the gate tests the closer captured
   BEFORE the call chains a new one — the fresh chain only when a
   live device was detached INTO it (a mid-run rebuild, where the
   newborn IS the board's real closer).
2. THE TICKET MURDER: every direct start bumped _restartTicket at
   its head — so the user's second Run press (the human's answer to
   a promise-making hint) killed the restart the first press had
   armed. THE LAW: a queued restart dies on a newer QUEUE (its own
   ticket) or a start that actually ran (the callbacks' _running
   check) — never on a failed attempt. The pin that DEMANDED the
   bumps locked the bug's own shape (trued — the R98f P2-9 lesson,
   again).
3. THE UNKEPT PROMISE: a busy refusal returned to the button and
   died — nobody re-queued. THE LAW: only the BUSY verdict re-asks
   the defer law, so the promise keeps itself (each honest busy
   refusal re-arms once per expired 10 s wait — a genuinely slow
   close converges; the deferred retry, the head defer, and the
   gate's own refusal all ride the same law now).

THE DOOM ORACLE: the fault verdict is read from _teardownChain
BEFORE the spawn — a post-spawn read always sees the newborn, whose
FaultedStopping flag matures only at its 8 s previous-stage bound,
and a fault hold would re-queue on its own doomed newborns forever
(the mirror caught this: an unconditional re-ask looped a 10 s lie).
An OLDER chain's park dooms every chain behind it, so the pre-spawn
read is conservative and race-free. The FAULTED hold and the CONFIG
refusal never re-queue — the borrower must exit; the dial is the
user's own.

Mirror-first: mirror_r100_one_session_gate.py, 7 laws (the race's
coin, the kept promise, the double-press murder isolated from the
gate fix, the mid-run rebuild, the fault arm, the config dead end,
the slow close) — it caught three bugs in its own harness first,
then convicted the unconditional re-ask. Negatives 4/4 RED (the
self-race shape, the missing re-ask, the head bump, the post-spawn
capture) + the honest control GREEN. Two old pins trued (R282l's
bump demand, GPT-F06's fault-arm spelling); battery 366/366.

Firmware untouched. Stamp R282.201 / 0.1.201.

## PART R101 — S17a3-06 ADJUDICATED: the query window law + the birth door

His V2 line-by-line report's item, needing adjudication: «Query and
Intersecting are time-only O(N), and NaN breaks the order». The
adjudication, on the tree:

* Intersecting's O(N) face was ALREADY closed by R46 (the maxSpan
  lookback) — the stale doc bullet that still said "a linear pass"
  is trued with it.
* What remained was QUERY: with no keyed filter its candidate base is
  the whole master, and even a keyed query walked the ENTIRE chosen
  list — a whole-list scan per protocol search (ProtocolMatcher.Find
  is that hot path) while Between does the same job by binary search.
  THE LAW: every candidate list is time-sorted by construction (the
  keyed indexes are appended during the walk over the sorted master)
  — Query binary-searches [from..to] on the CHOSEN list. O(log N +
  window) in every shape, keyed or bare; the predicate is UNCHANGED
  (the mirror pins exact equality with the old scan over randomized
  corpora — 20k-event law-of-motion: the old scan walked 20,000
  entries for a 0.1 ms window, the window law walked the 205-entry
  window itself). A NaN bound keeps the old scan's comparison law
  (`t < NaN` and `t > NaN` are false — a NaN bound excludes nothing;
  sanitized to unbounded, never silently redefined to empty).
* THE ORDER FACE (the conviction): OrderBy (CompareTo) sorts NaN
  FIRST while the binary search's `<` cannot see NaN at all — a NaN
  start leaked into every window from below the first finite time
  (the DEFAULT VIEW [0..duration] included), silently poisoning every
  query. And the old arms (`IsNaN || < 0`) at BOTH doors (AddEvent +
  Validate) let +Inf through — an event that never starts, entering
  by the PUBLIC API, riding Count/All/Summary and visible in no
  window: a phantom in the census. THE BIRTH DOOR: a start that is
  not finite cannot be positioned in time — the constructor refuses
  it the index and NAMES the refusal (NonFiniteStarts, all three
  ingress loops: events, annotation points, annotation regions), and
  never lets it kill the healthy events (the R94 family shape: a view
  never kills healthy data). THE FINITE TIME LAW: event times must be
  finite, non-negative at the insertion door AND Validate (the
  S17a4-03 shape, events edition; both doors agree — the round-trip
  law). An OPEN SPAN (end = +Inf) stays legal: the predicate is
  coherent with it and the cost is R46's own honest degenerate case
  (the lookback collapses to the list's head — every event starting
  before the window's end is walked, bounded by the data's own truth,
  never worse).

Mirror-first: mirror_r101_query_window_and_birth_door.py, 7 laws
(parity, the law of motion, the keyed arm, never-worse, the order
break + the door, the +Inf hole + the phantom, the survival law, the
NaN-bound law, the open span) — it convicted two of its own harness
laws first (a magic /100 threshold replaced by the exact window-size
pin; the open-span law's text was itself wrong about which bound
collapses). The compile shadow caught a REAL hole of its own: the
R57 undeclared-receiver scan's foreach pattern could not parse
multi-argument generics (Tuple<string, string, int?, int?> carries
spaces) — the shadow is TRUED (the name is the last identifier before
` in `), and the truing's own negative proves the teeth stay: a real
undeclared receiver is still caught. Negatives 4/4 RED (the whole-list
scan back, the birth door removed, the +Inf hole back, the mirror
oracle killed) + the honest control GREEN. Five console cards (parity
sweep, the birth door, the annotation door, the finite time law, the
NaN-bound law). Battery 367/367.

Firmware untouched. Stamp R282.202 / 0.1.202.

## PART R102 — S17a3-07 + S17a3-08 ADJUDICATED: the exports round

The last two members of the S17a3 family, adjudicated together (both
are R126 exports, both carry one honesty face and one efficiency
face):

MAT (S17a3-07 — «نام متغیر و حافظه»):
* THE NAME: the writer checked ASCII only. "ch 1", "0x", "a-b", "_x"
  wrote silently — MATLAB's load() RENAMES invalid identifiers (the
  user's script referencing the name breaks), and a name past 63
  (namelengthmax) is SILENTLY TRUNCATED: two long names sharing the
  63-char prefix COLLIDE and one variable overwrites the other on
  load — data loss dressed as an export. THE LAW: a variable name is
  a valid MATLAB identifier (letter start, [A-Za-z0-9_], 1..63),
  refused with the rule named. (The scope's export path builds
  variables from user channel names — the refusal surfaces through
  the existing catch, honestly.)
* THE MEMORY: three payload-proportional copies per export (the
  matrix body buffer + body.ToArray(), the full LittleEndian image of
  every double[], the final stream.ToArray()) plus the MemoryStream's
  doubling churn. THE LAW (the R98 streaming idiom): the exact file
  size is COMPUTED before the first byte (the layout is
  deterministic), the stream is born full-size, the elements stream
  in place through ONE shared 64 KiB scratch (8192 doubles — under
  the LOH threshold), and Save() writes straight to the FileStream —
  zero payload-proportional buffers alive. Bytes() keeps exactly one
  copy: the byte[] contract's own. THE BYTES ARE UNCHANGED — the
  scipy golden survives untouched.

VCD (S17a3-08 — «ظرفیت خالی و رانش کوانتیزه»):
* THE DRIFT: the quantized arm stamped s * step with step = round of
  the period — the error accumulated LINEARLY (at 3 MS/s, a third of
  a picosecond per sample: sample 1,000,000 landed 333 ns late) while
  the $comment claimed "never a silent distortion". THE LAW: the
  timestamp of sample s is the NEAREST unit tick to its true time —
  round(s * period / unit) — the error bounded at half a tick at
  EVERY sample, never accumulating. The integral arm keeps s * step
  (exact long arithmetic, bit-identical to every existing golden);
  the $comment now states the bound the code keeps.
* THE EMPTY CAPACITY: the StringBuilder was born EMPTY (capacity 16)
  and doubled its way up through every growth event. THE LAW: a
  counting pass (O(N), no allocation) sizes the builder from the
  capture's own truth — changes x per-change cost + lanes x 36; a
  flat capture sizes tiny, a busy capture sizes full, never a magic
  constant — and Save() STREAMS through a TextWriter (the whole
  string is never alive; Export and Save produce identical text by
  construction).

Mirror-first: mirror_r102_mat_vcd_export.py, 7 laws — it convicted
its own harness twice (the collision model mangled where MATLAB
truncates; the capacity constants missed the #0 block). Two pins
trued with the round: the R57 "ten links" pin now scoped to the R42
cluster it charters (a whole-file count made every future boolean-twin
card a breaker), and the R102 ban scan runs on code, not doc comments.
Negatives 4/4 RED (the name law gutted, the drift reverted, the empty
builder, the mirror oracle killed) + the honest control GREEN. Four
console cards (the name law, the streamed-save equivalence + exact
size, the bounded quantization stamps, the counting pass + streamed
save). The sandbox was rebuilt mid-round (numpy lost — reinstalled;
the battery re-run green after). Battery 368/368.

Firmware untouched. Stamp R282.203 / 0.1.203.

## PART R103 — the decode pipeline's honesty quartet + the mirror's fifth catch

Wave 1 of the open-36 (the LA/decoder cluster). Four items adjudicated
on the tree — three live, one dead — and the mirror caught a fifth
live one while verifying the unification:

* S17b-02 THE SPLIT STREAM (live): DecodeEvents maps row.Kind ->
  event Source — deliberate granularity ("uart-rx"/"spi-mosi" stay
  separable) — but I2C's byte rows carry TWO kinds ("i2c-addr" /
  "i2c-data"): ONE physical byte stream landed in the database as TWO
  sources, and ProtocolMatcher's run (consecutive bytes of one
  (source, lane)) broke at every address->data boundary — a pattern
  spanning address + data NEVER matched. THE LAW: the row keeps its
  kind (the DecodeTrigger address arm and the table ride it) but
  carries its STREAM; the event Source is the STREAM when present,
  the kind otherwise. I2C's bytes all ride stream "i2c".
* S17b4-05 THE UNSTABLE MERGE (live): the merge comment promised
  "stable — decode order breaks ties" but Array.Sort is NOT stable —
  equal StartSeconds (a full-duplex SPI pair, two instances' rows at
  one edge) could legally permute. THE LAW: the tie falls back to the
  ORIGINAL INDEX — the promise, now the comparer's own code.
* S17b4-06 THE MISSING ISOLATION (live): the honest-error path always
  continued (result.Error -> failCount, the other instances still
  decode) but a THROWN exception returned null — every row already
  gathered was discarded and the table dead-ended. THE LAW: a
  throwing decoder is ONE failed instance (failCount++, the summary
  names it, its rows skipped, continue). The design rule "decoders
  never throw for data reasons" is a contract, not a safety net.
* S17b2-06 THE LIN DISMISSAL (dead on the tree): "checksum و طول
  سراسری‌اند" — LinDecoder's LengthOption/ChecksumOption are
  per-INSTANCE DecoderConfig options (R155c), the UI edits them per
  instance (R87), CopyOptionsIfPresent carries them per instance, and
  the Lin math is stateless. CLOSED ON TREE.
* THE FIFTH FINDING — THE WALL'S ZERO-BASELINE HOLE (live; the
  mirror's own catch, verified against the shipped C# before the
  fix): the R96 wall's else branch wrote lastIntervalSeconds =
  interval even when the interval was ZERO (contiguous byte rows —
  one byte's end is the next byte's start, the I2C row shape). A
  zero baseline never passes the `> 0` arm, so the wall NEVER broke
  for a contiguous-byte stream — a pattern glued bytes across an
  arbitrary idle gap — and after one glued gap the baseline became
  the GAP ITSELF (the wall inverted). THE LAW: a zero interval never
  arms nor poisons the baseline — a positive interval updates it; a
  zero interval keeps the standing positive baseline, or arms it from
  the byte's OWN span the first time (a frame's contiguous bytes sit
  at the byte period; the row's span IS that period); a degenerate
  all-zero point stream stays unarmed (the old honest shape). No
  regression: positive-interval streams (UART) wall identically.

Mirror-first: mirror_r103_decode_pipeline.py, 7 laws (the split
stream + the stream law, the trigger survival, the unstable-merge
adversary + the tiebreak law, the isolation conviction + law, the LIN
dismissal, the wall hole + the zero-baseline law + no-regression +
the degenerate shape, the generic mapping's survival). Two console
cards (one stream/one source + the matcher across the boundary + the
trigger at sample 16; the wall's zero-baseline on a synthetic
contiguous+idle fixture). Negatives 4/4 RED (the split back, the
unstable comparer back, the abort-all catch back, the poison write
back) + the honest control GREEN. Battery 369/369.

Firmware untouched. Stamp R282.204 / 0.1.204.


## PART R104 — the decoder timing/options trio

Wave 2 of the open-36 (the decoder-semantics half of the LA cluster).
Three findings, all adjudicated LIVE on the tree, plus one dead
sub-finding:

* S17b-03 SPI — three live sub-findings:
  - THE CS-ABORT HOLE: the partial byte reset only at a SAMPLING
    EDGE while CS was deselected. A deselection WITHOUT a clock (the
    master aborts, the lines rest) kept the leftover bits, and they
    MIXED INTO the next transaction (one garbage row + a desynced
    tail). THE LAW: deselection resets the partial AT THE SAMPLE —
    clock or no clock — and gates all sampling while it sits
    inactive.
  - THE MISSING OPTIONS: CS was hard-wired active-low and the word
    hard-wired 8 bits — a 12/16/24-bit sensor (the most common SPI
    peripheral class) was UNREADABLE. THE LAW: a cs-polarity option
    (low/high — some boards gate through an inverted buffer) and a
    bits option (1..32, Error outside); the word renders at its own
    hex width (X2/X4/X6/X8); the printable-char suffix stays an
    8-bit-word courtesy. The UI panel carries both (the R87 LIN
    pattern), and CopyOptionsIfPresent moves them per instance.
  - THE CPOL SILENCE: the idle clock level was never compared with
    CPOL — a flipped CPOL decoded garbage without a word. THE LAW: a
    WARNING (the new DecoderResult.Warnings channel), never an Error:
    the decode still runs (the 8.2 fuzz battery's zero-error law
    holds untouched) and the mismatch is NAMED with both levels and
    the fix. The check fires only where the capture PROVABLY idles —
    CS deselected at that end; with no CS mapped, BOTH ends must
    mismatch (a capture that starts or ends inside a burst cannot
    prove idle and stays silent). The decode-all summary surfaces
    warnings with a (!) marker.
  - The ROW-ORDER sub-finding: DEAD on the tree — R81 gave every row
    its own lane and R103's index tiebreak made the table merge
    stably time-ordered.
* S17b2-03 THE ⌈spb⌉ PULL (FD): Feed.Pull consumed exactly ⌈spb⌉
  samples per bit, so a run of L samples yielded floor-ish pulls —
  at 5 Mbit/s on 12 MS/s (spb 2.4) a 12-sample run, FIVE bits, was
  pulled FOUR times and the frame desynced. THE LAW: the SEGMENT
  BUDGET — a (run, rate) segment holds round(len/spb) bits (>= 1: a
  requested bit is answered); each pull steps ~⌈spb⌉ samples, so a
  RATE SWITCH mid-run ends the segment and leaves the remainder for
  the new rate (the doc'd 8-sample BRS + 2-sample ESI shape stays
  byte-exact); when the budget is spent the sub-bit residue is
  skipped to the run end. At integer spb every cleanly tiled run (a
  multiple of spb — the shape of every shipped fixture) is
  pull-for-pull the old count; off-tile lengths land on round(L/spb),
  the clock estimate — the old tail-tolerance counted STALE samples
  after a quantization-lagged edge as bits: the overcount twin of
  this undercount (the mirror proved round(L/spb) exact for every
  run of a physically tiled stream at spb > 2: a run's quantization
  error is at most 1 sample = 1/spb bits < half a bit).
* S17b2-05 THE RTU GAP AT SPEED (Modbus): the frame gap was always
  3.5 x 11 x fs/baud. The spec fixes t3.5 = 1.75 ms above 19200 baud
  — the char-time gap shrank with baud (334 us at 115200) and the
  COMMON 334-750 us inter-byte pause of a fast microcontroller
  SHARDED one frame (and the CRC then honestly failed). THE LAW: baud
  > 19200 -> the fixed 1.75 ms (the boundary is STRICT: at 19200
  exactly the classic rule keeps holding); the classic boundary is
  pinned at 9600 baud now (385 samples at 96 kS/s — the same fixture
  shape), the 1.75 ms boundary at 100 kbaud/1 MS/s (1750 splits,
  1749 stays).

Mirror-first: mirror_r104_decoder_timing.py, 12 laws (the CS-abort
conviction with the old walk's garbage row 0x4B, the gated-byte
no-regression, the 16-bit active-high + 24-bit options, the CPOL
warning + the no-CS no-false-alarm shape, his 5 Mbit/s example, the
integer no-regression sweep, the fractional tiler sweep (400 random
streams x 4 rates), the mid-run phase switch, the stale tail, the
RTU boundaries, the strict 19200 edge). Console cards: five SPI (the
abort, 16-bit active-high, 24-bit width, the option Errors, the CPOL
warning), one FD (the golden frame round-trips at 5 Mbit/s on
12 MS/s on the fractional tiler), one new Modbus card (the 1750
boundary at 100 kbaud) + the classic pin re-based at 9600. Negatives
4/4 RED (the abort back, the 8-bit word back, the ceil take back,
the char-time gap back) + the honest control GREEN. Battery 370/370.

Firmware untouched. Stamp R282.205 / 0.1.205.


## PART R105 — the I2C/UART decode-surface pair

Wave 3 of the open-36: S17b-04, all four sub-findings adjudicated
live on the tree.

* THE INVISIBLE CONDITIONS: I2cBytes has extracted START/RESTART/STOP
  items since R177 (SMBus groups its transactions on them) but
  I2cDecoder SKIPPED them — the table was a flat byte list with no
  transaction structure. THE LAW: every condition renders as its own
  row (kinds i2c-start/i2c-restart/i2c-stop, a 1-sample span at the
  condition sample, an annotation on the SDA lane). The BYTE stream
  is untouched: condition rows carry NO i2c stream — their own kinds
  are their event sources — so the matcher's "i2c" run and the
  address trigger (which filters kind i2c-addr) see nothing new.
* THE EDGE RACE (the deeper half of his "< 4 samples per SCL period"):
  SDA was read ON the SCL-rise sample (zero setup margin), and a data
  change settling one sample after the rise fired a FAKE STOP/START
  that KILLED the whole transaction. THE LAW (the pair):
  (a) THE PAUSE MARGIN — a condition fires only when the clock is
  paused somewhere around the change: SCL high across the transition
  sample AND (two samples before OR two samples after). A racing
  change sits inside a high phase that ENDS within two samples; a
  paused clock does not; and a real minimal STOP (1 sample per level:
  the ACK's single high sample plus the stop region) carries its
  pause AFTER the change — the shipped 1-sample-per-level golden
  fixture survives through its after-arm.
  (b) THE CENTRE SAMPLE — the bit is the SDA level HELD through the
  SCL-high phase, read at the phase's centre (the UartBytes house
  style; the maximum margin from both the rise and the fall).
  Clean captures are byte-identical (every shipped fixture).
* THE SINGLE SAMPLE: UART read one sample per bit — a glitch AT the
  centre read as data. THE LAW: a THREE-SAMPLE majority at
  +-floor(spb/4) around the centre (the centre wins a tie — it is the
  bit's canonical position; a voter outside the capture is skipped);
  at spb < 4 the voters collapse onto the centre (d = 0 — the old
  shape; no room to vote). The start-bit glitch check keeps its
  single sample (the scan heuristic).
* THE BREAK CONFUSION: a held-low frame (start 0, all data 0, the
  parity bit 0 when present, the stop low) is the sender's deliberate
  out-of-band BREAK; the decoder reported it as "0x00 — framing
  error". THE LAW: BREAK is named BREAK (row + annotation); a GENUINE
  framing error keeps its text (nonzero data, or parity 1 with the
  low stop). RTU framing still excludes stop-low bytes — a BREAK is
  not a Modbus byte.

Mirror-first: mirror_r105_i2c_uart_surface.py, 11 laws (the
conditions conviction, the stream untouched, the RESTART name, the
edge race with the old walk's killed transaction, the clean-capture
no-regression, the glitch vote, the no-room-to-vote collapse, the
BREAK verdicts including the parity shape). Console cards: the trued
I2c quartet now pins START/STOP rows and the R103 card counts 9
events / 3 sources; the RESTART card names the RESTART; new cards —
the majority vote (a glitch at a bit centre), the BREAK verdict, the
edge race (bit 4 of 0x0F settling after the rise). Negatives 4/4 RED
(the conditions skip back, the pause margin back, the vote back, the
BREAK back) + the honest control GREEN. Battery 371/371.

Firmware untouched. Stamp R282.206 / 0.1.206.


## PART R106 — the LA acquisition/session/perf cluster

Wave 4 of the open-36 (S17b3-02 + S17b3-03 + S17b4-03 + S17b4-04 +
the S17b5-03 dismissal). Four live findings, one structural, one
dead.

* S17b3-02 THE LOOP HOTSPOTS (all live):
  - LogicTrigger.Find called capture.Level per SAMPLE per LANE (two
    range/index checks each; N x lanes at the 50M x 16 scale). THE
    LAW: the qualifiers fold into four bitmasks ONCE — one word read
    per sample: high (w & mustOne) == mustOne; low (w & mustZero) ==
    0; rising (~prev & w & rise) == rise; falling (prev & ~w & fall)
    == fall. First-match semantics identical (the mirror's
    2000-case equivalence, including the edge-qualifier start bump).
  - SnapToEdge scanned every edge linearly while Indices is sorted
    (O(E) per marker move). THE LAW: the binary search with the TIE
    law kept — an equidistant pair keeps the SMALLER index (the old
    strict-< first-wins); the ends clamp to the first/last edge.
  - TriggeredWordAcquisition ran two Queue<uint> rings (an
    Enqueue/Dequeue pair per word). THE LAW: circular arrays
    (head/count), zero steady-state allocation, the drain in ORDER —
    the queue semantics exactly (the mirror's every-(pre, post,
    chunk) equivalence; the shipped chunk-invariance and honest-tail
    cards pin it).
* S17b3-03 THE CONCRETE SOURCE: Capture took the CONCRETE
  DigitalBusGenerator — no hardware word stream could ever land on
  the acquisition. THE LAW: the IWordSource interface (the Generate
  contract); DigitalBusGenerator implements it; a canned list drives
  the same acquisition in the self-test. The hardware-input half is
  open-list item 5 (held for the hardware epoch); the empty-chunk
  break was adjudicated CORRECT in R97 (a finite source's honest
  end).
* S17b4-03 THE HALF SESSION: CollectSessionConfig wrote only the
  SELECTED instance's pins + the global combo indices; the
  multi-instance stack and the per-instance options (LIN, CAN FD,
  NEC, DMX, SMBus, I2S, Manchester, cs-polarity, bits) were never
  saved — while the load message said "the decoder setup restored".
  THE LAW: the whole stack serialises as FLAT scalar keys
  (instance.<i>.decoder / .pin.<role> / .opt.<key> + instance.count +
  instance.selected) — the proven opaque-scalar contract, no nested
  types; the legacy top-level keys stay (an older build still reads
  the selected instance); a session without instance.* keys (an OLD
  session) loads exactly as before. DecoderConfig exposes read-only
  PinMap/Options views for the writer. A decoder index outside
  today's catalogue is skipped honestly; the selection clamps.
* S17b4-04 THE DISCARDED PRE-TRIGGER + THE MARKER COST: the trigger
  sliced FROM the match — zero pre-trigger samples kept
  (TriggeredWordAcquisition had a pre-trigger the UI never used).
  THE LAW: a pre-trigger box; the window starts at max(0, trigger -
  pre) and the readout names the in-window index and the kept pre
  count. And the marker readout recomputed Edges() on EVERY marker
  move (O(N) per mouse move, then the old linear snap added O(E)) —
  THE LAW: the per-(capture, lane) edge cache, invalidated at every
  capture change; a marker move costs O(log E). (The Task.Run /
  Statistics / RefreshMeasureCard concerns are P3-now /
  P2-at-hardware-depth by his own text — held for the hardware
  epoch; the artificial sources are open-list item 5.)
* S17b5-03 THE HOVER REBUILD: DEAD on the tree — OnChartHover,
  _hoverCanvas and _laneEdges no longer exist (the R85/R271
  rewrites replaced the hover machinery); the surviving hotspot of
  that family was the marker path, fixed here. CLOSED ON TREE.

Mirror-first: mirror_r106_la_acquisition.py, 11 laws (the 3000-case
binary-snap equivalence with the tie law, the known pins, the
2000-case mask-walk equivalence, the ring/queue equivalence across
seven (pre, post, chunk) mixes, the chunk invariance, the honest
tail, the abstract source, the session stack round-trip + the old
session + the honest clamp, the pre-trigger slice). Console cards:
the 40-edge binary-snap sweep, the mask walk (three patterns + a
never-falling lane), the canned-source acquisition. Negatives 4/4
RED (the linear snap back, the per-lane walk back, the concrete
source back, the half session back) + the honest control GREEN.
Battery 372/372.

Firmware untouched. Stamp R282.207 / 0.1.207.

## PART R107 — the math/DSP cluster (wave 5 of the open-36)

Five findings adjudicated live, all five REAL (the report's numbers
verified against the tree; one sub-finding held as a perf epoch):

* S17c-01 THE BILLION-OP PLANNER: SelectPoints called Solve once
  per N (the sweep walks the whole table, up to 65535) and every
  Solve rescanned d0+-2 with TryFactor16 — each scan ~46k
  iterations, so a low target sat behind ~1e9 operations before the
  first line drew. THE LAW (the pair, both halves required): (1)
  THE EARLY EXACT — the scan's own priority already makes the
  first exact plan final (pass 0 ascending finds the smallest-N
  exact, pass 1 descending the largest-N), so the plan loop breaks
  at the first exact hit — the 10 Hz fixture returns N=64,
  PSC=599, ARR=624, d=375000 exactly as before, just without the
  remaining sweep; (2) THE FACTOR CACHE — TryFactor16 is pure, so
  one Dictionary<int, int[]> spans the whole N-sweep (SolveCore
  takes the cache; the public Solve shape is bit-identical). The
  mirror's d(N) = C/N model shows the repeats cluster in the
  large-N tail (the worst region: 60733 repeats out of 61439
  sweep steps at one fixture) — the cache kills exactly the tail.
* S17c-03 THE TWO LSBs: Quantize12 reported lsb = span/4096 while
  the codes and the back-map run on the real step span/4095 — a
  0.024% lie told beside its own code table. THE LAW: the reported
  LSB is the ACTUAL code step, span/4095; codes, back-map and the
  worst-error bound untouched (the console card's golden trued
  with it).
* S17c-04 THE EVALUATOR TRIO, all three live: (1) the recursion
  had no depth cap — a thousands-deep '(' (or '-'!) nesting bomb
  overflowed the stack straight through TryEvaluate. THE LAW: the
  cap is 64 frames counted in BOTH parser frames (ParseAtom AND
  ParseUnary — the minus chain never reaches ParseAtom), a plain
  FormatException with "deeper than 64" in the text; an honest
  40-deep formula parses. (2) CallNode.Evaluate allocated a fresh
  double[args] per call — at math-channel rates ~3M allocations/s.
  THE LAW: one reusable _values buffer per call node (single-
  threaded evaluator, documented). (3) Math.Sign(NaN) throws
  ArithmeticException — straight through TryEvaluate's
  FormatException-only catch, killing the math channel. THE LAW:
  sign(NaN) propagates NaN, no throw; sign(-3)+sign(2)+sign(0)
  still 0; TryEvaluate returns true (the channel-level
  finite-hold law handles NaN its own way).
* S17c2-03 THE DC GLUE: CrossCorrelation normalised by the TOTAL
  energies — a DC offset glued the peak to lag 0 (two UNRELATED
  +10-offset signals read as a ~0.997 'match'). THE LAW: subtract
  each mean before BOTH the correlation sum and BOTH energies —
  the Pearson shape per lag; the delayed-copy card's value now
  equals the fixture's own Pearson formula (the lag was always the
  invariant); autocorrelation unchanged in kind (r[0] = 1 exact,
  even symmetry). The FFT-rewrite half of the finding is a perf
  item — held for the perf epoch.
* S17c2-04 THE PERIODIC WINDOW: FirDesign multiplied the sinc
  kernel by the PERIODIC window form (2*pi*k/N — the spectral-
  analysis convention), so h[k] != h[N-1-k] and the group delay
  drifted (5.24 samples at 11 taps, not 5.00). THE LAW:
  WindowFunctions.SymmetricValue — the same cos series at
  2*pi*k/(N-1), the textbook linear-phase form — rides the kernel;
  odd-tap designs come out exactly symmetric (11/21/101 taps: max
  asymmetry < 1e-12) and the delay is exactly (taps-1)/2 = 5.000.
  The console card's old asymmetry numbers (4.1e-2 / 1.2e-2 /
  5.4e-4) are the periodic form's own — the card now trues them.

Mirror-first: mirror_r107_math_dsp.py, 12 laws (the early-exact
pair — both halves, the sweep-order laws, the large-N tail census;
the LSB vs the codes/back-map; the depth cap in both bomb shapes;
the per-node buffer; the NaN sign trio; the DC-glue contrast with
independent noises + the aligned delayed pair + the autocorrelation
identity; the Pearson value of the delayed copy; the FIR symmetry
at three tap counts + the exact group delay; the periodic-window
numbers as the honest before-witness; the textbook SymmetricValue
series). Console cards: the LSB card trued (span/4095), the C1
delayed-copy card trued to the Pearson expectation, +4 new (the DC
glue, the symmetric window 11/21/101, the depth cap '(' bomb, the
NaN sign). Negatives 5/5 RED (the LSB back, the sign throw back,
the periodic window back, the raw cross-term back, the cap back to
ParseAtom-only) + the honest control GREEN. Battery 373/373.

Firmware untouched. Stamp R282.208 / 0.1.208.

## PART R108 — the honest deep view + the honest Script Lab (wave 6 of the open-36)

Two findings adjudicated, both live (the report's claims verified
against the tree; every sub-claim real):

* S17a-04 THE LAZY PATH'S TWO LIES: (a) LoadDecimated SUBSAMPLED —
  one sample per bucket at the bucket START, so a spike between
  strided samples was INVISIBLE in the deep file view, and the
  big-file reference built from it (the Ref × channel) was aliased
  DATA — a mask/trigger compare against live could never see the
  spike; (b) the lazy readers never verified the payload checksum
  (documented structural-only) — and the old strided reader even
  IGNORED ReadFill's return: a short read silently served zeros as
  data. THE LAW (the pair, honest at both tiers): THE ENVELOPE —
  the truth reader, one SEQUENTIAL pass over the claimed payload
  (no per-point seeks, the payload never fully in RAM): values[i]
  is bucket i's EXTREME sample (largest |value|; ties keep the
  FIRST occurrence — deterministic; a later NaN never replaces the
  running extreme; a NaN-first bucket reports NaN honestly) and
  indices[i] is its TRUE sample index; the same pass hashes the
  bytes it reads, so the payload checksum verifies FOR FREE — a
  mismatch is the same Corrupt as Load's, a torn read Corrupts
  (never silent zeros), and the live tail beyond the claim is
  never read (the R21 law rides). THE PLACEHOLDER — the old
  strided shape renamed LoadDecimatedStrided, documented ALIASING
  and UNVERIFIED: the R22 law stands (the UI thread never walks
  the payload). THE HONEST DEEP VIEW — the placeholder renders
  instantly; the envelope runs as a background job and lands
  through the generation gate (a stale delivery drops); the landed
  view draws at TRUE X positions and the measurements re-add on
  the envelope (Vpp honest); the envelope is cached per (path,
  maxPoints) so re-renders serve the truth instantly; a checksum
  failure keeps the placeholder with the honest note (cached too —
  a damaged file is never re-walked per re-render). THE HONEST
  REFERENCE — the big-file reference is the envelope (spike-true
  values at bucket granularity, fs/stride), read off the UI thread
  (the R75 doctrine) behind a generation gate of its own.
* S17a2-08 THE SCRIPT LAB'S TWO SILENCE (live on net472 — the
  CodeDom engine is feature-flagged off on the net10 pilot, the
  B38 law): (a) stop is COOPERATIVE-ONLY — a pure CPU loop that
  never calls the api can never be stopped, and the UI never said
  so; (b) every run compiles a fresh assembly the in-box compiler
  can NEVER unload (a Framework platform fact), and nothing
  counted them. THE LAW: THE STOP'S TRUE POWER — the Stop button
  names its contract ("the script stops at its next app.* call"),
  and a 2 s watchdog (no api checkpoint since the stop) appends
  the honest note ONCE: a pure CPU loop cannot be interrupted
  in-process — the app's exit is the hard stop (a cooperative
  script is cancelled at its very next api call by the R178 guard
  and never reaches the note). THE CLOSE WARNING — closing while
  running names what stays alive (the script keeps running and
  keeps driving the instrument; its output is lost) and asks. THE
  ASSEMBLY LEDGER — ScriptHost.RunCount (Interlocked; ticks only
  on successful compiles — a compile error creates no assembly)
  and the window reports it with the platform truth after every
  run: each compiled assembly lives until the app exits.

Mirror-first: mirror_r108_deepview_scriptlab.py, 15 laws (the
envelope math on the self-test's own 1..10 fixture, the spike law,
the tie law, the NaN law, the short-bucket/identity shapes, the
free checksum + the live tail, the checksum wall vs the documented
placeholder, the torn read, the generation gate + the identity
cache, the honest failure, the honest reference, the stop's true
power, the cooperative script, the close warning, the assembly
ledger). Console cards: the two decimation cards trued to the
envelope + three new (the spike the old view could not see, the
checksum wall, the assembly ledger — the ScriptHost family runs on
the net472 build only, the B38 flag). Negatives 5/5 RED (the
extreme law back to bucket-first, the checksum back to unchecked,
the background pass back to nothing, the ledger tick back to
silent, the watchdog note back to silent) + the honest control
GREEN. Battery 374/374.

Firmware untouched. Stamp R282.209 / 0.1.209.

## PART R109 — the UI fault gate + the headless helper + the bounded marshal (wave 7 of the open-36)

Four findings adjudicated; three implemented, one closed on tree by
its own numbers:

* S17d-03 THE MODAL STORM: OnDispatcherUnhandledException showed a
  MODAL MessageBox for EVERY unhandled exception. A fault that fires
  per timer tick / render pass (the classic storm) turned the app
  into a modal box machine: dismiss one box, the next was already
  up — the UI never recovered even though e.Handled = true kept the
  app alive the whole time. THE LAW: THE FAULT GATE — a fault's
  FAMILY is its type + message; the modal is earned at most ONCE per
  family per session, and at most ONE modal per 5-second window
  whatever the family; every suppressed fault is still LOGGED (the
  log keeps them all) and counted, and the non-modal notice (the
  MainWindow config-notice surface — no new chrome) carries the
  count. The gate changes the PRESENTATION only: e.Handled stays
  true, the app keeps running either way. The terminating-domain
  box and the startup-failure box stay modal by their own natures
  (each fires once and ends the app's story).
* S17d-04 THE WHOLE-APP ELEVATION: LaunchElevatedRuleAdd relaunched
  THE ENTIRE APPLICATION elevated — a full WPF Application (config
  load, watchdogs, the splash) spun up for one COM call — and the
  helper branch still showed the R282i-era modal boxes (dialogs a
  headless child has no right to show). THE LAW: THE HEADLESS CHILD
  — the helper is FirewallHelper.Run, UI-less on BOTH build targets
  (no dialogs, no window; the UAC prompt was Windows' own, back at
  the launch): parse, scope, add, log one honest line to the app's
  log dir (best-effort — the exit code is the verdict), and exit
  with a CODE the caller can read: 0 the rule was added, 2 bad
  port, 3 the board's address missing/invalid (an any-host rule is
  REFUSED — the R86 law rides), 4 the COM call failed. The
  scoped-rule law is unchanged (ApplicationName + RemoteAddresses +
  the refusal); the two R86 check pins moved to their new home.
* S17d2-02 THE UNBOUNDED MARSHAL: ExecuteScpiOnOwner called
  Dispatcher.Invoke — SYNCHRONOUS, no deadline. A remote SCPI
  client that connected while the UI was busy (a modal, a long
  render) held its TCP thread on the UI thread's schedule forever;
  a stuck UI meant a stuck socket family. THE LAW: THE HONEST TIME
  BOUND — InvokeAsync + a 2 s Wait: a free UI executes the command
  (the engine-binding law — the scope follows the active window,
  the first command materialises the instrument — intact), a busy
  UI returns null at the bound (the wire's own silence, never a
  hung socket), the connection STAYS and the next command runs fine
  (the abandoned marshal is just abandoned — no poisoned state),
  and the timeout lands in the log by name.
* S17d2-03 THE SERIAL THREAD (VERDICT — closed on tree): the
  finding's own claim — disconnect stalls the UI thread up to 2 s —
  is DEAD on the tree: R255-b/GPT-F06 moved the ENTIRE device
  teardown (Stop, the wire accounting, Close, Dispose) onto a
  background chain ("every piece of this used to run inline on the
  UI thread at Stop — the freeze storm's opener"), and a cable
  pulled mid-run rides the pump's Error event through BeginInvoke.
  The OPEN page (Open/caps/Configure/Start on the UI thread) is a
  failure-path stall only: a healthy bench answers in milliseconds;
  a SILENT board costs STOP 150 ms + the tolerated SET_NET 500 ms +
  PING 2x500 ms = 1650 ms before the honest checklist throw —
  bounded, named, and followed immediately by the actionable
  checklist. The async-start refactor is a DESIGN HOLD: the start's
  busy gates are UI-thread-only by their own documented law, and a
  blind threading refactor of the 300-line start path without a
  compiler is exactly the R57 compile-shadow disease.

Mirror-first: mirror_r109_ui_fault_gate.py, 14 laws (the gate's
first contact, once-per-family, the 16-fault distinct-family storm,
the new earner after the cooldown, the honest meter + the unchanged
recovery; the child's bad port / any-host refusal / scoped success
/ honest failure / UI-less law; the free-UI execution, the 2 s
bound, the no-poisoned-state follow-up; the serial-thread verdict
with the 1650 ms math). No console cards (App layer — the standing
law; the bench items below cover it). Negatives 3/3 RED (the gate
back to always-modal, the helper back to boxes, the marshal back
to no deadline) + the honest control GREEN. Battery 375/375.

Firmware untouched. Stamp R282.210 / 0.1.210.

## PART R110 — the S2 trio: the re-armed Reset, the PEC verdict, the faithful replay (wave 8 of the open-36)

Three findings adjudicated — two implemented, one closed by protocol:

* S2-06 THE STALE EXPECTATION: DeviceStreamSource.Reset discarded
  the pending data and the R282ac ledgers but KEPT _nextIndex /
  _sawIndex — the tap's expectation of the next FirstSampleIndex. A
  device that restarted its stream from index 0 after a Reset (a
  replay re-run on the same source, a board reset mid-session) hit
  the duplicate law ('first < _nextIndex') for EVERY frame: the
  whole stream was skipped as retransmits — silent death, counted
  but never shown. THE LAW: a Reset re-arms the expectation with
  the data it discards (_sawIndex = false, _nextIndex = 0) — the
  next frame arms at ITS OWN truth; the honesty counters stay (a
  reset never launders losses — R282ac); the MID-STREAM backward
  index without a Reset stays a duplicate-skip (the R88 retransmit
  contract, unchanged) and a forward jump stays a counted gap.
* S2-07 THE PEC VERDICT (closed by protocol): the SMBus PEC is
  CRC-8 with polynomial x^8+x^2+x+1 (0x07), init 0 — the
  SPECIFICATION'S OWN packet error check (SMBus 1.1+), not our
  choice of strength. The audit's 'CRC-8 over a 254-byte payload'
  concern is the spec's own risk envelope: an undetected-error
  probability of ~2^-8 per protected message was the protocol's
  trade for its block sizes; replacing it with a stronger hash
  REJECTS valid devices' messages (an interop break) and accepts
  nothing the spec promises. Our SmbusDecoder.Crc8 implements the
  spec exactly (the check value over the ASCII of "123456789" is
  0xF4) — the decoder's job is the spec's law, verbatim.
* S2-08 THE FAITHFUL REPLAY: FileBackend's replay thread pushed
  frames as fast as the CPU allowed into the tap's bounded ring
  (256k samples) — a consumer slower than the replay (a render, an
  analysis) got OverflowDroppedSamples while the file's own header
  promised "replay is faithful, never resampled". THE LAW: THE
  PACED REPLAY — the backend carries a consumer-owned WaitForRoom
  delegate (volatile, set by whoever wires the tap), checked
  between frames in a 5 ms sleep loop: when the consumer's buffer
  is above ITS high-water mark the replay WAITS instead of
  overflowing. No lock is held in the wait (Stop's Join can never
  deadlock), the loop re-checks the stop flag every slice (stop
  stays prompt), a null delegate keeps the old unpaced shape for
  eagerly-draining test consumers, and the completion fires only
  when every sample landed.

Mirror-first: mirror_r110_s2_trio.py, 8 laws (the stale-expectation
disease reproduced, the re-arm law, the unchanged mid-stream
contracts, the PEC series + its check value, the spec's strength
envelope, the unpaced witness, the paced law with a live
producer/consumer pair, stop-responsiveness). Console cards: the
re-armed Reset (a replay re-run from index 0 after tap.Reset
streams clean — the old shape killed every frame as a 'retransmit')
and the faithful replay (a 200-capacity tap against 60-sample
frames: paced = 0 dropped / 200 delivered, where the unpaced shape
dropped 40). Negatives 3/3 RED (the re-arm back to stale, the paced
wait back to nothing, the PEC series off-spec) + the honest control
GREEN. Battery 376/376.

Firmware untouched. Stamp R282.211 / 0.1.211.

## PART R111 — the S17d3 cluster: the wire's true tongue, the bounded pipe, the config verdict (wave 9 of the open-36)

Three findings adjudicated — two implemented, one closed on tree:

* S17d3-01 THE WIRE'S TWO COSTS: (a) SequenceWire encoded and
  decoded ASCII — a payload character above 127 became 0x3F ('?')
  ON THE WIRE (the device received a DIFFERENT command than the
  YAML said, and nothing refused), and an RX byte >= 128 decoded
  to '?' (a UTF-8 or binary response could never match its own
  expect pattern); (b) every 25 ms poll re-snapshotted the WHOLE
  terminal buffer and re-decoded every RX chunk since the send —
  O(history) decode work and allocations per poll, forever. THE
  LAW (the pair): THE TRUE TONGUE — Latin-1 (ISO-8859-1, page
  28591): every byte 0..255 maps to exactly one char and back, the
  lossless byte-preserving mapping a serial terminal actually
  shows; a TX character above 255 is the HONEST REFUSAL (the wire
  is byte-wide; the payload names its own poison — never a silent
  best-fit). DECODE ONCE — the version-cursored wait:
  TerminalBuffer stamps every chunk with a monotonic Version and
  grows a SnapshotAfterVersion cursor; the wire keeps its
  accumulated text and its cursor, each poll fetches ONLY the new
  chunks (decode work proportional to the NEW bytes), and the
  pattern match runs over the accumulated whole (a seam spanning
  two chunks still matches).
* S17d3-02 THE UNBOUNDED PIPE: XmodemWire's Queue<byte> had no
  bound — a stalled reader under a streaming device grew the queue
  without limit (an OOM waiting to happen; the transfer would have
  died with the process). THE LAW: THE BOUNDED PIPE — 64 KiB
  (≈500 XMODEM packets of headroom); overflow drops the OLDEST
  bytes and COUNTS them (DroppedBytes, the honest meter — the
  reader is stalled; the newest window is what it will actually
  reach); the protocol's own per-packet checksum catches the drop
  (CRC fails -> NAK -> retransmit) — the transfer self-heals, the
  process never dies.
* S17d3-03 THE CONFIG VERDICT (closed on tree): the audit's
  'details' row does not survive the tree. ConfigStore.Load is a
  LADDER — primary, then the .bak (FromBackup = true, named in the
  user's notice: 'Settings were restored from the automatic
  backup'), then defaults; and the Replace-unsupported fallback
  writes the .bak FIRST (Copy before Delete), so every crash
  window in the fallback leaves the good old config exactly where
  the ladder picks it up; the atomic primary (File.Replace) has no
  window at all. The ScopeDiag half is healthy too (the bounded
  diagnostics ring with its own census sites). CLOSED ON TREE with
  the witnesses.

Mirror-first: mirror_r111_wire_pipe_config.py, 10 laws (the silent
'?' reproduced, the Latin-1 round-trip, the honest refusal, decode
once — 12 chunk decodes against 3 on the same history, the seam
law, the bounded pipe, the self-heal, the ladder over the crash
window, the corrupt main, the honest floor). Console cards: the
version cursor (the first sweep arms the high-water mark; an armed
cursor returns nothing until new chunks land, then exactly the new
ones in order — byte chunk + text chunk, versions strictly
growing). The wire and the pipe are App-layer — the standing law
(no headless cards; the mirror and the bench items carry them).
Negatives 3/3 RED (the tongue back to ASCII, the bound back to
unbounded, the cursor back to full snapshots) + the honest control
GREEN. Battery 377/377.

Firmware untouched. Stamp R282.212 / 0.1.212.

## PART R112 — the last three of the open-36: the seam, the budget's verdict, the autoset idea's verdict (wave 10)

Three findings adjudicated — one implemented, two closed with their
witnesses:

* S4-03 THE SEAM AT THE DEPTH KNOB: OnMemoryChanged copied the
  current rings' tails ON THE UI THREAD at the click moment and
  published pre-filled fresh rings; the worker adopted them at its
  next tick head. A drain tick already in flight appended its
  samples to the OLD ring AFTER the UI's copy — and the old ring
  was dropped at the adoption: a SILENT SEAM in the deep history
  (DeepMeasure and the export miss up to a tick's worth of samples,
  ~16 ms, on every depth change). THE LAW: THE WORKER CARRIES THE
  TAIL — the rolling branch publishes EMPTY fresh rings (capacity
  only); the drain's adoption, at its tick head — the one point
  where no append is in flight, because this very tick appends only
  AFTER the head and ticks are serialized on the worker — copies
  the tail from the old ring into the fresh one itself. The carry
  is complete by construction (everything every previous tick
  appended is in the old ring at the head). The stopped-drain
  branch (idle or triggered — no concurrent appender exists) keeps
  the UI-side carry: the old shape, now the SAFE branch.
* S7-05 THE BUDGET'S VERDICT (closed bench-decided): the report's
  own text — «the safe cap must be set by experiment 6b, not a
  guess». The experiment path EXISTS on the tree since GPT-F13:
  the OCSFFT_CHART_SINK=budget:N arm caps EVERY chart Append at
  the boundary, POINT-honest (a cap below the envelope's 4-point
  floor is REFUSED, and so is garbage — a typo never silently
  becomes a cap), with the unit migration documented (the pre-F13
  arm counted buckets: its budget:4096 is this arm's budget:8192).
  The DEFAULT is the B4 law's own bound (16384 points = 8192
  min/max buckets, >= 4 pairs per pixel at any width <= 2048). The
  NUMBER is the bench's to pick — ser/dmax at budget:4096/8192/
  16384 on his machine; the recipe rides TEST_QUEUE R112. The row
  closes bench-decided, the knob the witness, the default
  untouched until his bench speaks.
* S8-08 THE AUTOSET IDEA'S VERDICT (closed superseded): the
  auditor's idea — Autoset should also fix the timebase and the
  trigger level — predates and directly contradicts the user's OWN
  later standing order, the R282y law: «نمیخوام اسکیل بندی و
  پوزیشن ایکس و وای رو [تغییر بده] … چنل دو من دی سی بود و روی
  محور مینیمم صفر باید قرار بگیره» — Auto-set NEVER touches a
  useful trace's scale or position, and the X axis is exactly what
  the order forbids. The R282aa v3 shape stays: rescue-only
  vertical (an invisible trace gets the position-first rescue, the
  scale only when nothing fits; a visible-but-thin trace is
  rescaled at its own midline; an honest DC at its true place is
  never touched). A horizontal autoset is a NEW feature round if
  the owner ever asks — his call, not the auditor's.

Mirror-first: mirror_r112_last_three.py, 10 laws (the disease
reproduced, the worker-carry law across a multi-tick window, the
capacity clamp, the stopped branch, the zero-seam invariant; the
knob + its floor + the bench-decided verdict; the owner's order +
the shape that stays). App-layer round — no console cards (the
standing law; the bench items below carry the rest). Negatives 3/3
RED (the UI copy back in the rolling branch — the seam disease,
the adoption carry gone, the stopped-branch carry gone) + the
honest control GREEN. Battery 378/378.

Firmware untouched. Stamp R282.213 / 0.1.213.

## PART R113 — the compile round: his build caught what 377 green checks blessed (the R98 lesson, third time)

His first build since R100 stopped Core with 13 CS0103 errors — two
diseases, both mine, both invisible to a battery that greps shapes
while the compiler owns scopes:

* DacClock.SolveCore (R107, `plan` x12): the R107 split carried the
  old Solve's plan ASSIGNMENTS into the new core but lost the
  CONSTRUCTION on the way — twelve uses of a name that was never
  born. And a deeper hole hid under it: a blind `new` would have
  compiled while leaving the identity fields (TimclkHz/TargetHz/
  LoopLength/Cycles) at their defaults and dropping the refused
  base — SelectPoints' sweep would read Path==null plans. THE LAW:
  the callee builds its own plan, WHOLE — construction, the
  `Path="refused"` base, and the identity fields, so every caller
  (Solve's public face, SelectPoints' sweep) sees the same face the
  old single body always gave.
* CaptureFile (R108, `hash` at the verdict line): the envelope
  reader declared its FNV hash INSIDE the using block and verified
  it AFTER the stream closed — the name died with the block. THE
  LAW: a declaration must OUTLIVE every reader — the hash is
  hoisted above the using (the checksum verdict keeps its place,
  after the close, reading the accumulated state).

THE SEAM AUDIT (his build stops at Core — the App layer is
unverified until his next run): the eight App-layer .cs files
changed since his last verified build (R100) were walked
symbol-by-symbol to their definitions — the six App->Core
signature families (the wire's version cursor, the envelope's two
readers, the script ledger, the firewall child, the log path) all
match; the three new XAML control names are present and the
document well-formed; all 38 changed .cs files machine-parse clean
(the one flag was the grammar's own blind spot — `partial` is a
contextual keyword the real compiler accepts). The seam is now
PINNED in check #379: a future signature change on either side
breaks the battery, not his build.

Mirror-first: mirror_r113_compile_round.py, 8 laws (the
construction, the identity law, the blind-new trap, the scope
disease reproduced in Python's own flesh — NameError is CS0103 in
a second grammar; the first cut used `hash` and Python silently
resolved it to its own builtin — the mirror trued itself; the
hoist law, the seam registry, the parse sweep, the confession).
Negatives 3/3 RED (the whole head gone; the blind new; the hash
back inside the using) + the honest control GREEN. Battery 379/379.

No new console cards (a compile round moves nothing behavioural —
the bench meters stand at 3233 with the DLL). Firmware untouched.
Stamp R282.214 / 0.1.214.

## PART R114 — the honest tag (F-01, his selftest.txt flag): the header names its build again

His flag was one word — the file. The workspace selftest.txt is his
audit-era bench output (3132/0), and its second line is the disease:
`build R270 · 2026-10-02 — the precision round` — the header every
self-test run prints (SelfTest.cs: `_log("build " + BuildInfo.Tag)`)
named an era FORTY-FOUR ROUNDS OLD while `BuildInfo.Id` carried the
truth (R282.171 .. R282.214 all printed R270). A pasted header could
never identify its build — the exact class the tag exists to prevent
(its own file comment: "a screenshot or a pasted self-test header
always identifies the exact build").

THE PARITY LAW: THE TAG'S FIRST TOKEN IS THE ID. The two constants
move together in ONE ship step, pinned by check #380 — a round that
stamps the Id and forgets the Tag (the exact mistake forty-four
rounds made) breaks the BATTERY at its own door, never his bench.
The head carries the round's own date (2026-10-19); the body stays a
short paragraph (the thousand-word wall was the D-3 disease — the
name is the cure); the consumer map stands: the header, the records
(VCD export, the Python notebook, the AppTag provenance, the report
footer) carry the Tag — they are records — and the UI hints carry
the Id (the D-3 law: no .Text wall ever embeds the Tag again).

THE STALE-PIN CONFESSION: the battery itself wore the disease as a
check — the literal "R270" pin in the r255a continuity check could
only survive by going STALE (it stayed green for forty-four rounds
BECAUSE nobody refreshed the tag). Trued: the era pin keeps the
family, the parity law owns the duty, the relic dies.

The shipped tag (this round's own ship step — Id, Tag and the exe
version moved together, green at birth):
`R282.215 · 2026-10-19 — the honest tag round …`.

Mirror-first: mirror_r114_honest_tag.py, 9 laws (the disease, the
parity, the date, the brevity, the future-round trap — Id bumped
without the Tag fires the modelled check, the green-at-birth
parity, the HTML-safety of the decoded value, the consumer map, the
stale-pin confession). Negatives 3/3 RED (the relic tag back; the
Id bumped alone; the date stripped from the head) + the honest
control GREEN. Battery 380/380.

No console cards (a constants round — the bench meters stand at
3232/0 without the DLL, 3233 with). Firmware untouched.
Stamp R282.215 / 0.1.215.

## PART R115 — the bench-verdict round: his first run of the suite (3204/11), all eleven adjudicated

His build ran (R113 green) and he pushed the fresh selftest.txt — the
suite's first execution since R100: **3204 passed / 11 failed**, plus
two sections whose tails died in the cards' own crashes. The R279
lesson, twice over: a census counts call sites, his bench executes
them. Every failing card came from the R102-R107 waves — cards no
sandbox ever ran. The adjudication (every root verified against a
Python port of the engine before a byte of C# moved):

* ENGINE 1 — THE DEPTH CAP (R107's own card, the position-33 tell):
  the evaluator charged TWO frames per nesting level (ParseUnary and
  ParseAtom both incremented) — the honest 64-level cap was really
  32, and the card's 40-deep formula refused at the 33rd paren.
  LAW: one counter, one level — every paren body and every unary
  chain re-enters through ParseUnary exactly once; the atom carries
  no frame of its own.
* ENGINE 2 — THE GOLDEN'S FALSE NACK (his "rows 4 first 'START'",
  the mismatch hidden inside): the R105 centre sampling walked the
  SCL-high phase to its end — but a master that holds SCL high past
  the byte (the STOP setup into idle) leaves the phase running to
  the capture end, and the centre landed in the IDLE level: the ACK
  read NACK for a byte the slave had acknowledged. LAW: THE
  HELD-LEVEL WINDOW — the walk stops where the data stops being
  held (the clock falls or the line changes); the bit is the SDA
  level held from the rise.
* ENGINE 3 — THE MAT DIVERGENCE (the scipy golden): R102's rewrite
  wrote the name element with the PADDED length (8/16) where
  scipy.io.savemat — the oracle the header claims — writes the TRUE
  length (7/11); the bytes diverged under a comment saying
  "unchanged by this round". LAW: the true length — the pad stays
  WriteElement's own; the element total never moves.
* CARDS x6, trued against the ported engine: the mask-walk fixture
  was INVERTED (lane 2's bits inside the "low" window — the engine
  answered -1 honestly); the two-transactions fixture ended with a
  STOP after a NACK with no SDA-low setup — physically impossible,
  no rising edge, and the cascade card then indexed Rows[8] of 8;
  the SPI abort fixture looped m<11 over an 8-entry bit array (the
  UNCAUGHT was the card crashing ITSELF); the i2cbytes regression
  and both packet cards still expected the pre-R105 row counts (the
  conditions render: 4->6, 3->5, 1->3, byte texts unchanged); the
  VCD want-list was written in nanoseconds while the honest export
  writes the NEAREST PICOSECOND — the actuals his bench printed
  (333333, 666667, ...) were the law all along.

Mirror-first: mirror_r115_bench_verdict.py, 13 laws (every disease
reproduced and every law verified, the golden and all six trued
fixtures run through the ported fixed engine — 4 rows both-ACKed, 9
rows, 6/5/3 rows, words 236/92). Negatives 3/3 RED (the second
frame back; the unbounded walk back; the padded name back) + the
honest control GREEN. Battery 381/381.

The meter, honestly: the next bench should pass the 11 and recover
the aborted tails (the cards after the two crashes never ran) — the
true count is his run's to give, not a census. Firmware untouched.
Stamp R282.216 / 0.1.216.

## PART R116 — his second bench (3229/4): the settled segment + the invisible conditions

The next run: 3229 passed / 4 failed — seven of the eleven fixed,
the aborted tails recovered (18 cards), and all four survivors in
the recovered I2C 6.3 tail. The adjudication: two engine laws,
two card trues.

* ENGINE 1 — THE SETTLED SEGMENT (the R105 settle law and the R115
  held law reunified; his edge-race card). R115's held-from-rise
  window fixed the golden's false NACK but read a settling bit at
  its PRE-settle level (0x0F decoded as an '0x03 R' address — bit 4
  never arrived); the mirror also proved the old R105 centre flubs
  BOTH held-clock ACKs (the race card itself had never run). THE
  LAW: the bit is the level of the phase's FINAL constant segment —
  the settled level a receiver latches before the clock falls; when
  the run ends at the CAPTURE END after a change (a master holding
  SCL high through the STOP into idle), the FIRST segment owns the
  bit (the post-STOP idle belongs to no bit). A constant phase
  reads its centre — R105's shape untouched, zero collateral.
* ENGINE 2 — THE MATCHER'S INVISIBLE CONDITIONS (the R103
  whole-stream search, 'whole 0'). ProtocolMatcher reset its run
  at every source change, so the R105 condition events — designed
  to "never touch the byte stream" on their own sources — CHOPPED
  the one byte stream at every transaction boundary. THE LAW: a
  foreign event carrying no byte value neither joins nor breaks a
  byte run (skip); a same-source non-byte still breaks it (the R96
  unknown-content law) and a foreign BYTE still resets it — only
  valueless foreign markers became invisible. The wall stands
  (the R103 zero-baseline card reads identically).
* CARDS x2: RestartTransaction's final STOP was the R115
  impossible STOP a second time (no SDA-low setup after the NACK —
  his 'rows 5'; the canonical setup words added); the
  no-final-STOP card expected the last data at Rows[6] where the
  R105 layout puts the second address (Rows[7] — the timing card
  beside it already proved the layout and passed).

Mirror-first: mirror_r116_settled_segment.py, 9 laws — both engines
ported and run over every fixture (the golden, the race, both
TwoTransactions, the restart broken-vs-fixed = 5-vs-6 rows, the
R103 matcher events whole 0->1 with hits 1, the wall's glue card
0/2 unchanged). The mirror trued itself once (law 1: the old centre
flubs the race's ACK too — observed, recorded). Negatives 3/3 RED
(the settled law collapsed to held; the skip removed; the index
back) + the honest control GREEN. Check #382; the R105 centre pin
and the R115 held pin trued to the unified shape. Battery 382/382.

Firmware untouched. Stamp R282.217 / 0.1.217.
## PART R117 — his first interactive LA bench: one decoder, one window (and the rail learns manners)

THE CASE (his interactive verdicts on the Logic Analyzer): (1) the
decode dock is an overcrowded measurement panel — opening the editor
pushes the decode table out, options sit in one-line strips; he
ordered every decoder its OWN window beside the analyzer. (2) The
detach feature goes. (3) The promised pin naming on the left rail
never existed (hard-coded "D{n}"), and clicking a rail name
reordered the lanes (no drag threshold, 10-20 px slots).

THE WORK: DecoderWindow — one window per instance (keyed by the cfg
object): name + color chip, pins summary, status + measurements
(rows, span, per-pin edge ledger, warnings), its OWN decode table
from the new per-instance LastResult. Add auto-opens it (cascade,
work-area clamped); double-click / the window button re-opens; X
hides (decoding continues — the always-on law); removal and the
owner's close close for real (no hidden orphan holds the app open).
Edit hops to the dock editor; a row click zooms the chart. The dock:
the editor scrolls inside 340 px (it can never eat the results
again), the strips wrap, D-7 completed (LIN/PS2/JTAG were the last
horizontal holdouts). The rail: A CLICK IS NOT A DRAG (6 px
threshold); THE NAME IS HIS (double-click renames; empty restores
D{n}; session lanename.* keys; programmatic restores silent). The
detach left the analyzer (the host survives in scope/FFT pending his
word); the keyboard map stopped advertising it. Mirror-first:
mirror_r117_la_windows.py, 9 laws. Check #383 (the icon law's window
count followed 39 -> 40). Stamp R282.218 / 0.1.218.

## PART R118 — his dual-DAC bench: PHASE IS A COMMAND (the SYNC verb), shared registers written once

THE CASE: (1) phase — every apply starts its OWN timer (TIM7 CH0,
TIM2 CH1) at its own wall instant, so two channels applied seconds
apart sit at delta-t mod period (undefined, unfixable without a
verb). (2) crosstalk — the whole path measured per-channel clean
except ONE shared-register write per apply: DAC1->MCR = 0 (both
channels' MODE bits; the RM allows MODE writes only while the
channel is disabled).

THE WORK: the SYNC verb (tag 0x36, channel-less SET_DAC frame; a new
dac_sync_all port hook): stop both timers, abort + re-arm both DMA
streams at the buffer start with the remembered N, UG-zero both
counters, start the timers back-to-back (skew: one HAL call, named).
Only RUNNING channels restart; the echo's E_SYNCED mask (0x37) is
the device's truth (0 = honest no-op; NULL/refusing ports ST_PARAM;
sync riding config/stop refuses; old firmware refuses the
channel-less frame — new host fails honestly there). MCR write-once.
The 1 Hz diag reports the AWG state instead of "NOT STARTED". Host:
SetDacSync() (mask verified; a mask-less echo refuses with the
reason), BuildSyncPayload, EnfDacEcho.SyncedMask (-1 = pre-R118
echo), the fake twin, wire goldens (frame CRC 0xE584, echo ck
0xE23A), C battery cases (echo 19->22 B), the ARB editor's "Sync
both" button (unequal frequencies share only t=0 — said in the
verdict and tooltip). Mirror-first: mirror_r118_dac_sync.py, 8
laws. Check #384 runs the firmware battery in-sandbox (167/167
host + 115/115 port-stub, ASan sides). Stamp R282.219 / 0.1.219.
Needs the firmware reflash; an older flash refuses honestly.

## PART R119 — his XFER question: by design; the real gap was honesty (the persistent queued badge)

HIS QUESTION: mid-run, XFER/K changes apply only on the next Run —
bug or deliberate? VERDICT: deliberate, traced through three layers:
the firmware refuses SET_ACQ_CONFIG while streaming (ST_ORDER — a
session is one homogeneous sample grid; switching the wire family
mid-stream would splice two grids with no boundary marker), and the
client refuses Configure() while Streaming. The change is queued and
rides the next Run's configure (Stop not needed — Run reconfigures).

THE DEFECT UNDER IT: R282j's announcement was a hint — overwritten
by the next hint; afterwards the combo displayed a value the session
was not running, silently. THE FIX: the persistent amber badge
("queued — applies next RUN", Brush.Warning) beside the XFER combo,
lit exactly while (running && ENF && combo != streaming) — ONE
computation (TransferPending) now behind hint + badge; the R282b
RAW-K=1 law preserved; cleared by the adopting run and by the stop
(2 + 2 lifecycle sites). No protocol change (mid-session wire
redefinition stays refused — by design, documented here as answered
in the loudspeaker, not merely in code). Mirror-first:
mirror_r119_xfer_badge.py, 5 laws. Check #385 (also pins the
firmware's ST_ORDER wall as the badge's standing rationale). Stamp
R282.220 / 0.1.220.
## PART R120 — the compile round (his CS0103): a sibling block owns its names, the scope sweep stands guard

HIS BENCH: dotnet build (both TFMs) stopped at Transport — CS0103
x2 in EnfDeviceSelfTest.cs: the R118 cards (mine) used `codes`, a
local born inside the R282m AWG block's using scope, a sibling
block that had closed. THE LAW: a sibling block owns its names —
declare locally, or share through an enclosing scope (the R113
family: the unborn plan, the name that died with its using block).

THE FIX is one declaration (syncCodes, the block's own). THE SEAM
AUDIT (the standing rule — his build stops at the first sick
project, so the App had never seen a compiler): every App file
changed in R117-R119 re-read symbol-by-symbol against definitions
(DecoderWindow x:Name<->handlers, IDecoder.Name/Pins,
DecoderConfig.LaneOf -> int?, DecoderPin.Role, the Color[] palette,
Rect/WorkArea with no Drawing ambiguity, List<string> Warnings,
the badge hooks' statement contexts at all 4 sites, Log.Info x7 in
the editor, the keyboard-map array intact, IDecoder[] _decoders,
const double Fs) — all sound; Charting and Core had already
compiled on his log.

THE GUARD (check #386 + mirror_r120_scope_sweep.py, 5 laws): a
brace-aware scope sweep over the card-hosting self-test files —
flags any use of a local-universe name outside a live declaring
scope. Its own adjudications are recorded in the mirror (the sweep
was wrong four times before it was right: fields are members not
locals; `1e-12` and `0x80` and `!=` forged phantom tokens until
the tokenizer grew numbers and digraphs; the `using (...) {` body
brace is not an initializer — paren-aware classification; one
declaration rule, no fast paths that skip tokens). Teeth proven on
the exact reintroduced disease. Stamp R282.221 / 0.1.221.
## PART R121 — the accessibility round (his CS0051): a public surface carries only public types

HIS BENCH: Transport green (the R120 verdict held), then the App's
wpftmp markup compile stopped: CS0051 — DecoderWindow.Refresh
(public, on the public DecoderWindow) takes
IEnumerable<LogicAnalyzerWindow.DecodeRowItem>, and DecodeRowItem
was internal (R117 made it internal so the second window could
name it — reachable, but C#'s consistency law forbids a signature
type less accessible than the member exposing it). The R120 seam
audit verified the type exists and is nameable; it never asked
whether it may legally APPEAR in a public signature. His compiler
asked. THE LAW: a public surface carries only public types — a
DTO shared between windows is public currency; declare it public
or keep the consumer no more accessible.

THE FIX: DecodeRowItem is public (a six-string display DTO; public
is its honest level). THE SIBLING SWEEP: all 34 less-accessible
types declared in OcsFFT.App adjudicated — every public-line
mention is a private row class's own constructor (capped by its
class, legal), no second escape anywhere. THE GUARD (check #387 +
mirror_r121_accessibility.py, 5 laws): a brace walk tracking the
enclosing-class accessibility stack — a public header scanned
while every enclosing type is public may not mention a
less-accessible type (same-file or Outer.Inner); capped members
never flag. Teeth proven on his exact line (the sweep flags
DecoderWindow.xaml.cs:56 with the type reverted). Stamp
R282.222 / 0.1.222.

## PART R122 — the surgical tone-retirement round: the first send broke the OTHER DAC

HIS BENCH (firmware updated; SYNC "fully works", R118 confirmed on
the board): in the Waveform Editor, sending data to DAC1 broke
DAC2's output, and vice versa — ONLY the first time; the second
send is fine. THE ROOT, certain by construction: ENF_Init
auto-starts the boot test tones on BOTH pins (pace-shared on
TIM7), and the first AWG apply of either channel ran the GLOBAL
ENF_DAC_TestTones_Stop() — DAC1->CR = 0, both streams aborted,
TIM7 stopped. Whichever waveform the other pin was playing died
with it; by the second send the tones were already gone, hence
"first time only", symmetric in both directions (a full re-read of
the apply path confirmed no other first-apply asymmetry: every
later step is per-channel or write-once since R118).

THE LAW: RETIRE SURGICALLY. tones_on[2] + tones_tim[2] replace the
global flag; an apply retires ONLY its channel's tone (its stream,
its CR field — the full TSEL field mask); a pacing timer stops
only when its LAST tone leaves, and never under a live AWG; when
the apply claims the survivor's pacer (AWG ch0 takes TIM7), the
survivor is RE-PACED to the free timer first (stream re-armed on
the held handle, TSEL swapped, PSC 0/ARR 11999 — the same 20 kHz
integers, exact on either APB1 timer) and a DBG line names it.
TestTones_Stop is the same two retire calls (it can no longer
silence an AWG channel); TestTones refuses over a live AWG
(the mirror-image stomp it used to be capable of); the periodic
diag now reports tones/pacers per channel. Non-corruption law:
DAC1->CR is never zeroed wholesale on any DAC path.

EVIDENCE: mirror_r122_tone_retire.py 6 laws; the firmware stub
battery grew 7 register-level cases (the takeover leaves B singing
on TIM2 PSC 0 ARR 11999; SEND B leaves A's tone untouched on TIM7
PSC 0 ARR 11999 NDTR 400; the public stop never kills an AWG) —
167x2 host + 27x2 FFTA + 122x2 port-stub, all green; check #388
pins the wholesale-zero ban + the retire tokens. Stub header gained
DAC_CR_TSEL1_3 (the field's 4th bit, the silicon's TIM15). Bench
expectation: after re-flash, the first send to either DAC leaves
the other pin's boot tone playing (50 Hz on PA4 / 100 Hz on PA5)
until that pin gets its own first send. Stamp R282.223 / 0.1.223.

## PART R123 — the decoder-pages round: his correction, in the scope's own idiom

HIS VERDICT ON R117's WINDOWS: "not bad, but not what I meant...
like the scope's right panels, let each added decoder build its
OWN PAGE in the title strip of the right panel — settings applied
once, staying set there; clicking a decoder shows them, not an
Edit asking again." The scope's right dock is exactly that:
underline tabs (CH 1-4 / TRIGGER / MEASURE / HISTORY). So the
analyzer's decode dock now carries the same strip: one tab per
decoder instance (bold + the same orange accent underline +
the instance's palette chip, matching its chart-lane color),
and below it THE SELECTED DECODER'S PAGE.

The machinery was already the right shape (D-1's LoadEditor /
HarvestEditor pair): the settings always lived on the instance;
what changed is the experience. The page is ALWAYS bound to the
selected instance (no open-to-edit state, no Done button — both
deleted). Every option control, pin combo and checkbox now writes
its instance LIVE on change (wired in the constructor, never XAML
attributes — the R59b lesson — under the _loadingEditor guard so
a paint can never write), retitles its tab, and rides the D-3
debounced re-decode. Switching tabs harvests the outgoing page,
then paints the incoming instance's stored type/pins/options
verbatim. Add makes a page (cloning the selected, the standing
law); Remove drops it and the neighbor's page opens; the stack
never empties; a session restore rebuilds the pages of the
restored stack. The retired window's summary (pins line, status:
rows/span/warnings, the per-pin edge ledger) now lives at the
foot of the page (RefreshPageSummary — RefreshDecoderWindow's
builder, minus the per-window rows); the combined decode table
(src column names the decoder) and the chart lanes are untouched.
DecoderWindow's two files are deleted; the R117 mirror and check
#383 keep the rail/names/editor-bound/detach laws and re-pin the
home laws as pages (plus the window files' absence). DecodeRowItem
stays public (the R121 law — shared currency never narrows).

Mirror-first mirror_r123_decoder_pages.py, 7 laws (set-once by
simulation; the shape by pins). Check #389. Stamp R282.224 / 0.1.224.

## PART R124 — LA bench round II: a standard time axis, true arrows, a panel that scrolls

(R122 was confirmed on his bench first: "DAC is good now", and the
R123 pages landed as intended.) Four items from his LA bench:

A1 THE X AXIS HAD NO UNIT. Root by construction: LogicAnalyzerWindow
never called SetTimeAxisTitle (DigitalScope + SignalLab do), so the
axis ran SciChart's default fixed-decimal format — at µs zoom every
tick read ~0.000. The fix is span-driven, his request verbatim
("zoomed out: seconds; zoom in: milli; deeper: micro"): Core grows
EngineeringFormat.TimeTick(value, span) — unit = coarsest of
s/ms/µs/ns with span/unit >= 1, decimals = ceil(log10(40/spanU))
clamped 0..9, so neighbouring ticks differ even deep-zoomed at a
large absolute offset (the case a magnitude-driven SI tick cannot
express). The provider gains AxisTickStyle.Time + VisibleSpanSeconds;
DigitalLaneChart installs it in SetTimeAxisTitle and feeds the span
from its own VisibleRangeChanged subscription (WireNavigation in
this class has no caller — noted, not resurrected). The analyzer
now calls SetTimeAxisTitle("Time").

A2 THE ARROWS SAT A FEW PIXELS AHEAD (his D-7 complaint, residual).
The data geometry was always exact (the step verticals land ON
t0+i*dt and _laneEdges records the same x). The residue was the
D-7 pixel map: plot origin = the Y AXIS' ActualWidth, width = the
whole control. ONE TRUE MAP now: origin = the surface's
AxisAreaLeft/Top, slope = each axis' GetCurrentCoordinateCalculator
(the R224 freehand-verified pair), old affine only as fallback —
applied to the arrow endpoints, the hover pixel->data, the
ctrl-zoom anchors, and both pan slopes (all shared the error).

A3 ONE-LINE STRIPS FORCED THE WIDE PANEL: the Filter/Export/Pattern
row and the Add strip are WrapPanels now (the hint also wraps
properly for the first time — a horizontal stack gave it infinite
width).

A4 THE PANEL SQUEEZED ITS OWN RESULTS (a settings-rich decoder
starved the results tabs): THE PANEL SCROLLS — one outer vertical
ScrollViewer wraps the decode grid; the page shows its full
height (R117's inner 340 px ScrollViewer retires — check #383's
pin trued, law 9 reworded); the results TabControl is fixed at
320 so the lists keep their own scrollbars + virtualization; the
Measurements tab scrolls its cards.

Mirror-first mirror_r124_la_axis_panel.py, 6 laws. Check #390.
Stamp R282.225 / 0.1.225.

## PART R125 — the finite-honesty round: AUDIT V3 opens (A-01/A-02/A-05/A-10/A-11/A-16)

His third audit report (ReportClaudeV3Udates.txt, still growing) was
adjudicated finding-by-finding against the live code first
(docs/AUDIT_V3_ADJUDICATION.md, `d67a54c`): 16 of 17 confirmed as
written, A-04 a deliberate R260 design (owner decision), A-12 a
documented UI convention. He ordered: standard, professional,
continuous — the campaign runs R125..R130 in severity clusters, each
mirror-first with cards + a check, without stopping between rounds.

THE LAW (R19 codified, one wording everywhere): a non-finite sample
is SKIPPED — never fed to state, never counted; an output that must
exist carries NaN (the honest gap), never a plausible number.

1. A-01 (crash): StreamEnvelope.Process was the one acquisition mode
   without the S10-01 empty-chunk guard; a pending odd carry +
   an empty decimated slice made `consumed` -1 and the tail read
   chunk[-1]. Guard added (the carry SURVIVES the empty call —
   pinned by card + mirror).
2. A-02: the same envelope emitted `_minVal[_minHead]` unchecked —
   an all-NaN window read a fabricated 0.0 (fresh) or the previous
   run's stale extrema (Reset never clears the arrays). An empty
   deque now emits NaN per side.
3. A-05: ScopeChannel fed NaN (or probe*scale overflow to Inf)
   straight into the AC capacitor / BW recursions — one bad sample
   NaN'd the channel until Reset. The StreamAverager's skip law now
   guards the computed pin volts: the sample reads NaN, the state
   evolves exactly as if it never arrived (the A-05 card asserts
   bit-equality against a gapless twin).
4. A-11 (one law, four methods): Statistics now counts FINITE
   samples (Count = finite; an all-non-finite gate reads NaN/0 —
   before, Mean was NaN while Count claimed the whole gate and
   Min/Max silently ignored gaps); Median/Percentile no longer
   inherit Array.Sort's NaN-first bias; TopBase's min/max seed
   (x[i0]) can no longer NaN-freeze, its histogram/level means skip
   gaps (bin-0 bias gone), its `count` is the finite total, and an
   all-gap gate returns NaN levels.
5. A-10: TopBase's concentration test and the four cluster walks
   multiply in 64-bit now (int32 wrapped negative past ~67M samples
   in one gate — latent behind the 5M display decimation; proven by
   mirror arithmetic + the cast pinned by check #391: a 67M-sample
   SelfTest gate would cost 536 MB, so no runtime card by design).
6. A-16: AcquisitionStats.Add skips non-finite (a NaN Vpp poisoned
   the Welford history forever); Histogram1D bins finite only (the
   (int)NaN-clamped-to-bin-0 spike is gone; no finite values null).

Mirror-first mirror_r125_finite_honesty.py, 14 laws. Check #391.
Stamp R282.226 / 0.1.226.

## PART R126 — the rate-truth round (AUDIT V3 A-03/A-06/AS-01)

1. A-03 (the campaign's worst live bug so far): the triggered path
   (OscilloscopeWindow.ApplyChannelFrontEnd) ran ScopeChannel.
   Process without ever calling SetSampleRate — the only rate sets
   lived on the rolling paths (AutoSweep, the drain tick). A fresh
   session whose first act was Normal/Single therefore coupled with
   the field-initialized coefficients: _hpfA = 1.0 (AC = an exact
   difference integrator — DC passes unchanged) and _lpfA = 0 (the
   BW limit pins the trace to flat zero). Later singles silently
   inherited whatever stale rate the last rolling tick had set.
   THE FIX: the coefficients follow the CAPTURING source's own
   clock (_sources[ch].SampleRateHz — the same clock
   PushCaptureHistory already trusted one screen below).
2. A-06: the front-end summary claimed "BW 20 MHz" at any rate;
   below 40 MSa/s the corner sits above Nyquist and the one-pole
   is a numeric passthrough (alpha ~ 1 at 1 MSa/s, mirror). The
   label must not claim a filter the rate cannot express:
   ChannelFrontEndState now carries the channel's rate (ScopeChannel
   snapshots its own _fs) and prints "BW limit inactive (Nyquist
   below 20 MHz)" under 2x the corner. Display-only consumers; no
   pinned text existed to adjudicate.
3. AS-01: OnAutoSet judged visibility/span from RAW min/max over
   the last 4096 samples — one spike (or an Inf) owned the scale
   and the trace shrank under a phantom span. The scan now feeds
   MeasurementMath.TopBase (finite-only since R125) and the
   rescue/thin logic reads its two levels; a genuine DC still
   returns top == base (span 0) so his R282y never-touch branch
   is bit-intact (mirror law).

Mirror-first mirror_r126_rate_truth.py, 12 laws. Check #392.
Stamp R282.227 / 0.1.227.

## PART R127 — the frequency/time-truth round (AUDIT V3 A-07/A-09/A-14/A-17)

1. A-07: MeasurementMath.Frequency's R58 born-high marker fabricated
   a rise at the gate start and entered the span median. A born-high
   1.7-period gate read +25%; a one-real-rise gate fabricated a
   confident number where the honest answer is NaN. THE LAW: spans
   open only between real consecutive rises (<2 -> NaN), and the
   crossing walk skips non-finite samples with the last finite
   sample as the interpolation bracket. Phase inherits through the
   same method (it is Delay x Frequency, not edge-pairing).
   DeepMeasure's own born-high marker is a DIFFERENT, deliberate
   batch semantic (cycle enumeration from record start, R59) and is
   untouched — registered in the adjudication addendum.
2. A-09: Delay was integer-lag and NaN-naive (any NaN made every
   score NaN and the answer a silent 0). Now: finite-only means and
   pairs, the score curve kept, and the peak refined by the
   parabola through its three scores. Measured (mirror): ~0.005
   sample error at 10-20 samples/period (integer: ±0.5 = 9-18 deg
   of phase); never worse than the integer at high Oversampling,
   where the flat cosine peak is ill-conditioned (0.41 vs 0.6
   samples on the 100-sample-period case — the FFT-phase
   refinement remains a named future step). No finite pair reads
   NaN. The old exact-integer SelfTest card was trued to 0.05
   sample (the zeros-headed fixture measures delta -0.026).
3. A-14: the live up-detector rests armed (R282z), so an epoch
   that begins inside a high phase — the production hit is R276's
   RebuildEdgeReference landing there with mature refs — recorded
   a pseudo-stamp for a rise never observed, and the first
   interval/duty cycle read the partial span as a period. THE LAW
   (epoch-min witness): a stamp records only when the epoch has
   observed a sample below the arm rail (_epochMin < mid), tracked
   over ALL samples (guard open or closed) and restarted at both
   epoch sites (Reset, RebuildEdgeReference). The R241/R282z
   born-low golden is untouched BY CONSTRUCTION (its witnessed low
   phase is exactly the witness) — pinned by a dedicated card: the
   naive inside-the-guard witness would have re-opened R241.
   The discriminating card rides the deterministic 1024-sample
   adaptation cadence (rebuild at fed 3072 inside a long high era).
4. A-17: WaveformRuleStream's RiseTime/FallTime anchored on integer
   sample indices (a 1.4-sample rise read 1 or 2); the batch
   WaveformRules search shared the quantization. Both now judge
   the FRACTIONAL crossing positions (StampAtLevel's interpolation
   without the ceiling; two new trackers — below-Low, above-High —
   complete the witness set), consistently, so a search hit and a
   stream fire judge the same duration. The instant rise reads its
   true sub-sample width (0.889 on the mirror fixture). The R170
   goldens survive bit-exact — their ramps land samples exactly on
   the levels (fraction 1.0), hand-verified case by case.

Mirror-first mirror_r127_frequency_truth.py, 15 laws. Check #393.
Superseded pins amended: the R58 check's Frequency marker (armed-
at-rest line now pinned), the R37 mean-centered-products literal.
Stamp R282.228 / 0.1.228.

## PART R128 — the lockstep-truth round (AUDIT V3 A-08)

CaptureMulti/CaptureMultiAdvanced carried the comment "lockstep
keeps the channels aligned on absolute sample indices" — an
invariant nothing enforced. Two independent skew sources found by
reading (the audit named the first; the second was hiding in it):

1. PRE-EXISTING DIVERGENCE: sources own independent emitted clocks
   (SamplesEmitted). Any earlier uneven consumer (AutoSweep's
   per-channel pulls with null skips, mode switches, a discarded
   post-tail) leaves the clocks apart, and the chunk-local window
   assembly baked (emittedA - emittedB) of skew into every window
   while TriggerIndexInWindow claimed one index — Phase/Delay/XY
   read the manufactured offset as physics.
2. THE DRY-ROUND DISCARD: the search loop generated EVERY
   channel's chunk, then on a dry trigger channel waited and
   `continue`d — THROWING AWAY the siblings' already-emitted
   chunks. Each dry round jumped the siblings a chunk ahead of
   the trigger channel, manufacturing skew even with perfect
   pumps. (Mirror: 64 samples from a single dry spell.)

THE LAW (both paths, one helper pair): one clock at the gate in,
trigger-led rounds after.
- EqualizeClocks: laggards skip-generate to the leader's
  SamplesEmitted (a capture arms at "now"; skipped span on the
  trigger channel is pre-arm by definition). Live laggards wait
  the R20 slices; a finite source too short to reach the leader
  stays honest-short with its remaining span still aligned.
- FillChunk: the trigger chunk fills FIRST (the R20 live-wait
  inside — the R20 check's pin trued to the new home), a finite
  dry fill ends the search into the honest tail exactly as
  before; siblings fill to the trigger chunk's LENGTH, so a
  buffered sibling's surplus stays in its pump and a dry round
  consumes nothing anywhere. A mid-fill cancel abandons the
  round — the next capture's entry pass re-aligns.
The post-trigger pull consumes equal counts by construction; its
discarded per-channel tails are healed by the next entry pass.
Same-rate channels remain the capture's standing assumption
(sample indices ARE the clock).

Mirror-first mirror_r128_lockstep.py, 5 laws (both old skews
reproduced; aligned control bit-identical). Check #394.
Stamp R282.229 / 0.1.229.

==============================================
R129 — trigger semantics (AUDIT V3 A-12/A-13) [R282.230]

A-13 "Both" in Nth Edge was a silent Rising alias (both rule builders
flattened it to `edge != Falling`). FIXED for real: WaveformRule gains
BothEdges (default false — directed counting bit-identical); the
stream's NthEdge counts a crossing when (Rising-side || BothEdges) on
each direction — Schmitt crossings alternate by construction, so
"every Nth EDGE" is exactly counting both — and the batch search rides
the pre-existing AllCrossings. NthEdgeRule now takes the TriggerEdge;
both paths (file + live) pass it through. A-12 the Pulse family's
direction rides the shared edge combo whose items read Rising/
Falling — but in Pulse mode the combo chooses the CLOSING edge
(Rising close = Negative/low pulse, the documented PulseWidthRule
law). The items now read "-Width (low pulse)"/"+Width (high pulse)"/
"Either" in Pulse mode and restore the edge words for every other
type: the words were the bug, the mapping was the law. Indices,
session keys, SCPI — untouched.

Laws pinned by check R129 (#395) + 1 card (stream fires [30, 60] and
search 30 under Both; directed still 50) + mirror_r129 (5 laws).

BENCH: bench #R129 in TEST_QUEUE (Pulse labels by eye + Nth Both live).
==============================================

==============================================
R130 — the sinc table (AUDIT V3 A-15) [R282.231]

ResampleKernel paid 3 trig calls × 24 taps × every dense output for
(sinc, win) values that depend only on (phase, tap) — factor×24
distinct pairs, recomputed per frame per channel. TableFor caches
them per factor, stored UN-MERGED so the kernel's src*sinc*win
association (and hence every output bit) is preserved, and only for
POWER-OF-TWO factors ≤ 64 (production 2/4/8): there t = k0 +
phase/factor decomposes exactly in IEEE doubles, while factor 3's
decomposition differs in the last ULP — so non-power-of-two factors
fall through to the byte-untouched direct loop. ValueAt stays
direct (cursor one-shot), its R6-1 parity re-proven node-by-node.
Cost: ~1.15M trig calls per 2k-sample frame at ×8 becomes 576 once
per factor. API, sizing contracts, edge clamp — untouched.

Laws pinned by check R130 (#396) + 1 card (BitConverter equality at
every dense node, factors 2/4/8) + mirror_r130 (7 laws incl. the
honest control: on-grid identity was never the law, parity is).

BENCH: bench #R130 in TEST_QUEUE (sinc ×8 frame feel at wide windows).
==============================================

==============================================
R131 — the AC settle (AUDIT V3 A-04) [R282.232]

The owner-decision item, taken: triggered windows are DISJOINT
records and no longer share a capacitor. ScopeChannel gains Prime
(the steady state of the record's own first sample: AC → charged at
the input level reading 0; DC → the BW filter sitting at the level;
GND → the grounded switch forever; non-finite seed → the honest
cold Reset) and CaptureFilterState/RestoreFilterState;
ApplyChannelFrontEnd wraps each triggered window
save-prime-process-restore. The R260 continuity sentence is thereby
split in two: the rolling drain (a truly continuous stream) keeps it
untouched — Process is byte-identical — while across triggers it
manufactured a +1.69 V, ~450-sample exponential ghost on a 3.3→5 V
step at 10 kSa/s (τ = 1/(2π·10 Hz)); on a sine riding the stepped DC
the primed error is 0.049 V vs continuity's 1.64 V in the window's
first samples. The dead time between windows is exactly what a real
capacitor would have seen and we do not have it; the steady-state
prime is the standard software-scope answer.

Laws pinned by check R131 (#397) + 1 card (ghost vs exact zero) +
mirror_r131 (6 laws incl. the rolling-continuity + cold-Reset
controls).

BENCH: bench #R131 in TEST_QUEUE (AC-coupled repeated Single after a
DC step: no opening droop).
==============================================

==============================================
R132 — the decoy deletion (AUDIT V3 D-01) [R282.233]

PulseWidthTrigger and RuntTrigger are deleted: zero production
constructions since the unified WaveformRuleStream took both
families, yet each kept a full SelfTest section and drew audit after
audit onto dead doors. Their 302 card lines retire with them; every
law they witnessed keeps a LIVE witness — the Width/Runt goldens on
the unified engine, the polarity mapping (the window pins,
mirror_r68 as a standalone Python model, R129's truth table), the
ctor guard law (WindowTrigger survives; the R42 card trued), and the
acquisition engine's runt-centering/chunk-invariance cards now ride
the unified runt door (identical stamp 29 on the fixture by both
arithmetics). The R68 two-door golden retires by definition — one
door no longer exists — and check_r68 was trued to pin the live
side. The PulseCondition/RuntDirection/WindowEvent enums stay: the
scope's panel stores them; they name the UI's choices, not the dead
engines. WindowTrigger and EdgeStreamTrigger are live and untouched.

Laws pinned by check R132 (#398) — absence across all of src +
survivor census — and mirror_r132_decoy_census (10 censuses).

This closes the AUDIT V3 campaign: A-01..A-17 + AS-01 fixed
(R125–R131), D-01 deleted here; D-02 + the U/X roadmap stay with the
owner, and report sections B–J are unpublished. Net: −302 lines of
decoy surface.

BENCH: bench #R132 in TEST_QUEUE (pulse/runt trigger smoke through
the unified door — nothing user-visible may change).
==============================================

==============================================
R133 — the CAN FD CRC field's leading FSB (S17b2-02) [R282.234]

The last actionable suspended item of the V2 audit — parked as
"needs a real FD capture", closed by PRINT evidence instead: the
ISO task force's own article ("CAN FD and the CRC issue", CAN
Newsletter, describing ISO/CD 11898-1 2014-10-15) says it in words
— "the CRC field starts with a fixed stuff bit. Then a fixed stuff
bit is inserted after each 4 bits of the CRC field" — and Figure 13
prints the exact sequences (S00001CCCCSCCCCSCCCCSCCCCSC for
CRC-17/count 0, etc.). Our three citizens (wire decoder, LA demo
builder, SelfTest wire builder) shared the wrong grid — FSBs only
after complete 4-bit groups (5 for CRC-17, 6 for CRC-21) — so every
synthetic frame decoded while every REAL ISO frame would read one
bit early (the leading FSB eaten as the gray MSB: the anchor's
count would read 0110, then a form error). Wikipedia's 6/7, which
the R192 header had explained away as a "trailing partial group",
was right: the extra FSB is at the FRONT.

The fix: pull + verify the leading FSB (complement of the last
data-phase wire bit — `last` has been wire-true since R76) before
the body loop, and prepend it in both builders. The CANalyzer
0x6BD anchor is untouched (FSBs are not CRC input); the wrong-grid
wire now fails loudly at the field's first bit. One card trued
(badCount flips the gray MSB again, one bit later) + one new card
(the anchor frame on the true grid: 98+27+10 wire bits, decodes).
The dynamic-stuff boundary convention (a 5-run completing exactly
on the last data bit emits no stuff bit into the CRC field) was
CANalyzer-anchored already and is unchanged.

Laws pinned by check R133 (#399) + mirror_r133 (13 laws: the
anchor recomputed with an independent stuffer/CRC, Figure 13
reproduced verbatim, the old loop's misread exhibited, the
loud-refusal + CRC-21 + DLC=0 round trips).

BENCH: bench #R133 in TEST_QUEUE (a real CAN FD bus capture, if one
ever comes to hand, must now decode; demo smoke unchanged).
==============================================

==============================================
R134 — the MeasurementMath orphan census [R282.235]

Chasing R127's own leftover ("Delay's parabola is ill-conditioned
at very high Oversampling… the FFT-phase refinement is the named
future step") with the owner's caution #2 in hand — does the named
step land where the consumers are? — produced a census instead:
MeasurementMath has 11 public statics; THREE are live (Statistics,
GateWindow, TopBase → the scope measure path) and EIGHT have zero
production callers: the web Phase→Delay, Phase→Frequency→Median,
plus Area, Overshoot, Preshoot, AddMeasurement. The scope's live
measures ride RunningMeasurements; the DMM's frequency rides
DmmAnalysis' OWN counter (its "same engine as
MeasurementMath.Frequency, one truth" is a prose claim, not a
call). Two near-misses made the census worth writing down
mechanically: Task.Delay/PhaseChart name-collisions (qualified
matching required) and the AddMeasurement blind spot (a
CaptureEvent return the first regex missed).

Disposition: the FFT-phase refinement is MOOT without a consumer
and is struck from the named future steps (the V3 adjudication's
R127 addendum is corrected below its original line — history kept,
verdict superseded). The orphans are RETAINED deliberately:
unlike the R132 decoys (deleted — a live replacement made them
pure traps), these are correct golden-tested engines for a
two-channel phase/delay/edge-quality measure the product does not
have yet; wiring one is a FEATURE decision for the owner. Each now
carries the truth in its XML doc ("No production consumer as of
R134"), and the census turns red the day the table changes either
way. Zero behavior change; no bench item (nothing to see — that is
the point).

Laws pinned by check R134 (#400) + mirror_r134 (13 censuses).
==============================================

==============================================
R135 — section B verified independently [R282.236]

The V3 adjudication accepted section B's "verified correct" list
provisionally (window coefficients, NormalizeOneSidedAmplitude
with/without Nyquist doubling, WindowGain facts). R135 discharges
that debt with proof instead of trust: all eight WindowKinds
re-implemented from the C# source and judged four ways — (1) FFT
physics: a bin-centered tone of known amplitude through each window
and the exact C# normalization reads back its amplitude bit-clean
for the periodic cosine family (and DC/Nyquist undoubled, RMS with
DC exempt, odd-N's top bin a true split bin); (2) Harris (1978)'s
classical constants: ENBW to the printed digits for all six cosine
windows, scalloping inside every worst case (FlatTop 0.010 dB —
the R274 fifth-coefficient sign fix now pinned functionally), and
MainLobeHalfWidthBins equal to the measured DTFT first nulls; (3)
scipy's independent window implementations agree on both the
periodic and symmetric grids (Kaiser to 8.5e-9, Gaussian exact
under std=sigma*(N-1)/2); (4) the Numerical-Recipes BesselI0 tracks
the true I0 to 7.4e-8 relative over [0..20].

One tolerance adjudicated, no bugs found: the SYMMETRIC parametric
forms (Kaiser/Gaussian, FFTA's exact recipes) leak ~1e-6..1e-5 of
the negative-frequency image into a bin-centered peak — physics of
the symmetric form, accepted by R240's equivalence-first law and
now measured (the periodic cosine windows are exact because their
DFT is sparse). Bench cards pin what the R240 set lacked: the
BlackmanHarris ENBW (2.004), the odd-N normalization law, the
half-width table, true-I0 references. FftEngine/STFT/IFFT/
SpectralDescriptors remain explicitly unexamined (his B was
partial; our verification covers only what it claimed).

Laws pinned by check R135 (#401) + mirror_r135 (42 laws).
==============================================

==============================================
R136 — FftEngine verified independently [R282.237]

Section B of his V3 audit never examined the engine itself, so we
did (the "no claims either way" quadrant retires by proof):
Transform's iterative radix-2, the R241 packed RealForward with the
S13-01 cached-twiddle fixup, and RealInverse's Hermitian rebuild
were ported line-for-line and judged against numpy over random and
structured inputs at N = 2..4096. Forward/Inverse match fft/ifft
(1/N included), the packed path matches rfft with DC/Nyquist
exactly real, both round-trips are the identity to ~1e-13, Parseval
holds, the impulse/unit-delay/DC fixtures land on their closed
forms — and the recursive twiddle whose drift the S13-01 note
calls "documented-harmless (~6e-11 at k~5e5)" was measured directly
at the 2^20 stage: 2.3e-11. The claim was honest.

Bench cards add what round-trips cannot prove: the unit delay's
linear phase against numpy's exact constants (a flipped sign
convention round-trips fine and fails here), packed-vs-full
agreement, and the packed round-trip. Remaining in the
"unexamined" column after R136: the STFT analyzer's framing and the
spectrum descriptors in FftMetrics — next round.

Laws pinned by check R136 (#402) + mirror_r136 (31 laws).
==============================================

==============================================
R137 — STFT framing verified independently [R282.238]

The batch StftAnalyzer's frame loop was ported line-for-line and
judged by numpy: the 1 + (L−N)/hop schedule (last frame never
overruns; L=N yields one frame), the per-frame amplitude law
(periodic window → packed real FFT → DC/Nyquist undoubled, interior
doubled, over the coherent gain → 20·log10 floored at −240), the
P2-9 label law (f·hop + (N−hop)/2)/fs with the N=hop identity,
removeDc's ordering (the frame mean leaves BEFORE the window, so a
DC offset floors at bin 0 without touching the tone), silence
bit-exact at the floor, sub-floor tones clamping there, the R91
hole row (one NaN holes exactly the frames whose windows contain
it — 4 at hop N/4 — and the counter names them), and MagToDb
(20·log10(mag/ref), floored; ref≤0 → 1.0). No findings — the frame
laws all hold as written; bench cards pin the tone-in-every-frame
read, the label values, the removeDc order and the hole membership.

Still unexamined after R137: the spectral descriptors (FftMetrics'
SNR/SINAD/THD/SFDR/ENOB family) — next round verifies their
DEFINITIONS on synthetic fixtures (the goldens pin FFTA-parity;
this pins physics).

Laws pinned by check R137 (#403) + mirror_r137 (17 laws).
==============================================

==============================================
R138 — FftMetrics' definitions verified [R282.239]

The last engine on section B's "unexamined" list (SpectralDescriptors
= this metrics set) was verified at the DEFINITION level: Compute
ported from FftMetrics.cs and judged against closed-form
expectations on hand-built one-sided spectra. THD sums found orders
≥ 2 only; the noise power is the per-bin 0.5·amp² sum over exactly
the non-excluded bins (fixture A: 4079 — and a non-harmonic spur bin
counts as noise there, while owning the harmonic-blind SFDR
(33.979 dB) against SfdrTotal's H2-inclusive 26.021 dB); the ENBW
division adds exactly 10·log10(ENBW) to SNR; the full-scale ENOB
reference adds 20·log10(FS/A1)/6.02 without touching SINAD; the
GPT-F12 status layer is honest at every corner (NoFundamental →
NaN + the C's 0/0/−∞ THD family, never the old +∞ flawless-ADC
masquerade; the ideal tone over silence keeps the one allowed +∞;
OutOfBand NaNs the THD family; a NaN bin is InvalidSpectrum while
argument-fed THD still computes); exclusions clamp at both spectrum
edges; and the lroundf half-away centre was demonstrated against the
number half-to-even would print (6.02 dB of phantom SFDR loss).

With R138 the adjudication's section-B note retires completely:
windows/normalization (R135), the engine (R136), the STFT framing
(R137) and the descriptors (R138) are all independently verified.
No production findings in the whole sweep; bench cards carry
fixture A's absolute numbers + the status corners.

Laws pinned by check R138 (#404) + mirror_r138 (15 laws).
==============================================

==============================================
R139 — the campaign closing census [R282.240]

The V3 follow-through (R125-R138) is certified closed by a
mechanical census instead of by memory. Of the 74 S17 verdict rows
in BUG_INVENTORY_V2GAP, every row is closed except exactly the
owner-parked three — S17a2-04 (the report-path UX call), S17a2-05
(the synthetic-acquire hardware gap), S17d-02 (the embedded license
key) — with D-02, U/X and U6 parked beside them by the owner's own
word. The census re-asserts the campaign's structural facts in the
tree: the D-01 decoys absent everywhere, the ISO CAN FD
initial-FSB walk in the decoder, the MeasurementMath orphan
remarks, the adjudication's amendments (the FFT-phase
supersession, section B's proof note and closure, the CAMPAIGN
CERTIFICATION block) and all six campaign mirrors. A new open row
— or a parked item silently marked closed — turns this red, so
the next session starts from a queue, not a fog.

What the bench still owes (single better-build, TEST_QUEUE): the
R125-R133 visual items the owner queued, and the R135-R138
verification cards turning green under a real compiler — the
sandbox side is complete: 405 static checks, 9 campaign mirrors,
every golden referenced to numpy/scipy/printed ISO text.

Laws pinned by check R139 (#405) + mirror_r139 (15 censuses).
==============================================

==============================================
R140 — the harness-scope repair (CS0246 from the bench) [R282.241]

The owner's first real build of the certified tree (3b02022,
2026-10-20) returned the ground truth the sandbox could not:
4x CS0246 — R20ScriptedFiniteSource could not be found at the
R128 cards' four construction sites. Root cause, ours: the R128
lockstep cards (MeasurementTests) reused a helper that is a
PRIVATE NESTED class of TriggerTests. Grep-based authoring saw
the name and its constructor (both exist); name resolution is
the compiler's sight, not grep's — and the sandbox battery has
no compiler. The house law (the compiler log is the round's
meter; every error class earns a static check) applied both
ways: repair by promoting the helper to ONE namespace-level
internal class — body preserved byte-for-byte except one added
line, the end-of-data clamp (the original never clamped by the
remaining samples; every pre-R140 card was shown clear of the
tail by its consumption bounds, so the clamp is unobservable
to them and removes an Array.Copy overrun waiting for the next
draining consumer) — and fence the class with a mechanical
census: in the multi-class SelfTest files, a private nested
helper may be used only inside an owner class that declares a
helper of that name (same-named twins shadow legally — the
file's two FakeDevices are the living example the census first
adjudicated). Before the fix the census reproduced the
compiler's four sites exactly; after, green.

(R20's own static pin named the old private declaration; it was
trued to the promoted one in this same round — the pin describes
the law, and the law's shape is what R140 changed on purpose.)

Bench owes the rebuild (TEST_QUEUE R282.241): further errors
may surface downstream (the App project never got its turn) —
each log closes the same way, mirror-first.

Laws pinned by check R140 (#406) + mirror_r140 (5 laws).
==============================================

==============================================
R141 — App compile-readiness, censused ahead of the bench [R282.242]

Core binds now (R140 removed the only four errors his compiler
reported), so the next surface his build reaches is the App — which
carries campaign edits in exactly three files (the csproj stamp,
LogicAnalyzerWindow's R133 demo bit, OscilloscopeWindow's five
hunks across R126/R129/R131) and which no compiler has ever judged.
Rather than wait for the log, everything mechanically knowable was
censused sandbox-side: the R140 private-scope law generalized over
all 300 .cs files in src (both namespace layouts — clean); the
campaign's removed public surface proven to be EXACTLY the deleted
decoys (8 declaration lines) with zero consumers left anywhere in
the solution (tests included); and every identifier those App hunks
introduced or re-pointed adjudicated against its declaration — the
A-03 rate set against ISampleSource[] + SetSampleRate(double), the
R131 trio with FilterState line-proven inside ScopeChannel,
TriggerEdge.Both and WaveformRule.BothEdges, NthEdgeRule at exactly
three sites on the new (double, TriggerEdge, int) signature,
TopBase's outs in the call's order (out max=top, out min=base), the
A-12 relabel casts against the XAML's literal ComboBoxItems, and
the SelfTest surface the App binds (RegisterExternal/RunAll) in a
file the campaign never touched, with no InternalsVisibleTo
anywhere. Zero .xaml and zero Charting/Licensing/Transport/tests
files bear campaign edits.

Scope stated plainly: overload resolution and generics are beyond
grep — his compiler remains the judge. This round only guarantees
the next log cannot contain the classes of error the sandbox CAN
see. Zero production change (a census round).

Laws pinned by check R141 (#407) + mirror_r141 (14 laws).
==============================================

==============================================
R142 — SelfTest runner reachability censused [R282.243]

Before the bench's first suite run, the false-green class was
fenced: a test class COMPILES whether or not RunAll calls it, so
an unregistered class would leave the suite reporting green over
cards that never executed — the owner's caution #2 in test form
(it must land where it RUNS), and a class of blindness neither his
compiler nor the sandbox battery had covered. The census: 165
registrations in RunAll, each exactly once; all 164 runnable
classes in SelfTestCases.cs among them (zero stranded); the one
cross-file case (R213's TestSectionMapTests, in SelfTest.cs
itself) resolved; every campaign round's card markers
(R125..R138) inside registered owners; the App's four
RegisterExternal targets (Licensing/Wire/EnfProtocol/EnfDevice)
resolved to real declarations; and RunCase's honesty shape
pinned (exception → Fail "UNCAUGHT in …"; a sectionless case
fails loudly). Three classes declare Run() as internal (the
census accepts either visibility — the first extraction missed
them and was trued against the tree, which is what adjudicated
censuses are for).

So the bench sequence is now de-risked end-to-end on the sandbox
side: Core binds (R140), App identifiers resolve (R141), and the
suite provably reaches every card (R142). What remains is
genuinely his: the build, then `tests\run-tests.bat` (or the
app's Test button) — the numbers in any FAIL line are the next
round's input.

Laws pinned by check R142 (#408) + mirror_r142 (6 censuses).
==============================================

==============================================
R143 — the frozen-suite repair (his live symptom) [R282.244]

The bench built green (R140/R141 confirmed by his header) and then
reported the suite "never completes; it stops somewhere different
each time," with a log ending right after a section header whose
first cards are microseconds of work — the signature of blocked
OUTPUT, not blocked computation. Root cause, in the App's test
window: the 120 ms log-flush DispatcherTimer started once per run
and stopped ITSELF at the first tick that found the pending queue
empty. Any longer-than-120 ms silent stretch (a case computing
between checks) retired the timer forever; the suite kept running
behind a frozen view, its remaining output visible only in the
completion flush he never waited for. Timing-dependent freeze
point — somewhere different each time, exactly as reported.

The repair (two hosts, one class each):
- SelfTestWindow: a _running flag (set in OnRun, cleared in the
  completion callback — every timer touch stays on the UI thread
  as the R213 comment demands); the tick retires the timer only
  when idle AND drained. The discrete-event mirror shows the old
  policy delivering 10 of 18 burst lines before completion and
  the new one streaming all 18.
- The console runner (tests/Program.cs): Windows QuickEdit
  disarmed via kernel32 at startup — a click/select in the
  console blocks Console.Write indefinitely, the same freeze via
  the other host. Best-effort guarded; redirected runs unaffected.

Ruled OUT on the way (for the record): the App host runs the
suite on Task.Run with batched marshaling (no UI deadlock); the
reported stop sat inside no wait primitive (the suite's blocking-
primitive census is in the round notes); RunCase converts crashes
to loud FAILs (R142), so a crashed case could not look like this
either. Bench owes: pull, build, run to TRUE completion (Debug
may take minutes — watch output STREAM; it ends with Passed/
Failed + the FAILURES block; send that block).

Laws pinned by check R143 (#409) + mirror_r143 (7 laws).
==============================================

==============================================
R144 — the live-wire demand law (an R128 regression) [R282.245]

The bench's second stop, now with the display streaming honestly
(R143): the suite runs clean into TriggerTests and stops forever
after "trigger result independent of chunk size (chunk=1)" — CPU
"normal", no FAIL, no crash. The next statement in the class is the
first R20 live card: CaptureMulti over R20ScriptedLiveSource with
chunkSize 4096 and cancel null. R128's trigger-led rounds call
FillChunk(triggerChannel, chunkSize) — fill TO 4096 — but the
scripted wire only ever yields 530 samples (30, a wait-jump, then
500). FillChunk's exits are "full" or "cancelled"; neither ever
happens, so the hunt sits in 20 ms WaitForData slices forever at
~0% CPU, never even examining the trigger sitting at index 26.

Why the shape is wrong, not just unlucky: WaitForData()==false
means "nothing arrived this slice" — the slow-timebase law (a
200 ms/div window at 1 MS/s needs two seconds of wire time)
requires surviving ~99 consecutive false slices. So false can
never be treated as exhaustion, and a fill-to-count on the
trigger wire has NO honest exit whenever the wire's deliverable
total is below the count. THE LAW: never demand a count from a
live wire; demand counts only against data already PROVEN to
exist. Two demand sites satisfy that law and keep it: a sibling's
FillChunk top-up to the trigger chunk that really arrived (same
device, lockstep wires), and entry equalization's target (samples
a sibling already emitted). The trigger channel itself is now
PULLED — PullTriggerChunk: one Generate, whatever arrived IS the
round; a dry live pull waits one slice (cancel-checked) and pulls
again; a dry finite pull returns the empty round and the hunt
ends into the honest tail, exactly the pre-R128 termination
semantics. Both CaptureMulti and CaptureMultiAdvanced took the
same one-line swap (Advanced carried the identical latent hang;
its R20 card sits later in the same class and would have been
the third stop).

Everything R128 bought stays bought: entry equalization by
SamplesEmitted, trigger-led rounds, sibling top-ups to the
round's real length, dry rounds consume nothing anywhere (the
pull happens before any sibling is touched). The R128 bench cards
(pre-diverged finite clocks; the trickling sibling) exercise
paths whose pulls were already full-size, so they pin the
unchanged laws unchanged. The new micro-card pins this round's
class in its purest form: a 40-sample live script — never silent,
just shorter than one 4096 chunk — captures its window exactly;
under the old shape it waited forever with no silence involved
at all.

Mirror evidence (mirror_r144_live_pull.py, 15 laws): the hang
reproduced against a step cap (530 accumulated, >4000 waits, the
trigger never examined); the pull shape reproduces the R20
card's exact window [16..25 | 26..29 | 1500..1505] with
TriggerIndexInWindow 10 and exactly one wait, at chunkSize 4096
and 1; the micro shape hangs old / completes new; the source
carries PullTriggerChunk at both hunt loops and no
FillChunk(sources[triggerChannel]...) anywhere.

Battery archaeology (same round, recorded not hidden): the
first full battery read 408/410. Both reds were pins, not code.
R20's static pin still named FillChunk-on-trigger as the live
law's home; the mechanism moved in this round, so the pin
follows it (the law — both paths wait out a dry live wire — is
unchanged). R141's campaign-scope census diffed
4596bd6..HEAD open-endedly: it had read green in R143's battery
only because R143 was not yet committed, while R143's own
legitimate App/tests touches armed it. A scope census is a
closed statement about a finished campaign, so its range is
now closed at the campaign's certified end (ae0858ae, R142);
what it certifies about the campaign is unchanged, and later
rounds answer to their own checks (#409, #410).

Laws pinned by check R144 (#410) + mirror_r144 (15 laws).
==============================================

==============================================
R145 — the Delay/Phase accuracy law [R282.246]

The first COMPLETE bench run of the suite (R143+R144 cleared the
road): 3260 passed, 2 failed — both E1.4 phase cards, reading
89.9079205208053 for a true 90 and -89.91659719330727 for a true
-90. The sandbox's first act was to re-derive those numbers from
the shipped algorithm: they reproduce BIT-EXACTLY (sequential-order
mirror), so the model is the code and the disease can be dissected
offline instead of guessed at.

The dissection, by ablation on the card fixture. The lag error is
-0.0256 samples. A cosine peak model (known omega) changes nothing
(0.0256): the parabola's shape is innocent — at an exact-integer
vertex a symmetric triple fits exactly. Per-overlap local means
change nothing either (0.0274): the centering is innocent. What is
left is the score's MAGNITUDE: R127's per-lag covariance divides by
the overlap count but not by the overlap ENERGIES. The card's b is
a finite, non-integer-period record (25-sample zero head, 5.75
periods), so as the lag steps from 24 to 26 the paired windows'
energies drift almost linearly; that drift tilts the score triple
(0.49741529, 0.49834987, 0.49731452) and the parabola's vertex
rides the tilt by ~tilt/(2*curvature). Normalizing each lag by
sqrt(Ea*Eb) — the Pearson cross-correlation, the textbook score —
cancels the tilt: -0.0009 samples. The accuracy grid (spp 10..200,
fractional delays, clean and DC+gain pairs) shows the bench caught
a MILD specimen: the shipped covariance's worst grid error is 1.69
samples (spp=200, 600-sample DC-offset pair); the normalized score's
worst is 0.00648 (spp=10 — the parabola-on-cosine shape floor).
R58's in-tree note had met this same disease a era earlier ("the
covariance's window-edge residue swamps the cos peak") and routed
around it with a square-wave fixture; R145 removes the cause.

THE LAW: the refined lag is accurate to 0.01 sample (grid-derived,
margin over 0.00648). The cards assert the law instead of the
integer era's fortune: pre-R127 the integer lag landed on 25
exactly and Near()'s 1e-9-relative demand was silently satisfiable;
no finite-record estimator can honor it, so the E1.4 delay card
asserts < 0.01 sample (it reads 24.9991) and the phase cards assert
< 0.05 degrees at 100 samples/period (0.01 sample = 0.036 degrees,
rounded up). Everything else the function ever promised replays
unchanged in the mirror: flat pairs read exactly 0.0 (zero-energy
overlaps score 0 and tie to lag 0), an all-NaN partner reads NaN
(no finite pair anywhere), S11-01's offset square reads 25 samples
(the normalized score is offset- and gain-invariant per lag — the
DC law holds a fortiori), and R127's 2.4-sample seasonal card keeps
its numbers clean and NaN-sprayed. Nothing about peak SELECTION
changed: aliases remain the caller's maxLag law, as every card
already observes. mirror_r127's A-09 section keeps R127's own
verdicts as history and says so; mirror_r145 owns the current law.

Battery note: R33's static pin named the covariance sum literal
as the S11-01 score; it followed the mechanism to the normalized
score in this same round (its law — mean-centered, overlap-
normalized, never the raw DC-biased product — holds a fortiori).

Laws pinned by check R145 (#411) + mirror_r145 (18 laws).
==============================================

==============================================
R146 — metrology reads the filtered signal, not the window (V3 B-01) [R282.247]

From the bench-updated audit (new findings B-01/B-02, C-01..C-03;
C-02 parked on a firmware question only the owner can answer,
C-03 is an evidence note for the parked U1, B-02 IS the parked
U5). B-01 was the clear, high-confidence item, and the tree
agreed with it verbatim: RenderEdited's own comment recorded
the jump — "RMS 0.7081 for the demo, not the windowed frame's
0.4336; once edited, the edited IFFT frame (as documented)" —
and the worker's masked path (the half the report had not read)
carried the identical disease via maskedFrame. Analyze's law
was already written in its own comment ("the metrology
reference is the signal itself, never the windowed frame");
the two edited-spectrum call sites were the only violators
(censused: MeasureFromSpectrum has exactly three production
consumers — Analyze and these two).

Adjudication of the fix shape. The report's preferred cure (a
second editor over the un-windowed spectrum) and its cheap
sibling (parseval rescaling) were both weighed against the
tree: every mutation the editor exposes is a per-bin complex
gain (ApplyMask, ScaleBin, RotateBin — nothing additive), so
the edit HAS a transfer function, G[k] = Edited[k]/Original[k],
well defined at every bin (an exact-zero original cannot gain
energy multiplicatively and takes gain 1). The professional
definition of "the filtered signal" is then unambiguous: apply
G to the transform of the raw block and invert. That is
SpectrumEditor.ToFilteredWaveform(rawBlock) — one forward
transform, N/2+1 complex divisions, the existing inverting
helper; an unmodified editor returns the block itself to
1e-12 (G is exactly 1+0i in floating point when Edited ==
Original). The parseval shortcut was rejected on principle:
it estimates the energy of a signal it refuses to build, and
the built signal is what the bench (and someday U5's export)
can actually verify. Both metrology sites now hand the
filtered raw-domain frame to MeasureFromSpectrum; the
windowed ToWaveform remains what it always legitimately was —
the compensated display reconstruction (its three remaining
consumers are all display-domain, censused).

Measured (mirror_r146 + the new FftEditorTests section L
cards): the report's acceptance fixture — 1 kHz sine + DC
under Hann, one distant bin at gain 0.999 — reads RMS and DC
within 0.5% of the raw truth through the new path, where the
old path reads DC halved and RMS at x0.61; zeroing the tone's
mainlobe through the transfer collapses RMS to |DC| (the
transfer is real filtering, not a cosmetic rescale); a bin
rotation leaves both readings invariant; a leaking
(non-bin-centered) tone tracks the raw RMS within 1%.

Battery archaeology: two older checks (R258's worker-measure pin,
R282aq's duplicate-death pin) named the old call text
(..., maskedFrame,); both laws still hold — the worker still
owns the masked measure and the unmasked frame still aliases
the fresh analysis — so the pins followed the argument to
maskedMetroFrame in this same round.

Laws pinned by check R146 (#412) + mirror_r146 (12 laws).
==============================================

==============================================
R147 — Wire format v2: CRC-16 + the stall seam (V3 C-01) [R282.248]

The report filed C-01 as three smells on the Wire-only path:
CRC-8 too weak (a forged frame survives resync with odds
1/256), a fake length byte stalls the decoder while real
frames queue behind it, and per-byte copy costs. The owner,
asked which CRC, said CRC-16 "is better, isn't it? — you go
by the standard." He is right, and the reasoning is recorded
here so the format's future readers don't relitigate it: this
skeleton is the byte-level contract Phase 9 firmware will
speak, and today NOTHING shipped speaks it (the real boards
run the ENF datagram protocol; the census found every Wire
encoder/decoder pair in-tree and symmetric through
FrameCodec — WireSource/WireSelfTest/StreamSimulator encode,
WireDevice decodes). A format change is free exactly once:
now. After Phase 9 it would cost a version negotiation.

The standard's answer at this frame size (<= 263 bytes on the
wire): CRC-16 with a good polynomial. Chosen: CRC-16/CCITT-
FALSE — poly 0x1021, init 0xFFFF, MSB-first, no reflection,
no final xor; check value 0x29B1 for "123456789", stated in
the file header and bench-pinned so firmware has an
unambiguous contract. It covers type..payload exactly as the
CRC-8 did and is stored little-endian like the sequence
field. Proof strength, measured not asserted: EVERY 1-bit
and 2-bit corruption of the golden frame is rejected (3240
exhaustive cases in the mirror), and the random false-accept
falls to 1/65536. Overhead grows 7 -> 8 bytes; the 255-byte
payload budget (and WireProtocol's chunk math) is unchanged.

The stall: Drain stops at an incomplete head whose length
byte promises bytes that may never come; on a silent wire
that is forever. The cure respects the decoder's time-free
design — FrameDecoder.ExpirePartial() surrenders ONE head
byte (counted in DroppedBytes like any other) and re-drains,
returning whatever completes; the decision of WHEN belongs
to the transport, and WireDevice's pump now calls it after
~100 consecutive silent polls (its loop already sleeps 1 ms
per empty poll). In-tree encoders write frames atomically,
so 100 ms of silence can only be facing garbage. Costs: the
bitwise CRC through IList<> became a 256-entry table built
from the polynomial; Push bulk-adds its slice; the payload
copy is one CopyTo. The ring-buffer rewrite was weighed and
skipped — pending is bounded by one max frame (~264 bytes);
that rewrite belongs to U1-rate evidence.

Compatibility honesty: there is no version byte in the
layout (the type byte is the channel id) and none was
invented; a literal v1 golden fed to the v2 decoder is
bench-pinned as rejected-but-harmless (counted corrupt, the
v2 frame behind it decodes). The golden vectors moved:
454E0A0207000102CF8E (type 0x0A, seq 7, {01,02}) and
454E00000000C084 (empty) — mirror-derived, never hand-typed.
The Random(99) 1000-byte flood card was the one behavioral
risk (pending dynamics differ under +1 overhead); the mirror
replays the card's exact byte stream through the
bench-verified .NET Random port under BOTH format versions —
the post-flood golden decodes exactly once either way, so
the card stands untouched.

Laws pinned by check R147 (#413) + mirror_r147 (20 laws).
==============================================
