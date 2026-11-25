# DEBUG BRIEF — R282as (the drain-off-UI round) — THE PARALLEL DEBUGGERS' BRIEF

> **WHO YOU ARE:** a read-only debugger. Three of you are working in parallel.
> Your only deliverable is a REPORT (text, delivered in chat). You do NOT
> modify the source, you do NOT commit, you do NOT push, you do NOT create
> branches, you do NOT write files into the repository. If you want to take
> notes, keep them OUTSIDE the repo. The owner's agent (that wrote this
> brief and is implementing R282as) will consume your reports.

---

## 1. THE IRON LAWS (violating any of these voids your report)

1. **READ-ONLY.** No file inside the repository may be created, edited,
   renamed, or deleted by you. Verify with `git status --porcelain` before
   you finish — it must be EMPTY.
2. **Every claim carries its evidence:** file path + line number + the
   quoted code + the exact mechanism (for a race: name BOTH threads, name
   the interleaving, name the corrupt state). "Might be a problem" without
   a failure mechanism is not a finding — it is noise.
3. **Numbers over adjectives.** The house law: «بدون عدد، نه نظریه» — no
   number, no theory. If you claim a cost, compute it (bytes, ms, Hz).
4. **The compiler's eye is the highest authority** the sandbox lacks one —
   so your eye must be the compiler: definite assignment, nullability,
   reachability, overflow, capture semantics, `async` void.
5. **These are the owner's standing orders — do NOT propose breaking
   them,** only report genuine conflicts between them:
   - R282g: the staging grows, never drops («هیچ دیتایی رو نریزی دور»).
   - R282y / trigger paths: untouched, always.
   - Rolling must never freeze on window navigation; Single behaves like
     Run→Stop; DC-shift default ON; FFT shows 3 decimals; the poison-tail
     and #157 are never removed.
   - Presets in Core are untouched; BuildInfo.Tag carries no raw `& < > "`.
6. **Do not run long-lived servers or watchers.** One-shot commands only.
   The static battery takes ~5-6 minutes — run it at most twice.

## 2. THE REPO FACTS

- Repository: `Projech_OcsFFT`, branch `arena/01a0aa09-projech-ocsfft`
  (work ONLY on this branch's tip; `git log --oneline -5` to orient — the
  tip is an R282as-round commit or the R282ar verdict commit `37a8b48`+).
