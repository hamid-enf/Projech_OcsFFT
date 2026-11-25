# ENF OcsFFT — Competitor & Capability Scan R190

> **خلاصه (فارسی):** بازبینی کامل اینترنت در ۲۰۲۶-۰۹-۲۵ — ۵۵ برند در هفت دسته. سؤال ENF:
> «قابلیتی هنوز مونده که ما نداریم؟» جواب کوتاه: **بله — ده قلمرو سطح نرم‌افزار که رقبا
> دارند و ما نداریم؛ صدر فهرست: تحلیلگر پاسخ فرکانسی (بُد/گین-فاز)، ترند/هیستوگرام
> اندازه‌گیری‌ها، CAN FD و دکودرهای مدرن، نمای DMM، لاگر بلندمدت به دیسک، طراحی فیلتر
> FIR/IIR، خروجی WAV/HDF5/MDF4، همبستگی/کهسترال، IP3، و کتابخانهٔ ماسک‌های استاندارد.**
> بقیهٔ شکاف‌ها یا اپوک سخت‌افزارند (نرخ‌های real-time، RF/IQ) یا تصمیم فلسفی
> (رابط وب/ابر/چندزبانه/پلاگین). سمت دیگر سکه: باتری ۲۱۹۸ چکِ headless، آینه‌اول،
> trigger-on-decode، اکشن‌های ماسک با لاگ مانا (R190)، عمق EMC (خطوط حد + آشکارسازهای
> CISPR + ACPR/OBW)، ترتیب‌دهی تست با گزارش HTML، و session تک‌فایلی — این‌ها را هیچ‌کدام
> از ۵۵ برند با این انضباط تحویل نمی‌دهند.

**Status:** ✅ Round 2 complete (R190, 2026-09-25) — web-verified against current
vendor pages, manuals, datasheets and release notes (sources listed at the end;
claims cite [n]). Round 1 (Session 2, 2026-09-16, 24 products) remains the
baseline; this scan re-verifies and extends it. A handful of well-known brands
are carried at **category level** (marked †) where no page was re-fetched this
round — every GAP claim, however, is backed by a fetched source.

**Purpose:** ENF's order — "یک جستجوی کامل در سطح اینترنت… مثلا ۵۰ برند مطرح رو چک
کنی… ببینی قابلتی هنوز مونده که ما نداریم؟ با دقت."

---

## 1. What we already have (the honest baseline, from the code at `47bc9ac`)

- **Scope:** 4 simulated channels, 12 analog trigger families (edge…video
  PAL/NTSC), X-Y + phosphor persistence, math formula engine (R185 filters:
  lp/hp/movavg/bandpass/env + the full expression language), gated statistics,
  segmented memory + history ring + LabPlayer playback, waveform mask with
  on-fail ACTIONS (stop/save/log) and a session-durable event log (R190),
  zone search, deep measurements (DeepMeasure), auto-scale.
- **Frequency domain:** FFT analyzer with markers/holds (max/min/avg), CISPR
  QP/AVG detectors, EMC limit lines (piecewise log-linear), harmonic limit
  tables (IEC 61000-3-2), channel power/ACPR/99%-OBW, THD/SFDR/SINAD
  capabilities (FFTA), spectrogram window, 1/1-1/3-octave audio analyzer
  (IEC 61260) with weighting + Parseval honesty.
- **LA / digital:** 15 protocol decoders (UART, I²C, SMBus, SPI, I²S,
  Manchester, 1-Wire, CAN, LIN, Modbus, parallel, PS/2, NEC-IR, DMX512,
  JTAG) — all state machines with loud refusals; trigger-on-decode (R161);
  UART frame *output* engine (PatternOut); eye/TIE analyzer; mixed-signal
  view; motor analyzer with order tracking (RPM/orders/non-sync probe);
  power/polyphase/compliance/profiler windows.
- **Automation & I/O:** test sequences (YAML) + HTML reports, in-app script
  lab (R178), Python notebook export, SCPI console, serial terminal +
  XMODEM, command/send panels, serial dashboard (R164).
- **Containers:** .enfcap, .enfsession (captures + config + results +
  annotations + the mask log since R190), exports CSV/JSON/MAT/VCD/HTML.
- **Discipline:** 2198-check headless battery, mirror-first goldens, 53
  static checks — nobody else in this scan ships anything comparable.

---

## 2. The 55-brand matrix

Legend: **»GAP»** = they have it, we lack it (see §3). † = category-level entry
(carried from Round 1 / general market knowledge, not re-fetched today).

### A. Bench scope / MSO vendors (15)

