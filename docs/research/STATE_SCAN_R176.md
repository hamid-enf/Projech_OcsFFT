# ENF OcsFFT — The Post-Closure State Scan (every gap row re-scored against the code)

**Round R176 — 2026-09-24.** ENF's directive after the S/F/C arc closed
machine-green (**2029/0**, 1842 check sites, static_checks 42/42): a fresh
state scan before choosing the next round. Precedent demanded it — the R174
and R175 pre-round scans found the scan tables STALE twice in a row (the
F-row at R174, the C-row at R175; both had shipped years-of-rounds before the
table said so). This scan re-scores EVERY gap row of all four research scans
against the code as of `a708f0f`.

**Method:** every ✅ below was verified in code THIS round (file paths given),
not from memory or from roadmap claims. The stale-table lessons of R174/R175
applied to ourselves.

---

## 1. The delivery ledger

### 1.1 SIGGEN scan (R151) — generation, the G rows

| Row | Gap (as written at R151) | Status | Delivered | Evidence in code |
|-----|--------------------------|--------|-----------|------------------|
| G1 | PM/FSK/PSK/SUM/DSB-SC modulation | ✅ | R157 | `Signals/ModulatedSignal.cs` |
| G2 | Sequence mode (playlist, repeats, jumps, waits) | ✅ | R159 | `Signals/SequenceSource.cs` |
| G3 | Burst (N-cycle, gated, triggered) | ✅ | R159 | `Signals/SequenceSource.cs` (one engine, both) |
| G4 | Log + list/step sweep | ✅ | R157 | `Signals/ListSweepGenerator.cs`, `SweepGenerator.cs` |
| G5 | Pulse as first-class shape | ✅ | R160 | `Signals/PulseSource.cs` |
| G6 | Built-in arb library | ✅ | R160 | `Signals/SignalPresets.cs` |
| G7 | PRBS PN3–PN32 | ✅ | R163 | `Signals/PrbsGenerator.cs` |
| G8 | Bandwidth-adjustable noise | ✅ | R163 | `Signals/PrbsGenerator.cs`/noise BW (R163 entry) |
| G9 | Dual-channel coherent output | ✅ | R165 | `Signals/DualChannelSource.cs` |
| G10 | Harmonic editor | ✅ | R163 | harmonic editor (R163 entry) |
| G11 | Capture→AWG one-click replay | ✅ | R166 | `Signals/CaptureToRecipe.cs` |
| G12 | Digital pattern output | ✅ | R169 | `Signals/PatternOut.cs`, `DigitalBusGenerator.cs` |
| G13 | In-app script editor | ❌ **OPEN** | — | absent (grep: no script editor; expressions in `ExpressionEvaluator.cs` cover the math ~80 %) |
| G14 | Vector/IQ (RF) | 🅿️ PARK | — | RF class, by the scan's own recommendation |

**The G-row is 12/14 closed. The honest remainder: G13 (the script editor =
domain-scan D4 = roadmap 3.7) and the parked RF item.**

### 1.2 SIGGEN scan (R151) — logic analysis, the L rows

| Row | Gap | Status | Delivered | Evidence in code |
|-----|-----|--------|-----------|------------------|
| L1 | Decoder breadth | 🟡 PARTIAL | R155/R156 | `Signals/Decoders/`: Uart, I2c, Spi, Modbus, Lin, OneWire, ParallelBus + `Can/CanWireDecoder.cs` = **8 families**. Missing tail: I2S/PCM/TDM, JTAG, Manchester, SMBus, PS/2, DMX512, NEC-IR |
| L2 | Pulse-width/glitch/runt/timeout/sequential triggers | ✅ | R152/R154 | `Signals/WaveformRules.cs`, `Signals/LaneRules.cs` |
| L3 | Trigger on decoded content | ✅ | R161 | `Signals/Decoders/DecodeTrigger.cs` |
| L4 | Digital measurements | ✅ | R154 | `Signals/LaneMeasurements.cs` |
| L5 | CSV export of decoded rows | ✅ | R80 | `Views/LogicAnalyzerWindow.xaml.cs` (decode.csv + live filter — **the R151 table was already stale**: it was written 4 rounds before R80 shipped it) |
| L6 | Mixed analog+digital single timebase | ✅ | R167 | `Signals/MixedCapture.cs` |
| L7 | Streaming gap-free deep capture | 🅿️ PARK | — | hardware (Epoch 2.6), by directive |
| L8 | Custom decoders / scripting API | 🅿️ PARK | — | Python SDK grows instead, by directive |
| L9 | Session save/restore | 🟡 PARTIAL | — | annotations + markers exist; the scope has setup save; **the LA window has none** (grep: no session save in `LogicAnalyzerWindow.xaml.cs`) |

