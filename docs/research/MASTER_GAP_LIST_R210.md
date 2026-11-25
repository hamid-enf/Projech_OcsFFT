# MASTER_GAP_LIST_R210 — the discipline map + the option-completeness axis

> **خلاصه (فارسی):** بازساخت لیست به دستور ENF با دو تغییر اساسی: **(۱) رشته‌محور** — مخابرات/RF گروه مستقلِ «کلی» شد (نه تخصصی‌سخت‌افزاری)؛ **(۲) محور جدید ممیز: «آپشن‌های هر قابلیت کامل و استاندارد است؟»** — نه فقط «قابلیت را داریم/نداریم». ممیز آپشن امروز روی کد اجرا شد (جدول‌های §۱) و **۱۶ ردیف جدید** پیدا کرد که هیچ راند قبلی ندیده بود — بزرگ‌ترینشان: **حالت‌های Acquire اسکوپ (PeakDetect/HighRes/Envelope/Average) اصلاً نداریم — فقط Sample**، در حالی که **کوپلینگ تریگر (DC/AC/HF-reject/Noise-reject) کامل داریم**. این سند **جامع‌ترین و جایگزینِ** `FINAL_GAP_LIST_R209.md` است: **۷۰ قلم شماره‌دار در ۱۱ رشته** + دو منو. §۰ = تغییر روش (قانون دائمی جدید).

---

## §0 THE METHOD CHANGE — now a standing rule

From this round on, a capability is NEVER declared "complete" until two checks pass:
1. **EXISTS** — the capability itself (the old axis);
2. **OPTION-COMPLETE** — its standard market option set is present (the new axis): markers, capture, triggers, math, decoders, export — every knob the reference products ship.

Consequence for the roadmap: every implementation round's definition-of-done gains an **option checklist** row (per capability: the market-standard options listed, each implemented or explicitly honest-refused). Recorded in ROADMAP as a standing rule beside the chart/layout rules.

---

## §1 THE OPTION-COMPLETENESS AUDIT (code-verified 2026-09-26)

