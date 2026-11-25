# COMPETITOR_SCAN_R209 — the fresh market scan (the new map's foundation)

> **خلاصه (فارسی):** اسکن تازهٔ بازار پس از بسته‌شدن صفحهٔ نرم‌افزاری (R208، درخت `666634f`، سوئیت ۲۳۷۶). ۱۱ دستهٔ محصول برتر بررسی شد؛ فیچرها استخراج و با درخت ریپو (نه حافظه) تطبیق داده شد. **نتیجهٔ اصلی:** دامنه‌های اسکوپ/FFT/LA/صوت/توان‌آنالوگ/اتوماسیون ما در تراز یا جلوتر از میانگین بازارند؛ گپ‌های واقعیِ نرم‌افزاری در سه خوشه متمرکزند: **(۱) الکترونیک قدرت** (تلفات کلیدزنی · SOA · دابل‌پالس · منحنی B-H)، **(۲) ماشین‌های الکتریکی و نگهداشت پیش‌بینانه** (MCSA با فرکانس‌های خطا · پاکت Hilbert)، **(۳) لایه‌های بالاتر CAN** (ISO-TP · UDS · J1939 · OBD-II) — به‌علاوهٔ متد Farina در صوت و ابزارهای ریز (curve tracer · lock-in · فاز-نویز · bathtub). صف پیشنهادی R209+ در §5.
>
> **اصلاحیهٔ عمق (همان روز، پس از چالش ENF):** چهار ردیف این سند در هر دو جهت غلط بود و اصلاح شد (DBC multiplexing در واقع **رد می‌شود**؛ دکدرهای LIN/Modbus/Manchester/1-Wire/I²S/SMBus **موجودند**؛ SINAD/IMD/SFDR و channel-power/OBW/ACPR **داریم**). ممیزی عمیقِ موتورها (خواندن کد، نه نام) + شش دستهٔ بازار جدید (NI/DIAdem · Dewesoft · باتری/خورشیدی · VNA · کیفیت توان · REW) در **`DEPTH_AUDIT_R209.md`** — پاسخ کامل به «دیگه تمومه؟» آنجاست (§5).

## 1. Scope & method

