# FINAL_GAP_LIST_R209 — THE ONE LIST — the complete result of the four scan passes

> **خلاصه (فارسی):** این «لیست نهایی» است — نتیجهٔ هر چهار راند اسکن (R209 پهنا → R209b عمق → R209c رسیدگی/UI → R209d بستن)، در یک سند واحد و شماره‌دار: **۵۴ قلم شماره‌دار + دو منو (Tier B/C)**. بخش ۱ = چیزی که داریم (کد-verify شده)؛ بخش ۲ = گپ‌ها، گروه‌بندی‌شده با اندازهٔ تخمینی هر قلم (S = نیم‌راند تا یک راند · M = ۱–۲ راند · L = اپوک کوچک). روش: ۳۶ جستجوی وب روی ۲۴ دستهٔ محصول + خواندن ~۱۲۰ موتور Core + ممیزی expose تک‌تک موتورها به UI + تأیید هر ادعا با grep روی درخت. **پاسخ به «اگر پیاده کنم دیگه تمومه؟»: بعد از این ۵۴ قلم + منوها، هیچ گپ شناخته‌شدهٔ نرم‌افزاری باقی نمی‌ماند — تا بازار دستهٔ جدیدی بسازد.**

---

## PART 1 — WHAT WE HAVE (verified against the tree, all four passes)

- **Scope/acquisition:** edge·pulse-width·window·runt·glitch·timeout·nth-edge triggers (chunk-invariant stateful streams) + holdoff + A→B sequences + zone triggers + PAL/NTSC video trigger + decode/pattern triggers; segmented (pre-ring), history (10k ring, honest ids), deep streaming recorder, persistence, math channels + reference traces, cursors math, search&mark → event timeline.
- **FFT/spectrum:** windows family · prominence-peak markers (delta/table/next-peak/max-min-hold) · **CISPR QP + average detectors** · limit lines + CISPR 32 Class B presets · **channel power / OBW 99% / ACPR** · **THD+N / SINAD / SFDR / CCIF IMD** · IP3/SNR/−3dB presets · spectrum EDITOR + IFFT round-trip (unique) · spectrum + zone masks + campaigns · STFT spectrogram + Morlet CWT scalogram.
- **LA/decoders — 16 families:** UART · I²C · SMBus · SPI · CAN · CAN FD · **LIN · Modbus · Manchester · 1-Wire · I²S** · JTAG · PS/2 · NEC-IR · DMX512 · parallel bus; protocol search + auto-detect (PWM/I²C/…) + sessions + **VCD export** (GTKWave-native).
- **CAN/DBC:** DBC subset (BO_/SG_/VAL_, Intel/Motorola, scale/offset, value tables — **multiplexing honestly refused**) · symbolic decode + event bridge.
- **Audio:** octave + A/C/Z weighting (IEC 61672-1) · room acoustics EDT/T30/C50/C80/D50 (Schroeder) · **STI full IEC 60268-16** · stepped THD vs f/level (coherent lock-in) · Rub&Buzz · T/S free-air · WAV read+write.
- **Power:** 1φ metrology (P/Q/S, PF vs DPF, harmonic power rows) · 3φ + symmetrical components + unbalance + **Clarke-Park DQ0 + phasor** · IEC 61000-3-2 gates · efficiency 2V2I/3V3I (OverUnity honesty) · IoT profiler (state bands) · rainflow (ASTM four-point).
- **Motor/NVH:** tach RPM + order amplitudes by exact projection (non-sync immune) + order waterfall over run-up.
- **FRA/impedance:** 3-param sine-fit gain/phase · Z=V/I + R/L/C models.
- **Modulation:** PSK any order · APSK 16/32 (DVB-S2) · QAM any order (Gray) · **EVM/MER/BER · CCDF** · eye + TIE + spectral RJ/PJ split.
- **Measurements:** threshold-parameterized rise/fall/width/duty · overshoot/preshoot · delay/phase · area · per-cycle DeepMeasure · histograms V+H · trends · DMM face (Vdc/Vac/rms + counter).
- **Math:** full expression engine (22 functions, channels, t/n/fs, IEEE honesty) + in-formula filters/envelopes + FIR/biquad designer + arbitrary sources (7 editable-expression library presets, unbounded).
- **Signal generation:** tones/sum/AM/FM/PM/FSK/BPSK/ASK (modulator = ANY sub-recipe) · sweep lin/exp (phase-continuous) · pulse (EasyPulse-class) · PRBS (Galois, PN3-32) · sequence/burst · arbitrary · PWM/pattern out · dual-channel coherent · capture→AWG recipe replay.
- **Automation/export:** YAML ATE + HTML reports · SCPI console · C# script host · Python notebook · run-until campaigns (mask + measurement) · mask library/actions · disk logger · .enfsession/.enfcap/.enfla · CSV/JSON/HTML/**VCD**/**MAT-L5 (scipy-twin)**/WAV · education labs · serial console + Xmodem + dashboard + static IO (16 virtual pins).

