# Power Lab — Simulation Time Research (Phase 1: up to 100 MHz)

Date: 2026-12-17 · Branch: `arena/1b6eead4-projech-ocsfft`
Status: research for the simulation engine round (owner request: «تحقیق و بررسیش بکنیم»)
Companions: `POWER_SCHEMATIC_LAB_TOP20_RESEARCH.md`, `POWER_SCHEMATIC_LAB_REQUIREMENTS_V1.md`

---

## 1. The requirement, in the owner's words

> کاربر باید بتونه رویدادها رو **به تفکیک ثانیه** ببینه، ولی محاسبات باید واقعی باشه
> (غیرایدهال، با زمان و نرخ‌های واقعی). هدف فاز ۱: **تا ۱۰۰ مگاهرتز**.

Decoded into testable statements:

1. **R-TIME-1 — Viewer seconds are seconds.** Events shown to the user are
   placed on a wall-clock timeline: one viewer second is one real second at
   playback rate ×1 (with rate control around it).
2. **R-PHYS-1 — Engine time is real time.** Inside the computation, time is
   physical: a 100 MHz square wave has a 10 ns period, an RC with τ = 3.5 ns
   behaves like an RC with τ = 3.5 ns, and the *same* netlist that would
   produce a given waveform in ngspice produces that waveform here.
3. **R-BW-1 — Phase-1 bandwidth: ≤ 100 MHz** (period 10 ns) for the circuits
   the user can build and play back.

These three can conflict on a single machine (see §2). The whole point of
this research is to show the conflict is **structural, not accidental**, and
to pick an architecture that satisfies all three *honestly*.

---

## 2. The arithmetic of 100 MHz (why a naive loop cannot work)

| Quantity | Value at 100 MHz |
| --- | --- |
| Period T | 10 ns |
| Display refresh (UI) | ~16.7 ms per frame (60 Hz) |
| Viewer seconds wanted | 1 s of wall time |
| Sim events in that second | ≥ 10⁸ edge pairs (a plain square wave) |
| Physics-faithful dt (10–100× under the shortest feature) | 0.1 – 1 ns |
| Internal steps per viewer second | **10⁹ – 10¹⁰** |

A managed C# step loop cannot execute 10⁹–10¹⁰ circuit solves inside the
same wall second (order-of-magnitude: even a 1 µs/step kernel — already
optimistic for a nonlinear solve — needs 10³–10⁴ s for that window). So
"the engine computes in real time while the user watches real time" is
**impossible as stated** for phase 1. The requirement must be — and can be —
satisfied by *decoupling the two clocks* (§3) exactly the way instruments
and simulators already do.

**Decision rule for phase 1:** the engine never races the wall clock. It
either (a) precomputes a window and plays it back through a clock mapping,
or (b) computes ahead of the clock with a bounded step budget and lets the
viewer run at whatever rate the machine can honestly sustain — never
silently dropping physics to keep up.

---

## 3. Two clocks, one mapping (the core design)

```
wall clock:  t0 ──────────────────────────────► now (real seconds)
                 rate × (now − t0) + pauseOffset
sim clock:   ts ──────────────────────────────► t_sim (physical seconds)
```

- **Playback rate** `rate ∈ {0, ×0.1, ×1, ×10, …}` maps wall time to sim
  time: `t_sim = rate · (now − t0) + pauseOffset`. At `rate = 1`, one wall
  second advances the simulation by exactly one physical second — R-TIME-1
  holds by construction.
- **R-PHYS-1** is about *what is being advanced*, not how fast: the state
  at `t_sim` must be the state a physical circuit has at that instant.
  That is guaranteed by solving the real equations (§5), never by
  interpolating "as if" events happened.
- **Pause / single-step** fall out naturally: freeze `t_sim`, advance it
  by one UI tick or one event on demand.
