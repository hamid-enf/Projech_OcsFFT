# DEPTH_AUDIT_R209 — the deep pass: our engines' real depth vs the market, and the categories the first pass missed

> **خلاصه (فارسی):** پاسخ صریح به چالش ENF («فقط همین‌هاست؟ کامل بررسی کردی؟ عمیق؟»): **نه — لیست R209 به‌تنهایی «تمام» نیست، و خودِ سند R209 چهار ردیف غلط داشت که در این ممیزی از هر دو جهت اصلاح شد.** اسکن اول «پهنا» بود (وجودِ فیچر را grep کردم)؛ این پاس «عمق» است: (۱) موتورهای «داریم» را از روی کد خواندم — قراردادها، پارامترها، و چیزهایی که صادقانه «refuse» می‌کنند؛ (۲) شش دستهٔ بازارِ جدید هم اسکن شد (NI/DIAdem · Dewesoft X · باتری/خورشیدی · نرم‌افزار VNA · کیفیت توان EN 50160 · REW به‌عنوان بنچمارک صوت). **پاس سوم (R209c، §۶، پس از تکرار چالش ENF):** حساس‌ترین ابعاد — آیا موتورها واقعاً در UI دیده می‌شوند؟ ممیزی expose تک‌تک موتورها **دو گپ واقعی wiring پیدا کرد** (ListSweep و DecodeTrigger فقط Core هستند) + ~۴۵ سربرگ موتور خوانده شد (§۶.۲ = ریز جزئیات داریم‌ها) + سه دستهٔ آخر بازار (sensor-math/rosette · مواد/کشش · control-loop/margins) اسکن شد. لیست نهایی کامل = §۶.۴. «تمام‌شدن» یعنی چک‌لیست §۶.۴ — نه لیست R209.

## 1. Method — and the honest answer to "did you check deeply?"

- The R209 pass verified **existence** by grep. Grep is not depth: a hit can be a **refusal message** (the DBC multiplexing lesson of this audit) and an existing file can be far deeper or shallower than its name. This pass **read the engines** — every header contract, the public API surface, and the explicit "HONEST SCOPE" divergences the engines themselves declare.
- Six market categories the first pass never opened were scanned (§4). Total new sources this pass: 12 (NI/DIAdem×2, Dewesoft×2, battery/PV×3, VNA×3, PQ×3, REW×3 — see §4 headers).
- **Direct answer:** implementing the R209 Tier-A list does **not** finish the software side, for three reasons: (a) four R209 rows were wrong in both directions (§2 — fixed); (b) the "have" domains each carry specific depth rows the market ships and we don't (§3); (c) whole categories were missing (§4). The corrected complete picture and the definition of "done" = §5.

## 2. Corrections to R209 — grep is not depth (tables-rot, both directions)

| # | R209 claimed | The code says | Evidence |
|---|---|---|---|
| 1 | "DBC with multiplexed signals ✓" | **WRONG — multiplexed signals (M/m markers) are REFUSED with a line-numbered error, an honest 'not supported yet'** | `Can/CanDatabase.cs:175` + header. SavvyCAN/webCAN support M/m incl. multi-level → moves to the gap list |
| 2 | "15 decoders; LIN/Modbus in the long-tail gap list" | **WRONG — 16 decoder families EXIST**: UART, I²C, SMBus, SPI, CAN, CAN FD, **LIN, Modbus, Manchester, 1-Wire, I²S**, JTAG, PS/2, NEC-IR, DMX512, parallel bus | `Signals/Decoders/` directory listing. Remaining tail: SWD, USB, Ethernet, I³C, SD/MMC, MIDI, HDMI-CEC, HD44780, FlexRay, SENT |
| 3 | "SINAD + two-tone IMD = gap" | **WRONG — shipped (R195)**: THD+N, **SINAD**, **SFDR**, twin-tone **IMD (CCIF family)** as one-keystroke readings | `Fft/DistortionMetrics.cs` header |
| 4 | (channel power / OBW / ACPR never credited) | **HAVE (R162)**: channel power + 99% OBW + ACPR, beside CISPR QP/average detectors and limit lines | `Fft/EmcAnalysis.cs` header |
| 5 | "mask auto-generation = small gap" | **PARTIAL**: the parametric from-shape generation + tolerance + run statistics SHIPPED (R194); only generation from a captured golden unit + per-sample tolerance remains | `Signals/MaskLibrary.cs` header |
| 6 | "math equation editor (?)" | **HAVE, deep**: full formula language — 22 functions, `^` right-assoc, IEEE honesty, channel variables, t/n/fs, **filters + envelopes callable in-formula** (`lp(CH1,1000)`). Missing only derivative/integral/frequency built-ins | `Signals/MathEngine.cs` + `ExpressionEvaluator.cs` headers |

