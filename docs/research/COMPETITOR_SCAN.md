# Competitor & Prior-Art Scan — Scope / FFT / Logic-Analyzer / Serial tools

> **خلاصه (فارسی):** بذر پژوهش فاز ۲. هدف نهایی: بررسی ۲۰–۳۰ محصول صنعتی و استخراج الگوهای UX، مدل تریگر، امکانات FFT و مدل قیمت/لایسنس. این فایل در سشن فاز ۲ با نتایج کامل پر می‌شود.

**Status:** 🌱 seed (to be filled in Phase 2 — Session 2+)
**Target:** 20–30 products across five categories, each with: role, target user, key features, FFT capability, trigger model, transport, performance claims, licensing/pricing, what to steal (ideas) and what to avoid.

## Candidate list (to investigate)

### PC oscilloscopes / mixed-signal suites
1. **PicoScope (Pico Technology)** — the reference for PC-based scopes; deep memory, fast FFT, math channels
2. **WaveForms (Digilent Analog Discovery)** — student/prototyping bench-in-a-box; excellent free suite
3. **Scopy (Analog Devices)** — open-source ADALM2000 suite
4. **Keysight BenchVue / Scope apps**
5. **Tektronix TekScope / OpenChoice**
6. **LeCroy Oscilloscope UI** (widely praised UX)
7. **Rigol UltraScope / UltraSigma**
8. **Siglent EasyScope**
9. **Hantek scope software**
10. **Owon PC software**
11. **NI LabVIEW / DIAdem / SignalExpress** — the industrial DAQ incumbent

### Logic analyzers
12. **Saleae Logic 2** — the UX benchmark; protocol decoders, measurements
13. **sigrok / PulseView** — open-source, huge protocol list
14. **DSLogic / DreamSourceLab**
15. **Kingst VIS**

### FFT / spectral analysis tools
16. **ARTA** — audio-domain FFT/S.T.F.T. benchmark, THD, sweeps
17. **REW (Room EQ Wizard)** — RTA/FFT UX, averaging, export
18. **Visual Analyzer**
19. **Spectrum Lab (DL4YHF)**
20. **Audacity (spectrogram view)** — mass-market spectrogram UX
21. **MATLAB Signal Processing Toolbox / Simulink Scope** (for interaction models)
22. **Python: scipy.signal + pyqtgraph ecosystems** (what engineers cobble together today)

### Serial consoles & instrument terminals (direct Phase-1 rivals)
23. **RealTerm** — the power-user serial tool
24. **HTerm** — hex-focused terminal
25. **Docklight** — commercial scripting terminal
26. **Tera Term** — the classic
27. **Termite / CoolTerm** — minimal terminals
28. **Serial Studio** — plot-from-serial (open source, Qt)
29. **Arduino IDE Serial Monitor/Plotter / PLX-DAQ** — the baseline we replace
30. **Advanced Serial Port Monitor / ElasticLogic?**

## What we extract per product

- UX: layout, dockable panels, dark mode, keyboard model, density
- Capture: trigger types, memory model, decimation strategy
- FFT: windows, averaging modes, cursors/markers, THD/THD+N, SNR, export formats, waterfall/STFT
- Performance: sample rates, points on screen, claimed FPS
- Licensing: free vs paid tiers, activation style, price points → **direct input for our tier design**
- Gaps we can exploit (the "بدون رقیب" angles): built-in C-grade FFTA math + spectrum editing + IFFT round-trip is rare in ANY of these; combined serial+scope+logic in one industrial app with offline licensing is rare

## Method (for Session 2)

Web research per product (official docs/manuals/YouTube demos), 15–30 min each, record into a table + per-product notes; end with a **feature matrix** and a distilled requirements spec for our scope module.