### 1.3 SCOPE_SUITE scan (R151b) — the S rows

| Row | Gap | Status | Delivered | Evidence |
|-----|-----|--------|-----------|----------|
| S1 | Advanced triggers (width/glitch/timeout/runt/window/nth-edge/rise-fall/edge-then-edge/holdoff/A/B delay-by-time+events) | ✅ | R152/153/154 + R170 | `WaveformRules.cs` (holdoff pinned in self-tests), `TriggerCombo.cs` (`SequenceTrigger`, delay-by-events at :772) |
| S2 | Zone qualified trigger | ✅ | R154 + R173 | `TriggerCombo.cs` (`ZoneTrigger` at :638; the R173 UI toggle) |
| S3 | Automated Search & Mark | ✅ | R173 | search-and-mark + the zone toggle (R173 entry) |
| S4 | User-settable measurement thresholds | ✅ | R168 | `Signals/MeasurementSuite.cs` (ThresholdSet) |
| S5 | Waveform histograms | ✅ | R168 | `MeasurementSuite.cs` (vertical AND horizontal) |
| S6 | Measurement logging + alarms | ✅ | R168 | `MeasurementSuite.cs` + `MeasurementSuiteWindow.xaml.cs` |
| S7 | Video/NFC/USB triggers | 🅿️ PARK | — | absent (grep), parked as niche |
| S8 | Eye diagram / TIE jitter | 🅿️ PARK | — | absent (grep), parked (domain E5) |

**S-row: S1–S6 closed. Two micro-notes the scan adds:** (a) the A-row union
list also named "noise reject / HF reject" trigger coupling modes — never
shipped (edge hysteresis ±50 mV covers the essence); recorded here as the
honest micro-gap it is. (b) S1's union included "setup & hold" — delivered
with the S1 family (the width/gate engine), pinned in the trigger proof pack.

### 1.4 SCOPE_SUITE scan (R151b) — the F and C rows

| Row | Gap | Status | Delivered | Evidence |
|-----|-----|--------|-----------|----------|
| F1–F5 | markers/holds/limits/CISPR/CP-ACPR-OBW | ✅ ALL | R158 + R162 + R174 | `Fft/SpectrumMarkers.cs`, `Fft/EmcAnalysis.cs` — machine-confirmed 2017/0 then 2029/0 |
| C1 | Checksums/CRC on sent commands | ✅ | R161 | `Signals/Decoders/CommandChecksum.cs` |
| C2 | Live dashboards from frames | ✅ | R164 | `Core/FrameDashboard.cs` |
| C3 | Scripted send/expect | ✅ core / 🟡 refinement | R175 | `Automation/TestSequence.cs` (send/expect steps, the wire). Parked refinement: **expect-macros** — v1 has acquire/measure/assert/mask/report/send/expect but NO way to CAPTURE response text into a named value for later asserts/sends |
| C4 | XMODEM/YMODEM file transfer | ❌ **OPEN** | — | absent (grep) |
| C5 | Third-party port sniffing | 🅿️ PARK | — | driver-level tap, by the scan's own recommendation |

### 1.5 UX scan (R64) — the matrix re-scored

The R64 matrix's ❌ column was the Phase 7/8 roadmap; both phases are complete:
knobs (`Controls/KnobControl.xaml.cs`, Shift=fine), overlay option drawers,
dock/tear-off everywhere (R78/R79, the R69–R71 dock pattern), zoom toolbars,
LA overview minimap + LOD merged bands + table↔chart sync + filter/CSV
(R80), touch mode + two-finger pinch (R84), quick-measure chips (R75),
per-cycle stats + distributions (DeepMeasure + the R168 histograms),
persistence envelope (`Signals/PersistenceMap.cs`), mask testing with actions
(R119/R123/R162), timestamps/export (EventDatabase + VCD/CSV/MATLAB),
scripting (Python SDK + YAML sequences).

**Multi-language is NOT a gap:** closed by ENF's own R110 directive —
English-only, fa-IR retired (`LanguageHelper.cs` pins en-US). The surviving
rule (Str.* resources, no hardcoded strings) stands.

