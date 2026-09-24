# ENF OcsFFT — Signal-Generator × Logic-Analyzer World Scan (50 devices)

> **STATUS (R176, 2026-09-24):** every G/L row re-scored against the code in
> `STATE_SCAN_R176.md` — G1–G12 and L2–L6 closed (L5 was stale at birth: R80 shipped
> it before this scan was written); the honest open: G13 script editor, the L1
> decoder tail, the L9 session save.


**Round R151 — 2026-09-22.** ENF's directive: before growing the Signal Lab and the
Logic Analyzer, extract the feature set of ~50 top international instruments and
software in the two dimensions we care about — (1) signal GENERATION (any signal,
any method) and (2) logic ANALYSIS — then diff against what we have. Sources: the
manufacturer datasheets/pages below (searched today) plus the standing competitor
files (`OSC_SOFTWARE_UX_SCAN.md`, `ENGINEERING_DOMAIN_SCAN.md`). This document is
the input for the next implementation rounds; nothing is implemented yet.

---

## The 50, grouped

### A. Dedicated function/AWG generators (13)
| # | Device | Sig-gen dimension highlights |
|---|--------|------------------------------|
| 1 | Keysight 33600A Trueform | 512-segment sequencing; AM/FM/PM/FSK/BPSK/PWM/**Sum**; linear+log sweep; counted+gated burst; PRBS PN3–PN32; variable-BW noise; 17 built-in arbs (cardiac, haversine, Lorentz…); 2-ch copy/track/couple/phase |
| 2 | Keysight 33500B | same feature set, smaller memory (1–16 MSa) |
| 3 | Tektronix AFG31000 | Basic + **Sequence mode (256 steps, loop/jump/wait)**; AM/FM/PM/FSK/PWM; on-instrument **ArbBuilder** editor; burst 1..1,000,000 cycles; 12 std shapes incl. sinc/Gaussian/Lorentz/exp-rise/exp-decay/haversine |
| 4 | Rigol DG4000 | DDS; 2-ch phase-locked; **harmonic generation**; pulse trains; 150 built-in arbs; UltraStation PC software |
| 5 | Rigol DG800/DG900 | TrueArb + EasyPulse (fine edge control); harmonic gen; modulation suite |
| 6 | Siglent SDG7000A | TrueArb 2.5 GSa/s point-by-point; EasyPulse 1 ns/500 ps; **PRBS to 312.5 Mbps**; **16-bit digital bus output**; AM/FM/PM/PWM/FSK/PSK/ASK/QAM/DSB-SC; noise BW 1 mHz–1 GHz adjustable; **dual-channel track/copy/superposition/mutual modulation**; 1024-segment sequencing × 65535 repeats; harmonic gen; IQ/vector option |
| 7 | Siglent SDG2000X | the entry class of the same engine |
| 8 | R&S SMA100B / SMBV100B | RF class: list sweep, IQ, AM/FM/PM (park for us — RF) |
| 9 | NI PXIe-5413/5433 (NI-FGEN) | seq + FSK/PSK; LabVIEW palette; multi-module sync |
| 10 | Aim-TTi TGF4000 | dual-channel bench; sweep + modulation representative |
| 11 | B&K 4050B | the education-bench classic |
| 12 | LeCroy WaveStation 3000 | 350 MHz; linear/log/**arbitrary list** sweep |
| 13 | Chase Proteus P2524D | AWG+digitizer fusion; sequencing; hopping |

### B. Oscilloscopes / MSOs with a built-in generator (13)
| # | Device | Highlights |
|---|--------|-----------|
| 14 | Keysight MSOX3000G (WaveGen) | 20 MHz function/arb inside the scope; 16 digital ch; I2C/SPI/UART/I2S/USB-PD decode |
| 15 | Keysight DSOX1204G (1000X) | education class with the same WaveGen |
| 16 | Tek MDO3000 / 3 Series MDO | AFG 13 waveforms + arb; 16 digital ch; serial trigger/decode options incl. CAN/CAN-FD/LIN/FlexRay/MIL-STD-1553/ARINC429; 6-in-1 |
| 17 | Tek MSO4/MSO5 | optional AFG; 16 digital; zone touch trigger; deep decoder set |
| 18 | R&S RTM3000 | ARB + **4-bit pattern generator** option; 16-ch LA option; mask tests; DVM |
| 19 | R&S MXO4/5/8 | integrated AWG option; 16 digital |
| 20 | Siglent SDS2000X+/5000X | dual AWG option (SDG engine inside); 16-ch MSO; decoders |
| 21 | Rigol MSO5000/8000 | I2C/SPI/RS232/CAN/LIN trigger+decode standard; 16 digital |
| 22 | LeCroy WaveSurfer 3000z | optional AWG; 16 LA; protocol decoders |
| 23 | PicoScope 6000E | built-in 50 MHz FG + 14-bit 200 MS/s AWG; sweep; **triggered output**; **captured-waveform replay**; 21 decoders; 16 digital MSO |
| 24 | PicoScope 3000/5000D | AWG + MSO16 |
| 25 | GW Instek MDO-2000E | AFG + 16 LA + decoders |
| 26 | Hantek/Owon/Uni-T MSO class | budget AFG/decode basics |

### C. Dedicated logic analyzers (8)
| # | Device | LA dimension highlights |
|---|--------|------------------------|
| 27 | Saleae Logic Pro 16 / Logic 8 | 25+ decoders; **live trigger-on-protocol**; search; bookmarks; measurements; CSV/VCD/MATLAB/binary export; **Python automation API**; custom decoders (HLA/LLA SDK); Logic MSO = 4 analog + 20 digital gap-free |
| 28 | Kingst LA5016 | 16 ch 500 MHz; **2× PWM outputs**; ~20 decoders (UART/RS-232/485, I2C, SPI, CAN, DMX512, HDMI-CEC, I2S/PCM, JTAG, LIN, Manchester, Modbus, 1-Wire, UNI/O, SDIO, SMBus, USB1.1, PS/2, NEC-IR, parallel); edge/high/low multi-channel triggers; stream mode |
| 29 | DreamSourceLab DSLogic Plus | 16 ch 400 MHz; ~100 sigrok decoders; adjustable threshold; 16 G stream |
| 30 | Ikalogic SQ/SP + ScanaStudio | **pattern generator built in**; scripted decoders |
| 31 | Intronix LogicPort LA1034 | 34 ch; interactive interpreters |
| 32 | Zeroplus LAP-C | 50+ software protocol modules |
| 33 | sigrok/PulseView (open source) | ~100 decoders; cross-platform; Python; any cheap hardware |
| 34 | Open Bench Logic Sniffer | the community legacy |

### D. USB multi-instrument benches (6)
| # | Device | Highlights |
|---|--------|-----------|
| 35 | Digilent Analog Discovery 3 (WaveForms) | **13 instruments**: scope, 2-ch AWG (AM/FM, custom, playback-from-scope), LA, **pattern generator**, static I/O, spectrum, **network (Bode) analyzer**, impedance, curve tracer, protocol analyzer, data logger, voltmeter, **script editor**; SDK C/Python; LabVIEW/MATLAB |
| 36 | Digilent Digital Discovery | 32-ch LA + pattern generator |
| 37 | ADI ADALM2000 | 2× AWG + 16 digital I/O (pattern gen + LA), cross-domain |
| 38 | NI myDAQ | 2× AO + DIO |
| 39 | NI ELVIS III | the education bench |
| 40 | BitScope Micro/BS10 | scope+LA+AWG+pattern, one probe |

### E. Software suites (10)
| # | Package | Highlights |
|---|---------|-----------|
| 41 | MATLAB + Signal Processing Toolbox | any synthesis scriptable: chirp (linear/**log**), PRBS, comms (QAM/PSK), waveform → instrument files |
| 42 | Simulink | model-based generation to DAQ |
| 43 | NI LabVIEW / SignalExpress | graphical virtual instruments, gen+acquire loops |
| 44 | Dewesoft X | function-generator plugin out to DAQ + analyzers |
| 45 | Python NumPy/SciPy | everything scriptable |
| 46 | sigrok suite | CLI scripting over decoders |
| 47 | Keysight PathWave/BenchVue | instrument control + arb authoring |
| 48 | R&S ARB Toolbox | arb creation/editing |
| 49 | Virtins Multi-Instrument | soundcard scope+spec+gen |
| 50 | GNU Radio Companion | flow-graph SDR generation |

---

## The extracted UNION of capabilities

### Signal generation (what "complete" means on the world market)
1. Standard shapes: sine, square (duty), triangle, ramp/saw, **pulse (independent rise/fall/width/delay)**, DC, noise — *all 13 generator makers*
2. Built-in arbitrary library: sinc, Gaussian, Lorentz, exponential rise/decay, haversine, cardiac/ECG, … (Keysight 17, Rigol 150)
3. Arbitrary authoring: table editor, math expression, CSV/WAV import, **on-instrument editor**, **captured-waveform replay** (PicoScope, AD3)
4. **Sequencing**: playlist of segments with per-segment repeat counts, jumps, waits (256–1024 steps everywhere)
5. **Modulation**: AM/FM/**PM**/**FSK**/**PSK-BPSK/QAM/ASK**/**SUM (carrier+signal)**/DSB-SC; source internal/external/**channel**
6. **Sweep**: linear / **log** / **list (step-frequency with dwell)**; triggered/gated sweep
7. **Burst**: N-cycle counted (1..10⁶), gated, triggered output
8. **Dual-channel coherence**: copy, track, couple, phase-shift, sum, **mutual modulation**
9. **Noise with adjustable bandwidth** (1 mHz…1 GHz class)
10. **PRBS** PN3…PN32 with bit-rate control (bus/eye testing)
11. **Harmonic synthesis editor** (amplitude/phase per harmonic — Rigol/Siglent "harmonic generation")
12. **Digital pattern output**: parallel 16-bit bus, PWM outputs, serial byte-stream playback (SDG7000A, Kingst, AD3, ADALM2000)
13. Edge/jitter control (EasyPulse class, 500 ps edges; jitter injection)
14. Vector/IQ (QAM/PSK symbols, IQ files) — RF class
15. Scripting/SDK: in-app script editor (AD3), LabVIEW/Python/C SDKs
16. Sequencing + waveform memory to 512 Mpts (hardware scale — not our axis yet)

### Logic analysis
1. 16–34 channels, adjustable threshold (hardware axis), **streaming gap-free deep memory** (Saleae/Kingst/DSLogic)
2. **Decoder breadth**: the common core = UART(+RS-232/485), I2C, SPI, CAN/CAN-FD, LIN, 1-Wire, I2S/PCM/TDM, JTAG, Manchester, Modbus, parallel bus; the long tail = PS/2, DMX512, HDMI-CEC, USB, SDIO, SMBus, UNI/O, NEC-IR, MIL-STD-1553/ARINC429 (MSO class); open platforms ship 20–100+
3. **Triggers**: edge/high/low per channel + multi-channel combinations (we have), **pulse-width/glitch (narrow/wide)**, runt, **timeout**, **setup & hold**, sequential two-stage, **trigger on DECODED content** (I2C address, CAN id, UART byte — Saleae "live trigger-on-protocol")
4. Search in decoded data (Saleae, sigrok) — **we have this**
5. Auto-detect of protocol configuration — **unique to us** (nobody else ships ranked auto-detection)
6. Digital measurements: frequency, duty, period, **pulse-width statistics, edge counts**, jitter/eye (park)
7. Mixed analog+digital on one timebase (every MSO; Saleae MSO)
8. Exports: VCD (**we have**), CSV of decoded rows/samples, MATLAB, binary
9. Scripting + custom decoders (Saleae HLA/LLA Python, sigrok Python)
10. A pattern generator living BESIDE the analyzer (Kingst PWM, Ikalogic, AD3/Digital Discovery, ADALM2000)
11. Session save/restore, bookmarks/annotations (we have annotations + markers A/B)

---

## The diff — US vs the world

### What we HAVE (verified in code this round)
**Generation:** recipe kinds = tones-sum (per-tone sine/square/triangle/sawtooth, freq/amp/**phase**/duty) + DC + seeded Gaussian noise; linear chirp sweep; arbitrary table playback; **AM and FM with an ARBITRARY modulator** (sub-recipe — stronger than most bench instruments, whose internal modulator is a fixed shape list); PWM train; the Arb Editor (anchor points × linear/step/smooth interpolation, **math-expression authoring with t/n/fs** — rare even among the 50; WAV + CSV import); 14 presets; play + record to .enfcap; the 13-rung rate ladder; recipes persist in profiles; static-I/O square generator (R150).
**Analysis:** 16 lanes; decoders UART/I2C/SPI; **protocol auto-detect** (ranked, config-applying — unique); pattern search + FindNext on decoded streams; word/pattern trigger + per-lane qualifiers; markers A/B; the event timeline over the EventDatabase (density, spans, search, click-to-nearest); VCD export; per-lane frequency/duty (Digital Scope) + hex bus; capture annotations.

