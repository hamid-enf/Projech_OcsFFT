# R282at-B13 — the three agent prompts (the heap-corruption hunt: the SciChart contract, the forensics, the mitigation)

Hand ONE prompt to EACH agent (three parallel, read-only). The agents do
NOT talk to each other. Bring the three reports back whole — the triage
and the fixes land in one round on the branch.

Repo: github.com/hamid-enf/Projech_OcsFFT, branch
`arena/01a0aa09-projech-ocsfft`, HEAD `275b850` (or newer on the same
branch). Build: .NET Framework 4.7.2 WPF (AnyCPU, runs x64) + SciChart
v8.0.0.27737 (VisualXccelerator DirectX11 or the software renderer, a
config switch). Our chart wrapper:
`OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs`;
the scope: `OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs`;
the transport: `OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs`.

## THE EVIDENCE DOSSIER (every agent gets this; read it first)

THE CRASH CLASS. Under a heavy-churn recipe (2ch at 1 M sample/s; the
user rapidly toggles channels OFF/ON — each toggle restarts the device
stream, giving Run start/finals pairs ~0.5 s apart — and spins the
timebase knob across the big windows 1-2 s), the process dies
natively: Managed Debugging Assistant `FatalExecutionEngineError`,
code `0xc0000005`, exit code `0x80131506`, at the SAME faulting
address `0xf63b1b5e` across sessions, renderer modes and days (NGEN'd
system images share one base per boot). The deaths are probabilistic:
clean runs exist alongside 4+ mid-run deaths in one evening.

THE THREE STACKS (verbatim, the hunt's whole catch):
1. `EnfDevice.EmitFrame` — `double[] analog = new double[raw.Length];`
   (a plain allocation, receive thread)
2. `EnfDevice.OnDatagram` line 1202 —
   `rawChannels[i] = new short[count];` via `UdpDatagramSource.ReceiveLoop:163`
   (a plain allocation, receive thread)
3. INSIDE SciChart: `pointResampler.Execute(_xColumn, _yColumn,
   resamplingParams, resamplingMode, point2DSeries)` — SciChart.Data's
   own resampling pass walking its own columns (render side)
Plus two UI-thread detonations early in the hunt: a
`VerticalLineAnnotation` layout pass and a UI Automation peer.

THE CANARY LAW (our reading — challenge it): every detonation is at an
innocent site; the receive thread (5,600 datagrams/s of array churn =
the process's highest allocation rate) is the CANARY that first touches
the poisoned GC heap, not the criminal. `!verifyheap` has not run yet
(the toolchain fight is below).

THE A/B VERDICT (run by the user, 571-line bench
`docs/logs/bench-2026-10-06-r282at-B11b-ab-571lines.log`): the GPU
renderer (VisualXccelerator) died twice; the SOFTWARE renderer
(`VisualXccelerator disabled by config`) died twice. The renderer is
EXONERATED — the corruption is renderer-independent.

THE MEMORY VERDICT (our own instrument, `mem=` on every census row and
knob line): the process is x64 (`proc=x64` self-reported), private
822-1513 MB stable, managed heap 313-1270 MB, GC healthy (gen2 0-1/s)
through the whole churn. The 32-bit 2 GiB wall theory is DEAD (it was
mine; the instrument killed it).

THE ELIMINATION TABLE so far: our stream path (all managed,
bounds-checked, no `unsafe` anywhere in App/Transport/Core on the
stream path; the mirror ring is lock-guarded managed code written by
the drain worker while SciChart series writes are UI-thread-only) —
audited clean. `Enf.Ffta.dll` — ABSENT from the process (the user
checked; our only P/Invoke with array marshaling never loads; winmm
audio is SignalLab-only, kernel32 GlobalMemoryStatusEx is startup-only).
Remaining suspects: SciChart's Data/Charting layer (in the process in
both renderer modes), the CLR itself, WPF's MILCore, hardware (the
user games heavily on this machine at 31 GB RAM with zero crashes —
hardware is PARKED as unlikely but not falsified).

