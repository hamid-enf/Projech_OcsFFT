# ENF OcsFFT — Scope/Suite World Scan #2 (50 devices, the OTHER dimensions)

> **STATUS (R176, 2026-09-24):** every S/F/C row re-scored against the code in
> `STATE_SCAN_R176.md` — S1–S6, F1–F5 and C1–C3 core all closed and
> machine-confirmed (2029/0); the honest open: C4 XMODEM, the C3 expect-macros
> refinement; S7/S8 stay parked.


**Round R151b — 2026-09-22.** The companion to `SIGGEN_LA_FEATURE_SCAN.md`: this
scan covers everything EXCEPT signal generation and logic analysis — the
oscilloscope core, the FFT/spectrum instrument, the serial console, automation
and the surrounding suite. Sources: manufacturer datasheets/user guides searched
today (Keysight 3000X/4000X manuals, Tek MSO/DPO5000B & 3-Series MDO datasheets,
Tek SPECMON, Anritsu Spectrum Master, PicoScope 7 release notes/pages, serial
tool roundups) + the standing `OSC_SOFTWARE_UX_SCAN.md`. Our side grounded in
CODE this round (the DeepMeasure surprise below is why).

---

## The 50, grouped by what they teach us

### A. Bench DSO/MSO core (14) — the trigger/measurement/deep-analysis union
Keysight 3000X/T · Keysight 3000G · Keysight 4000X · Tek MDO3000 · Tek 3-Series MDO ·
Tek MSO4/5 · Tek MSO/DPO5000B · R&S RTM3000 · R&S MXO4 · Siglent SDS2000X+ HD ·
Rigol MSO5000/DHO800 · LeCroy WaveSurfer 3000z · GW Instek MDO-2000E · Hantek TO/MSO class

**Their union (the "complete scope" checklist):**
- Triggers: edge, edge-then-edge, **pulse width**, pattern, OR, **rise/fall time**,
  **Nth edge burst**, **runt**, **setup & hold**, video, **zone qualified** (Keysight 4000X),
  serial-packet; **A/B sequences with delay-by-time and delay-by-events**;
  **holdoff**; noise reject; HF reject
- **Automated Search & Mark**: search a long record for edge/glitch/runt/width/
  setup-hold/timeout/window/pattern — up to 8 event types, results marked (Tek)
- Measurements: 53 automated (Tek) with **user-settable thresholds**,
  **measurement statistics**, **measurement logging to file**, alarms on limits
- Math: add/sub/mult/FFT/**d/dt**/**∫integrate**/sqrt + Ax+B, abs, log, exp,
  **LPF/HPF**, magnify, **measurement trend**, logic-bus charts; **arbitrary
  equation editing** (Keysight advanced option); **reference waveforms**
- **Waveform histograms** (vertical + horizontal), eye/TIE jitter (park for us)
- Infinite persistence, XY, zone touch, FastAcq/phosphor-class intensity

### B. Spectrum analyzers (8) — the marker/trace union
Keysight N9000B CXA · R&S FPC1000/1500 · Tek RSA3000/SPECMON · Anritsu Spectrum Master ·
Siglent SSA3000X · tinySA Ultra · Rigol RSA5000 · Aaronia SPECTRAN

**Union:** 3+ traces with **Normal/Max-Hold/Min-Hold/Average** functions and
**trace math (A−B, B−A)**; **detectors** (peak, −peak, sample, average-RMS,
±peak, **CISPR average/quasi-peak**); **6 markers + 6 delta + marker TABLE**;
marker→center/ref-level/step; **next-peak left/right**; **noise marker**;
frequency-counter marker; **limit lines (40 segments, envelope generation,
save-on-event on crossing)**; channel power, ACPR, occupied BW; spectrogram
with trace-to-spectrum; DPX-class density bitmap (hardware).

### C. PC scope suites (8)
PicoScope 7 (DeepMeasure per-cycle table + distributions · 30+ decodes free ·
mask testing · **measurement logging** · alarms · history mode · **demo
hardware mode** · 27 languages · multi-monitor workspaces) · Dewesoft X
(plugins, math, reporting, GPS/IRIG) · MATLAB Data Acquisition Toolbox ·
NI LabVIEW SignalExpress · Keysight PathWave BenchVue · sigrok · Virtins ·
Serial Studio (dashboards from parsed frames) · GNU Radio