### What we DON'T have — generation (ranked by how many of the 50 ship it)
| Rank | Gap | Who ships it |
|------|-----|--------------|
| G1 | **PM / FSK / PSK(BPSK·QAM·ASK) / SUM / DSB-SC modulation** | 13/13 bench AWGs |
| G2 | **Sequence mode** (segment playlist, repeats, jumps, waits) | all (256–1024 steps) |
| G3 | **Burst** (N-cycle counted, gated, triggered output) | all |
| G4 | **Log + list/step sweep** (we only have linear chirp) | all |
| G5 | **Pulse as a first-class shape** (independent rise/fall/width/delay) | all (EasyPulse class) |
| G6 | **Built-in arb library** (sinc, Gaussian, Lorentz, exp-rise/decay, haversine, cardiac) | Keysight 17 / Rigol 150 |
| G7 | **PRBS** PN3–PN32 | Keysight, Siglent, PicoScope |
| G8 | **Noise with adjustable bandwidth** | Keysight, Siglent |
| G9 | **Dual-channel coherent output** (copy/track/couple/phase/sum/mutual modulation) | all 2-ch AWGs |
| G10 | **Harmonic editor** (amplitude/phase per harmonic) | Rigol, Siglent |
| G11 | **Capture→AWG one-click replay** (our Signal Lab loads a capture for inspection only; the Arb Editor takes WAV/CSV — no .enfcap→play path) | PicoScope, AD3 |
| G12 | **Digital pattern OUTPUT** (16-bit bus, PWM outs, serial-stream playback) | SDG7000A, Kingst, AD3, ADALM2000 |
| G13 | In-app script editor over generation (our expressions cover 80 %; a script/playlist UI does not exist) | AD3, MATLAB, LabVIEW |
| G14 | Vector/IQ (RF) | RF class — PARK |