### 1.1 Oscilloscope — acquisition & display
| Option | Ours | Market standard |
|---|---|---|
| Triggered single + segmented + history + deep-record + persistence + **XY (DisplayMode 1)** + zoom + math/ref | ✅ | ✅ |
| **Acquisition modes: Sample / PeakDetect / HighRes / Envelope / Average-N** | ❌ **Sample only — the round's biggest find** | Tek/Keysight/LeCroy/Pico: all five (average 2..512) |
| **Roll mode** (slow-signal chart-recorder) | ❌ | everyone |
| Waveform average/envelope over history segments | 🟡 (HistoryStore exists; the mode doesn't) | Pico buffer math |
| sin(x)/x vs linear display interpolation option | 🟡 verify-in-round (CursorMath interpolates linearly) | everyone |
| Per-channel AC-coupling / bandwidth-limit options | 🟡 (lp exists in math; not a channel option) | everyone |
| Trigger position (pre-fraction) | ✅ (preSamples) | ✅ |

### 1.2 Oscilloscope — triggers
| Option | Ours | Market standard |
|---|---|---|
| Edge + slope + level + hysteresis | ✅ | ✅ |
| **Coupling: DC / AC / HF-reject / Noise-reject (band + stable-samples)** | ✅ **complete — verified in EdgeTrigger** | ✅ |
| Holdoff (rearm discipline) | ✅ | ✅ |
| Width/window/runt/glitch/timeout/nth-edge · A→B · zone · decode/pattern · video | ✅ | ✅ |
| Auto / Normal trigger modes + force-trigger | 🟡 verify-in-round | everyone |
| Trigger on math/reference channel | 🟡 verify-in-round | most |

### 1.3 Markers — time domain (cursors)
| Option | Ours | Market standard |
|---|---|---|
| Paired cursors + value-at + dx/1/dx (CursorMath) | ✅ | ✅ |
| **Cursor statistics block** (Vrms/mean/Vpp BETWEEN cursors) | 🟡 (Area exists; the stats block = packaging) | everyone |
| Cursors on math/ref channels | 🟡 verify-in-round | most |

### 1.4 Markers — spectrum (vs the SA canon: Anritsu/Keysight/LeCroy)
| Option | Ours | Market standard |
|---|---|---|
| Delta pair (F1/F2) + marker table + next-peak L/R + max/min-hold | ✅ | ✅ |
| Peak search by topographic prominence + excursion | ✅ (**better than most**) | ✅ |
| **Multiple markers (6–20) + fixed markers + delta-to-ref chains** | ❌ | Anritsu 6+6, LeCroy 20 |
| **Marker→center / marker→reference actions + next-POINT L/R** | ❌ | everyone |
| **Noise marker (dB/Hz normalized)** | ❌ | everyone |
| **Band-power marker (power in the marker span)** | ❌ | everyone |
| **Frequency-count marker (interpolated high-resolution reading)** | ❌ | everyone |
| **Peak-search threshold + min-spacing + max-peaks + sort-by** | 🟡 (prominence only) | everyone |

### 1.5 Capture
| Option | Ours | Market standard |
|---|---|---|
| Pre/post trigger · segments · deep streaming · annotations · checksums · run-until · history 10k | ✅ | ✅ |
| Acquisition-mode rows (§1.1) | ❌ | ✅ |
| **Selected-region export** (drag a span → export just it) | 🟡 verify-in-round | everyone |
| **WAV export from scope channels** | ❌ (CSV/JSON only; WAV exists in audio domain) | common |

### 1.6 FFT / spectrum
| Option | Ours | Market standard |
|---|---|---|
| Windows **Rect/Hann/Hamming/BlackmanHarris/FlatTop** | ✅ 5 | + **Kaiser/Gaussian/Tukey/Blackman** in most |
| QP/average detectors (CISPR) + limit lines + presets | ✅ | ✅ (specialized) |
| Channel power / OBW / ACPR / THD+N / SINAD / SFDR / IMD / IP3 | ✅ | ✅ |
| **Unit system: V / dBV / dBm@Z / dBµV / dBµA + impedance** | ❌ **V only** (dBµV exists only inside EMC limits) | every SA |
| **Trace modes Normal/Average-N/MaxHold as first-class + trace math (A±B, A/B)** | 🟡 (max/min-hold only; no avg-count, no trace math) | LeCroy Normal/Average/MaxHold |
| **STFT overlap %** | ❌ (fixed hop) | everyone |
| Center-span + ref-level UI (SA-style) | 🟡 (start/stop + scale) | every SA |
| Gated FFT · log-log EMI · multi-view · marker stats | ❌ (already items 27) | ✅ |

### 1.7 LA / decoders
| Option | Ours | Market standard |
|---|---|---|
| 16 decoder families + per-decoder options (baud/parity/databits/cpol/cpha/I²S-widths — verified) + search + auto-detect + sessions + VCD | ✅ | ✅ |
| **Per-lane invert/polarity option** | ❌ | Saleae/everyone |
| **Row display-format choice (hex/dec/ASCII/bin)** | ❌ (fixed per decoder) | everyone |

---

## §2 THE RF/TELECOM DISCIPLINE — رشتهٔ مخابرات، کلی و software-side

**The honest boundary:** real RF front-ends, mixing, swept-SA hardware = Tier C. Everything below is **general RF on data** (captured baseband/IF/IQ or any signal) — exactly our architecture:

**Already ours (RF-grade):** QAM-Gray/PSK/APSK with EVM/MER/BER + CCDF · eye/TIE + spectral RJ-PJ split · full spectrum engine (windows/detectors-QP/masks/limits/channel-power/OBW/ACPR/IP3) · AM/FM/PM/FSK/ASK/BPSK **generation** (any sub-recipe modulator) · FRA = scalar network sweep to Nyquist · DMM counter.

**RF rows (merged old items + the new option rows):** RF-1 SA marker canon (§1.4 gaps) · RF-2 spectrum unit system + trace modes/math (§1.6) · RF-3 **demodulation views** — AM/FM/PM demod time-traces (+ audio playback of the demodulated signal) · RF-4 phase-noise L(f) dBc/Hz + integrated jitter (old 28 part) · RF-5 spurious/emission search table (peaks vs a limit per band — markers+limits exist; the packaged spurious table doesn't) · RF-6 jitter completion (bathtub/tail-fit/DDJ — old 28) · RF-7 IQ depth (PAM3/4, IQ-imbalance, trajectory — old 33) · RF-8 VNA-data face (Smith/group-delay/Touchstone/gating/TDR — old 29) · RF-9 zero-span/detector-output view (time trace of a detector over a span — packaging on existing engines) · RF-10 frequency-count marker (§1.4). Tier-B extras: noise-figure suite · antenna-factor field units (dBµV/m) · multi-tone TD+N.

---

## §3 THE MASTER LIST — 70 items in 11 disciplines (supersedes the 54-list; old numbers in brackets)

### WR — گرم‌کردن: فیکس‌های wiring (موتور هست، UI نیست)
WR-1 ListSweep UI [1] (S) · WR-2 DecodeTrigger در Acquire زنده [2] (S)

### RF — مخابرات (۱۱ قلم؛ ۶ جدید این راند)
RF-1 مارکرهای SA: چندمارکره + fixed + delta-to-ref + marker→center/ref + next-point (S-M) **جدید** · RF-2 noise-marker dB/Hz + band-power marker (S) **جدید** · RF-3 فاصله‌شمار فرکانس (frequency-count marker) (S) **جدید** · RF-4 آپشن‌های peak-search: threshold/spacing/max/sort (S) **جدید** · RF-5 واحدساز طیف: V/dBV/dBm@Z/dBµV/dBµA + trace-modes Average-N + trace-math + پنجره‌های Kaiser/Gaussian/Tukey + overlap% (M) **جدید** · RF-6 **نماهای demodulation** AM/FM/PM + پخش صوتی (M) **جدید** · RF-7 spurious/emission table (S) **جدید** · RF-8 phase-noise L(f) + bathtub/tail-fit/DDJ [28] (M) · RF-9 IQ depth: PAM3/4 + imbalance + trajectory [33] (S) · RF-10 VNA-data: Smith/group-delay/Touchstone/gating/TDR/LCR-comp [29] (L) · RF-11 zero-span view (S) **جدید**.

### PW — الکترونیک قدرت (۶)
PW-1 تلفات کلیدزنی Eon/Eoff [3] (M) · PW-2 هدایت + Rds-on دینامیک [4] (S-M) · PW-3 SOA با ماسک [5] (S-M) · PW-4 دابل‌پالس WBG (trr/Qrr/Qg) [6] (M) · PW-5 B-H + تلفات هسته [7] (M) · PW-6 dv/dt·di/dt + ریپل + inrush بسته‌بندی [8] (S).

### MC — ماشین‌ها/NVH/PdM (۹)
MC-1 موتور Hilbert [9] (M) · MC-2 طیف envelope + دیتابیس یاتاقان [10] (S) · MC-3 MCSA [11] (M) · MC-4 orbit [12] (S) · MC-5 run-up Bode/Nyquist [13] (S-M) · MC-6 tacho-less [14] (S) · MC-7 روتور-بالانسینگ [15] (M) · MC-8 ارتعاش پیچشی [16] (M) · MC-9 QEI مکانیکال [17] (S-M).

### CAN — خودرو (۸)
CAN-1 DBC multiplexing [18] (M) · CAN-2 ISO-TP [19] (M) · CAN-3 UDS [20] (S) · CAN-4 J1939 PGN/SPN+TP [21] (M) · CAN-5 OBD-II PID [22] (S) · CAN-6 نمودار سیگنال DBC [23] (S) · CAN-7 bus-load/error-frame [24] (S) · CAN-8 import لاگ BLF/ASC/PCAP [25→38] (S-M).

### GEN — ابزار عمومی پلتفرم: اسکوپ/FFT/LA/خروجی (۱۶؛ ۶ جدید)
GEN-1 **حالت‌های Acquire: PeakDetect/HighRes/Envelope/Average-N** (M) **جدید** · GEN-2 **Roll mode** (S) **جدید** · GEN-3 **آپشن‌های LA: invert لاین + فرمت نمایش hex/dec/ASCII/bin** (S) **جدید** · GEN-4 **خروجی ناحیهٔ انتخابی + WAV از اسکوپ + آمار بین کرسرها + گزینه‌های کانال (AC-couple/BW-limit)** (S) **جدید** · GEN-5 Math: مشتق/انتگرال/فرکانس + آمار روی کانال [26] (S) · GEN-6 طیف: چندنما/log-log/gated/marker-stats [27] (M) · GEN-7 دکدرهای دنباله + HLA پایتون + CI [34] (M) · GEN-8 settling/gating/جدول آمار N-acq [35] (S) · GEN-9 overlay سگمنت‌ها + playback [36] (S) · GEN-10 curve fitting + Peak Analyzer [37] (M) · GEN-11 کتابخانهٔ import (MAT/PCAP/TDMS/HDF5/Touchstone) [38] (M) · GEN-12 batch روی پوشه [39] (M) · GEN-13 طراح قالب گزارش [40] (S-M) · GEN-14 curve tracer [41] (S) · GEN-15 lock-in view [42] (S) · GEN-16 Welch PSD + ماسک از واحد سالم [43+44] (S).

### AU — صوت/الکتروآکوستیک (۸)
AU-1 Farina ESS + deconvolution [31a] (M) · AU-2 Leq/SEL متر (31b) (S) · AU-3 min/excess phase + unwrap + group delay [31c] (S) · AU-4 T/S added-mass/sealed [31d] (S) · AU-5 stepped-IMD + burst-decay [31e] (S) · AU-6 IR windowing فرکانس-وابسته [31f] (S) · AU-7 Klippel غیرخطی Bl(x)/Kms(x)/Le(x) [53] (M) · AU-8 کیفیت توان EN 50160 (رویدادها+فلیکر+TDD) [30] (L) —*(بند PQ اینجا ماند چون بستر توان است؛ در صف اجرا کنار PW می‌نشیند)*.

### ROB — رباتیک/IMU (۲)
ROB-1 IMU/Allan + roll/pitch [48] (S-M) · ROB-2 دکدر quadrature A/B/Z [49] (S).

### EN — انرژی (۳)
EN-1 باتری: fade/DCIR/dQ-dV/کولنی [50] (M) · EN-2 PV I-V [51] (S) · EN-3 EIS روی FRA [52] (S).

### MAT — مواد/سنسور (۲)
MAT-1 sensor-math: rosette/ترموکوپل/scaling [45] (S-M) · MAT-2 مواد: Rp0.2/UTS/toughness [46] (S-M).

### CTRL — کنترل (۲)
CTRL-1 gain/phase margin + Nyquist + IAE/ITAE از FRA [47] (M) · CTRL-2 PID face (step metrics + ZN recipes + plant sim) (S-M) **جددید**.

### TH (۱)
TH-1 نمودار زمان-دما از فایل حرارتی [54] (S).

**جمع: ۷۰ قلم** (WR 2 · RF 11 · PW 6 · MC 9 · CAN 8 · GEN 16 · AU 8 · ROB 2 · EN 3 · MAT 2 · CTRL 2 · TH 1) + منوی Tier B (SRS·FDS·modal·ISO 2631·sound power·psophometer·احتراق·EMD/VMD·Wigner·multitaper/Lomb·Bessel/Chebyshev·polar/contour·SystemView·ROS·ODX/CDD·CAN XL·noise-figure·multitone…) + مرز Tier C (transports 2.6·real-time·RF HW·compliance fixtures·video/GPS sync·cloud·چندزبانه).

**صف پیشنهادی (وابستگی‌مرتب):** WR (نیم‌راند) → GEN-1 (حالت‌های Acquire — بزرگ‌ترین گپ آپشنی) → PW-1..6 → MC-1..9 (Hilbert اول) → CAN-1..8 → RF-1..7 (مارکرها/واحدها/demod) → RF-10 VNA-data + GEN-10/11 → AU → بقیه به‌اندازهٔ اشتها. قانون §۰ از این راند در هر راند اعمال می‌شود: هیچ قابلیتی «کامل» نیست تا چک‌لیست آپشن‌های استانداردش پاس شود.