### D. Serial tools (10) — our console's true market
Docklight (scripted send/wait, **checksums**, logging, simulating) · RealTerm
(binary-safe, timestamps, logging) · Serial Port Monitor (sniffing a third
party's traffic) · Advanced Serial Data Logger (parse/filter/export DB) ·
Serial Studio (**live dashboards/graphs from name=value frames**) · CoolTerm
(macros, triggers) · Tera Term (macro language) · YAT (scripting, filtering) ·
Bray Terminal · SerialPortTool (ASCII/Hex + **graphing**)

### E. Handheld/field + specialty (10)
Fluke 120B ScopeMeter · Fluke 87V DMM trend · Keysight U1600 · Rigol DHO
handheld · Gossen Metrahit energy · Otii (power profiling — we have the pack) ·
Tek IMDA (motor — have) · IEC 61000-3-2 pre-compliance rigs (have, R119) ·
Hantek 3-in-1 handheld · Uni-T UTD oscilloscope DMM

---

## The diff — grounded in OUR code this round

### The pleasant surprises (we ALREADY ship; scan 1 could not have known)
- **DeepMeasure** — per-cycle statistics table in the scope's Measure tab
  (stage 4.6) — PicoScope's flagship differentiator, already ours
- **Infinite persistence + XY** (stage 4.5), **reference waveforms** (4.9)
- **Math channel = arbitrary EXPRESSION over channels + filters** (MathEngine,
  R104) — Keysight ships this only as an advanced option
- History mode + segmented acquisition (R105/106), capture annotations,
  A/B + C/D cursors (4 cursors!), gated statistics (R101/R104), waveform
  MASK testing (R119/R123), FFT masks/harmonic limits + editor with IFFT
  round-trip, protocol auto-detect (unique), event timeline + EventDatabase,
  VCD/CSV/MATLAB export, .enfcap deep recorder, Python SDK, test sequences
  with HTML reports, SCPI console

### Scope gaps (S-series)
| # | Gap | Who ships it |
|---|-----|--------------|
| S1 | **Advanced triggers: width/glitch, timeout, runt, window, nth-edge, rise/fall-time, edge-then-edge; holdoff; A/B sequences with delay-by-time/events** — we are EDGE-ONLY today | all 14 |
| S2 | **Zone qualified trigger** (draw a zone, must/must-not intersect) | Keysight 4000X, R&S MXO4 |
| S3 | **Automated Search & Mark** over a long record (8 event types, results listed/marked) | Tek standard |
| S4 | **User-settable measurement thresholds** (10/50/90 % or absolute) | all |
| S5 | **Waveform histograms** (vertical/horizontal, with stats) | Tek, Keysight |
| S6 | Measurement **logging to file** + alarms feed | Pico, Keysight |
| S7 | Video/NFC/USB triggers | niche — park |
| S8 | Eye diagram / TIE jitter | park (D11 E5) |

### Spectrum/FFT gaps (F-series)
| # | Gap | Who ships it |
|---|-----|--------------|
| F1 | **Delta markers + marker table + next-peak left/right + marker→center** (we have 5 auto peak markers only) | all 8 |
| F2 | **Trace functions: max-hold / min-hold** (+ explicit average) over successive analyses | all 8 |
| F3 | **Limit lines with verdict + save-on-event** (we have harmonic limits + FFT masks; a general upper/lower envelope verdict is missing) | Anritsu, Willtek |
| F4 | **CISPR detectors (quasi-peak/average) — EMC pre-compliance** (our IEC 61000-3-2 is the harmonics half; the CISPR radio-noise half is missing) | Tek SPECMON, R&S |
| F5 | Channel power / ACPR / occupied bandwidth | all RF-class |

### Console gaps (C-series)
| # | Gap | Who ships it |
|---|-----|--------------|
| C1 | **Checksums/CRC appended to sent commands** (sum, XOR, CRC-16 variants) | Docklight, RealTerm |
| C2 | **Live dashboards from parsed name=value frames** (graphs from console traffic) | Serial Studio, SerialPortTool |
| C3 | **Scripted send/expect sequences** (we have command buttons + auto-repeat; no expect logic — but our YAML test sequences are the honest 80 %) | Docklight, Zoc |
| C4 | XMODEM/YMODEM file transfer | niche |
| C5 | Third-party port sniffing | needs driver-level tap — park |

### The creative differentiators we can lead with (not copy)
1. **ONE rule engine, three instruments**: a width/glitch/timeout/runt/nth-edge
   engine that simultaneously powers scope TRIGGERS, LA triggers and waveform
   SEARCH — competitors ship these as three separate features; ours land as one
   Core engine with every match feeding the EventDatabase timeline
2. **Zone trigger from the mask vocabulary**: the user already draws mask
   zones (R123); the SAME zones qualify the trigger (must-hit / must-miss) —
   Keysight needs a separate zone-drawing mode
3. **Search & Mark lands on the timeline with timestamps and click-to-zoom**
   (we own the EventDatabase — a scope "search" that becomes navigable events)
4. **EMC pre-compliance complete**: IEC 61000-3-2 (have) + CISPR detectors (F4)
   + limit-line verdicts (F3) in one app at student pricing
5. **Console dashboards riding the existing capture/chart stack** (C2) —
   name=value frames straight onto the workbench charts
6. **Free-SKU replay analysis**: every new analysis runs on .enfcap files
   without hardware — none of the 50 can do that with THEIR software

---

## Recommended build order (merged with scan 1's G/L series — see ROADMAP)
1. **R152 — WAVEFORM RULES (the unified trigger & search engine)**: edge-with-
   hysteresis, width/glitch, timeout, runt, nth-edge + FindAll/FindFirst —
   Core-only, mirror-first; fills S1's core + L2 + S3's engine in one stroke
2. R153 scope adoption: the advanced-trigger combo + Search & Mark → timeline
3. R154 LA adoption: width/timeout trigger + the digital measurement panel (L4)
4. R155 decoder wave 1: Modbus-ASCII/RTU framing, LIN, 1-Wire, parallel bus (L1)
5. R156 CAN-from-lanes (the CAN pack's missing lane bridge)
6. R157 the modulation family PM/FSK/PSK/SUM + log/list sweep (G1+G4)
7. R158 spectrum markers suite (F1+F2: delta markers, table, max/min hold)
8. R159 sequence + burst (G2+G3) · 9. R160 pulse + arb library (G5+G6) ·
10. R161 trigger-on-decode (L3) + console checksums (C1) · 11. R162 EMC pack
    (F3+F4+F5) · 12. R163 PRBS/noise-BW/harmonic editor (G7+G8+G10) ·
13. R164 console dashboards (C2) · 14. R165 dual-channel gen (G9) ·
15. R166 capture→AWG replay (G11) · 16. R167 mixed analog+digital view (L6) ·
17. R168 waveform histograms (S5) + measurement thresholds (S4) + logging (S6) ·
18. R169 digital pattern output (G12) — the 2.6 bridge rehearsal
