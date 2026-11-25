# ROADMAP-200 REVIEW — the platform audit (2026-09-19)

**Purpose.** ENF delivered the 208-item platform roadmap («PC-Based Engineering Measurement,
Analysis & Automation Platform»). This document is the honest audit of that roadmap against
what the repository ACTUALLY contains today (verified file-by-file, not from memory), the gap
analysis, and Arena's proposed plan. Nothing here is decided — §10 lists the decisions ENF owns.

**How to read.** §2–§4 are the have/partial/missing inventories (roadmap item numbers in
parentheses). §5 maps the roadmap's own «25 golden cores». §6 is the architectural gap
analysis. §7 is the proposed epoch plan. §8 are Arena's OWN additions (things the 208 list
under-weights or misses). §9 is the explicit park-list. §10 = the decisions.

---

## 1. Vision alignment — the reframe is already our trajectory

The roadmap's thesis — *platform, not oscilloscope; software-first; hardware swaps underneath
a stable abstraction* — is not a course change. It is a confirmation:

- Since Phase 0 the repo's own rule has been **"protocol comes last"** (ROADMAP.md phase 9:
  *"designed LAST, after everything else is tested"*). Phases 0–8 built exactly the layers the
  roadmap's architecture diagram (#205) demands: GUI → instruments → analysis core → capture
  core → device abstraction → transports.