| # | Brand | Standout software capability (verified) | Relevant »GAP» |
|---|---|---|---|
| 1 | Keysight | Mask testing with **sigma-quality statistics** + downloadable industry-standard masks [1]; **Bode plots (FRA) standard even in Essential scopes** [2]; waveform+measurement histograms [2]; EZJIT jitter decomposition (Rj/Dj, BER bathtub) [3]; compliance suites PCIe/DDR/MIPI + vector signal analysis (75+ wireless standards) [4] | A1, A2, A10, B1, B9 |
| 2 | Tektronix | Spectrum View with RBW/center-span + RF-vs-time + spectrogram + IQ capture [5]; free 4-digit DVM + 8-digit counter [5]; "36 standard measurements with **trend, histogram, and spectrum plots**" [6]; user-defined filter creation tool (5-UDFLT) [5]; protocol breadth: I3C, SPMI, SENT, PSI5, CXPI, 10BASE-T1S, MIL-STD-1553, ARINC-429 [5]; IMDA motor + WBG-DPT [5] | A2, A3, A4, A6, B3 |
| 3 | Rohde & Schwarz | **Zone trigger on analog, SPECTRUM and MATH** (32 zones, polygons) [7][8]; history mode with player + overlay/average/envelope [9]; FreeRun triggerless mode for EMI debugging; 50k FFT/s; mask testing 4M tests/s; web-based remote UI [9] | A2, B3, C4 |
| 4 | Teledyne LeCroy | **All-instance measurements** with histicons/histograms, **Tracks/Trends**, parameter math, custom measurements via MATLAB/C++/VBScript [10]; WaveScan anomaly scan over hours/days; XDEV plugin scripting; 12 chainable math functions [11] | A2, A6, B6(plugins→C6) |
| 5 | Rigol | UltraSigma/UltraScope; deep memory (24→500 Mpts class) [12][13] | C1 (memory is HW) |
| 6 | Siglent | EasyScopeX; **built-in webserver remote control from any browser** [13]; 1 Mpts FFT [13] | C4 |
| 7 | Owon | **Documented SCPI** enabling custom automation apps [14] | — (we have SCPI console) |
| 8 | Hantek | 8-channel automotive specialization [14] | — |
| 9 | GW Instek † | Value PC scope software (Round 1) | — |
| 10 | Yokogawa | DLM5000HD + **IS8000 integrated platform** (multi-scope same time axis); dual-unit sync (8ch); auto-setup for in-vehicle serial buses; MATLAB WDF toolbox; symbol editor [15][16] | C4 (platform play) |
| 11 | Iwatsu † | Legacy high-integrity Japanese DSOs | — |
| 12 | Fluke † | ScopeMeter rugged handhelds + FlukeView | — |
| 13 | B&K Precision † | Budget bench + PC software | — |
| 14 | FNIRSI | DPOS350P tablet: scope + generator + spectrum + **Bode plotter** (a ~€400 tablet!) [17][18]; digital fluorescence display [18] — but edge-only trigger, no PC software, no math [17] | **A1 (even here!)** |
| 15 | Uni-Trend † | Budget tablets/handhelds | — |

### B. PC-scope / DAQ suites (12)

| # | Brand | Standout software capability (verified) | Relevant »GAP» |
|---|---|---|---|
| 16 | Pico Technology | PicoScope 7: 6 instruments; **DeepMeasure** (params on every cycle, up to 1M cycles) [19][20]; 30+ free decoders incl NMEA2000, isoSPI, 10BASE-T1S, diff-Manchester, I3C [21][22]; advanced math (integrals, derivatives, stats, Atan2, crest factor) [21]; **measurement logging to file** [21]; Actions exporting on events (incl MATLAB save) [21]; mask limit testing standard+custom [22]; 27 languages [22] | A2, A3, A5, A10, C5 |
| 17 | TiePie | Multi Channel software: scope/spectrum/**24-7 data logger**/multimeter-with-gauge/AWG + protocol analyzers incl **J1939, SENT, FlexRay** [23]; LAN/WiFi transparent network instruments; CMI multi-unit sync; unlimited zoom [24] | A3, A4, A5, C4 |
| 18 | Digilent WaveForms | 14+ instruments incl **Network analyzer (Bode/Nyquist/Nichols)**, **Impedance analyzer**, **Curve tracer**, Voltmeter, Data Logger, Protocol, **JavaScript script editor**; CZT in spectrum; LabVIEW/MATLAB interop [25][26] | A1, A4, A5, B2, C6 |
| 19 | NI † | LabVIEW graphical DAQ programming, the industrial ecosystem (Round 1) | C6 |
| 20 | Dewesoft | DewesoftX math: cepstrum, correlation, order tracking, modal, **rainflow fatigue**, class-1 SLM, PID; video/GPS/CAN sync; **unlimited streaming recorder >500 MB/s**; TEDS smart sensors; free unlimited analysis seats [27][28] | A5, A8, B6, C3(video/GPS) |
| 21 | VIRTINS | Multi-Instrument: **transfer function (Bode)**, coherence, auto/cross correlation, **LCR meter**, vibrometer, device test plan automation, DDP viewer with alarm limits, jitter statistics, shock response spectrum, multilingual, ActiveX [29][30] | A1, A2(stats), A6, A8, B2 |
| 22 | BitScope † | Mixed-signal USB scopes, networkable DSO software | — |
| 23 | Cleverscope † | PC spectrum+scope (NZ) | — |
| 24 | Red Pitaya | **Web-based app suite: Bode analyzer, LCR, VNA**, scope, spectrum, logic; visual programming; Bazaar app marketplace; C/Python APIs [31][32] | A1, B2, C4 |
| 25 | Analog Devices Scopy † | Free ADALM2000 multi-instrument suite (Round 1) | — |
| 26 | Keithley KickStart | Multi-instrument control (up to 8); **millions of readings streamed to PC disk**; waveform/measurement/screenshot logging; trend identification plots [33] | A5 |

### C. Logic analyzers (6)