---

## PART 2 — THE GAP LIST (numbered; the definition of "done")

### Group 0 — immediate wiring fixes (engines exist, UI absent — half-round)
1. **ListSweep UI** — the R157 phase-continuous list-sweep engine has zero App references. (S)
2. **DecodeTrigger UI** — wire the R117 decode-trigger into the live acquisition (LA wires only pattern search). (S)

### Group 1 — POWER ELECTRONICS (cluster A — the #1 gap)
3. **Switching loss** — Eon/Eoff per switching event from dual V+I captures. (M)
4. **Conduction loss + dynamic Rds(on)/Vce-sat** — on-state V×I during conduction intervals. (S-M)
5. **SOA with mask** — V-I boundary (I²·t etc.) + violation count, on our mask engine. (S-M)
6. **Double-pulse test (WBG)** — Eon/Eoff extraction, reverse recovery trr/Qrr, gate charge Qg. (M)
7. **B-H curve** — V + ∫I → hysteresis loop, saturation, core-loss estimate. (M)
8. **dv/dt · di/dt + packaged ripple (line/switching) + inrush** — the small power rows in one view. (S)

### Group 2 — MACHINES & PdM (cluster B)
9. **Hilbert envelope engine** — analytic signal; ONE engine serving everything below + MATLAB parity. (M)
10. **Envelope spectrum + bearing frequency database** — BPFO/BPFI/BSF/FTF markers + auto-highlight. (S after 9)
11. **MCSA** — broken-rotor-bar f₁±2sf₁, static/dynamic eccentricity, stator negative-sequence trend + severity bands. (M)
12. **Orbit plot** — X/Y shaft probes on one polar grid. (S)
13. **Run-up Bode/Nyquist (+Nichols)** — order amp+phase vs speed. (S-M)
14. **Tacho-less order extraction** — first order from the vibration itself. (S)
15. **Rotor balancing** — influence coefficients, correction planes/weights. (M)
16. **Torsional vibration** — torque-angle from encoder/twin-sensor. (M)
17. **QEI mechanical face** — A/B/Z → angle, R-vector, speed/torque (the IMDA-MECH view). (S-M)

### Group 3 — CAN higher layers (cluster C)
18. **DBC multiplexing (M/m, multi-level)** — today honestly refused; must become support. (M)
19. **ISO-TP reassembly** — multi-frame → one PDU (also as synthetic-frame for DBC decode). (M)
20. **UDS decode** — services/DID/NRC on reassembled PDUs. (S after 19)
21. **J1939 PGN/SPN** — priority/SA decoding + J1939-TP fast-packet. (M)
22. **OBD-II service-01 PIDs** — the standard PID table. (S)
23. **DBC signal-vs-time graphing** — decoded signals as live plotted channels. (S)
24. **Bus-load / error-frame statistics view.** (S)
25. **Log formats — BLF/ASC (Vector) + PCAP import** (rides item 38). (S-M)

### Group 4 — DEPTH ROWS inside existing domains
26. **Math completion** — derivative/integral/frequency built-ins; statistics readout (min/max/avg/σ) on any channel/math trace. (S)
27. **Spectrum depth** — simultaneous multi-spectrum views; log-log EMI axis; gated FFT; marker-statistics over sweeps. (M)
28. **Jitter completion** — BER bathtub; tail-fit RJ; DDJ-vs-bit; vertical-noise decomposition. (M)
29. **FRA/VNA-data face** — per-step averaging+coherence; custom traces; memory-normalize; **group delay; Smith chart; Touchstone .s1p/.s2p I/O; time-domain transform + gating/de-embedding; TDR; LCR open/short/load compensation.** (L — the biggest single row)
30. **Power quality** — IEEE-519/TDD/K-factor; **EN 50160 events (sag/swell/interruption/transient with pre/post buffers — rides EventDatabase)**; flicker Pst/Plt; supply-sequencing masks. (L)
31. **Audio depth** — **Farina ESS + inverse-filter deconvolution (linear IR + per-order distortion IRs)**; Leq/SEL integrating meter; minimum/excess phase + unwrap + group delay; T20/Ts; T/S by added-mass/sealed-volume; stepped IMD; burst-decay waterfall; frequency-dependent IR windowing. (M-L)
32. **Trigger depth** — polygon multi-zone with Boolean combination; dV/dt (slew) trigger. (S)
33. **Modulation depth** — PAM3/PAM4; IQ imbalance/offset measures; constellation trajectory view. (S)
34. **LA depth** — tail decoders (SWD, USB, Ethernet, I³C, SD/MMC, MIDI, HDMI-CEC, HD44780, FlexRay, SENT); **HLA-style user-Python analyzer framework**; headless CI recipe. (M)
35. **Measurement depth** — settling time; measurement gating windows; N-acquisition statistics table. (S)
36. **History view** — segment overlay (all windows ghosted) + timed playback. (S)