- **What the user sees at ×1 with a 100 MHz source:** the viewer cannot
  draw 10⁸ edges per second — *neither can a real oscilloscope*. A real
  scope shows the envelope/band with intensity-graded persistence (§4).
  Our scope does the same: the **display** is intensity/envelope-based,
  the **data** underneath is full-rate and physical. "Events per second"
  then means: the event *timeline* is real (each edge has its physical
  `t_sim`), and the display presents them the way a real instrument
  presents what it cannot literally draw.

---

## 4. What real instruments do (borrowed authority)

### 4.1 Real-time vs equivalent-time sampling (Tektronix)

Tek's application note defines two bandwidths: *analog bandwidth* (input
path) and *real-time bandwidth* = sample rate ÷ 2.5 (samples per period
needed for faithful reconstruction). **Equivalent-time sampling** acquires
signals up to the analog bandwidth *regardless of sample rate* by
accumulating samples across many triggers — but it **requires a
repetitive signal** and cannot represent single-shot events [1][2].

*Mapping to us:* precomputed playback is our "ETS": we reconstruct a
high-frequency waveform from a full-rate record, not from a per-frame
solve. The corollary ETS teaches us: **single-shot/transient events must
come from the real-time path** — i.e. anything the user changes (a switch
flip, a fault) invalidates the record and triggers re-simulation of that
window, exactly as a scope re-arms its trigger.

### 4.2 Display decimation: millions of points → ~1000 columns

Scopes store up to millions of samples but display ~1000 horizontal
pixels. The standard solutions:

- **Plot every point into its pixel column** and map overlap density to
  intensity (Tek: "many points plotted on top of each other … mapped into
  an intensity variation"; Keysight: all 8 M points drawn across 1000
  columns) [3][4].
- **Max–min (envelope) decimation per pixel:** for each pixel column keep
  the minimum and maximum of the samples inside it. This keeps a
  one-sample glitch visible in 10⁶ points and renders an over-range sine
  as a solid band with no aliasing — "simple decimation … leads to
  aliasing artifacts" and must not be used [5][6].
- **Redecimate on every zoom/pan from the full record** — zooming in
  reveals the actual samples again (LabVIEW practice) [5].

*Mapping to us:* the Power Lab scope viewer must (a) keep the full
waveform in memory/file, (b) decimate **at draw time** to ≈2× pixel width
using min–max pairs, (c) never subsample with `x[::k]`. This is a
pure display transform — it changes nothing about R-PHYS-1 because
measurements and event detection always read the full record (Tek notes
that scopes which measure from display points give zoom-dependent
wrong answers — we will not do that) [3].

---

## 5. Engine options for phase 1

### 5.1 ngspice as a subprocess (truth runner)

Our netlist format already *is* ngspice syntax (`NetlistBuilder` emits
`.tran`-ready SPICE, `FormatSpice`, ambient `.temp` already appended from
the project-wide `AmbientConditions`). The transient control line gives us
the knobs we need [7]:

```
.tran tstep tstop <tstart <tmax>> <uic>
```

- `tmax` is the **hard ceiling on the internal step** — this is how we
  guarantee dt ≤ T/100 at 100 MHz (e.g. `.tran 0.1n 10m 0 0.1n`).