| # | Brand | Standout software capability (verified) | Relevant »GAP» |
|---|---|---|---|
| 27 | Saleae | Logic 2: 23 built-in analyzers (incl SWD, MDIO, MIDI, HDMI-CEC, HDLC, USB, addressable LEDs) + 50 community; Python **HLAs** + analog-measurement extensions; automation API (Python + gRPC); live trigger on protocol + protocol search [34][35] | A3(long tail), C6 |
| 28 | sigrok/PulseView | 60+ decoders and growing (chip-level: EEPROMs, ADCs, DACs, ARM TPIU/ITM/ETM); **stackable decoders**; tabular output; binary/MIME export (I2S→WAV playback) [36][37] | A3, A7(WAV), C6 |
| 29 | Kingst | KingstVIS: 30+ decoders, polished UI, **decoder search**, autobaud, marker pairs, live mouse measurements [38][39] | A3 (minor) |
| 30 | DreamSourceLab | DSView: **~100 protocol decoders**, stacked decoders, dual-mode stream+buffer (16 G samples stream), demo mode [40][41] | A3 |
| 31 | IKALogic | ScanaStudio script ecosystem: decoder + **trigger-sequence generator** + **signal builder (protocol packet GENERATION)**; SDK Python/NodeJS/Rust/C; industrial receivers [42][43] | A3, B7 |
| 32 | ZeroPlus † | PC LA with protocol plugins + mixed analog/digital view [44] | — |

### D. RF / spectrum (6)

| # | Brand | Standout software capability (verified) | Relevant »GAP» |
|---|---|---|---|
| 33 | Signal Hound | Spike (free): real-time + zero-span, **analog+digital demodulation (LTE/WiFi/BT, EVM)**, phase noise, noise figure, EMC pre-compliance, interference hunting, **frequency mask trigger** [45][46] | A9(β), B3, B9, C2 |
| 34 | TinySA | Measurement presets: **harmonic, OIP3, phase noise, SNR, −3 dB width**; waterfall; big-number display; listen mode (AM/FM audio) [47][48] | A9 |
| 35 | Aaronia | RTSA Suite PRO: real-time 3D waterfall, unlimited recording, **automatic pulse classification** (WiFi/BT/GSM/DECT/QPSK/QAM…), block-based mission graphs, IQ record/replay, GPU [49][50] | B10, C2 |
| 36 | RF Explorer † | Windows companion analyzer | — |
| 37 | SDR#/SDRangel † | SDR ecosystem display/decoding | C2 |
| 38 | GNU Radio † | Flowgraph DSP framework | C6 |

### E. Audio / acoustics (6)

| # | Brand | Standout software capability (verified) | Relevant »GAP» |
|---|---|---|---|
| 39 | REW | Swept-sine IR + **stepped-sine THD vs frequency AND level**; IMD/multitone TD+N; **ISO 3382 room acoustics** (EDT/T20/T30, C50/C80/D50); **wavelet spectrogram**; impedance + Thiele-Small; EQ auto-design; 1/48-oct RTA; SPL meter; API (v5.40) [51][52][53] | B4, B5, B6 |
| 40 | ARTA | Dual-channel FRA; IMD per SMPTE/DIN/CCIF + DIM; **STI/RASTI speech intelligibility**; directivity; STEPS stepped-distortion/linearity suite [54][55] | A1(α), B5, B6 |
| 41 | Audio Precision | APx: production electroacoustics — Rub&Buzz, Thiele-Small, impedance in a **one-second sweep**; Bluetooth/HDMI/PDM I/O; self-contained project files [56][57] | B5, B6 |
| 42 | Smaart † | Live-sound transfer function / IR analysis | A1(α) |
| 43 | SpectraPlus † | Sound-card FFT suite (Round 1 adjacent) | — |
| 44 | FuzzMeasure † | macOS IR suite | — |

### F. Serial / telemetry / terminal (5)