- **Tree:** `666634f` (R208 delivered; the software page closed against every prior scan). Every HAVE/LACK claim below was **grep-verified against the repo** (the 3.325 lesson — the R184 scan's stale remainder table cost us a wrong answer once already).
- **Categories scanned (2026 sources):** bench DSOs, PC-based USB scopes/DAQ, logic analyzers, power-electronics analysis suites, motor-drive & machine-diagnostics tools, CAN/automotive higher layers, audio/acoustics methods, vibration/NVH, math ecosystems, embedded trace, robotics/IMU tooling.
- **The filter (ENF's directive):** every feature that an electrical / electronics / computer / robotics engineer uses, **workable from analog + digital DATA** (captured or file-loaded) — i.e. software-side analysis. Hardware-bound capabilities are listed once in Tier C for the map, not scanned deeply.

## 2. Where we stand (the "have" inventory, verified)

~150 Core engine files, 31 instrument windows, 2376 self-test checks, 62 static guards. *(Corrected by the depth pass — see `DEPTH_AUDIT_R209.md` §2; four rows below were wrong in both directions.)* Domains shipped: scope (full trigger zoo incl. zone/window/runt/pulse/glitch/serial-decode triggers, segmented, history, persistence, math channels + reference traces, DeepMeasure, cursors math) · FFT (masks + zone verdicts + campaign, EMC/CISPR pre-compliance **with QP/average detectors, channel power, OBW, ACPR**, presets IP3/SNR/−3dB, spectrum EDITOR, markers **delta/table/prominence**, STFT spectrogram + Morlet CWT scalogram, **THD+N/SINAD/SFDR/IMD**) · LA (**16 decoder families** incl. CAN FD, **LIN, Modbus, Manchester, 1-Wire, I²S, SMBus**, JTAG/PS2/NEC/DMX; DBC import — **multiplexing refused today**; pattern triggers, decode-trigger, protocol search, sessions) · audio (octave/RTA + **A/C/Z weighting**, room acoustics Schroeder **EDT/T30/C50/C80/D50**, stepped distortion, **STI (full IEC 60268-16)**, **Thiele-Small**, **Rub&Buzz**, WAV) · RF/baseband (QAM/PSK/APSK **EVM/MER/BER**/CCDF, eye + **jitter decomposition**) · power (1φ/3φ, Clarke/**Park DQ0 + phasor** ✓ verified, compliance IEC 61000, efficiency, IoT profiler, rainflow) · motor (order waterfall **with tacho** ✓, PWM analysis) · FRA/Bode · impedance/LCR · correlation/**coherence**/cepstrum · filters FIR/IIR designer + envelope presets · automation (YAML ATE + HTML reports, SCPI engine, Python/C# scripting, **run-until campaigns**) · measurement suite (histograms/trends/logging, **threshold-parameterized**, overshoot/preshoot/delay/phase) · session/export containers (.enfsession/.enfcap/VCD/MAT/CSV/HTML).

## 3. Category scans

### 3.1 Bench oscilloscopes — Keysight Infiniium/InfiniiVision, Tek 4/5/6-Series MSO, R&S MXO 3/5/8, Rigol DHO, Siglent X-E
Sources: keysight.com (D9010JITA, D9010PWRA), tek.com (4/5/6-series help + IMDA datasheet), rohde-schwarz.com / valuetronics / allaboutcircuits (MXO interviews), testflowinc.com, element14 comparison.

| Their analysis feature | Ours |
|---|---|
| Mask/limit testing + actions, statistics | ✅ have (waveform + spectrum, actions, campaigns) |
| Measurement histograms / trends / spectra | ✅ have (MeasurementSuite + jitter suite) |
| Zone trigger (R&S: up to 8-point polygons, boolean, on waveform) | ✅ have (rect zones on waveform); polygon/multi-zone boolean = 🟡 partial |
| Jitter: TIE hist/trend/spectrum, RJ/DJ separation | ✅ have (JitterDecomposition) |
| Jitter: **BER bathtub**, **DDJ-vs-bit**, **phase noise dBc/Hz** (EZJIT Complete) | ❌ **lack** |
| Vertical-noise decomposition | ❌ lack (niche) |
| Spectrum with RBV/SVB + per-channel simultaneous spectra (Spectrum View / MXO 4×) | 🟡 have one FFT window; multi-spectrum views = minor UI gap |
| RF-vs-time traces, IQ capture (Tek) | 🟡 have baseband IQ via modulation suite; scope-inline RF traces = niche |
| Search on any trigger, FastFrame, history, reference traces, equation editor | ✅ have all |
| Compliance suites (USB/PCIe/HDMI…) | Tier C (standards bodies, hardware-adjacent) |

### 3.2 PC-based scopes / DAQ — PicoScope 7, Digilent WaveForms (Analog Discovery 3)
Sources: picotech.com datasheets (3405A/3000E/5000-series), gsasindia.com, digilent.com (AD3 reference manual + datasheet).

| Their feature | Ours |
|---|---|
| 40+ free decoders incl. **FlexRay** | 🟡 15 decoders; FlexRay + SWD + USB-PD + MIDI + HDMI-CEC + HD44780 = the long tail (Tier B) |
| DeepMeasure on every cycle | ✅ have |
| Mask auto-generation from a known-good capture (tolerance) | 🟡 parametric from-shape generation + run statistics shipped (MaskLibrary, R194); **generation from a captured golden unit = small gap** |
| Math channels incl. **derivative/integral/freq/min/max/average** | ✅ equation editor is deep (channels, filters, envelopes in-formula — MathEngine/ExpressionEvaluator); **only derivative/integral/frequency built-ins = gap** |
| Spectrum auto-measurements **THD+N, SINAD, IMD, SNR** | ✅ **have** (DistortionMetrics, R195: THD+N/SINAD/SFDR/CCIF two-tone IMD) — corrected by the depth pass |
| Waveform buffer playback/overlay | ✅ have (History) |
| **Curve tracer** (WaveForms) | ❌ **lack** — V-I curves from 2 channels, natural for us |
| **Lock-in amplifier** view (WaveForms) | ❌ **lack** — coherent demodulation; our lock-in math in R201/R204 is 90% of it |
| Data logger (60-day) | ✅ have |
| Nichols/**Nyquist** plots from network analysis (WaveForms) | ❌ **lack** — pure plotting of FRA data we already produce |
| PID controller, pattern-out, static IO, scripting | ✅ have (StaticIo, PatternOut, Python/C#/SCPI) |

### 3.3 Logic analyzers — Saleae Logic 2 + ecosystem
Sources: saleae.com, github.com/saleae/logic2-extensions, gsasindia.com partner pages.

| Their feature | Ours |
|---|---|
| Mixed analog+digital on same timeline | ✅ have (MixedSignal) |
| Trigger-on-protocol + protocol search | ✅ have |
| **Python Automation API (headless capture→decode→export, CI)** | 🟡 have ScriptHost/IScriptApi + SCPI; a documented headless/CI recipe = packaging gap |
| **High-Level Analyzer extension framework** (user Python decoders on top of our decoders) | ❌ **lack** — the one structural gap vs Saleae; fits our automation epoch |
| 23 built-in + 50 community analyzers | 🟡 15 built-in; community marketplace = Tier C (ecosystem) |

### 3.4 Power-electronics analysis suites — Keysight D9010PWRA/D4000PWRB, Tek SUP-PWR + WBG-DPT, Teledyne LeCroy PAS
Sources: keysight.com, tek.com app notes, cdn.teledynelecroy.com manuals, electronicdesign.com.

| Their feature | Ours |
|---|---|
| Input analysis: V/I RMS, crest, P/Q/S, PF, phase, harmonics (to 40th), inrush | ✅ have (PowerAnalysis + compliance); inrush = trivial on capture |
| **Switching loss (turn-on/off energy), conduction loss, Rds(on)/Vce-sat** | ❌ **lack — the headline gap** (verified: no switching-loss code) |
| **SOA with user mask + violation count** | ❌ **lack** (our SOA greps are false friends) |
| **Double-pulse test analysis (WBG-DPT): Eon/Eoff, reverse-recovery trr/Qrr, Qg** | ❌ **lack** — WBG-era table stakes |
| **B-H curve** (V + ∫I → hysteresis loop, core loss) | ❌ **lack** (LeCroy PAS ships it) |
| dv/dt, di/dt slew | 🟡 trivial on captured edges; packaged view = small gap |
| Modulation analysis (duty/period/freq vs time) | ✅ have (trend of running measurements) |
| PSRR + control-loop response (Bode) | ✅ have (FRA) |
| Multi-channel supply turn-on/off sequencing mask | 🟡 have waveform masks; sequencing view = packaging gap |

### 3.5 Motor drives & machines — Tek IMDA (5/6-series), MCSA platforms (iFactory, mcp-mcsa)
Sources: tek.com IMDA datasheet + primer, ifactoryapp.com, github.com/LGDiMaggio/mcp-motor-current-signature-analysis.

| Their feature | Ours |
|---|---|
| 3φ phasor diagram, DQ0 (Clarke/Park) | ✅ **have** (verified in PolyPhaseAnalysis — a prior scan assumption said gap; the tree wins) |
| Efficiency 2V2I/3V3I, harmonics IEC 61000-3-2 / **IEEE-519** | ✅ have IEC; IEEE-519 limits = small gap |
| PWM demod / edge-qualified envelope on drive outputs | 🟡 have envelope presets; packaged PWM-demod view = small gap |
| Line/switching ripple analysis | 🟡 partial (ripple measurement packaged = small gap) |
| Mechanical: speed/torque from encoder (QEI, PPR, pole pairs), commutation observation | 🟡 have tacho order tracking; **encoder QEI → angle/R-vector view = small gap** |
| **MCSA fault-frequency library**: broken rotor bar sidebands f₁±2sf₁, static/dynamic eccentricity f₁±f_r, stator negative-sequence | ❌ **lack — the PdM gap** (our FFT + slip + Park are the ingredients; the diagnostic layer is missing) |
| **Bearing defect frequencies (BPFO/BPFI/BSF/FTF) + envelope (Hilbert) spectrum** | ❌ **lack** (no Hilbert anywhere — verified) |

### 3.6 CAN / automotive higher layers — SavvyCAN, webCAN (CSS), Kvaser CanKing 7, canbus-sniffer
Sources: savvycan.com, csselectronics.com, kvaser.com, github.com/isecwire/canbus-sniffer.

| Their feature | Ours |
|---|---|
| CAN FD decode, DBC signal decode (incl. multiplexing ✓, Intel/Motorola) | ✅ decode itself verified — **but multiplexing (M/m) is REFUSED today** (CanDatabase honest refusal; corrected by the depth pass — a real gap) |
| DBC signal graphing over time + annotated value tables | 🟡 have CAN window + DBC; **signal-vs-time plotting = small gap** |
| **ISO-TP reassembly (multi-frame)** | ❌ **lack** |
| **UDS service/DID/NRC decode** | ❌ **lack** |
| **J1939 PGN/SA/priority + SPN names, J1939-TP** | ❌ **lack** |
| **OBD-II service-01 PID decode** | ❌ **lack** |
| Bus load %, per-ID statistics, error frames | 🟡 per-lane stats exist; CAN-specific bus-load/ErrorFrame view = small gap |
| Frame comparison/diff, fuzzing | Tier B (appetite) |

### 3.7 Audio & acoustics — the Farina method (ESS), APx/Klippel-class (from R190 + fresh)
Sources: Farina AES 108 (2000) via researchgate; umu.diva-portal.se thesis; ioa.org.uk.

| Their feature | Ours |
|---|---|
| Stepped-sine THD vs f/level, STI, T/S, Rub&Buzz, RT60, octave | ✅ have (R201-R204) |
| **Exponential sine sweep (ESS) + inverse-filter deconvolution: linear IR separated from per-order harmonic-distortion IRs** | ❌ **lack — the modern audio lab's core method** (our FFT engine is the whole ingredient list) |
| IMD / two-tone, SINAD | ✅ have (DistortionMetrics R195 — SINAD/SFDR/CCIF IMD; corrected by the depth pass) |
| Polar/directivity plots (Klippel) | Tier B (needs a turntable or many captures; plot-side doable) |

### 3.8 Vibration / NVH — Dewesoft, Vibration Research ObserVIEW
Sources: dewesoft.com (vibration, order analysis, envelope), vibrationresearch.com.

| Their feature | Ours |
|---|---|
| FFT/order tracking (with tacho ✓ + **tacho-less first-order extraction**), order waterfall vs RPM | ✅ have waterfall+tacho; tacho-less extraction = 🟡 small gap (peak-track math) |
| **Bearing envelope analysis + bearing-fault-frequency database/cursor** | ❌ lack (same Hilbert gap as §3.5 — one fix serves both) |
| **Orbit plot (X/Y shaft probes)** | ❌ **lack** — trivial from 2 channels, loved by rotating-equipment people |
| **Bode/Nyquist from run-up (order phase vs speed)** | 🟡 FRA has Bode; run-up-derived = packaging gap (ties to Nyquist §3.2) |
| Cepstrum, autocorr/cross-corr, coherence | ✅ have |
| Octave/RT60/sound quality | ✅ have (audio side) |
| SRS shock spectrum, FDS fatigue (Basquin on rainflow), modal testing (hammer FRF), torsional vibration, ISO 2631 weighting, ODS animation | Tier B (each is real math on data we can hold; appetite-ranked) |

### 3.9 Math ecosystems — MATLAB Signal Processing / Wavelet / Navigation toolboxes
Sources: mathworks.com help (spectral estimation, time-frequency), toolbox function lists.

| Their feature | Ours |
|---|---|
| FFT, windows, STFT, CWT scalogram, filter design, cepstrum, coherence | ✅ have |
| **Welch PSD (averaged, max/min-hold)** as a first-class spectrum mode | 🟡 averaging exists in domain engines (EMC/audio); **a general Welch PSD view = small gap** |
| **findpeaks with prominence/width, refinepeaks** | 🟡 spectrum markers peak-find; general prominence-based peak tool = small gap |
| **Hilbert analytic signal / envelope** | ❌ lack (the recurring gap) |
| **Lomb-Scargle (uneven sampling)**, multitaper, parametric (Burg/Yule-Walker) PSD | Tier B |
| EMD/VMD/HHT, synchrosqueezing, Wigner-Ville, spectral kurtosis | Tier B (niche-research) |
| Resample/detrend/median/SG filters | 🟡 have resample-class math? — detrend/SG = small gaps in FilterDesigner |
| imuSensor + **sensor fusion** (ecompass etc.) | ❌ lack (robotics face — see §3.10) |

### 3.10 Embedded trace & robotics/IMU — SEGGER SystemView, ADIMU eval, MATLAB nav
Sources: segger.com, analog.com, mathworks.com/nav.

| Their feature | Ours |
|---|---|
| RTT/SystemView **event timeline** (tasks/IRQ/timers, cycle timestamps) | Tier C for capture (needs the debug link); **a trace-FILE timeline viewer** = Tier B software-side |
| **IMU log analysis: Allan variance (noise characterization), roll/pitch integration + drift, quaternion/heading preview** | ❌ **lack** — pure math on 3+ channel logs, a natural robotics face |
| **Encoder quadrature → position/speed/angle** (A/B/Z lanes) | 🟡 LA lanes + PatternOut exist; **quadrature decoder = small gap** (fits the decoder family) |
| ROS bag import | Tier B (container format, appetite) |

## 4. THE GAP LIST (ranked, grep-verified)

### Tier A — software-side, high engineering value, analog+digital data in hand
1. **Power-device analysis pack** — switching loss (Eon/Eoff) + conduction loss + Rds(on)/Vce-sat + SOA-with-mask + dv/dt/di/dt, from dual V+I captures. Everyone ships it (Keysight/Tek/LeCroy); we have zero (verified). *The single most conspicuous gap of the scan.*
2. **Double-pulse test (WBG-DPT) analysis** — Eon/Eoff extraction, reverse-recovery trr/Qrr, Qg. The WBG-era workflow; Tek sells it as its own option.
3. **MCSA diagnostics** — fault-frequency library (broken-rotor-bar f₁±2sf₁, eccentricity, stator negative-sequence) + sideband markers + severity bands over a captured motor current; rides our FFT + slip + Park.
4. **Hilbert envelope + envelope spectrum** — one engine serving bearing diagnostics (BPFO/BPFI/BSF/FTF), AM demod, and MATLAB-parity `envelope()`. Verified absent; unlocks §3.5/§3.8/§3.9 at once.
5. **CAN higher layers** — **DBC multiplexing (M/m) — today refused** → ISO-TP reassembly → UDS decode → J1939 PGN/SPN → OBD-II PIDs, stacked on the existing CAN FD wire decoder (the Saleae/SavvyCAN parity wave).
6. **Farina ESS measurement** — exponential sweep synthesis + inverse filter + deconvolution, linear IR + per-order distortion IRs; the modern audio/acoustics lab method (and it upgrades our room-acoustics acquisition story).
7. **B-H curve / core analysis** — V and ∫I → hysteresis loop, saturation, core loss estimate (LeCroy PAS parity).
8. **Jitter completion** — BER bathtub + phase-noise dBc/Hz view + DDJ-vs-bit (we already have the decomposition; these are the EZJIT-Complete views).
9. **Orbit plot + run-up Bode/Nyquist** — 2-channel orbit; order-phase Bode + Nichols/Nyquist views from both run-up and FRA data (three products want the same plot).
10. **Robotics/IMU face** — Allan variance, roll/pitch integration + drift, heading preview, quadrature-encoder decode (A/B/Z → angle/speed).
11. **Small-but-real lab items** — curve tracer view · lock-in amplifier view · Welch PSD spectrum mode · derivative/integral/frequency math built-ins · mask generation from a captured golden unit · findpeaks-with-prominence · **curve fitting (poly/LS — no engine today)** · **import format library (MAT-read, PCAP, TDMS, HDF5, Touchstone)**. *(SINAD/IMD removed from this row by the depth pass — we ship it.)*

### Tier B — appetite / niche (real math, ranked by user value)
SRS shock spectrum · FDS (Basquin/Miner on our rainflow) · modal hammer FRF packaging · torsional vibration · ISO 2631 weighting · tacho-less order extraction · DBC signal graphing + CAN bus-load/ErrorFrame view · decoder long tail (**SWD, USB, Ethernet, I3C, SD/MMC, MIDI, HDMI-CEC, HD44780, FlexRay, SENT** — LIN/Modbus/Manchester/1-Wire/I²S/SMBus already shipped, corrected by the depth pass) · HLA-style user-Python decoder extension framework · EMD/VMD/HHT, synchrosqueezing, Wigner-Ville, multitaper, Lomb-Scargle · SG/detrend filters · trace-file (SystemView-style) timeline viewer · ROS bag import · polar directivity plot · PAM3 · IEEE-519 limit table · polygon/multi-zone boolean trigger. **Added by the depth pass:** battery cycling analytics (capacity fade, DCIR, dQ/dV, coulombic efficiency) · PV I-V curves · VNA-data face (Smith chart, group delay, Touchstone I/O, gating, TDR) · PQ events + flicker Pst/Plt · rotor balancing · combustion P-V · sound power/intensity · psophometer · curve fitting · batch-over-files · buffer overlay view · Bessel/Chebyshev filters · report template designer.

### Tier C — hardware/transport-bound (the map must name them, the scan does not chase them)
Real instrument links (transports 2.6 — THE boundary; Serial+Loopback today) · real-time/gap-free rates · RF/SA hardware features · automotive Ethernet PHY · USB/PCIe compliance fixtures · video/GPS sync · multilingual UI · plugin marketplace · cloud/remote.

## 5. The recommended candidate queue for the new map (ENF's call, in dependency order)

- **R209 — the power-device pack** (Tier A §1): the scan's #1 gap, one coherent domain (V+I in → losses/SOA out), a perfect mirror-fit (closed-form demo DUT: ideal switch + R-L load).
- **R210 — double-pulse analysis** (§2): rides R209's V+I engine; the WBG workflow.
- **R211 — the Hilbert engine + MCSA** (§4+§3): one engine, two diagnostics faces (bearings + rotor bars).
- **R212 — CAN higher layers** (§5): ISO-TP → UDS → J1939 → OBD-II, stacked on the wire decoder.
- **R213 — Farina ESS** (§6): audio lab method; pairs with room acoustics.
- **R214 — B-H + orbit + Nyquist/Bode run-up plots** (§7+§9): the rotating-machinery/power plotting wave.
- **R215 — jitter completion (bathtub + phase noise)** and **R216 — robotics/IMU + quadrature** (§8, §10).
- Then the Tier-B menu by appetite; the Tier-C items stay bound to the transports/licensing epochs.

*Every item above is mirror-first per the standing rule; every demo DUT computed (the R196 convention); the campaign/automation rails (R206/R207) already exist for the production-facing ones (R209/R210 are natural run-until citizens).*