- `tstep` only controls the *printing/output* increment; the solver picks
  its own steps between them. For a uniform playback grid use ngspice's
  `linearize` command (community-confirmed: "ngspice selects time steps
  automatically … use `linearize` to interpolate onto TSTEP") [8].
- Accuracy knobs that make "non-ideal" real rather than decorative:
  `reltol` (default 1e-3; tightening costs time), `trtol`, `itl4` iteration
  caps — with the known tradeoff "stricter → slower, may not converge"
  [9].

**Precedents already in this repo:** engine subprocesses are not new
(engine-run/analysis flows exist), and `.temp <T>` from the Environment tab
already flows into generated netlists — ambient temperature is wired end
to end today. Known operational risk from the ngspice community: the
minimum timestep is a **fixed ratio** of `maxStep` (`CKTdelmin =
1e-11 × CKTmaxStep`), so over-tight `tmax` cannot be rescued by lowering
the floor further; "timestep too small" aborts are a model/edge problem,
not a knob problem [10].

### 5.2 Native in-process kernel (speed runner)

`Charting.Native` proves native DLL deployment in this app. A native
kernel (C/C++ or similar, built once, P/Invoked) is the only realistic
way to ever *stream* windows near real time without precomputation, and
it gives full control of dt, the step budget, and event callbacks.
Phase-1 scope: the circuit classes the library can build today
(R/C/L/V/I/switch/opamp/MOS/transformer/gnd — still exactly 16 parts).

### 5.3 Recommended split (decision)

| Role | Runner | Why |
| --- | --- | --- |
| **Ground truth / verification** | ngspice subprocess | battle-tested solver; our format already matches; `.tran tmax` enforces bandwidth discipline [7] |
| **Interactive playback** | precomputed record → clock mapping (§3), native kernel later | satisfies R-TIME-1 without lying about R-PHYS-1 |
| **Calibration** | golden netlists run on both | the native kernel is *accepted* only where it matches ngspice within tolerance |

This split is how the requirement is actually met: **ngspice (or the
native kernel) owns physics; the playback clock owns the viewer's
seconds.**

---

## 6. Playback architecture (concrete)

```
[netlist + ambient .temp] ──► ngspice .tran (tmax = T/100 …)
        │ .raw (variable-step)
        ▼
[linearize → uniform grid dt_play] ──► waveform store (full rate)
        │                                    │
        │                          event list (edge detect on full record:
        │                          threshold crossings + timestamps t_sim)
        ▼                                    ▼
[t_sim = rate·wall + offset] ──► 60 Hz UI tick ──► min–max decimate
                                                 to pixel columns → scope
```

1. **Run phase.** Button "Run": build netlist (already exists), append
   `.tran` sized to the requested window with `tmax ≤ T_min/100`,
   launch ngspice, parse `.raw`, linearize to a uniform grid.
2. **Store phase.** Full-rate record per probed net + an event list
   (timestamped edges). Memory math: 100 ms at dt = 0.1 ns = 10⁶
   samples/net × 8 B = 8 MB/net — fine; 1 s = 80 MB/net → window cap or
   file-backed store, decided by the M1 spike measurement (no invented
   numbers here — we benchmark, we do not guess).
3. **Playback phase.** A `DispatcherTimer` at UI rate computes `t_sim`,
   slices the record, min–max-decimates to the plot width (§4.2), draws.
   Rate control and pause/step operate on the mapping only.
4. **Event view.** The event list is the literal answer to «به تفکیک
   ثانیه»: a table/strip of edges with their physical timestamps; the
   viewer groups them per wall second at the current rate (per second of
   *sim* time at ×1).
5. **Interactivity.** Any schematic edit or control change invalidates
   the record for affected windows → re-run (re-arm), like a scope
   trigger — never patch the record by hand.

---

## 7. What "non-ideal / real" must contain (honesty checklist)

Grounded in the requirements doc; each item maps to something already
present or explicitly queued:

| Non-ideal aspect | Status |
| --- | --- |
| Project-wide ambient temperature → `.temp` in engine | **done** (`AmbientConditions`, schema 2) |
| Real device models (level-1 MOS, opamp macromodel, transformer) | queued (requirements §H-02, model quality risk) |
| Source/load series resistance, wire resistance | library growth — *not* this round (16-part freeze) |
| Switch on/off resistance + transition time | `R{ref}` switch exists (0.001 Ω); edge time = model detail |
| Solver tolerances (`reltol`/`trtol`) as user-visible "accuracy" | phase-1: fixed engineering defaults, documented [9] |
| Device temperature coefficients, Monte-Carlo tolerances | post-phase-1 |

---

## 8. Milestones (spike-first)

| # | Spike | Exit criterion |
| --- | --- | --- |
| M1 | ngspice subprocess end-to-end: netlist → `.tran tmax=T/100` → `.raw` parse → plot | one RC divider + one 100 MHz source window renders; **measured** steps/s and MB/s recorded here |
| M2 | Uniform grid + min–max decimated scope over the record | 10⁶-sample record draws at 60 Hz; single-sample spike still visible |
| M3 | Playback clock: rate ×0.1/×1/×10, pause, step, event list | a 100 MHz square wave plays with real-second event grouping |
| M4 | Native kernel prototype + benchmark vs ngspice | steps/s table; golden-case agreement within tolerance |
| M5 | Non-ideal loop: ambient → engine verified on temperature-sensitive model | `.temp` changes the waveform measurably |

---

## 9. Risks

1. **Timestep-too-small aborts** at aggressive `tmax` with sharp edges —
   known fixed-ratio floor [10]; mitigation: model edge times ≥ 10·dt and
   keep `tmax` at T/100, not T/1000.
2. **Window memory/time** at 1 s × 100 MHz — bounded by the M1
   measurement; until then the UI caps windows honestly (no silent
   truncation).
3. **Model quality** (H-02) — playback fidelity is bounded by the models;
   golden-case calibration (§5.3) is the guard.
4. **Subprocess hygiene on Windows** — reuse the existing engine-run
   patterns (temp files, timeouts, structured outcomes) rather than
   inventing new ones.
5. **Scope creep toward "true real-time streaming"** — explicitly *out*
   of phase 1; the architecture leaves the door open (native kernel +
   bounded step budget) but never blocks on it.

---

## 10. "Watch 100 MHz happen inside one second" — the direct answer

The owner's clarification: *the circuit must behave physically at its own
time scale (a moment may be 100 ns; phase-1 max 100 MHz), but what I want
to SEE is the second — 100 MHz unfolding across one wall-clock second. I
don't know if that is possible; my words don't have to be confirmed.*

**It is possible — and it is exactly what real instruments already do.**
The answer has three layers, each honest:

1. **Engine layer — physical, untouched.** The solver advances real time
   with dt ≤ T/100 (§5). A 100 MHz source really has a 10 ns period
   inside the computation; nothing about the viewer changes that.
2. **Clock layer — the mapping (§3).** `t_sim = rate × t_wall`. At
   `rate = 1`, one wall second carries one physical second — the record
   contains every one of the ~10⁸ edges of that second, each stamped
   with its physical timestamp. "100 MHz during one second" is literally
   in the data.
3. **View layer — what a screen can draw.** A 60 Hz screen paints ~10⁶
   pixel-operations per second; it cannot draw 10⁸ distinct edges per
   second — **neither can any oscilloscope** (§4). The view therefore
   shows what a scope shows: min–max/intensity envelope per pixel, plus
   an event list you can scrub. Every edge remains individually
   addressable (click the timeline → jump to that timestamp) even when
   the drawing is an envelope.

**Seeing individual cycles is a clock problem, not a physics problem.**
Cycles visible per wall second = f × rate. For 100 MHz you slow the
clock (rate ≈ 10⁻⁶…10⁻⁷ puts individual cycles on screen); for the
owner's 100 Hz example, rate ≈ 0.01 shows millisecond-scale motion
comfortably. Nothing is faked at any rate — the same record is read
through a different mapping.

## 11. Electron-flow animation (planned): prior art + physics honesty

The owner wants animated charge flowing along the wires, with speed
factors ×10 / ×100 / ×1000 (simulate 10 s / 100 s / 1000 s ahead), and
the ability to SLOW the clock to watch electrons crawl (e.g. a 100 Hz
source viewed at millisecond scale).

### 11.1 Prior art — the two-slider insight (Falstad/CircuitJS)

Paul Falstad's circuit simulator — the reference implementation of this
idea — animates **yellow dots on the wires: direction = conventional
current, speed and density ∝ |i|** [11][12]. The decisive design detail
is that it exposes **TWO INDEPENDENT controls** [11]:

- **Simulation Speed** — how fast simulated TIME advances (slow down a
  10 MHz oscillator to watch its cycles; speed up a slow RC charge);
- **Current Speed** — how fast the DOTS move, purely a display factor,
  "in case the currents are so weak (or strong) that the dots are moving
  too slowly (or too quickly)" [11].

CircuitJS (the HTML port) keeps both, plus a user **time step** for
high-frequency circuits — smaller step = accurate HF, slower simulation
[13]. We adopt the split verbatim: **playback rate owns time; flow
speed owns the dots.** They never have to agree, and neither one is
allowed to alter the physics.

### 11.2 Physics honesty — what the dots are and are not

Two velocities, nine orders of magnitude apart:

| Quantity | Typical copper value | Source |
| --- | --- | --- |
| Electron **drift velocity** (1–20 A, 1–3 mm² wire) | **0.07 – 0.42 mm/s** | [14][15] |
| **Signal propagation** (EM wavefront on a wire) | **0.6 – 0.98 × c** | [16][17] |

Drift: `v_d = I / (n·A·q)` with n ≈ 8.5×10²⁸ m⁻³ gives ~7×10⁻⁵ m/s at
1 A in 1 mm² [14] — an electron takes about an hour to walk one meter
[15]. Meanwhile the *field* that pushes it races ahead at most of the
speed of light [16][17]. Consequences for our animation:

- **Dots are a visualization of conventional current, not literal
  electron footage** — exactly what Falstad's dots are [11]. At real
  drift speed nothing would visibly move, so a display factor is not
  optional; the owner's ×10/×100/×1000 is the physically informed way
  to do it (and can be labeled "flow visualization ×N" in the UI).
- **Direction = sign(i), density and speed = |i|** — the Falstad law
  [12], read from the SAME waveform record (§6): the animation is a
  pure view transform; it can never disagree with the solved physics.
- **Slow-motion for the 100 Hz example** is just playback rate ≈ 0.01
  (§10) plus the independent dot-speed slider — no special case.

### 11.3 Rendering plan (WPF, 60 fps budget)

1. Precompute per-wire cumulative arc lengths once per rebuild
   (O(points)); dots are dashes at phase `φ += i(t)·k·speed·dt_frame`
   along that parameterization.
2. Per frame: update φ per wire (O(wires)), redraw with one pen per
   style — budget ≤ ~5k dash segments/frame, batched; fall back to
   envelope-only rendering when the sheet is dense (dots off = zero
   cost).
3. Both controls are log-scale: playback `0.001× … 1000×`, flow
   `×0.1 … ×1000`, each with presets; changing either NEVER re-solves —
   it only re-maps or re-paints.

## 12. Rate architecture (updated)

| Preset | Wall second shows | Typical use |
| --- | --- | --- |
| ×0.001 | 1 ms of sim | electron crawl, ms-scale events |
| ×0.01 | 10 ms | the owner's 100 Hz example at comfortable scale |
| ×0.1 | 100 ms | slow transients |
| ×1 | 1 s — **physical real time** (100 MHz inside) | the headline requirement |
| ×10 / ×100 / ×1000 | 10 s / 100 s / 1000 s | time-lapse of slow physics (heating, RC drift) |

Event view («رویداد به تفکیک ثانیه») always groups by **sim timestamps**
converted through the current rate — at ×1 that is literally events per
real second. Animation (§11) reads the same record, so dots, scope and
event list can never disagree with each other or with the engine.

## 13. Real-time data-stream architecture (three sources, one contract)

The owner's requirement (round 5): the Power Lab simulation must NOT
become a second oscilloscope. Its three probes are three CHANNELS that
enter the program through the SAME ingestion point where hardware /
internet data already enters — exactly like the ENF simulation board
does today. Start the simulation and a standardized stream appears that
the EXISTING scope and FFT analyzer consume unchanged.

### 13.1 The existing ingestion point (verified against the tree)

- `OcsFFT.Transport` — the transport layer: `ITransport`,
  `SerialPortTransport`, `TcpStreamSource` (the internet/TCP ingress),
  `EnfDevice` (ReliableUdp framing), and `SimulatedEnfBoard` — the ENF
  simulation board that already injects a synthetic device stream at
  the transport level (the pattern to copy).
- `OcsFFT.Core.Acquisition.PlanarAcquisitionContracts` — the
  hardware-independent STANDARD: `SampleCodeFormat`,
  `ChannelLinearMap` (exact affine calibration y = slope·c + intercept
  that commutes with min/max/sum aggregates), planar pyramid storage in
  `PlanarAcquisitionStore`.
- Consumers already reading that contract: `OscilloscopeWindow.LiveFft`,
  `SpectrogramWindow`, the FFT analyzer — the scope is NOT redesigned;
  it keeps consuming frames from the same store.

### 13.2 Three sources, one stream

| # | Source | Status |
|---|--------|--------|
| 1 | External hardware board (`EnfDevice` over UDP / Serial / TCP) | exists |
| 2 | ENF simulation board (`SimulatedEnfBoard`, transport-level fake device) | exists |
| 3 | **Power Lab simulation** (this project) | becomes a producer |

Each source emits frames that satisfy the planar contract: per-channel
`ChannelLinearMap`, sample rate + time base, calibrated sample codes.
A source selector at the acquisition boundary picks the active
producer; every consumer downstream (scope, FFT, spectrogram, logging)
sees ONE standardized stream and needs no source-specific code.

### 13.3 Power Lab as producer (design for the next round)

- The simulation's **3 probes = 3 channels** (probe A/B/C ↔ channel
  0/1/2) — the probes behave exactly like scope probes.
