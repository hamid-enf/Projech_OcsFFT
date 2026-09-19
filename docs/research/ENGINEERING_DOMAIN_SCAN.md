# ENGINEERING DOMAIN SCAN — where the ENF platform serves engineering

**2026-09-19 · R108 (research round) · companion to `ROADMAP_200_REVIEW.md` (the 208-item audit)**

ENF directive this round: *"A fundamental search across the engineering sciences — where can this tool serve, in what form, with which better options? Search the internet, find the exemplars, make ours more advanced, and put it in the roadmap. Future-proof, expandable, low total cost."*

This document is the answer. It maps **every engineering domain where a PC-based measurement/analysis platform plays**, what each domain needs, which competitor proves the need (and the price), and where each capability lands in our five-epoch plan. Nothing here is speculative vapor — every feature row cites a shipping product that already sells it.

---

## 0. The product frame (what we are)

**A PC-based engineering measurement, analysis & automation platform** — oscilloscope + FFT/spectrum + logic analyzer + decoders today; network/impedance analyzer, power profiler, sensor DAQ, and automation sequencer tomorrow — over cheap STM32H7 hardware now and FPGA later, at a fraction of competitor cost (Dewesoft-class software runs on $10k+ DAQ chassis; AD3-class hardware is $400; our thesis: **Dewesoft's software scope on Digilent's price curve, for the Iranian market first**).

Three structural advantages the scan confirms:
1. **Software-first** — every domain below is mostly *software* over the same ADC/DAC stream; one hardware platform, many instruments.
2. **The session container (.enfsession)** — Dewesoft's selling point is "all signals, one synchronized file"; we already built that (R107).
3. **The raw-data doctrine** — Dewesoft: *"always stores raw data; math never alters it; re-apply offline"*. Our standing rule since Phase 3. A validated philosophy, not a gamble.

---

## 1. Domain-by-domain scan

### 1.1 Electronics & embedded debugging — *the core, already strong*

| Need | Competitor evidence | Our status |
|---|---|---|
| Scope/LA/AWG/pattern-gen/protocols in one bench | Digilent WaveForms AD3: 12+ instruments (scope, wavegen, LA, pattern gen, static I/O, spectrum, network analyzer, impedance analyzer, curve tracer, protocol decoder, script editor, data logger, voltmeter) | ✅ scope+LA+decoders+generators; network/impedance/curve-tracer = E5; static I/O trivial once GPIO transport exists (E2) |
| Eye diagram, lock-in amplifier | AD3 software features | eye = park; lock-in = E5 candidate (AWG+FFT) |
| Deep memory, segmented capture, rare events | PicoScope segmented memory; every scope | ✅ R105/R106 (history + segmented) |
| Mixed-domain: analog + digital + protocol in one view | Saleae Logic 2, PicoScope | ✅ phases 4–6 |

**Delta:** nothing major missing that isn't already scheduled. Script editor (WaveForms ships JavaScript scripting of all instruments) → **E3**.

### 1.2 Low-power IoT & battery devices — *the highest-leverage NEW domain*

An entire instrument class exists for one question: *how long will the battery last?* Otii (Qoitech) and Joulescope built whole companies on nA-resolution current profiling; Nordic's PPK2 is free-ish; ZS1100A $499. The software workflow (from Otii/Joulescope):

- **Dynamic current profile** over seconds-to-weeks: sleep floor (nA) → wake events → radio TX spikes (mA), µs resolution;
- **Statistics per state**: mean/σ/min/max of sleep current; charge (µC) per event — *our MathEngine + Area measurement already computes exactly this*;
- **Battery-life estimator**: `avg = sleep + (events/day × charge/event)/86400`; `life = capacity/avg` — a 50-line calculator over an energy-integrated capture;
- **Battery profiling & digital-twin emulation** (Otii Battery Toolbox) — profile a real cell, replay it as a programmable supply = **E5 hardware feature** (our DAC path);
- **Power regression in CI**: baseline traces compared across firmware builds via the Python SDK = **E3** (A/B compare + pass/fail engine do the work).