| # | Brand | Standout software capability (verified) | Relevant »GAP» |
|---|---|---|---|
| 45 | Serial Studio | **14 bus drivers** (MQTT, Modbus, **CAN with DBC import + CAN FD**, OPC UA, Siemens S7, EtherNet/IP, IEC 104, BLE, TCP/UDP, audio, USB, HID); JS/Lua parsers; 20+ widgets incl waterfall w/ order axis; **MDF4 export**; TCP/gRPC/**MCP** APIs [58][59] | A3, A7, C4 |
| 46 | IO Ninja | Session **sniffer** (watch another app's port), attachable analyzer layers (Modbus), regex markup, terminal replay [60] | — (niche) |
| 47 | Docklight † | Scripted send/receive automation (Round 1) | — |
| 48 | RealTerm/HTerm † | Hex-first power terminals (Round 1) | — |
| 49 | YAT/CoolTerm/Termite † | Ubiquitous simple terminals (Round 1) | — |

### G. Math / scripting / plotting (5)

| # | Brand | Standout software capability (verified) | Relevant »GAP» |
|---|---|---|---|
| 50 | MATLAB | Signal Analyzer app: **persistence spectrum, scalogram (wavelet)**, ROI extraction; **Filter Designer (FIR/IIR)**; comm toolbox: **BER/EVM/MER/CCDF/constellation**; Instrument Control [61][62][63] | A6, B4, B9 |
| 51 | GNU Octave † | Free MATLAB-alike | — |
| 52 | Python stack † | numpy/scipy/pyqtgraph — our own origin (Round 1) | — |
| 53 | OriginLab † | Publication plotting/analysis | — |
| 54 | LabPlot/SciDAVis † | Open plotting | — |

*(55 = ENF OcsFFT itself — the reference.)*

---

## 3. THE GAP LIST — what they have and we don't

### Tier A — software-side, table-stakes at competitors, feasible on our demo/sim bench today

1. **»A1» Frequency-Response Analyzer / Bode plot (gain-phase).** The single
   clearest gap. Keysight ships FRA **standard** in entry-level Essential
   scopes ("Bode plots (FRA), mask testing, math, FFT, and serial protocol
   analysis, all standard" [2]); LeCroy's T3DSO explicitly markets the Bode
   plot as "replac[ing] expensive network analyzers" [64]; WaveForms has a
   dedicated Network instrument (Bode/Nyquist/Nichols) [25]; Red Pitaya has a
   Bode analyzer app [31]; VIRTINS computes the transfer function by dual FFT
   [29]; a €400 FNIRSI tablet has a Bode plotter [18]; REW/ARTA/Smaart are
   built around dual-channel FRA [51][54]. **We have nothing** — no transfer
   function anywhere in Core (grep-verified). The kicker: gen + scope already
   live in one app here, which is exactly the architecture FRA needs
   (stimulus out, response in, per-step gain/phase). Natural R191.
2. **»A2» Measurement trend/track + histograms (parameter and waveform).**
   Tek: "36 standard measurements with trend, histogram, and spectrum plots"
   [6]. LeCroy: All-instance measurements feeding histicons, histograms and
   tracks/trends [10]. Keysight: waveform + measurement histograms standard
   [2]. R&S exports per-acquisition measurement data with history [9]. We
   have running statistics (current/min/max/mean) but **no trend plot, no
   histogram** — the two views that turn statistics into diagnosis.

   **Correction (2026-09-25, the R191 recon — this row was half wrong):**
   the waveform histograms were ALREADY shipped in R168 (S5: the vertical
   sample-distribution and the horizontal per-cycle period histograms live
   in the Measurement Suite — the lesson: grep the tree before claiming a
   gap). What was actually missing was the TREND. R191 delivers exactly
   that and nothing more: TrendSeries over DeepMeasure's per-cycle rows
   (8 metrics, null/NaN skipped honestly with the holes kept in the
   indices), the suite's trend panel + CSV. The row narrows to
   "measurement trend".
3. **»A3» CAN FD + the modern bus long tail.** CAN FD: Tek [5], LeCroy [65],
   Serial Studio (with **DBC signal import**) [58]; SENT: Tek [5], TiePie
   [23], IKALogic [43]; I3C: Tek [5], PicoScope [22]; 10BASE-T1S / automotive
   Ethernet: Tek [5], Pico [21]; J1939: TiePie [23]; FlexRay: Tek, LeCroy,
   TiePie; MIL-STD-1553/ARINC-429 (aerospace): Tek [5]. Our 15-decoder family
   covers the classic head (and uniquely: PS/2, NEC-IR, DMX512, JTAG with
   honest resync semantics) but stops at CAN classic. CAN FD is the highest-
   value single addition (same frame family we already parse); DBC import is
   the deep version.

   **Correction (2026-09-25, the R191 recon):** DBC import ALREADY EXISTS
   here (Core/Can/CanDatabase.cs, shipped with the CAN analyzer) — the
   "DBC import is the deep version" framing overstated the gap. What is
   actually missing is CAN FD alone (batch 2).
4. **»A4» A real DMM/volteter + counter view.** Tek includes a 4-digit DVM
   and 8-digit trigger counter free with registration [5]; WaveForms has a
   Voltmeter instrument [25]; TiePie a multimeter with gauge display [23];
   VIRTINS a whole multimeter module with jitter statistics [29]; even tinySA
   has a "big number" marker readout [47]. Our numbers exist but live inside
   the measurements/statistics panels — no always-on meter face. Cheap,
   visible, honest.
5. **»A5» Long-duration data logging to disk.** TiePie: 24/7 uninterrupted
   streaming logger with stored-file navigation [24]; WaveForms: Data Logger
   instrument [25]; PicoScope: measurement logging to CSV, restart-on-change
   semantics [21]; Keithley KickStart: "millions of readings… streamed to PC
   disk" [33]; Dewesoft: unlimited transient recording >500 MB/s [27]. Our
   history ring is memory-bounded and session-embed-only. A logger window
   (CSV spool + time navigation) is the software-side answer.
6. **»A6» User-defined FIR/IIR filter design.** Tek sells a User-Defined
   Filter creation tool (5-UDFLT) [5]; MATLAB ships the Filter Designer app
   [62]; R&S lists user-defined filtering [9]; VIRTINS has digital filtering
   [29]. We have the preset composer (now channel-aware, R190) + the formula
   language — but no place to enter b/a coefficients or design a windowed
   FIR and apply it as a math function.
7. **»A7» Export formats: WAV now, industrial containers next.** REW exports
   signals and impulse responses as WAV [51]; PulseView exports decoded I2S
   as WAV [36]; Serial Studio records/replays **MDF4** [58]; Dewesoft exports
   to "universal file format, Excel, Matlab, FlexPro, Diadem, CSV, and many
   others" [28]; the NI world runs on TDMS/HDF5. We export CSV/JSON/MAT/VCD/
   HTML/enfcap. WAV is trivial for us (audio-range captures); HDF5/TDMS/MDF4
   is a real container-engineering round.
8. **»A8» Correlation as a VIEW + coherence + cepstrum.** VIRTINS: auto/cross
   correlation and coherence function displays [29]; Dewesoft: correlation +
   cepstrum in the standard math library [27]; ARTA/MATLAB likewise. We have
   cross-correlation *delay* (a single number, MeasurementMath) — no
   correlation-function plot, no coherence (the FRA companion!), no cepstrum.
9. **»A9» Spectrum measurement presets: IP3/OIP3, SNR, −3 dB width.** tinySA
   ships one-keystroke HARMONIC / **OIP3** / PHASE NOISE / SNR / −3DB-WIDTH
   modes [47][48]; Signal Hound adds noise figure and phase-noise suites
   [45]. We have THD/SFDR/channel-power/ACPR/99%-OBW and harmonic limit
   tables — but no two-tone IP3 and no one-keystroke SNR/width modes.
10. **»A10» Standard mask libraries + sigma-grade mask statistics.** Keysight:
    "automatic mask creation using input standard", downloadable multi-region
    industry masks, pass/fail statistics with **sigma quality**, run-until
    (N tests / duration / sigma) [1]; PicoScope: standard and custom masks
    [22]. We have custom segments + episode/verdict counters + actions
    (arguably better *responses* than most) — but no standard-mask library
    and no sigma-style quality metric.

### Tier B — present at competitors, heavier or a domain decision

- **»B1» Jitter decomposition (Rj/Dj, TJ@BER, bathtub).** Keysight EZJIT
  Plus: wizard-driven Rj/DJ separation, spectral + tail-fit RJ extraction,
  BER bathtub [3]. We stop at TIE/eye. Computable from deep captures;
  a statistics-heavy round.
- **»B2» Impedance/LCR + curve-tracer views.** WaveForms Impedance analyzer
  + Curve tracer [25]; Red Pitaya LCR app [31]; VIRTINS LCR [29]; REW
  impedance + Thiele-Small [51]. Our power pack already does V/I math — an
  impedance view is a domain skin on it (shunt/series model), honest with a
  real reference resistor.
- **»B3» Zone trigger on spectrum/math + frequency-mask trigger.** R&S zone
  trigger works across analog, **spectrum** and **math**, 32 zones [7][8];
  Signal Hound has hardware frequency-mask triggering [46]. Our zone is a
  time-domain search qualifier on the waveform trace.
- **»B4» Scalogram (wavelet) + persistence spectrum.** MATLAB [61][63]; REW
  wavelet spectrograms [51][53]. We have the STFT spectrogram only.
- **»B5» The audio distortion suite: stepped-sine THD vs level/frequency,
  IMD per SMPTE/DIN/CCIF/DIM, multitone TD+N.** REW [51][53], ARTA [54],
  APx [56]. Our THD lives in the FFT window; there is no swept-distortion
  campaign.
- **»B6» Room-acoustics + electroacoustics domain** (ISO 3382 RT60/EDT, C50/
  C80, STI, Thiele-Small, Rub&Buzz): REW [51], ARTA [54], APx [56]. A
  domain choice, not a tooling hole.
- **»B7» Protocol packet builders beyond UART.** IKALogic's signal builder
  generates protocol packets for the LA's generator [43]; we output UART
  frames (PatternOut) — I²C/SPI/CAN packet builders would close the loop.
- **»B8» Rainflow fatigue counting.** Dewesoft [28]. Niche machinery domain.
- **»B9» Digital modulation analysis** (EVM/MER, constellation, BER, CCDF):
  MATLAB comm toolbox [63], Signal Hound Spike [45], Aaronia auto-
  classification [49]. A whole new domain; software-computable but large.
- **»B10» Automatic signal classification.** Aaronia decodes WiFi/BT/GSM/
  DECT/QPSK/QAM automatically [49]. ML-adjacent; not now.

### Tier C — hardware epoch (transports 2.6) or philosophy (documented decisions)

- **»C1»** Real-time hardware rates (R&S 4.5 Mwfms/s + 50k FFT/s + ASIC zone
  trigger at 600k/s [7][8]; Tek >500k wfms/s [5]; Keysight 270k mask tests/s
  [1]) — meaningless until real inputs stream.
- **»C2»** RF hardware: IQ capture, demodulation engines, phase-noise
  measurements, tracking generators (Signal Hound, Aaronia, SDR world).
- **»C3»** Video/GPS/TEDS sensor sync (Dewesoft [27]).
- **»C4»** Remote/web/cloud interfaces — Siglent webserver [13], LeCroy
  embedded web server [65], Red Pitaya browser apps [31], TiePie LAN/WiFi
  instruments [23], TekDrive cloud [5], Serial Studio MQTT/gRPC/MCP [58],
  REW's new API [53]. Our offline-by-design stance is documented; if the
  licensing epoch wants remote activation, a minimal local API is the
  honest boundary — a decision, not an oversight.
- **»C5»** Multilingual UI (PicoScope 27 languages [22]; VIRTINS; R&S) —
  our English-only rule is an explicit R110 decision.
- **»C6»** Community plugin ecosystems (Saleae HLAs + 50 community analyzers
  [34]; sigrok Python decoders [36]; ScanaStudio scripts [43]; WaveForms
  SDK [26]; LeCroy XDEV [11]). We have the in-app ScriptLab (R178) but no
  external plugin SDK — an architecture decision with licensing
  implications.

---

## 4. Where we are ahead (verified against the same sources)

- **Engineering discipline:** 2198 headless checks, mirror-first goldens, 53
  static checks, session round-trips with checksums. No vendor in §2
  publishes anything equivalent — PicoScope's release notes are the closest
  culture [21], and they don't ship a self-verifying battery.
- **Trigger-on-decode composed from decoder rows** (R161): Keysight/Tek
  charge option money for protocol triggers [5]; ours is generic over any
  decoder's row kinds.
- **Mask ACTIONS with a durable event log** (R186/R190): stop/save/log with
  episode semantics — PicoScope's "Actions" arrived at 7.1.29 [21]; most
  bench scopes still stop-or-nothing.
- **EMC pre-compliance depth:** CISPR QP/AVG detectors + piecewise limit
  lines + channel power/ACPR/OBW + IEC 61000-3-2 harmonic tables — at our
  tier, only PicoScope/Siglent play here, and none expose the verdict
  semantics we do (NotMeasured is reported, never silently passed).
- **Automation:** YAML test sequences + self-contained HTML reports + Python
  notebooks + in-app script lab — the closest competitor feature is
  VIRTINS' "Device Test Plan" [29] and KickStart [33], both shallower.
- **Sessions as one portable file** with embedded captures, annotations,
  config, results, and now the mask event log (R190) — WaveForms'
  workspace/.dwf3split [25] and APx project files [56] are the only
  comparable containers, and neither embeds the raw captures the way
  .enfsession does.
- **The exotic decoder tail done honestly:** PS/2, NEC-IR, DMX512, JTAG with
  documented resync semantics — Saleae ships PS/2 and DMX-512 too [35], but
  nobody documents mid-stream resync the way our rows do.

---

## 5. Recommendation (ENF's call, per the R187 epoch framing)

The software side is still feature-complete against *bench basics*, but this
scan shows ten specific, software-side capabilities the market now treats as
table-stakes (Tier A). Ranked by value-per-round with our architecture:

1. **R191 — FRA/Bode (»A1») — DELIVERED (batch 1 of the harvest, with »A2»):**
   the #1 gap; gen+scope in one app is the exact architecture it needs.
   Mirror-first (mirror_r191.py, 12/12); demo DUTs = the one-pole RC
   low-pass (fc = 1 kHz, the honest golden is its z-domain response:
   −3.00994 dB / −44.105° at the corner) plus the trivial ×0.5 / ×2 /
   ×−2.5 references.
2. **The measurement TREND (»A2», narrowed) — DELIVERED in the same R191
   batch:** pure Core + chart work on existing DeepMeasure rows (the
   histograms were already there since R168 — see the Tier-A correction).
   ENF's batching directive (2026-09-25): the harvest proceeds in
   multi-item batches with a joint manual test after each — batch 1 =
   A1+A2 (this round); batch 2 = A3 CAN FD + A4 DMM view + A5 disk
   logger; batch 3 = A6 FIR/IIR + A7 WAV + A8 correlation/coherence;
   batch 4 = A9 IP3/SNR presets + A10 mask library.
3. **R193 candidate — CAN FD decoder + DBC import (»A3»):** the ×15 pattern's
   natural wave 3; CAN FD alone is one round, DBC signal naming a second.
4. **R194 candidate — the meter/logger pair (»A4»+»A5»):** always-on DMM face
   + long-run CSV logger; two small visible rounds.
5. **R195 candidate — user FIR/IIR (»A6») + WAV export (»A7»):** one round
   each; the filter tool doubles as an FRA validator.

Or the epochs, unchanged from R187: **(b) licensing/release hardening** —
now with a scan-backed argument that the software differentiators above
(deserves shipping) are real; **(c) transports 2.6** — which unlocks Tier C
and makes Tier A measurable on real signals.

---

## 6. Sources (fetched 2026-09-25)

1. Keysight — Using Oscilloscope Mask Testing: https://docs.keysight.com/kkbopen/using-oscilloscope-mask-testing-to-capture-elusive-events-601758717.html
2. Keysight — Essential Benchtop Oscilloscopes (FRA/mask/histograms standard): https://www.keysight.com/us/en/products/oscilloscopes/infiniivision-2-4-channel-digital-oscilloscopes.html
3. Keysight — EZJIT Plus jitter analysis: https://www.keysight.com/us/en/assets/7018-01186/data-sheets/5989-0109.pdf
4. Keysight — Oscilloscopes Catalog (compliance/VSA): https://www.keysight.com/us/en/assets/7120-1220/catalogs/Oscilloscopes.pdf
5. Tektronix — 5 Series MSO Low Profile datasheet (DVM, counter, RFVT, UDFLT, protocol list, IMDA): https://www.tek.com/en/datasheet/5-series-mso-low-profile
6. Tektronix — 5/6 Series features flyer (36 measurements w/ trend/histogram/spectrum plots): https://assets.testequity.com/te1/Documents/pdf/tektronix/MSO5-MSO6-features-flyer.pdf
7. R&S — MXO 4 product page (zone on analog/spectrum/math): https://www.rohde-schwarz.com/us/products/test-and-measurement/oscilloscopes/rs-mxo-4-oscilloscope_63493-1164992.html
8. R&S — Zone trigger software (8 zones, polygons, time+frequency): https://www.rohde-schwarz.com/us/products/test-and-measurement/general-analysis/zone-trigger-oscilloscope-software_63493-504643.html
9. R&S — MXO 3 brochure (history player/overlay/average/envelope, FreeRun, 50k FFT/s, web remote): https://assets.testequity.com/te1/Documents/pdf/rohde-schwarz/R&S_MXO-3-Series_Digital-Oscilloscopes_Brochure_1025_Sep25_V403.pdf
10. LeCroy blog — The Periodic Table of Oscilloscope Tools: Measure (all-instance, histicons, tracks, parameter math, custom measurements): https://blog.teledynelecroy.com/2017/07/the-periodic-table-of-oscilloscope_12.html
11. LeCroy — Scope Options & Accessories (WaveScan, XDEV, 12 math functions): https://cdn.teledynelecroy.com/files/pdf/scope-options-accessories.pdf
12. ElectricNerds — Rigol vs Siglent vs Hantek: https://electricnerds.com/rigol-vs-siglent-vs-hantek/
13. MiSec — Best Hobbyist Oscilloscopes (Siglent webserver, Rigol SCPI/HDMI): https://misec.net/best-hobbyist-oscilloscopes-rigol-siglent/
14. FCCJ — 12 Best USB Oscilloscopes (Owon SCPI, Hantek automotive): https://www.fccj.org/best-usb-oscilloscopes/
15. Yokogawa — DLM5000HD (IS8000, DLMsync, MATLAB WDF): https://tmi.yokogawa.com/solutions/products/oscilloscopes/digital-and-mixed-signal-oscilloscopes/dlm5000hd-series-mixed-signal-oscilloscope/
16. Electronic Design — DLM3000HD + IS8002CDV: https://www.electronicdesign.com/technologies/test-measurement/article/55140337/electronic-design-yokogawa-high-definition-oscilloscopes-supported-by-advanced-viewing-software
17. FNIRSI — DPOS350P product page (4-in-1 incl FRA): https://www.fnirsi.com/products/dpos350p
18. Elektor — FNIRSI DPOS350P review (Bode plotter, digital fluorescence, limits): https://www.elektormagazine.com/review/fnirsi-dpos350p-oscilloscope-review
19. Pico Technology — PicoScope 7 announcement (DeepMeasure): https://www.picotech.com/library/news/product-news/picoscope-7-next-generation-oscilloscope-software-for-enhanced-performance-and-user-experience
20. element14 — Hands-on with PicoScope 7 (DeepMeasure cycle table): https://community.element14.com/challenges-projects/element14-presents/workbenchwednesdays/w/documents/71842/
21. Pico Technology — PicoScope 7.2.24 release notes (NMEA2000, isoSPI, 10BASE-T1S, I3C, diff-Manchester, measurement logging, actions, math additions): https://www.picotech.com/downloads/_lightbox/picoscope-7-stable-for-windows
22. GSAS India — PicoScope 7 overview (mask standard+custom, 27 languages): https://gsasindia.com/products/pico-technology/picoscope-7-software
23. TiePie — Multi Channel software (instruments incl J1939/SENT/FlexRay decoders, gauge multimeter): https://www.tiepie.com/en/oscilloscope-software
24. TiePie — MultiScopes (24/7 data logging, network, CMI): https://www.tiepie.com/en/multi-oscilloscope
25. Digilent — WaveForms 3.24.3 manual (instrument list incl Network/Impedance/Tracer/Voltmeter/Logger/Script): https://files.digilent.com/manuals/WaveForms/3.24.3/main.html
26. Digilent — Analog Discovery 3 (SDK, LabVIEW/MATLAB, script editor): https://digilent.com/shop/analog-discovery-3/
27. Dewesoft — DewesoftX (math library, FFT/order/fatigue, transient recorder): https://dewesoft.com/products/dewesoftx
28. Dewesoft — Fatigue analysis (rainflow/Markov, exports): https://dewesoft.com/applications/fatigue-analysis
29. VIRTINS — Multi-Instrument (Bode/coherence/LCR/vibrometer/test plan/DDP/ActiveX): https://www.virtins.com/multi-instrument.shtml
30. VIRTINS — brochure (correlation, transfer function, multilingual): https://www.virtins.com/Multi-Instrument-Brochure.pdf
31. Meilhaus — Red Pitaya (Bode/LCR/VNA apps, marketplace): https://www.meilhaus.de/en/Infos/redpitaya
32. Red Pitaya GitHub (web-based instruments, C/Python APIs): https://github.com/RedPitaya/RedPitaya
33. Tek/Keithley — KickStart (8 instruments, millions of readings to disk): https://www.tek.com/en/products/keithley/keithley-control-software-bench-instruments/kickstart
34. Saleae — Extensions & API overview (HLAs, analog measurements, 23 built-in + 50 community): https://www.saleae.com/support/extensions-api/extensions-apis-and-sdks
35. Saleae — Protocol Analyzer SDK (pre-installed analyzer list incl PS/2, DMX-512, SWD, MDIO, MIDI, USB): https://www.saleae.com/support/extensions-api/protocol-analyzer-sdk/protocol-analyzer-sdk
36. sigrok blog — the ever-expanding world of sigrok (stacked decoders, WAV/MIME export): https://www.sigrok.org/blog/node
37. sigrok releases history (60+ decoders, ARM TPIU/ITM/ETM): https://sigrok6.rssing.com/chan-9800496/all_p7.html
38. Of Zen and Computing — 10 Best Logic Analyzers (KingstVIS 30+ protocols): https://www.ofzenandcomputing.com/best-logic-analyzers/
39. Tech-Twist — Kingst LA5016 review (decoder search, autobaud, markers): https://tech-twist.eu/en/posts/2025/la5016/
40. GoodiesRC — 10 Best USB Logic Analyzers (DSView ~100 decoders, dual mode): https://goodiesrc.com/best-usb-logic-analyzers/
41. Tom Verbeure — DSLogic U3Pro16 review (stacked decoders, demo mode): https://tomverbeure.github.io/2025/04/12/DSLogic-U3Pro16-Teardown.html
42. IKALogic — SP259 (ScanaStudio decoders, hardware trigger engine, scripting): https://www.ikalogic.com/logic-analyzers/sp259/intro/
43. IKALogic — ScanaStudio manual (script ecosystem: decoder + trigger generator + signal builder; SDK): https://cdn.ikalogic.com/docs/man/Ikalogic-logic-analyzers-manual.pdf
44. classic-computing forum — ZeroPlus software/plugins (German): https://forum.classic-computing.de/forum/index.php?thread/19897-logic-analyzers/
45. Signal Hound — Spike at-a-glance (modes incl demod, phase noise, NF, EMC, interference): https://signalhound.com/news/signal-hounds-spike-at-a-glance-part-1-what-is-spike/
46. Armada — SM200B + Spike (frequency mask trigger, IQ): https://www.armadainternational.com/2021/06/the-strength-of-signal-hound/
47. TinySA wiki — Menu tree (harmonic/OIP3/phase-noise/SNR/−3dB, big number, listen): https://tinysa.org/wiki/pmwiki.php?n=TinySA4.MenuTree
48. TinySA Ultra menu chart PDF (measurement presets, waterfall): https://www.radiomanual.info/schemi/ACC_instrument/TinySA_Ultra_user_2023.pdf
49. Aaronia USA — RTSA-Suite (3D, classification, blocks, remote): https://aaroniausa.com/rtsa-suite-software/
50. everything RF — Aaronia RTSA PRO (unlimited markers, IQ record/replay): https://www.everythingrf.com/community/safely-detect-fast-and-short-signals-precise-measurements-with-real-time-spectrum-analyzers-from-aaronia
51. REW — Features page (swept sine, stepped THD, IMD, ISO 3382, impedance, T-S, EQ, WAV): http://www.roomeqwizard.com/features.html
52. REW — What's new in 5.40 (API, 3D waterfall, stepped THD vs level, wavelet): https://www.roomeqwizard.com/betahelp/help/html/newin5.40.html
53. AES Melbourne — REW overview talk (feature tables, wavelet, min-phase): https://www.aesmelbourne.org.au/wp-content/media/AESMelb_REW_August2022.pdf
54. ARTA — User manual (dual-channel FRA, IMD standards, STI/RASTI, directivity): https://artalabs.hr/download/ARTA-user-manual.pdf
55. ARTA/STEPS — stepped distortion & linearity: https://artalabs.hr/download/STEPS-user-manual.pdf
56. Audio Precision — APx555B (electroacoustic suite, project files, ASIO): https://www.ap.com/analyzers-accessories/apx555
57. Electronic Design — APx electroacoustic suite (Rub&Buzz, T-S, impedance): https://www.electronicdesign.com/technologies/communications/article/21203634/audio-precision-software-enhances-loudspeaker-test
58. Serial Studio — homepage (14 drivers, CAN FD + DBC, MDF4, MCP/gRPC/TCP): https://serial-studio.com/
59. Serial Studio — AGENTS.md capability matrix (widgets, parsers, replay): https://github.com/Serial-Studio/Serial-Studio/blob/master/AGENTS.md
60. IO Ninja — Serial Port Monitor (sniffer, layers, regex markup): https://ioninja.com/plugins/serial-monitor.html
61. MathWorks — Signal Analyzer app (persistence spectrum, scalogram, ROIs): https://www.mathworks.com/help/signal/ug/use-signal-analyzer-app.html
62. MathWorks — Signal Processing Toolbox (Filter Designer): https://www.mathworks.com/products/signal.html
63. MathWorks — Test & Measurement (BER/EVM/MER/CCDF/constellation): https://www.mathworks.com/help/comm/test-and-measurement.html
64. ValueTronics — LeCroy T3DSO3054HD (Bode plot "replaces expensive network analyzers", trend/track, histogram): https://valuetronics.com/products/t3dso3054hd-teledyne-lecroy-digital-oscilloscope-new
65. Metronic — LeCroy T3DSO3000 datasheet (CAN FD, SENT, web server control, histogram/trend): https://www.metronic.dk/CustomerData/Files/Folders/6-lecroy-pdf/6017_t3dso3000datasheet.pdf