- On **StartSimulation** the engine begins emitting frames into the
  same store the transport writes to (`PlanarAcquisitionStore`, via the
  same call path the simulated ENF board uses); on stop, the producer
  detaches and the stop flows through the existing
  `AcquisitionStopReason`.
- Time base: simulation time ↔ wall time through the rate architecture
  of §12 (rate multiplier), so the scope's real-time view and the
  simulation share one clock story.
- No oscilloscope redesign: the scope simply sees three live channels;
  zoom/decimation/metrology keep working on the standardized record.

### 13.4 Note on "ماسپات"

The owner mentioned the standardized stream may also affect/feed
«ماسپات». The contract makes any consumer a drop-in, but no
Maspat-specific work is scheduled in round 5 — recorded here so the
follow-up round can pick it up.

### 13.5 Round-6 call-path map (verified in the tree)

The exact route a sample takes from "some source" to "every panel" —
this is the answer to *where the data enters*:

1. `IAcquisitionDevice` — the plug point. `EnfDevice` (hardware over
   UDP/Serial/TCP) and `SimulatedEnfBoard` (transport-level fake)
   implement it today.
2. `PlanarLiveSession` — one session per device; each channel is a
   PLANE of the session.
3. `PlanarAcquisitionStore` — the calibrated planar store: affine
   `ChannelLinearMap` per plane, the shared 64-bit wire index G, gap
   ledger. **This is the single ingestion point** the owner means:
   ethernet data, the ENF sim board and (next) the Power Lab sim all
   land HERE.