- Layout: `OcsFFT_Solution/src/OcsFFT.Core` (engine: Devices/StreamPump.cs,
  Fft/*, Signals/StreamDrain.cs), `OcsFFT.App` (Views/OscilloscopeWindow
  .xaml.cs ~19k lines — the scope), `OcsFFT.Charting` (SimpleLineChart
  .xaml.cs — the chart + the mirror), `OcsFFT.Transport` (EnfProtocol.cs).
- Read-only checks you may run (from the repo root):
  - `python3 tools/static_checks.py` → expect `all 196 checks passed`
  - `python3 tools/struct_scan.py` → expect `285 files, ALL BALANCED`
  - `python3 tools/wrap_audit.py` → expect 0 overflowing rows
  - any single `python3 tools/mirrors/mirror_r282XX.py` (each prints
    `[PASS]`/`[FAIL]` per check; `mirror_hw_proto.py` needs `selftest`
    as its argument).
  - There is NO compiler here (Windows/net472 on the user's machine only).
    Do not try to build. The console self-test (2860/0) runs on the user's
    machine, not here.
- Logs: `ocsfft-2026-10-06.log` = the LIVE verdict bench (317 lines);
  `docs/logs/bench-2026-10-06-r282ao-443lines.log` = the preserved OOM
  death bench; `docs/logs/bench-2026-10-06-r282an-618lines.log` = the
  preserved FEEE bench. `docs/SESSION_LOG.md` is the full history.

## 3. THE CONTEXT (what just happened — the numbers you must know)

His bench (317 lines, build R282, clean exit) issued three verdicts:
R282ap PASS (the stuck collapse is GONE: 0 stuck episodes, lock/yld/boxs
all 0), R282ao PASS (the growth fence fired 14 times, every rung named),
R282aq PASS on GC (gen2 median 0.0/s — the LOH storm is dead). THE HONEST
FINDING: the FFT tax persists and was NEVER GC — pull medians 969k/555k/
957k per channel (pre-FFT / pane open / after close), the pane-era debt
slope +0.428 M/s/ch, the debt never repays after close (buf 57.56M ->
57.52M flat). THE WALL: the drain is throughput-bound ON THE UI THREAD —
tick self-starves to 109/118/104 ms (pre/pane/post) with the drain phase
owning 85/107/86 ms; the pipeline moves ~2.5k samples/ms alone; 2ch/1M =
1.95 M/s arrival vs a ~2.5 M/s single-thread ceiling = 22% headroom; even
without the pane the drain bleeds +0.044 M/s/ch (a ~50-minute fuse to the
128 Mi staging rung).

## 4. THE ROUND UNDERWAY (what the owner's agent is building — attack THIS)

**R282as — the drain leaves the UI thread** (the architecture's D1). The
plan, so you can hunt its holes:

- Today: `OscilloscopeWindow.OnStreamTick` (a `DispatcherTimer`,
  `TickIntervalMs = max(16, profile.FrameIntervalMs)`) does EVERYTHING on
  the UI thread, rolling mode only (`if (!_running || _triggerMode) return;`):
  registration → the fair pass + the round-robin pass (the drain, ~85-107
  ms) → `ProcessAcquiredChunk` (decimate, acquire-mode, recorder, tap
  feed, mirror feed, measurements) → render.
- Tomorrow: a dedicated long-lived DRAIN THREAD owns the pull + the data
  half of `ProcessAcquiredChunk`; the UI tick keeps only the render
  (`RenderStreamWindow` + viewport pins) and the readouts/census logging.
- THE KNOWN UNSYNCHRONIZED SEAMS (found by recon — confirm and extend):
  1. **The chart mirror has NO lock.** `SimpleLineChart.MirrorAppend`,
     `RenderStreamWindow`, the epoch tables, `_dataSerial++`, `_windowX/Y`,
     `_bucketMin/Max/Has`, the overview envelope, cursor reads — all
     single-thread TODAY by construction. The split needs a gate (or a
     swap protocol); hunt every reader/writer and call site.
  2. **The census/meter counters** (`_chanPulledTotal`, `_drainYieldCount`,
     `_boxSpentCount`, `_drainStuckTicks`, `_drainMsSum/Max`, `_fps`,
     `_acqStats`, `_trendRing`) — written by the drain, read by the status
     path; today same thread. After the split: torn reads/inconsistency.
  3. **Lifecycle**: `StartRolling`/`StopRun`/`AttachPump`(~4858)/
     `DetachPump`(~4880)/window close vs a live drain thread; `_sources`
     registration swap mid-run; `_drainSlice[ch]` buffer ownership.
  4. **WPF affinity inside the drain path**: `ConfigHint.Text` (a
     DependencyObject!) is set in the recorder-failure branch inside
     `ProcessAcquiredChunk` — that must marshal after the split. Find
     EVERY other UI touch in the drain phase (`AppendXyBuffer`,
     `AppendPersistCarry`, the math-channel path, `MathTickAdd`).
  5. **Single-writer state objects** that are safe today only because one
     thread touches them: `_avgers/_envelopes/_chanCfg/_tickMeas/
     _deepBuffer/_drainRound*` — verify no OTHER thread ever reads them
     (cursors, DeepMeasure, the status timer, the overview).
  6. Already thread-safe (verify, don't re-report): `ScopeTapHub`
     (lock-guarded CopyIn/SnapshotLatest), `Log` (lock-guarded),
     `PumpedSampleSource`/`DeviceStreamSource` (own `_gate`), the pump's
     `_growthNotice` handoff (under-gate write, pump-thread fire).

## 5. YOUR HUNT LIST (each item: enumerate call sites, then judge)

- **H1 — the mirror races.** Every field of the per-line mirror state and
  every method that reads/writes it, from any thread (render timer, cursor
  drag, overview, scrollback, the wire-clock readers). Name the gate (or
  the swap) you would use and its lock-ordering vs the pump's `_gate` and
  the tap hub's `_gate`.
- **H2 — the counters.** Which become `Interlocked`, which become a
  snapshot struct under one small gate, which stay thread-affine. The
  census's per-second consistency (`census build=` line) must survive.
- **H3 — the lifecycle.** Stop pressed mid-drain; Run re-pressed before
  the drain thread exits; pump detach while a pull is in flight; window
  close while rolling; the `R282an` run-start fence lines must still fire
  at second zero. Propose the join protocol (and its timeout story —
  a stuck join must never freeze the UI).
- **H4 — the affinity.** Grep the drain phase for every DependencyObject,
  Dispatcher, .Text/.Content/.Visibility touch, and every SciChart series
  call. The render stays UI; the data must not be.
- **H5 — the math/XY/persist/recorder paths.** Do they belong on the drain
  thread (data) or the UI (paint)? `AppendPersistCarry` paints a phosphor
  bitmap — affinity? The recorder does file I/O on the UI thread today —
  moving it is a win; is `_recorder` thread-safe?
- **H6 — the triggered path.** `OnStreamTick` early-returns in triggered
  mode; verify the triggered capture loop shares NO mutable state with the
  rolling drain that the split would now race (the trigger engine is
  UNTOUCHABLE — the round must not move it).
- **H7 — the last two rounds' patches (fresh eyes on fresh code):**
  - R282aq's borrow ctor: `SpectrumEditor` aliases `result.Re/_Im` as its
    originals while `m` aliases `result` — hunt any code path that
    MUTATES `result.Re/Im` (or the editor's arrays) after the borrow, or
    that keeps `_editor` alive past the next frame's fresh editor.
  - R282aq's kernel cache: is the key COMPLETE (does `WindowParams` carry
    anything else that changes the kernel? `Clamp()` semantics — can two
    different wp objects be `==`-equal on the key fields yet build
    different kernels? double `NaN` as a key?), and is capacity-6 eviction
    correct under two concurrent misses?
  - R282ap's want-named guards: the `fairWant == 0` continue path, the
    `PartialSlice(ch, 0)` impossibility, the ternary `fairGot == fairWant`
    — construct the interleaving (skew values, hole flags) that would
    still break the rotation, if one exists.
- **H8 — the residual GC diet.** What still allocates per live frame in
  `RunAnalysis`/`PullLiveSnapshot`/`SpectrumResult` (the `originalDb`
  clone, the result object, `Task.Run` delegates, strings)? Size each in
  doubles/bytes at block 4096 and 131072.
- **H9 — open season.** Anything the rounds missed: lock-ordering
  deadlocks the new gates could create (chart gate vs pump gate vs tap
  gate vs UI), `Dispatcher.BeginInvoke` storms, the `_liveTimer`'s
  interval re-arm path, `StopLive` vs an in-flight analysis commit.

## 6. THE REPORT FORMAT (deliver exactly this, in chat, as markdown)

```
# DEBUG REPORT — <your agent id> — <date>

## Executive summary (one paragraph, the three most dangerous findings)

## Findings
### F-01 <short title>
- Severity: P0 (crash / data loss / deadlock) | P1 (wrong numbers on
  screen) | P2 (degraded under load) | P3 (hygiene)
- Where: <file>:<line> (quote the code, a few lines)
- Mechanism: the exact failure path — for a race: thread A does X while
  thread B does Y, leaving Z corrupt; for a logic bug: the input that
  reaches it and the wrong output.
- Evidence: numbers (bytes/ms/Hz), or the bench line that shows it.
- Suggested fix: PROSE ONLY (what to change, not code to paste).
- Confidence: certain | likely | needs-a-bench

## Verified clean (what I checked and found solid — so the next agent
doesn't re-hunt it)

## Disagreements with the round's plan (if any, with mechanisms)
```

Severity honesty: a P0 without a complete mechanism is a P3. Reports that
respect the laws get consumed; noise gets ignored.

## 7. WHAT NOT TO REPORT

- Style, naming, formatting, comment language. (Not your mission.)
- Architecture taste without a failure mechanism.
- Proposals that break the owner's standing orders (Section 1.5).
- Anything you could not tie to a line of code in THIS branch.