**Delta → new roadmap item E3.6 "IoT power-profiler pack"** and **E2.8 "current-sense channel"** (shunt/Hall probe profile → engineering-unit channel in A/V/W). Cheap in software once the transport exists; the H7 board adds a shunt input in its next revision.

### 1.3 Power electronics & energy — *the biggest analysis-pack domain*

The reference is Dewesoft's power module (300+ parameters) and Tektronix IMDA (Inverter Motor Drive Analysis option). Proven, shipping, priced at $ thousands:

- P, Q, S, PF, cos φ — per phase and total; fundamental (P_H1…) separately;
- **Harmonics table per IEC 61000-4-7** (to 150 kHz), THD-F/THD-R/TDD, interharmonics, with **pass/fail bars against IEC 61000-3-2 / IEEE-519 limits** — the limit-line check is our pass/fail engine (E3.1) wearing a power hat;
- **Wiring configs**: 1φ, 3φ star/delta/V/Aron, DC; **efficiency** (2V2I / 3V3I methods — 4–8 channels);
- **Vector scope / phasor diagram**, Clarke & Park (DQ) transforms — a plot type over data we already have;
- Power quality: flicker, unbalance, symmetrical components, RVC, sags/swells (IEC 61000-4-30 class-A is the certification ceiling — we do the *measurements*, not the certificate);
- Applications: EV inverter/battery/recuperation, PV inverters, chargers, motor drives, white-goods efficiency.

**Delta → E4 Power pack gets a concrete spec** (harmonics table + limits, P/Q/S/PF meters, phasor + DQ view, efficiency from V×I channel pairs). Pure software over 4–8 voltage/current channels; our math engine already evaluates expressions per-sample.

### 1.4 Electric machines & drives

Same instruments as 1.3 plus: torque/speed via sensor inputs (encoder/counter — **E2 counter channel**), RPM-referenced **order tracking** and waterfall/Campbell plots, run-up/coast-down capture (our segmented/history covers the acquisition), orbit plots. Dewesoft sells this as "motor analysis module"; Tek IMDA is the scope-based version.

**Delta → E4 Motor pack**: order tracking (needs RPM channel — tach gate in the event DB is nearly there), waterfall spectrogram (STFT exists → 3D view), efficiency mapping sessions.

### 1.5 Control systems & mechatronics — *the teaching/industry bridge*

Step response, plant identification, Bode/nyquist from swept-sine — that's a **network analyzer** = AWG sweep + ratio of FFTs. WaveForms ships it (20 µHz–9 MHz, Bode/Nichols/Nyquist plots); it is *the* instrument that makes the platform a control-lab tool. Already planned: **E5 closed-loop AWG + live Bode/FRA**. The scan adds: Nichols/Nyquist plot views are cheap once Bode exists; system-ID export (poles/zeros text) is a nice-to-have.

**Delta → E5 FRA gains Nichols/Nyquist views + CSV/FRF export** (frf export also feeds modal analysis later).

### 1.6 Mechanical — vibration, NVH, materials, thermal

This is where "voltage/current" must become **physical engineering units** — the universal-input DAQ model (MCC/Digilent USB-TEMP/2404, DATAQ, KiDAQ: $349–$1,159/8ch): per-channel sensor profiles — thermocouple (J/K/T/B/R/S/E/N), RTD Pt100/Pt1000, thermistor, bridge/strain-gauge, IEPE accelerometer, potentiometer, LVDT — 24-bit, isolated, software-configured. **Dewesoft's whole multi-physics story is sensor profiles + units + one synchronized file.**

Analysis features this domain buys (Dewesoft DSA/NVH): octave (CPB) analysis, order tracking, modal FRF/coherence, envelope detection, torsional vibration, human-vibration weighting; materials testing needs 40 MS/s strain capture (REL DAQ-1000).