4. `PlanarChannelStreamSource` — the per-channel view (plane index +
   channel id + configured rate) exposing `IWireIndexedSampleSource` /
   `ILiveSampleSource` / `IBufferedSampleSource` straight from the
   store, zero staging rings.
5. Consumers: `OscilloscopeWindow.LiveFft` (the independent scope
   core — it only knows the stream, never the source),
   `SpectrogramWindow`, `ScopeLogger`, the FFT analyzer.

Scope start law: the user picks the sample rate
(`SelectedSampleRate()`), the run freezes it
(`ActiveSampleRate`/`EffectiveSampleRate`), and the stream delivers at
that rate — exactly "data collected on the rate the run started with".

Round-6 conclusion: the Power Lab engine becomes producer #3 by
emitting its probe planes (probe A/B/C = planes 0/1/2) into a
`PlanarLiveSession` exactly like `SimulatedEnfBoard` does. No consumer
changes. Time display stays in REAL SECONDS by default (the owner's
choice); the ×10/×100/×1000 fast-forward multipliers are a view-layer
option on top of the §12 rate architecture.

## 14. Wire physics contract (round 6 — the >= 95 % law)

The owner's project-wide contract: everything on the sheet behaves
like real physics to AT LEAST 95 % — configurable upward, never
below. `PowerLabWirePhysics` (Core/PowerLab) is the single source of
truth for the wire half; every number below is implemented and
pinned by self-test 15.