### Group 5 — general tools (new engines)
37. **Curve fitting + Peak Analyzer** — poly/LS/exponential fits; baseline detection (ALS/anchor points); multi-peak fit & deconvolution; FWHM/areas; batch themes (the DIAdem/Origin canon — we have NO fitting engine). (M)
38. **Import library** — MAT-read, PCAP, TDMS, HDF5, Touchstone, BLF/ASC, generic CSV (today import = WAV + own containers). (M)
39. **Batch-over-files** — apply a sequence/analysis to a folder of captures. (M)
40. **Report template designer** — user-editable templates over the HTML report engine. (S-M)

### Group 6 — small lab faces & domain tails
41. **Curve tracer** — V-I characteristic view from 2 channels. (S)
42. **Lock-in amplifier view** — coherent demodulation display. (S)
43. **Welch PSD spectrum mode** — averaged/max-min-hold as a first-class mode. (S)
44. **Mask generation from a captured golden unit** (+ per-sample tolerance). (S)
45. **Sensor-math face** — strain rosette reduction (principal stresses, orientation), thermocouple linearization, mV/V scaling. (S-M)
46. **Materials face** — stress-strain: Young's modulus (elastic slope), Rp0.2, upper/lower yield, UTS, elongation, toughness (= our Area integral), resilience, fracture detect. (S-M)
47. **Control-loop face** — **gain/phase margin + Nyquist from the FRA Bode**; step metrics (settling time, IAE/ITAE, steady-state error); Ziegler-Nichols-class recipes. (M)
48. **Robotics/IMU face** — Allan variance; roll/pitch integration + drift; heading preview. (S-M)
49. **Quadrature encoder decoder** — A/B/Z lanes → position/speed/angle (LA decoder family). (S)
50. **Battery cycling analytics** — capacity fade, DCIR, dQ/dV–dV/dQ, coulombic efficiency, SoC/SoH trends on logged V/I/T. (M)
51. **PV I-V curve analysis** — Isc/Voc/Pmax/fill-factor. (S)
52. **EIS face** — impedance spectroscopy on the FRA stack (rides 29/30). (S after 29)
53. **Klippel-class nonlinear ID** — Bl(x)/Kms(x)/Le(x) identification + displacement limits (X_Bl/X_C/X_L/X_D). (M — research-grade)
54. **Thermal time-plots** — ROI temperature-vs-time from imported thermal data files (the data-side half of FLIR-class). (S)

### Tier B — the appetite menu (real math, ranked by user value, not counted)
SRS shock spectrum · FDS fatigue (Basquin/Miner on our rainflow) · modal test/analysis (hammer FRF + curve fit) · ISO 2631 human vibration · sound power/intensity/quality · psophometer · combustion P-V analysis · packaged cepstrum view · EMD/VMD/HHT · synchrosqueezing · Wigner-Ville · multitaper/Lomb-Scargle PSD · Savitzky-Golay/detrend · Bessel/Chebyshev/elliptic filter types · polar/contour plot types · SystemView-style trace-file timeline · ROS bag import · directivity polar plot · ODX/CDD diagnostic descriptions · CAN XL · noise-figure suite · restbus simulation · multitone TD+N · dual/triple-tone IMD campaigns · ML anomaly detection.

### Tier C — hardware/transport-bound (the map names them; software cannot close them)
Real instrument links (transports 2.6) · real-time gap-free streaming · RF/SA hardware front-ends · automotive Ethernet PHY · USB/PCIe/HDMI compliance fixtures · video/GPS/IR camera sync · cloud/remote · multilingual UI · plugin marketplace.

---

**Total: 54 numbered items + 2 menus.** Dependency order for the queue: 0 (warm-up half-round) → 3-8 (cluster A: power pack + DPT + B-H) → 9-17 (cluster B: Hilbert first) → 18-25 (cluster C) → 29/30 (the two L-rows) → 31 (ESS) → then 26-28/32-36 folded into domain rounds → 37-40 (general tools) → 41-54 by appetite. *Every item mirror-first, demo-DUT computed, golden before code — the standing rules.*