**Delta → new E2.7 "sensor & probe profiles"** (per-channel: sensor type, sensitivity, units, scaling — the #81 seed promoted; TEDS = slot) — **the single most leveraged architecture item outside EE**. Vibration-specific analysis (octave/order/modal) = **E4 NVH pack**, parked behind hardware (needs IEPE front-end; FPGA era). Thermal/strain logging over slow-rate sensor profiles = cheap once 2.7 exists (data logger view = rolling + history we have).

### 1.7 Automotive & transportation

CAN/CAN FD/LIN decode + DBC import (Dewesoft sells it standalone; our LA has CAN decode already). DBC-symbolic decoding, J1939, in-vehicle logging sessions = natural E4 Automotive pack growth. FlexRay/XCP/ARINC = park-with-slot (aviation/defense niche, certification heavy).

**Delta → E4 CAN pack grows: DBC import, symbolic channels in the event DB, logger mode (session autosave on trigger).**

### 1.8 Audio & acoustics

REW-class: THD sweeps, room acoustics, octave bands, SPL. Our FFT editor covers analysis; audio-weighting filters (A/C) and octave CPB are small math-engine adds. Sound-level *meter certification* = never (standards). **Delta → fold A/C weighting + CPB into the E4 Audio pack; keep it hobby/pro-oriented.**

### 1.9 Education & teaching labs — *strategic market #1 for Iran*

Evidence: Keysight builds an entire education business (Smart Bench + PathWave remote labs + LMS integration + courseware: editable slides, lab sheets, kits); Virginia Tech's Lab-in-a-Box proved demand ("cost per student = price of a textbook"; online labs + professor screen-share); Reddit's r/EE consistently recommends the AD3 *because* one cheap box is the whole bench at home.

What the education market buys:
- **Cheap all-in-one bench** (we win on price in Iran — no import duty, no sanctions premium);
- **Courseware**: per-course lab templates (steps, expected measurements, pass/fail checks = our E3 pass/fail + YAML sequences), auto-graded lab reports (E3 report generator);
- **Remote labs**: scheduling + browser access (E4, after licensing; the app already separates acquisition from display);
- **Professor over-the-shoulder**: share a live session file (`.enfsession` + replay = the cheap 90%).

**Delta → E4 Education pack gets a spec**: lab-sequence templates with grading hooks, report auto-fill, "course mode" lock-down of the UI. This is where the roadmap's grading note (E4) becomes concrete.

### 1.10 Research & physics (generic DAQ)

Long-duration logging, export to Python/MATLAB (pyVISA/NumPy/SciPy is the *default* research stack — the LabVIEW-alternatives literature is unambiguous: "your tests live in Git, diff cleanly, run anywhere"), reproducible sessions, batch analysis. We cover this via E3.4 Python SDK + E3.5 exports (MAT/VCD/HDF5) + sessions. **Delta: none beyond existing plan — priority confirmation.**

### 1.11 Industrial monitoring / predictive maintenance — *park with slots*

A real market (Augury/Tractian/Senseye: vibration+temp → ML anomaly → work orders) but a *different business* (cloud CMMS). Our slots: event DB + alarms (E3 pass/fail notifications) + ML anomaly hooks (park list). **No delta — the park decision is re-validated.**

### 1.12 Biomedical (ECG/EEG/EMG) — *park, hard*

Safety regulation (IEC 60601), not a market for a general bench tool. Students do build ECG amps and look at them on scopes (AD3 project gallery has DIY ECG) — that works with zero changes: it's just an analog channel. **No delta.**

---

## 2. Cross-cutting technology themes

1. **Sensors & engineering units are the bridge out of EE** (theme of every DAQ vendor). Everything from 1.2–1.6 funnels through E2.7 sensor profiles + unit-aware channels/measurements. Design the channel model so `V` is just the default unit, not the identity.
2. **Scripting is table stakes.** WaveForms: JavaScript instrument scripting; Dewesoft: C++ script IDE + plugin API + sequencer; research world: Python. → E3.4 SDK + in-app script editor (E3.7).
3. **The free viewer grows the ecosystem.** Dewesoft: unlimited free licenses to *view and analyze* stored data — exactly our A5 free-SKU decision, now competitor-validated.
4. **One file, all domains, synchronized** (Dewesoft's pitch) = our `.enfsession` (R107). Keep every new domain (power, IoT, sensors) writing into it — the container was designed for this.
5. **AI is arriving in test software** (AI-native sequencing tools; ML anomaly PdM). Our posture: Python SDK first (E3.4) — users bring their own ML; we expose the data. In-app ML stays parked.
6. **Price architecture**: AD3 $400 / PPK2 ~$100 / Joulescope $800 vs Dewesoft $10k+ — the *software* is where the money is; hardware near cost + free offline analysis SKU (A5) is the wedge. Confirmed strategy.

---

## 3. Feature → epoch ledger (the deltas this scan adds)

| # | Feature | Epoch | Size | Proven by |
|---|---|---|---|---|
| D1 | **2.7 Sensor & probe profiles** — per-channel sensor type/sensitivity/units/scaling; probe DB; TEDS slot | E2 | M | MCC/KiDAQ/Dewesoft universal inputs |
| D2 | **2.8 Current-sense channel** — shunt/Hall profiles → A (and W via V×I) | E2 | S | every power product; PPK2/Otii |
| D3 | **3.6 IoT power-profiler pack** — energy integration, sleep/active/wake stats, battery-life estimator, baseline A/B | E3 | M | Otii, Joulescope, ZS1100A |
| D4 | **3.7 In-app script editor** — drive instruments, automate, small UI (JS/Python) | E3 | M | WaveForms script editor |
| D5 | **3.1 enrichment** — pass/fail gains standard limit tables (IEC 61000-3-2/IEEE-519 style) | E3 | S | Tek IMDA, GFUVE |
| D6 | **E4 Power pack spec** — harmonics table+limits, P/Q/S/PF, phasor & DQ views, efficiency (2V2I/3V3I) | E4 | L | Dewesoft power, Tek IMDA |
| D7 | **E4 Motor pack spec** — RPM/order tracking, waterfall/Campbell, efficiency mapping | E4 | L | Dewesoft motor module |
| D8 | **E4 CAN pack growth** — DBC import, symbolic decode, logger sessions | E4 | M | Dewesoft CAN |
| D9 | **E4 Education pack spec** — lab templates + grading hooks + course mode + report auto-fill | E4 | M | Keysight courseware, VT Lab-in-a-Box |
| D10 | **E4 Audio pack adds** — A/C weighting, octave CPB | E4 | S | REW/Dewesoft acoustics |
| D11 | **E5 FRA growth** — Nichols/Nyquist views, FRF/CSV export | E5 | S | WaveForms network analyzer |
| D12 | **E5 instruments** — impedance analyzer, curve tracer, battery emulator (DAC path) | E5 | M | AD3 impedance/curve-tracer; Otii |
| D13 | **Static I/O instrument** (virtual buttons/LEDs over GPIO) | E2/E4 | S | WaveForms static I/O |
| — | ML anomaly / cloud CMMS / IEPE NVH pack / FlexRay/ARINC / biomedical | **park (slots)** | — | §1.11, §1.12 |

---

## 4. Explicit non-goals (re-validated by the scan)

- Power-quality **certification** (IEC 61000-4-30 class A) — we measure, we don't certify.
- Sound-level-meter class certification; IEC 60601 biomedical; IVI/LabVIEW bridges — all stay parked with architectural slots.
- In-app ML model training — the SDK exposes data; users own the models.
- Multi-GS/s serial/TDR/de-embedding — FPGA-era discussion.

---

## 5. What this changes about priorities

Nothing before E1's close — R108 (session wiring) still completes Epoch 1, and the domain scan *strengthens* the case: sessions + Python SDK + pass/fail are the substrate every domain above reuses. The first NEW work item the scan pulls forward is **E2.7 sensor profiles** (units model), because D1 gates three domains (thermal/strain, power, IoT) and it is cheapest to design into the E2 device layer *before* backends multiply.