### 14.1 Scale law

Resistor pin-to-pin IS 1 cm (the owner's definition). The library
places resistor pins 6 cells apart, therefore:

    1 cell = 10 mm / 6 = 5/3 mm = 1.6667 mm

Wire length = Euclidean path length in cells x CellMm (diagonals
count true length). Selecting a wire shows mm, mil width and the
computed resistance on the status line.

### 14.2 The wire is a PCB track

| Quantity | Law |
|---|---|
| Cross-section | rectangular: width (mils) x 1.378 mil copper (1 oz/ft², IPC reference) |
| Resistance | R = rho20 · (1 + 0.00393·(T−20)) · L / A · humidity, rho20 = 1.724e-8 ohm·m |
| Humidity | +2 % series resistance at 100 %RH, linear from the 50 % reference — documented oxidation approximation, never silently zero |
| Current rating | IPC-2221: I = 0.048 · dT^0.44 · A^0.725 (external), dT default 10 °C, ambient derate 1 %/°C above 20 °C (floor 25 %) |
| Units | mil AND mm, both first-class (Altium carries both; the dock popup has a unit toggle) |
| Default width | 10 mil (standard signal trace ≈ 0.84 A at 10 °C rise, 25 °C ambient); presets 10/20/40/60 mil |

### 14.3 Thermal life and the melt fault

First-order thermal model (the engine ticks it with its own dt):

    stress ← stress + ((I / I_rating)² − stress) · dt / 30 s

* stress < 0.6 → Ok, 0.6–0.9 → Stressed (the line swells 0.4 px),
* 0.9–1.0 → Overload (the line reddens),
* stress >= 1.0 → **MELT**: the wire is drawn CUT (gap + red ticks),
  `SchematicWire.Broken` persists, the netlist drops that connection
  and WARNs `open circuit (wire cut by overload)`.

The simulation does NOT stop — the equations take the hit and the
user sees the cut, exactly the pause-like fault the owner described.
A healthy half-load never approaches the limit.

### 14.4 Colour: cosmetic by law

Four colours (default accent / red / green / blue) from ONE creative
swatch in the top dock — never a row of chips. `ColorArgb` never
enters the netlist, the physics, or the engine. Width changes are
subtle by design (1.4 px + 0.022 px per mil, capped): a detail
between tracks, not an ugly rope.

### 14.5 Export law (why normal wires stay shorts)

Like every schematic editor (LTspice, Altium schematic), a NORMAL
wire exports as an ideal short — that IS >= 95 % real at schematic
level; component models carry the circuit. The wire's physical R/L/C
and thermals are enforced by the engine through
`PowerLabWirePhysics`, and a FAULTED wire exports as a real open.
The contract lives in code; the export stays honest; the engine round
consumes the rest.

## 15. Citations

1. Tektronix — *Real-Time Versus Equivalent-Time Sampling* (application
   note): https://www.tek.com/en/documents/application-note/real-time-versus-equivalent-time-sampling
2. Pico Technology — *Oscilloscope equivalent time sampling (ETS)*:
   https://www.picotech.com/library/knowledge-bases/oscilloscopes/equivalent-time-sampling
3. Tektronix — *Sample Processing in a Digital Oscilloscope* (blog):
   https://www.tek.com/en/blog/sample-processing-digital-oscilloscope
4. Keysight — *What does the scope decimate large amount of acquisition
   data to fit into the display?*
   https://edadocs.software.keysight.com/kkbopen/what-does-the-scope-decimate-large-amount-of-acquisition-data-to-fit-into-the-display-589751878.html
5. NI — *Memory Management for Large Data Sets* (max–min decimation):
   https://www.ni.com/docs/en-US/bundle/labview/page/memory-management-for-large-data-sets.html
6. NI — *Sample Rate and Decimation* (ELVIS III):
   https://www.ni.com/docs/en-US/bundle/ni-elvis-iii-specs/page/samrate.html
7. ngspice manual (mirror) — *.TRAN: Transient Analysis* (tstep/tstop/
   tmax semantics): https://nmg.gitlab.io/ngspice-manual/analysesandoutputcontrol_batchmode/analyses/tran_transientanalysis.html
8. ngspice-users — *tstep in tran* (automatic steps; `linearize`):
   https://sourceforge.net/p/ngspice/discussion/127605/thread/d4afb6ae3c/
9. すきまエンジニア — *Option Parameters for ngspice Transient Analysis*
   (reltol/trtol/itl4/maxstep tradeoffs):
   https://note.com/sukimaengineer/n/nb78528258c64?hl=en
10. ngspice-users — *Minimum time step setting* (`CKTdelmin =
    1e-11 × CKTmaxStep`):
    https://sourceforge.net/p/ngspice/discussion/120973/thread/7339eec613/
11. Paul Falstad — *Circuit Simulator Directions* (Simulation Speed +
    Current Speed sliders, yellow dots = current):
    https://www.falstad.com/circuit/directions.html
12. OKAWAWORKS — *Introduction to the Circuit Simulator "Falstad"*
    (dot speed/direction ∝ current):
    https://note.com/okawaworks/n/n2a6f14047735?hl=en
13. BreadboardHub — *CircuitJS Online: Free Simulator & Tutorial*
    (animated current flow, simulation speed, time step for HF):
    https://www.breadboardhub.com/articles/circuitjs-tutorial-simulate-circuits-free-in-browser
14. Physics Fundamentals — *What Is Drift Velocity? Formula & Examples*
    (1 A in 1 mm² copper ≈ 0.07 mm/s; v_d = I/(nAq)):
    https://physicsfundamentalsz.com/blog/what-is-drift-velocity-in-physics/
15. ElectricalFlux — *Drift Velocity, Amps, and Wire Sizing*
    (12 AWG at 20 A ≈ 0.12 mm/s; HyperPhysics n = 8.5×10²⁸ m⁻³):
    https://electricalflux.com/learn-guides/electricity-movement-electrons-drift-velocity-wire-sizing
16. Wikipedia — *Velocity factor* (cable VF 0.58–0.99 → signal speed is
    a large fraction of c):
    https://en.wikipedia.org/wiki/Velocity_factor
17. TheSanLupeProject — *Speed of Electricity in Copper* (wavefront ~90%
    of c vs drift velocity paradox):
    https://www.thesanlupeproject.org/speed-electricity-copper-drift-velocity

18. Volteq — *IPC-2221 PCB Trace Width Explained* (formula, k
    constants, worked examples): https://volteq.io/guides/ipc-2221
19. Engicalchub — *PCB Trace Width Guide — IPC-2221 Formula*
    (rho(T), copper weights, ambient derate):
    https://engicalchub.com/guides/pcb-trace-width-guide/
20. A2Z Tools — *IPC-2221 Trace Width Calculator (internal and
    external layers)*: https://a2z.tools/pcb-trace-width-calculator