THE KNOB-RETARGET SIGNATURE: the log is flush-per-line, and the LAST
line before four consecutive deaths was a `Timebase knob ->` line to
the BIG window each time (e.g. `200 ms/div · mirror<=2.31 MS/ch ·
render fifo=2.10 Mpts`) — the retarget territory. The knob triggers
`EnsureRollingRetention` (our mirror ring grows in place, managed) and
`RetargetRenderFifo`, which under the R104c law creates a NEW
`XyDataSeries` per line at the NEXT rewrite and swaps it in.

THE PRODUCT CONTEXT you must not break (the standing laws): no data
loss ever (R282g); no freeze-for-navigation; the live path allocates
nothing per tick (the zero-alloc law, R253-c instruments included);
the drain runs on its own worker thread (R282at part B) writing ONLY
our mirror ring; the composition hook (UI thread) owns the rewrite,
the viewport pin and the heal (`RebuildStreamFromMirror`: series.Clear
+ Append per epoch); the render FIFO's ceiling is 2.10 Mpts = 32 MB per
line; the mirror's ceiling is 4 M samples = 32 MB per line.

THE BENCHES (all in docs/logs/, all with census rows): B7-463, B8-229,
B8b-346, B10b-720, B10c-debug-1433, B11b-ab-571, B12-pageheap-358,
B12b-resampler-102. The census fields: fps/fmax/g50-99/gN/fgap/upd/rnd/
pin/rwr/dmax/tick/tmax/dms/rmax/smax/ovmax/pull/cap/meas/adv/xdrift/utk/
tf/pmax/srs/xq/etk/duty/buf/lag/heal/xe/ep/sinc/fft/fftms/drop/wire/rx/
ser/vis/mir/gen0-2/mem/proc + stall= (B11) + cint= (B8).

---

## PROMPT 1 — THE SCICHART CONTRACT AUDITOR

Question: are WE violating a SciChart v8 threading/lifecycle contract
such that SciChart's own internals corrupt memory? You are auditing
OUR call sites, not SciChart's code.

Audit every SciChart touchpoint on the live path, in
`SimpleLineChart.xaml.cs` first, then the scope's calls into it:
1. THE R104c SWAP (`RetargetRenderFifo`, `EnsureStreamSeries`): a new
   `XyDataSeries` with a new FifoCapacity replaces the old per line at
   the next rewrite. We believe the swap never runs concurrent with our
   own appends (same UI thread) — but the RENDER THREAD's resampler
   (`pointResampler.Execute`) may be walking the OLD series when we
   swap/`Clear()` it. Is that a documented hazard in v8? What is the
   documented-safe way to resize a FIFO series mid-stream?
2. `RenderStreamWindow`'s `series.Clear()` + `Append(xs, ys)` per pass;
   `RebuildStreamFromMirror`'s Clear + per-epoch Append (the heal).
3. `SuspendUpdates` — do we ever use it (search); should the swap and
   the heal ride it?