### What we DON'T have — logic analysis (ranked)
| Rank | Gap | Who ships it |
|------|-----|--------------|
| L1 | **Decoder breadth**: Modbus/ASCII-framing over UART, LIN, **CAN/CAN-FD from LANES** (our CAN pack decodes log lines only — the lane bridge is missing), 1-Wire, I2S/PCM, JTAG, Manchester, SMBus, parallel-bus decoder with search, PS/2, DMX512 | everyone ships 20–100+ |
| L2 | **Pulse-width/glitch trigger** (+ runt, timeout, sequential two-stage) | Kingst, Saleae, MSOs |
| L3 | **Trigger on decoded content** (I2C address, UART byte, CAN id) | Saleae (live), MSO options |
| L4 | **Digital measurements** (pulse-width/period statistics, edge counts) | all |
| L5 | **CSV export of decoded rows/samples** (VCD exists) | Saleae, sigrok, Kingst |
| L6 | **Mixed analog+digital single-timebase view** (scope CHs + LA lanes in one window) | every MSO |
| L7 | Streaming live capture (gap-free to disk) | Saleae, Kingst, DSLogic — **hardware (2.6), PARK** |
| L8 | Custom decoders / scripting API | Saleae, sigrok — PARK (our Python SDK grows instead) |
| L9 | Bookmarks/session save | Saleae — partial (annotations + markers exist) |

### The recommended build order (software-only, no hardware dependency)
1. **L1-lite**: UART framing options (Modbus-ASCII/RTU) + LIN + 1-Wire + parallel-bus decoder + CAN-from-lanes (reuses CanDecoder + the lane capture) — the highest visible value per round
2. **G1+G4**: the modulation family (PM/FSK/PSK/SUM) + log/list sweep — pure Core, mirror-first
3. **G2+G3**: sequence mode + burst (they share the playlist engine)
4. **G5+G6**: first-class pulse (edge control) + the built-in arb library (mostly presets/expressions — cheap)
5. **L2+L3**: pulse-width trigger + trigger-on-decode (both ride the existing word-trigger path)
6. **L4+L5**: digital measurement panel + CSV export
7. **G7+G8+G10**: PRBS, bandwidth-limited noise, harmonic editor
8. **G9**: dual-channel coherent output (a Signal Lab UI rework)
9. **G11**: capture→AWG one-click (scope/Signal Lab bridge)
10. **L6**: the mixed view (biggest UI round — scope + LA on one timebase)