- Phase 8 (R85–R96) was precisely the "software foundation before hardware" investment: a
  935-check deterministic self-test, decoder fuzzing, soak, error-proofing, a UI-freeze
  watchdog, an accuracy audit — **and the StreamSimulator + FrameCodec pair that is the
  virtual instrument (#66–68) and the phase-9 bridge in embryo.**
- The extension-point discipline the roadmap demands for plugins (#69) already exists in
  miniature: `IDecoder` (role-based pins, `ActivityDecoder` proving the path), `IStreamTrigger`,
  `ITransport` (serial + loopback, Ethernet slot documented).

**Verdict: nothing built so far is wasted; nothing built so far is the wrong shape.** The gaps
are concentrated in six keystones (§6) — all pure software, none hardware-blocked.

---

## 2. WHAT WE HAVE (verified in the tree)

### 2.1 Platform & architecture (#69, #133, #191–195)
| Capability | Evidence |
|---|---|
| Transport abstraction: `ITransport` + `SerialPortTransport` + `LoopbackTransport` + `PortEnumerator` (#194: 3 of 5 backends) | `OcsFFT.Transport/` |
| Decoder extension point, role-based pin mapping, honest-error contract | `Signals/Decoders/IDecoder.cs` |
| Stream-trigger extension point `IStreamTrigger` | `Signals/AdvancedTrigger.cs` |
| Workbench arbitration: busy states + exclusive owner-tracked resource claims | `Core/Workbench.cs` |
| Single source of truth for channel counts (16 digital / analog catalogue) | `Channels/ChannelCatalog.cs` |
| Licensing skeleton: `Edition`, `FeatureId`, `FreeLimits`, `LicenseManager`, diagnostics window (#133) | `OcsFFT.Licensing/` |
| Layered architecture matching #205; GUI never touches hardware | `docs/ARCHITECTURE.md` |
| The CI spine: 935 self-test checks + 25 static checks + verify tools (#68 seed) | `Core/SelfTest/`, `tools/` |

### 2.2 The eight instruments (#0)
Console (hex/ASCII terminal, macro buttons, profiles, tap hub) · Signal Lab (recipes, presets,
annotations, honest output routing) · Arb Editor (WAV/CSV import + point editing) ·
Oscilloscope (multi-channel, rolling mode, cursors, live measurements, DeepMeasure) ·
Digital Scope · FFT Analyzer (windows, harmonics/THD, peak markers, A/B cursors, mask
editing, CSV/JSON export) · Spectrogram (live STFT waterfall) · Logic Analyzer (16 lanes,
decoder table with a text search box, export).

### 2.3 Acquisition — software side (#2, #3)
- **Edge** trigger (rise/fall/both/level) — `EdgeTrigger.cs`
- **Pattern** trigger: per-lane Low/High/Rising/Falling/Ignore over 16 lanes — `LogicTrigger.cs`
- **Digital edge** trigger — `DigitalTrigger.cs`
- **Advanced stream triggers: PulseWidth, Window, Runt, EdgeStream** — `AdvancedTrigger.cs`
  (4 of the ~13 advanced types the roadmap lists; missing: timeout, interval, rise/fall-time,
  Nth-event, sequence, delay, qualified, holdoff, slew-rate, state)
- **Pre/post-trigger multi-channel acquisition** — `TriggeredAcquisition.CaptureMulti/Advanced`
- **Ring capture buffer** with DropOldest/StopWhenFull policies + exact loss accounting
- **Rolling mode** (bounded raw buffer, live)
- **Deep memory**: streaming `DeepRecorder` to disk + header-only `LoadRange`/`LoadDecimated`
  readers (#2's memory section, software side, largely done)

### 2.4 DSP chain (#22–26)
- Native FFT engine (CMSIS DLL) + managed fallback, power-of-two sizes
- Windows: Rect/Hann/Hamming/BlackmanHarris/FlatTop — CG-calibrated, coefficient-audited (R95)
- `SpectrumAnalyzer`: freqs/amplitudes/dB/Re/Im, DC/RMS, fundamental, harmonic array, THD,
  noise floor, bin width
- **`SpectrumEditor`**: bin-level editing + IFFT back to time domain with an honesty residue
  metric (a real frequency-domain math capability)
- `StftAnalyzer`/`StftStreamer` + live spectrogram/waterfall (#25, #26 ✅)
- Spectrum export CSV/JSON

### 2.5 Measurements (#7)
- `RunningMeasurements`: live min/max/Vpp/mean/RMS/duty per channel
- `DeepMeasure`: per-cycle period/frequency/duty/rise/fall/Vmin/Vmax/Vpp/mean/RMS + global
  stats (the roadmap's own reference pattern)
- `CursorMath` (cursor deltas)

### 2.6 Protocol (#16–20)
- **UART** (5–8 data bits, parities, 1–2 stops, rx+tx lanes, parity/framing error rows)
- **SPI** (CPOL/CPHA ×4, bit order, CS, mosi+miso)
- **I²C** (START/repeated-START/STOP, addr+R/W, ACK/NACK, data with ASCII)
- **Activity** decoder; decoder table with text search + export (#19 partial)
- Error reporting inside rows (#20 partial: UART parity/framing, I²C NACK)

### 2.7 Generators — the AWG software side (#33, #34)
Sine/square(duty)/triangle/sawtooth, Gaussian noise, linear+exponential sweeps, **AM+FM**
modulation, arbitrary signals via the expression composer, point-waveform editor, 14 presets,
full recipe model. WAV + CSV import (#34 partial). No hardware output — *by design since R21*
(output honestly disabled until Phase 9).

### 2.8 Files & integrity (#88–90, #96–98, #120)
`.enfcap`: magic + schema version + JSON header (source params, created-utc) + FNV-1a-64
payload checksum + **annotations (points/regions with labels)** + range/decimated deep
readers. CSV/JSON/WAV import+export. Config autosave/backup/quarantine (`ConfigStore`).

### 2.9 UX (#165, #167)
Dark/light themes · dockable/detachable multi-window workbench · knobs→sliders · touch mode +
pinch · zoom toolbars everywhere · navigation model · FPS meter · minimum sizes.

### 2.10 Robustness (Phase 8 — the roadmap's silent prerequisite)
Decoder/trigger fuzz, million-frame codec soak, exact-accounting ring/budget soaks,
error-proofing at every parse boundary, global exception handlers, UI-freeze watchdog,
benchmark suite, accuracy goldens, `FrameCodec` + `StreamSimulator` (deterministic
fault-injecting stream source — the **virtual instrument seed**, #66–68).

---

## 3. PARTIAL / SEED (exists in miniature, needs promotion)

| Roadmap item | Today's seed | What's missing |
|---|---|---|
| #1 Unified Capture Model | `LogicCapture` (digital) + `CaptureData` (analog) + annotations | ONE multi-domain capture object; schema v2 |
| #15 Event Database | `CaptureAnnotations` (static points/regions) | typed events, timeline, queries |
| #9 Math Engine | `ExpressionEvaluator` (generation-domain), `SpectrumEditor` (frequency-domain) | capture-domain math: CH1±CH2, filters, chains |
| #13 Mask testing | spectrum *editing* masks (bin select/extract) — different purpose | pass/fail compliance masks (time + freq) |
| #14/#19 Search | LA decoder-table text filter | query language, jump-to-event, cross-capture |
| #66–68 Virtual instrument | `StreamSimulator` + `LoopbackTransport` + self-test | `IAcquisitionDevice` + SimulationBackend + FileBackend |
| #81 Engineering units | `ExpressionEvaluator` formulas | unit engine on channels/measurements |
| #133 Feature licensing | Edition/FeatureId skeleton | activation model (Phase 10, by design) |

---

## 4. MISSING (grouped by class)

**Architecture-critical:** Unified Capture v2 · Event Database + timeline · Session/Experiment
container (#89, #207) · Public API layer between GUI and Core (#206) · `IAcquisitionDevice`
+ backends (#191–192) · capability query (#132) · SCPI (#54).

**Analysis engines:** channel Math Engine (#9) · measurement completion — gate (#8), statistics
panel (#7), overshoot/preshoot/area/delay/phase/AC-RMS · reference/golden/compare (#10–12) ·
time-domain mask (#13) · THD+N/SNR/SINAD/SFDR/ENOB (#24) · Kaiser/Gaussian/Blackman windows,
dBm/PSD, zero-padding (#22) · jitter (#27) · eye (#28) · cross-correlation/coherence (#29–30) ·
Bode/FRA (#31).

**Capture modes:** History (#5) · Segmented memory (#6) · protocol trigger (#4).

**Automation:** pass/fail engine (#37) · test sequences (#36, #170) · macro recorder (#39) ·
report generator (#91) · CLI (#168) · batch/watch-folder/dataset (#136–138) · notifications
(#140).

**Integration:** Python SDK (#41) · MATLAB doors (#43–52, #208) · LabVIEW (#57) · VISA/IVI
(#55–56) · REST/WebSocket (#60–61) · remote lab (#62–64) · VCD/MAT/HDF5 exports (#121, #124) ·
LTspice/KiCad workflows (#118–119).

**Packs & meta:** power/motor/audio/sensor/industrial/CAN packs (#73–80) · education platform
(#111–117) · smart signal recognition + decoder guess (#103–104) · anomaly/ML (#105–106) ·
calibration manager/wizard (#83–84) · probe manager (#82) · self-test/diagnostics of the
device (#85–87) · audit/permissions (#172–173) · MQTT/DB (#141–142) · A/B compare + what-changed
(#145, #149) · one-clicks (#150–160) · plugin manager (#162) · custom dashboards (#163).

---

## 5. The roadmap's own 25 golden cores (#204) — status

| # | Core | Status |
|---|---|---|
| 1 | Unified Capture Model | 🔶 partial (split models) |
| 2 | Event Database | ❌ (annotations seed) |
| 3 | Trigger Engine | 🔶 strong (edge/pattern/pulse/window/runt; 9 advanced types missing) |
| 4 | History | ❌ |
| 5 | Segmented Memory | ❌ |
| 6 | Math Engine | ❌ (seeds only) |
| 7 | FFT Engine | ✅ strong (5 windows, editor+IFFT, native) |
| 8 | Measurement Engine | 🔶 (live+per-cycle done; gate/stats/set missing) |
| 9 | Protocol Engine | ✅ core 3 + errors-in-rows |
| 10 | Protocol Search | ❌ (text filter seed) |
| 11 | Cross-domain Correlation | ❌ |
| 12 | AWG Engine | ✅ software side (HW out by design) |
| 13 | Bode/FRA | ❌ (sweep stimulus exists) |
| 14 | Automation Engine | ❌ |
| 15 | Pass/Fail | ❌ |
| 16 | Mask Test | ❌ (editing masks ≠ compliance masks) |
| 17 | Project/Experiment File | ❌ (.enfcap = single capture) |
| 18 | Report Engine | ❌ (CSV/JSON exports only) |
| 19 | SCPI | ❌ |
| 20 | VISA/IVI-ready arch | 🔶 (ITransport is the right seam) |
| 21 | Python SDK | ❌ |
| 22 | MATLAB SDK | ❌ |
| 23 | LabVIEW | ❌ |
| 24 | Plugin SDK | 🔶 (IDecoder proven in-process) |
| 25 | Offline Replay | ✅ mostly (whole app runs on files/synthetic) |

**Headline: ~6 strong ✅ · ~6 partial 🔶 · ~13 absent ❌ — and every absent item is pure software.**

---

## 6. The six keystones (what actually blocks the platform)

1. **Unified Capture Model v2.** Everything downstream — events, correlation, protocol
   trigger, session files, even the STM32H7 firmware's data layout — encodes what a Capture
   IS. Designing the wire protocol BEFORE this risks freezing the wrong shape into firmware.
2. **Event Database + timeline.** The substrate for search (#14, #99–102), correlation
   (#21, #100), protocol trigger (#4), the event timeline (#101) — the roadmap's own
   "most differentiating core".
3. **Public API layer (#206) + `IAcquisitionDevice` (#191).** GUI, SCPI, Python, MATLAB all
   clients of one core. The SimulationBackend becomes the CI device (#68).
4. **Math + Measurement completion.** Gate, statistics, full measurement set, channel math,
   filters — the raw material of every pack, golden compare, and pass/fail.
5. **Automation core.** Pass/fail + test sequences + report generator — the bridge from
   "measurement" to AUTOMATE.
6. **Session container (#207).** The Universal Engineering Session: reproducibility, reports,
   the MATLAB/Python handoff, compare experiments.

---

## 7. Proposed plan — five epochs

> Replaces/absorbs the old "Phase 9 transports / Phase 10 licensing" headers. The old
> principle survives: the REAL wire protocol is still designed last — but the data model it
> will carry is designed FIRST.

**Epoch 1 — DATA PLATFORM (pure software, no hardware dependency)**
1.1 Unified Capture v2 (analog ×N + digital words + metadata + annotations + event hook;
    .enfcap schema v2, backward-compatible load) · 1.2 Event Database + timeline UI ·
1.3 Math Engine v1 (CH1±CH2, ×, /, ABS/SQRT/LOG/EXP, MA/LPF/HPF/BPF; capture-domain formula
    engine = ExpressionEvaluator generalized) · 1.4 Measurement completion (gate via
    CaptureRegion, statistics panel, overshoot/preshoot/area/delay/phase) · 1.5 History Mode
    + Segmented Memory (software ring, 5000-capture browser) · 1.6 Session container +
    reproducibility (load session → restore settings/analysis/plots).

**Epoch 2 — CONNECTIVITY & DEVICE ABSTRACTION (old Phase 9, reshaped)**
2.1 `IAcquisitionDevice` + SimulationBackend (StreamSimulator/FrameCodec behind it) +
    FileBackend (replay) · 2.2 Capability query + Edition wiring (#132) · 2.3 SimulatedTransport
    end-to-end (CI without hardware) · 2.4 SCPI layer v1 + in-app SCPI console (#54, #159) ·
2.5 Protocol trigger + protocol search (consumes Epoch 1's Event DB) · 2.6 STM32H7 wire
    protocol co-design when firmware starts (FrameCodec as the basis — see A7).

**Epoch 3 — AUTOMATION & INTEGRATION**
3.1 Pass/fail + time-domain mask · 3.2 Test sequences (YAML) + macro/API recorder ·
3.3 Report generator (HTML→PDF) · 3.4 Python SDK v1 + "Open in Python/MATLAB" + Jupyter
    notebook generator · 3.5 VCD/MAT exports + batch analysis.

**Epoch 4 — APPLICATION PACKS + LICENSING (old Phase 10 merges here)**
Power · Motor · Education lab (templates/grading) · Industrial (4–20 mA, Modbus) · CAN ·
edition/pack activation model on the existing skeleton.

**Epoch 5 — HARDWARE BRING-UP**
STM32H7 firmware · real AFE bring-up · closed-loop AWG (#35) · live Bode/FRA (#31) ·
calibration wizard · device self-test/diagnostics (#85–87).

**Ordering rationale:** capture model before wire protocol (keystone 1); events before
protocol trigger/search (keystone 2); simulation-first CI already proven in Phase 8; no epoch
depends on hardware that doesn't exist yet.

---

## 8. Arena's OWN additions (not in — or under-weighted by — the 208 list)

- **A1 — VCD export, promoted to Epoch 3.1.** Trivial from `LogicCapture`, massive value for
  the FPGA/Zynq path (#122 is buried; GTKWave + HDL testbenches = capture-to-simulation #123).
- **A2 — Golden capture corpus as test fixtures.** Formalize a set of .enfcap files as
  regression fixtures — extends the 935-check discipline from code to DATA (serves #92, #146).
- **A3 — Time-domain waveform mask.** Natural extension of the existing chart masks into
  pass/fail — the cheapest QC feature we can ship (#13 + #37 together).
- **A4 — Persian (fa-IR) localization decision EARLY.** [REVERSED 2026-09-19, R110: ENF directive — the product is English-only; the fa-IR dictionary, language combo and RTL plumbing were retired. The mechanism's surviving value (the Str.* string table + the theme-swap re-merge) stays.] NOT in the 208 list, but for the
  Iranian market it is a genuine differentiator — and retrofitting hardcoded strings later is
  expensive. A WPF resource-dictionary language layer decided now costs little; deferring
  costs a sweep of every window.
- **A5 — Free SKU = the offline analysis suite.** Elevate #135 to product strategy: the
  file-replay mode (which already works) IS the free edition that onboards users into the
  ecosystem; hardware + packs + automation = paid. Fits the existing FreeLimits skeleton.
- **A6 — Auto-detect (baud, PWM, protocol guess).** Cheap wow-factor on existing decoders
  (#103–104); "these lanes look like I²C at ~100 kHz" from the Activity decoder's bones.
- **A7 — Ratify FrameCodec as THE device link protocol.** 8.1 gave us a proven
  CRC-8-framed, resync-capable, fuzz-audited format. The STM32H7 firmware team should design
  against it (versioned type byte) rather than inventing a second protocol.
- **A8 — Record the doctrine.** MEASURE → UNDERSTAND → AUTOMATE → INTEGRATE belongs in
  ARCHITECTURE.md as the product philosophy, next to the existing design rules.
- **A9 — Every new engine lands with self-test checks.** Codify what Phase 8 practiced:
  no engine merges without deterministic checks + a static guard where a bug class was caught.
- **A10 — Multi-monitor layouts.** The detach model is 90% of #167; finishing it (position
  persistence per monitor) is a cheap professional touch.

---

## 9. Explicit PARK list (revisit after hardware; do not build now)

Eye diagram (#28) · jitter decomposition (#27) · ML/anomaly (#105–106) · MQTT/DB backends
(#141–142) · audit/permissions (#172–173) · camera sync (#186) · multi-device/PTP (#126, #188)
· IVI certification (#56) · LabVIEW (#57) · remote lab/reservation (#63–64) · REST/WebSocket
server (#60–61) · high-speed serial/TDR/de-embedding (#189) · modular AFE SKUs (#127, #190).
All get ARCHITECTURE SLOTS (plugin points, extension enums) but no implementation.

---

## 10. Decisions ENF owns (proposed, nothing decided)

| # | Decision | Arena's recommendation |
|---|---|---|
| D1 | Epoch order: Data-Platform-first vs lean-connectivity-first vs parallel | **Data Platform first** (keystone 1 before any wire protocol; Epoch 2.1–2.3 simulation slices can run in parallel if hardware motion is wanted) |
| D2 | fa-IR localization: now / placeholder / never | **Decide the mechanism now** (resource layer), translate whenever |
| D3 | Restructure ROADMAP.md into the epoch plan (absorbing phases 9/10) | **Yes** — one plan, one truth |
| D4 | Which of A1–A10 to adopt | **All ten** — each is small, none blocks others |
| D5 | Ratify FrameCodec as the device link protocol basis | **Yes** (A7) |

**OUTCOME (2026-09-19, ENF): all five decided — D1 data-platform-first · D2 mechanism-now/translation-later · D3 restructure YES (ROADMAP.md is now epoch-structured) · D4 all ten proposals adopted · D5 ratified. Epoch 1 (Data Platform) is next; its stages are the checkboxes in ROADMAP.md §2.**

---

*Verified against the tree at commit `27904bc` (R96). Self-test 935/0 expected; static 25/25.*