**The class lesson (goes to SESSION_LOG):** grep proves a word exists, not a behavior. A refusal message and a feature share the same token. Read the engine or say "unverified."

## 3. THE DEPTH TABLE — the "have" domains, engine-read, vs the market

### 3.1 Spectrum / FFT — benchmark: PicoScope 7, Tek Spectrum View, R&S MXO, RF SA software
**We ship:** windows (Hann/Hamming/BlackmanHarris/FlatTop/…) · markers with **delta, marker table, next-peak, max/min-hold, prominence-based peak search** · **CISPR quasi-peak + average detectors** · piecewise-log-linear limit lines + CISPR 32 Class B presets · **channel power, OBW 99%, ACPR** · THD+N/SINAD/SFDR/IMD · the spectrum EDITOR + IFFT round-trip (unique) · presets · STFT spectrogram + Morlet CWT scalogram.
**Depth rows missing:** simultaneous multi-spectrum views · log-log EMI axis · **group delay trace** (−dφ/dω — REW/VNA both ship it) · gated FFT (window-restricted evaluation) · marker-statistics table over sweeps.

### 3.2 Jitter / Eye — benchmark: Keysight EZJIT Complete
**We ship:** TIE, histogram-based eye height/width, **spectral RJ/PJ split** (strongest line = PJ, residual = RJ, TJ = √(PJ²+RJ²) — with the engine itself stating DDJ rides unseparated).
**Depth rows missing:** tail-fit RJ extraction (the second algorithm) · DDJ-vs-bit-position · **BER bathtub** · **phase noise L(f) dBc/Hz + integrated jitter** · vertical-noise decomposition. (Unchanged from R209 — but now engine-confirmed as the exact honest scope.)

### 3.3 Triggers — benchmark: R&S MXO, Tek, PicoScope
**We ship:** edge+hysteresis, pulse-width, window, runt, glitch, timeout, nth-edge — all as **chunk-invariant stateful stream triggers** — plus holdoff, A-then-B sequences, rectangular zones, serial-decode trigger, LA pattern + bus triggers, PWM/I2C auto-detect suggestions.
**Depth rows missing:** **polygon/multi-zone with Boolean combination** (MXO: 8-point polygons on waveform/spectrum/math) · slew-rate (dV/dt) trigger.

### 3.4 Math channels — benchmark: PicoScope math, Tek advanced equation, DIAdem formula interpreter
**We ship:** the full expression engine (§2 row 6) — arithmetic/trig/power/log/round/min/max/clamp/sinc, channels, **in-formula filters (lp/hp/movavg/bandpass) and envelopes (envmax/envmin)**, math-channel chaining, reference traces.
**Depth rows missing:** **derivative/integral/frequency built-ins** (PicoScope ships freq, derivative, integral, min/max/avg/peak as functions) · statistics readout on a math channel (min/max/avg/σ — likely composable from MeasurementSuite; the packaged row is the gap) · memory-normalize (÷ reference trace, VNA-style).

### 3.5 Measurements / meter — benchmark: bench-scope measurement lists, Tek DVM
**We ship:** Vpp/max/min/mean/RMS, freq/period, rise/fall/width/duty **parameterized by threshold sets (relative 10/50/90 or absolute)**, overshoot/preshoot, inter-channel delay/phase, area, **per-cycle DeepMeasure** (freq/duty/Vpp/RMS/rise/fall per cycle), histograms (vertical + horizontal), trends/running measurements, the **DMM face** (Vdc/Vac/Vrms/min/max/pp + 4-digit frequency/counter — the Tek free-DVM pattern).
**Depth rows missing:** measurement gating windows · statistics table over N acquisitions packaged (the engines exist; the table view is the row) — minor.