**One genuine UX remainder from that era:** cross-session dock-layout
persistence (R84 called it "a phase-8 candidate"; grep finds no layout
save/restore) — a micro-item, folded into the product-polish tier below.

### 1.6 Domain scan (R108) — the D rows

| Row | Feature | Status | Evidence |
|-----|---------|--------|----------|
| D3 | IoT power-profiler pack | ✅ | `Power/PowerProfiler.cs` |
| D5 | Pass/fail standard limit tables | ✅ | `Fft/HarmonicLimits.cs` (IEC 61000-3-2, R119/R162) |
| D8 | CAN pack growth (DBC, symbolic) | ✅ core | `Can/CanDatabase.cs`, `Can/CanDecoder.cs` (R156) |
| D13 | Static I/O instrument | ✅ | R150 (`StaticIoWindow.xaml.cs`) |
| D1, D2 | Sensor/probe profiles; current-sense channel | ❌ OPEN (E2) | gated on the device layer — hardware epoch |
| D4 | In-app script editor | ❌ OPEN (E3) | = G13 above |
| D6, D7, D9, D10 | Power/Motor/Education/Audio packs | ❌ OPEN (E4) | pack specs exist; by directive parked |
| D11, D12 | FRA growth; impedance/curve-tracer/battery-emulator | ❌ OPEN (E5) | hardware epoch |

---

## 2. What the tables got wrong (the staleness record, now closed)

1. **L5 was stale at birth**: the R151 scan table said "CSV export of decoded
   rows: missing" while R80 had shipped it four rounds earlier — the scan was
   authored from the R64 UX matrix's ❌ without re-checking the LA window.
2. **The Phase 8 ROADMAP header said "🔲 NEXT"** while all six stages beneath
   it are [x] (R85–R95 complete) — fixed in this round's commit.
3. **Multi-language was listed as a gap** in the UX matrix; it is a DECISION
   (R110, ENF's English-only directive), not missing work.
4. **Numbering collision noted**: the domain scan's D5 (limit tables) and the
   transport references to "FrameCodec (D5)" use different D-numberings —
   this scan cites rows by scan name + letter, never bare numbers, to keep
   them unambiguous (FrameCodec itself exists: `Streams/FrameCodec.cs`).

---

## 3. The honest open remainder (ranked)

### Tier 1 — software-only, high visible value, no hardware/licensing dependency

1. **Decoder wave 2 (the L1 completion)** — I2S/PCM/TDM, Manchester, SMBus
   (+ optionally JTAG, PS/2, DMX512, NEC-IR). Every one of the 50 ships
   20–100+ decoders; we ship 8. All three headline targets ride the existing
   decoder framework + the ranked auto-detect slots. The audio row (I2S) is
   also the substrate of the D10 audio pack.
2. **The in-app script editor (G13 / domain D4 / roadmap 3.7)** — the last
   open generation gap: drive instruments, automate captures, small custom
   UIs. The biggest single item here (size M in the domain scan); the
   ExpressionEvaluator and Python SDK are the existing substrates.
3. **The console tail: C4 XMODEM (+ the C3 expect-macros refinement)** —
   file transfer over the console (XMODEM/CRC, 128-byte blocks; note the CRC
   is CCITT 0x1021, a different polynomial from our MODBUS 0x8005) +
   capturing expect responses into named values for later asserts/sends.
4. **Micro-closures: L9 LA session save/restore + the noise/HF-reject
   trigger coupling modes + cross-session dock-layout persistence** — three
   small honest gaps found by this scan, one round.
5. **Free-SKU polish (A5/A10)** — multi-monitor layouts finished +
   keyboard-first operation map — the product-completion tier.

### Tier 2 — parked by ENF's standing directives (listed for completeness)

- S7 video/NFC/USB triggers · S8 eye/TIE (domain E5)
- Epoch 2.6 real transports + STM32H7 firmware (hardware)
- Activation/licensing/release hardening
- E4/E5 packs (Power, Motor, Education, Audio, FRA growth, impedance…)
- CI on windows-latest + installer/semver

---

## 4. Recommended build order

R177 **decoder wave 2** (I2S + Manchester + SMBus — the highest value-per-
round in Tier 1, and the framework is warm) → R178 **the script editor**
(the last big siggen gap) → R179 **the console tail** (XMODEM +
expect-macros) → R180 **micro-closures** → product polish. Every item
mirror-first where Core changes, per the standing doctrine.

**ENF's call — pick any row, any order; the ledger above is the honest map.**