4. Annotations churn: point markers (a `VerticalLineAnnotation` per
   marker — the FIRST crash's detonation frame!), cursors, gates —
   add/remove cycles per frame or per action?
5. `IsVisible` flips mid-run (our new B11 stall law flips a line's
   visibility from the census's UI tick) — churn-relevant?
6. `SetXRange` per composition frame (the viewport pin) — legal?
7. Any `DataSeries`/`IRenderableSeries` access from a non-UI thread
   anywhere in the solution (search hard; `TryGetDrawnWindow` reads
   from the census — what does it touch?).
8. The FIFO ceiling: 2.10 Mpts per line at 2 lines + the 4 M-sample
   mirror + our DeepRing — is there a SciChart-side practical limit we
   are near (their big-data docs say 10M-1B with resampling)?

Deliverable: a findings table — each row: the site (file:line), the
contract we may be violating (cite SciChart's documented threading/
lifecycle rules, the version we pin: v8.0.0.27737), the severity, and
the concrete fix. End with a verdict on the R104c swap-under-walk
hypothesis: plausible root cause of the resampler detonation or not,
and what evidence would confirm it.

## PROMPT 2 — THE HEAP FORENSICS CHAIR

Question: given every detonation is a plain allocation faulting inside
the CLR's allocator/GC code at a stable address, what EXACTLY is
corrupted, and what is the shortest instrumented path to the criminal?

The user's toolchain fight so far (solve it): in VS2022 debugging a
net472 app, the Immediate window answered `error CS1525` to `.load
sos`, and the Command Window answered `Command ".load" is not valid`.
Deliver the EXACT working procedure: the debug-engine setting (the
legacy engine / Managed Compatibility Mode in Tools → Options →
Debugging → General), the right window at the FEEE break, the quoted
full SOS path fallback, and — if VS refuses — the WinDbg route
(`where /r "C:\Program Files (x86)\Windows Kits" windbg.exe`, attach,
`sxe` setup) with the same commands. Then the command sequence AT the
stop: `.load sos`, `!verifyheap`, `!clrstack`, `!eeheap -gc`, `!pe` —
for each: what it tells us and what we do with each possible outcome
(build the interpretation matrix: bad-method-table object found → its
type is the criminal's neighborhood — enumerate the likely types given
our object graph; heap reads valid → CLR-internal or hardware — what
next, `!gle`, the TEB, the faulting thread's raw stack `k`?).

Then the analysis half: (a) can pure managed C# corrupt the GC heap?
(argue it precisely — bounds checks, the verifier; then who is left:
SciChart's assemblies, WPF/MILCore, the CLR, native drivers — rank the
remaining suspects with reasons tied to the evidence above); (b)
assess the hardware hypothesis fairly given the user's heavy-gaming
stability (games stress different paths; a DRAM fault in a rarely-
touched physical page can spare games and kill us — but the corruption
pattern is highly reproducible under one specific recipe, which argues
software); (c) what would a 20-minute Windows Memory Diagnostic add or
not add, and when is it worth the user's time.

## PROMPT 3 — THE MITIGATION ENGINEER

Question: what do we change in OUR code to stop feeding the churn —
without breaking the standing laws (no data loss, no freeze, zero
alloc per live tick, grow-in-place retention)?

Pressure-test these candidates with arithmetic, in order:
1. FIFO-ONCE: allocate every line's render FIFO at the 2.10 Mpts
   ceiling at `BeginStream` and NEVER retarget mid-run — kills the
   entire R104c swap class. Cost: 32 MB/line held idle at small
   windows (128 MB at 2ch) against an observed 1.5 GB peak on an x64
   process on a 31 GB machine. Check SciChart v8: does a FifoCapacity
   series preallocate eagerly (memory now) or grow lazily (no saving)?
2. SUSPEND-THE-SWAP: keep the adaptive FIFO but wrap the swap (and the
   heal's Clear/Append) in `SuspendUpdates`/`ResumeUpdates` — is that
   documented as making a series swap safe against the walking
   resampler, or only a batching optimization?
3. IDLE-SWAP: perform the series swap only between render passes via
   the composition hook we already own (B8's dam) — the swap can never
   interleave a walk... or can it, if the walk is async on the render
   thread?
4. KNOB COALENCING: debounce the retarget ask (the user's knob storm
   asks 10+ retargets in seconds) — what debounce window, and what is
   the UX law it must respect (the pin floor, the label floor)?
5. The B11 stall law's `IsVisible` flips and the heal's full rebuild —
   churn-relevant under SciChart's lifecycle rules or noise?

Then the REPRODUCIBILITY question, because the crash is probabilistic:
design the acceptance bench — define a churn unit (one toggle pair +
one big-window knob sweep), the soak duration, and the pass/fail
statistics (e.g. 300 churn units over 15 minutes × 3 sessions, zero
deaths = the mitigation holds at 95% confidence given the historical
death rate of ~1 per 50-100 churn units). Deliverable: the recommended
patch plan, ordered, each step with its risk to the standing laws and
its acceptance numbers.