### 3.6 CAN / DBC — benchmark: SavvyCAN, webCAN, CanKing
**We ship:** DBC subset (BO_/SG_/VAL_; Intel/Motorola; scale/offset; value tables; line-numbered errors), CAN + CAN FD wire decode, symbolic decode to physical values + labels, decode-trigger, event bridge, auto-detect, sessions.
**Depth rows missing (engine-confirmed):** **DBC multiplexing — refused today (§2 row 1)** · ISO-TP reassembly · UDS · J1939 PGN/SPN (today J1939 is only a test-fixture naming) · OBD-II PIDs · **DBC signal-vs-time graphing** · bus-load/error-frame statistics view · frame diff · LDF for the LIN decoder. (CAN higher layers remain the #3 cluster — now with multiplexing joined to it.)

### 3.7 Power (AC / 3φ) — benchmark: Tek IMDA/PWR, Dranetz/Metrel/Yokogawa PQ
**We ship:** 1φ metrology (P/Q/S, true-PF vs DPF, φ, THD, per-order harmonic power that closes to P), IEC 61000-3-2 Class A/B gates, 3φ totals + **symmetrical components + IEC unbalance + sequence order + Clarke-Park DQ0 + phasor**, efficiency 2V2I/3V3I with OverUnity honesty, profiler, rainflow.
**Depth rows missing:** IEEE-519 tables + **TDD + K-factor** · **power-quality EVENTS (sag/swell/interruption/transient, EN 50160, with pre/post-event waveforms — we have the EventDatabase rails already)** · flicker Pst/Plt · packaged inrush/ripple views · mechanical speed/torque (QEI/PPR/pole-pairs — IMDA's R-vector view) · and the R209 cluster: switching loss, SOA, DPT, B-H.

### 3.8 Motor / NVH — benchmark: Dewesoft DSA, Tek IMDA-MECH
**We ship:** tach RPM (hysteresis edges, per-revolution), **order amplitudes by exact projection (no bin rounding) with phase convention and non-synchronous immunity**, order waterfall over run-up with local per-block rotation and honest skipped blocks.
**Depth rows missing:** tacho-less first-order extraction · **orbit plot** · run-up Bode/Nyquist (order phase vs speed) · MCSA sideband markers (f₁±2sf₁ etc.) · envelope/bearing frequencies (the Hilbert cluster) · **rotor balancing** (Dewesoft ships it) · torsional vibration · cepstrum packaging (engine exists in CorrelationMath).

### 3.9 Audio / acoustics — benchmark: REW (full feature list read this pass), ARTA, APx
**We ship:** octave bands, **A/C/Z weighting per IEC 61672-1 (per-bin)**, Schroeder room set (**EDT, T30, C50, C80, D50**), **STI by the full IEC 60268-16 modulation method (7 octaves × 14 mod freqs)**, **stepped THD vs frequency AND vs level by coherent lock-in** (integer periods, exact finite sums), Rub&Buzz high-harmonic ratio, T/S free-air (fs/Qms/Qes/Qts from impedance), WAV import/export.
**Depth rows missing (the REW delta, engine-confirmed):** **ESS acquisition + deconvolution (Farina)** · integrating SLM (**Leq/SEL, Fast/Slow time weighting** — weighting curves we have, integration we don't) · T20/Ts-centre-time (trivial) · **group delay + minimum/excess phase + wrap/unwrap** · frequency-dependent IR windowing · burst-decay waterfall · stepped IMD campaign · **T/S by added-mass / sealed-volume methods** · EPDR · parametric-EQ design view.

### 3.10 FRA / impedance — benchmark: WaveForms Network+Impedance analyzer, VectorVu-PC, S2VNA
**We ship:** 3-parameter sine-fit gain/phase per step (Cramer normal equations), Z = V/I per bin, R/L/C + series-RLC models with resonance-cancellation proof.
**Depth rows missing:** per-step **averaging + coherence** (the coherence engine exists — CorrelationMath) · custom result traces (series R/L/C, parallel) · **open/short/load compensation (LCR calibration)** · **Smith chart** · **group delay** · **Touchstone .s1p/.s2p import/export** · memory-normalize · time-domain transform + **gating/de-embedding** · TDR. (This is a coherent new face: "VNA-data mode" on our own FRA data + imported Touchstone files — pure data-side.)

### 3.11 Modulation / RF-baseband — benchmark: Tek SignalVu, IQ tools
**We ship:** PSK (any order), APSK 16/32 (DVB-S2 ring gammas), **square QAM any order with Gray labeling**, **EVM (rms/%/dB), MER, BER, CCDF**, eye + jitter suite.
**Depth rows missing:** PAM3/PAM4 · IQ imbalance/offset measures · constellation-transition (trajectory) view · equalizer (FFE/CTLE) — Tier B appetite row.

### 3.12 Logic analyzer / decoders — benchmark: Saleae Logic 2
**We ship:** 16 decoder families (§2 row 2) incl. the exotic quartet (JTAG/PS/2/NEC/DMX), protocol search, decode-trigger, auto-detect with confidence, sessions (.lasession), **VCD export (IEEE-1364, GTKWave-native)**.
**Depth rows missing:** the tail decoders (SWD, USB, Ethernet, I³C, SD/MMC, MIDI, HDMI-CEC, HD44780, FlexRay, SENT) · **HLA-style user-Python analyzer framework** (the one structural Saleae gap) · headless/CI automation recipe (the API exists — ScriptHost/SCPI; the recipe is packaging).

### 3.13 Automation / export / import — benchmark: Saleae automation, DIAdem, Maccor, TestStand
**We ship:** YAML test sequences + HTML reports, SCPI engine (seed set: ACQuire/MEASure/RUN/STOP/SYSTem class), Python/C# scripting, run-until campaigns (mask + measurement), PythonNotebook; exports CSV/JSON/HTML/**VCD**/**MAT Level 5 (scipy byte-twin)**/WAV; captures .enfcap/.enfsession/.lasession; **DBC import**.
**Depth rows missing (a real cluster):** **an IMPORT format library — MAT-read, PCAP (CAN logs — SavvyCAN/sniffer ecosystems trade in it), TDMS, HDF5, Touchstone; today import = WAV + our own containers** · **curve fitting / linear regression / polynomial fit (no engine — DIAdem's most-used analysis class)** · batch-over-files processing (DIAdem-style: apply an analysis to a folder of captures — our sequences are capture-oriented) · report template designer (HTML generator exists).

### 3.14 History / segments — benchmark: PicoScope waveform buffer
**We ship:** HistoryStore (ring of captures with provenance, to 10k), segmented collector, deep recorder, event database + search/mark.
**Depth rows missing:** buffer **overlay** view (all segments ghosted on one grid — PicoScope's Overlay) · playback with adjustable rate — UI-level, minor.

## 4. THE NEW CATEGORY SCANS (the breadth pass 2)

### 4.1 NI DIAdem / LabVIEW (sources: ni.com DIAdem page, DIAdem informer, researchgate LabVIEW paper, testflowinc)
Hundreds of mouse-driven analysis functions: formula interpreter, **integration/differentiation/summation/peak-search/RMS**, **curve fits + running averages + linear regression**, statistics, histograms, FFT/**coherence/transfer functions**/auto+cross-correlation, **digital filter design IIR+FIR: Bessel, Butterworth, Chebyshev, LP/HP/BP/BS** (we ship Butterworth-class biquads + FIR — Bessel/Chebyshev/elliptic = FilterDesigner depth rows), 3D isolines/contours, batch processing, DataFinder metadata search, 1000+ format DataPlugins, template reports. **Net new vs us: curve fitting, import formats, batch, contour/polar plot types.**

### 4.2 Dewesoft X (sources: dewesoft.com product + applications, monodaq matrix)
Module list: torsional/rotational vibration, **orbit**, rotor balancing, combustion engine analyzer, human/arm/whole-body vibration (ISO 2631), modal test+analysis, **Class-1 SLM + sound power + intensity + quality**, brake test, vehicle dynamics, FFT advanced cursors/markers, **bearing fault frequencies**, octave, order tracking, psophometer, counting/classification, reference curves, GPS/video sync, SENT/FlexRay/XCP/CCP/ARINC/MIL-STD-1553, 30+ export formats. **Net new vs us: rotor balancing, combustion P-V analysis, sound power/intensity, psophometer, SENT decode (data-side); the rest confirms existing gap rows.**

### 4.3 Battery & solar (sources: dewesoft battery testing, maccor.com, energsoft dQdV portal, ECS)
The battery-test software canon: capacity/energy per cycle, **capacity-fade + internal-resistance (DCIR) vs cycle**, **coulombic efficiency**, **dQ/dV & dV/dQ differential analysis**, SoC/SoH trends, multi-run overlay, CC/CV/CP/CR/rest step protocols with Boolean end-conditions (our YAML sequences already express this), **EIS** (impedance spectroscopy — rides our FRA + the missing Nyquist), alarm limits. Solar PV: **I-V curve tracing — Isc/Voc/Pmax/fill-factor**. **Net new vs us: a whole coherent domain — cycling analytics + PV I-V — all pure math on logged V/I/T channels.**

### 4.4 VNA software (sources: Tek TTR500/VectorVu-PC datasheet, Mini-Circuits eVNA-63+, Copper Mountain S2VNA, NanoVNA ecosystem)
Formats: log-mag, phase, **group delay, Smith chart, polar, SWR, real/imag**; 9 markers + reference marker; **memory math (normalize)**; averaging/smoothing; **Touchstone .s1p/.s2p import AND export (offline simulation mode!)**; **time-domain transform (lowpass/bandpass) + gating + fixture de-embedding**; **TDR/distance-to-fault**; limit testing/SPC. **Net new vs us: the whole VNA-data face on our FRA stack (§3.10).**

### 4.5 Power quality instruments (sources: Dranetz HDPQ, Metrel Class A, Yokogawa CW500)
EN 50160 survey with PASS/FAIL: **voltage dips/sags, swells, interruptions, transients (with pre/post-trigger waveform buffers), RVC**; **flicker Pst (1-min/short) + Plt**; harmonics to 50th + **TDD + K-factor**, interharmonics; unbalance (we ship ✓); inrush recording; event alarms; IEC 61000-4-30 Class A semantics. **Net new vs us: the PQ-event engine + flicker + TDD/K-factor — rides PolyPhaseAnalysis + EventDatabase + MaskActions rails.**

### 4.6 REW as the audio benchmark (source: roomeqwizard.com features + AES Melbourne paper)
The definitive free-tool list — captured in full; the delta rows are in §3.9. Notable REW items we already match: ESS is the exception, not the rule — we already match or beat REW on STI (full IEC method), stepped THD (coherent lock-in), T/S, weighting, octave; REW's remaining edge is acquisition (ESS), phase analysis (group delay/min-phase), and metering (Leq).

## 5. THE COMPLETE ANSWER — "if I implement the list, is it done?"

**No.** The corrected, complete software-side picture — this is what "done" means, in order:

**A. The three clusters (unchanged from R209, now engine-confirmed + one addition):**
1. Power devices: switching/conduction loss, Rds-on/Vce-sat, SOA mask, dv/dt, double-pulse (Eon/Eoff, trr/Qrr, Qg), B-H curve.
2. Machines & PdM: **one Hilbert-envelope engine** → bearing frequencies (BPFO/BPFI/BSF/FTF) + MCSA sidebands (f₁±2sf₁, eccentricity, negative-sequence trend) + orbit + run-up Bode/Nyquist + tacho-less extraction.
3. CAN higher layers: **DBC multiplexing (the refusal must become support)** → ISO-TP → UDS → J1939 PGN/SPN → OBD-II, + signal graphing + bus-load/error stats.

**B. The depth completions inside "have" domains (each small, each enumerable):**
- Math: derivative/integral/frequency built-ins · statistics-on-channel row.
- FRA/VNA-data face: averaging + coherence + custom traces + memory-normalize + **group delay + Smith chart + Touchstone I/O + time-domain gating** + LCR compensation.
- Audio: ESS (also in cluster tail) · Leq/SEL integrating meter · group delay/min-excess phase · T/S added-mass/sealed · stepped IMD · burst-decay waterfall.
- Spectrum: multi-view + log-log EMI + gated FFT + marker statistics.
- Jitter: tail-fit + DDJ-vs-bit + bathtub + phase noise.
- Power: IEEE-519/TDD/K-factor + **PQ events (sag/swell/interruption/transient + flicker Pst/Plt)** + inrush/ripple packaging + QEI mechanical face.
- Triggers: polygon multi-zone Boolean + dV/dt.
- Modulation: PAM3/4 + IQ-imbalance rows.
- LA: the tail decoders + **HLA-style user-analyzer framework** + headless CI recipe.
- Analysis core: **curve fitting (poly/LS/exponential) — no engine today** · **import library (MAT-read, PCAP, TDMS, HDF5, Touchstone)** · batch-over-files · buffer overlay view.

**C. The R209 tail (unchanged):** Farina ESS · curve tracer · lock-in view · Welch PSD · IMU/Allan + quadrature encoder · IQ capture packaging.

**D. New Tier B rows from this pass:** battery cycling analytics (capacity fade, DCIR, dQ/dV, coulombic efficiency, SoC/SoH) · PV I-V curves · EIS/Nyquist on FRA · rotor balancing · combustion P-V · sound power/intensity · psophometer · ISO 2631 · contour/polar plot types · Bessel/Chebyshev filters · report template designer · ROS bag/trace-file viewers.

**E. Tier C unchanged:** real instruments (transports 2.6), real-time rates, RF/SA hardware, video/GPS/thermal sync, multilingual, marketplace.

**Verdict:** the software side is NOT "one list from finished" — but the remainder is now *completely enumerated*: three clusters (A), ~40 small depth rows (B), the tail (C), and an appetite menu (D). Nothing in this pass suggests a fifth hidden cluster; every category scanned — including the six new ones — reduces to rows already on this page. **Recommended queue order stands (R210 power-device pack first), with B-rows folded into their domain rounds and the VNA-data face + import library as the two most valuable new round candidates after the clusters.**

---

## 6. THE THIRD PASS (R209c) — the UI-exposure audit + the last categories

> ENF asked the challenge a second time. The honest gap in §1-§5: they audited engines, but never asked **"is the engine actually REACHABLE from the UI?"** — a feature that lives in Core + self-test only is not a user feature. This pass closes that, reads the remaining ~45 engine headers, and scans the last market categories.

### 6.1 UI-exposure audit (every engine → is a window wired to it?)

Method: for every public engine class, grep the App project (`.cs`+`.xaml`) for references; zero-hit names re-verified by their REAL class names (file name ≠ class name — the first pass missed `SpectrumCisprDetector` behind a word-boundary, `SerialTapHub` behind `SerialTap`, `OrderAnalysis` behind `MotorAnalysis`).

**Wired and confirmed (the healthy list):** CISPR QP/average detectors + channel power/OBW/ACPR (FftAnalyzerWindow, lines 82-84/572-584/1390/1468-1473) · zone + sequence triggers (OscilloscopeWindow) · Search&Mark + WaveformRules (OscilloscopeWindow) · protocol pattern search via ProtocolMatcher (LogicAnalyzerWindow:1088) · PRBS/Pulse/Sequence/Sum/AM/FM/PM/FSK/BPSK/ASK/Arbitrary/Burst/PWM/NoiseBand/Library/Harmonic recipe kinds (SignalLab switch) · video trigger + PAL demo source · static IO · Xmodem · script host · SCPI console · DMM · disk logger · FRA · impedance · correlation/CWT · eye/jitter · CAN analyzer · motor analyzer · polyphase/efficiency/compliance · profiler · rainflow · audio suite ×5 · mask library/actions/campaign · TestSequence/HTML · dashboard · mixed signal · pattern out · measurements suite · spectrogram/scalogram · arb editor.

**THE TWO REAL FINDS (engines shipped, UI absent):**
1. **ListSweep (R157/G4)** — the phase-continuous frequency-list sweep engine + self-tests exist; **no `ListSweep` string anywhere in the App project** — the Signal Lab kind switch has no case for it. Not user-reachable.
2. **DecodeTrigger (R117)** — trigger-on-decoded-protocol for the live acquisition path; **zero App references** — the LA window wires the pattern SEARCH (ProtocolMatcher) but not the decode TRIGGER.

Both are small wiring rounds, not engine work — added to the B-list as immediate items. (Everything else that looked unexposed was a class-name artifact, verified away.)

### 6.2 The fine-grain inventory (headers of the remaining ~45 engines, read this pass)

The details that matter, engine by engine — the "ریز جزئیات" of what we HAVE: **SignalLab sources:** Pulse = EasyPulse-class (independent rise/fall/width/delay, 50%-crossing width convention) · Sum/Modulation = ANY sub-recipe as the modulator/second voice (competitors: fixed shape lists) · Sequence = WAVEFORM steps + repeats + burst/gating, seamless within steps · ListSweep = phase-integral continuous across steps (unexposed, §6.1) · PRBS = Galois LFSR over the standard BERT tap table PN3-32 (26/27 honestly refused) · Sweep = lin/exp chirp, phase-continuous, drift-free modulo position · FilteredSource = one-pole bandwidth wrapper over ANY source · WaveformLibrary = 7 named presets as EDITABLE EXPRESSIONS (unbounded, vs Keysight's 17 closed) · ArbitrarySignal/ArbEditor with formula rows. **Scope/acquisition:** TriggeredAcquisition = lockstep multi-channel windows · SegmentedCollector = pre-ring ARMED discipline · DeepRecorder = streaming .enfcap with a reserved header slot for the trailing checksum · HistoryStore (10k ring, honest ids) · RunningMeasurements = chunk-continuous live stats · LaneMeasurements = digital width/period stats on the SAME edge layer as the width trigger (cross-engine pinned) · CursorMath = O(1) uniform-grid interpolation · MaskActions = stop/save/etc. on fail. **Fft:** SpectrumAnalyzer = FFTA-aligned (DC measured-never-removed, noise floor, harmonics) · StftAnalyzer = FFTA frame scheduler · SpectrumPresets = one-keystroke IP3/SNR/−3dB (tinySA parity; Signal Hound's noise-figure suite = the named remainder) · HarmonicLimits = per-order limit lines · SpectrumMask/ZoneMask = FFTA mirror + frequency-axis zone judging · SpectrumEditor = bin editing + IFFT round-trip (unique). **Power:** PowerProfiler = state-classification bands with unclassified counted (Otii/Joulescope workflow) · Efficiency = 2V2I/3V3I with OverUnity honesty. **Capture/automation:** EventDatabase + TimelineModel = the queryable substrate with golden PIXEL values · ProtocolMatcher = byte-sequence search across decode events · SessionFile/.enfsession (embeds captures+config+results+annotations) · LaSessionFile/.enfla · CaptureAnnotations (points/regions, fwd-compatible) · YamlSubset = honest documented YAML subset · HtmlReport = self-contained single-file · Xmodem = CRC-16/CCITT (per-protocol CRC, never shared) · StaticIoBoard = 16 virtual pins LED/Button/Toggle · LabTemplate = graded steps with inclusive-tolerance relative grading · WavFile = write+read 16/24-bit PCM + 32-bit float multichannel · CanEventBridge = frames → typed events · FrameCodec = the 2.6 framing skeleton.

### 6.3 The last categories (3 scanned; the audit's breadth is closed)

- **Sensor/DAQ math (StrainDAQ, Dewesoft Oxygen):** strain-gauge ROSETTE reduction (principal stresses, orientation, equivalent stress; biaxial/triaxial rect+delta), bridge corrections (nonlinearity, transverse sensitivity, apparent strain), **thermocouple linearization (all types + cold junction)**, mV/V load-cell scaling. → New row: a sensor-math face (rosette + TC linearization + scaling) — pure data-side, we have nothing.
- **Materials/UTM:** stress-strain analysis — Young's modulus (elastic-slope fit), **Rp0.2 offset yield**, upper/lower yield, UTS, % elongation, % reduction of area, **toughness (the integral — our MeasurementMath.Area exists)**, resilience, fracture detect. → New row: the materials face (force+extension channels → the certificate numbers).
- **Control-loop/PID (LOOP-PRO, the simulator canon):** step-response metrics (overshoot ✓ have, **settling time — NOT in MeasurementSuite's list**, IAE/ITAE, steady-state error), **gain/phase margin from Bode** (confirmed absent in FraAnalyzer — the control engineer's #1 readout of an FRA), Nyquist stability (absent), Ziegler-Nichols class recipes. → New row: the control-loop face on our FRA + step engines.

### 6.4 THE FINAL REMAINDER (supersedes §5's list — complete as of this pass)

Everything software-side still missing, one list: **(A) the three clusters** (power devices · machines/PdM incl. the Hilbert engine · CAN layers incl. multiplexing + ISO-TP/UDS/J1939/OBD) — unchanged. **(B) depth rows:** §5-B's ten rows **+ the two exposure fixes (ListSweep UI, DecodeTrigger UI) + settling-time measurement + gain/phase-margin & Nyquist (control-loop face) + sensor-math (rosette/TC/scaling) + stress-strain/materials face** ≈ 46 rows. **(C) the tail** (Farina ESS, curve tracer, lock-in, Welch, IMU/Allan + quadrature). **(D) Tier B appetite menu** (§5-D grown by battery/PV, VNA-data, PQ events, rotor balancing, combustion, sound power/intensity, psophometer…). **(E) Tier C hardware-bound.** The B-rows are small (each ≲ a round); A-clusters are the big epochs; nothing found in any pass suggests a sixth hidden domain — **the enumeration is closed until the market invents a new category.**
