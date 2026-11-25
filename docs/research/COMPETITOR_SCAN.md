# Competitor & Prior-Art Scan — Scope / FFT / Logic-Analyzer / Serial tools

> **خلاصه (فارسی):** تحلیل ۲۴ محصول و ۵ کیس‌مطالعه‌ی عمیق (PicoScope 7، Saleae Logic 2، WaveForms، REW و کنسول سریال ENF) برای استخراج الگوهای UI، امکانات FFT، مدل‌های عملکردی و قیمت‌گذاری — مبنای طراحی ماژول اسیلوسکوپ/FFT فازهای ۳ به بعد.

**Status:** ✅ Round 1 complete (Session 2, 2026-09-16) — sources: official docs/knowledge bases + product pages
**Purpose:** requirements input for the scope module + UI quality bar + licensing/pricing reference

---

## 1. Feature matrix (24 products)

| # | Product | Category | Platform | Pricing model | Standout strength |
| --- | --- | --- | --- | --- | --- |
| 1 | **PicoScope 7** | PC scope/MSO suite | Win/Mac/Linux | Free software, hardware-locked | 6 instruments in one app; DeepMeasure; 70+ decoders free |
| 2 | **Saleae Logic 2** | Logic analyzer | Win/Mac/Linux | Free software + paid hardware | Best-in-class UX; Python extension SDK |
| 3 | **Digilent WaveForms** | Multi-instrument DAQ suite | Win/Mac/Linux | Free software + hardware | 14 instruments incl. network/impedance analyzer |
| 4 | **REW (Room EQ Wizard)** | Audio FFT/RTA analyzer | Win/Mac/Linux | Free (Pro upgrade emerging) | Deep FFT practice: averaging, windows, distortion |
| 5 | **ARTA** | Audio FFT/STFT suite | Windows | Free/donation | Reference THD/IMD + STFT implementation |
| 6 | **NI LabVIEW** | Graphical DAQ programming | Win/Linux | Paid licences (expensive) | Industrial ecosystems, block diagrams |
| 7 | **NI DIAdem / SignalExpress** | Data post-processing | Windows | Paid | Huge dataset management |
| 8 | **sigrok / PulseView** | LA + instruments | Cross-platform | Open source (GPL) | 400+ protocol decoders, community |
| 9 | **Kingst VIS** | Budget LA | Win/Mac | Free software | Cheap hardware |
| 10 | **DSLogic (DreamSourceLab)** | LA | Cross-platform | Open source + paid HW | Decent open UI |
| 11 | **Keysight BenchVue** | Instrument control | Windows | Paid tiers per app | Bench integration |
| 12 | **Tektronix TekScope** | Scope software | Windows | Hardware bundle | Analysis portfolios |
| 13 | **Teledyne LeCroy scope UI** | Bench scope UX | — | Hardware | Legendary measurement UI |
| 14 | **Rigol UltraSigma/UltraScope** | PC scope | Windows | Free with HW | Value hardware |
| 15 | **Siglent EasyScopeX** | PC scope | Windows | Free with HW | Value hardware |
| 16 | **Hantek Scope software** | PC scope | Windows | Free with HW | Budget |
| 17 | **Owon PC suite** | PC scope | Windows | Free with HW | Budget |
| 18 | **Analog Devices Scopy** | ADALM2000 suite | Win/Mac/Linux | Open source (BSD-ish) | Free multi-instrument |
| 19 | **MATLAB/Simulink (SP toolbox)** | Numerical analysis | Cross | Paid subscription | Algorithm power, weak live UX |
| 20 | **Python (numpy/scipy/pyqtgraph)** | DIY stack | Cross | Free | What engineers cobble together (our Python app's origin!) |
| 21 | **Serial Studio** | Serial plot/dashboard | Cross | Open source | Quick telemetry dashboards |
| 22 | **RealTerm / HTerm / Docklight** | Power serial terminals | Windows | Free/paid (Docklight) | Hex-first workflows |
| 23 | **Tera Term / Termite / CoolTerm** | Simple terminals | Cross | Free | Ubiquity |
| 24 | **Audacity (spectrogram)** | Audio editor | Cross | Free | Mass-market waveform+spectrogram UX |

**ENF Serial Command Console (Python)** — our own baseline for the console tier: command buttons, profiles, bounded rendering at 8 Mbit/s.

---

## 2. Five deep dives

### 2.1 PicoScope 7 (Pico Technology) — the PC-suite benchmark

*Six instruments in one application*: oscilloscope, spectrum analyzer, function generator, AWG, serial decoder, logic analyzer (MSO). Free software for the lifetime of the hardware; all 70+ protocol decoders included at no extra cost — an explicit competitive stance against per-decoder licences [1](https://gsasindia.com/products/pico-technology/picoscope-7-software).

**UI/UX patterns**
- Multi-view workspace: scope, XY, spectrum and persistence views side by side on the same data; multiple spectrum views with different zooms possible [4](https://en.wikipedia.org/wiki/PicoScope_(software))
- Light/dark modes, touch-optimized controls, multi-monitor workspaces [1](https://gsasindia.com/products/pico-technology/picoscope-7-software)
- Rulers (horizontal, vertical, tracking, phase), notes/annotations, reference waveforms, zoom+pan with deep memory [2](https://www.picotech.com/library/knowledge-bases/oscilloscopes/waveform-display-and-analysis)
- Demo mode: full software usable without hardware — evaluates the UI before buying [1](https://gsasindia.com/products/pico-technology/picoscope-7-software)

**FFT implementation (their spectrum mode)** [5](https://www.picotech.com/library/knowledge-bases/oscilloscopes/spectrum-analyzer)
- Windows: Rectangular, Hann, Hamming, Blackman-Harris, Flat-Top — selectable with leakage trade-off explanations in docs [3](https://gsasindia.com/blog/picoscope-7-software-deep-dive-math-masks-india)
- Scaling: linear / log / log-log; display modes: instantaneous, average, peak-hold
- Automatic frequency-domain measurements incl. SFDR, SINAD, THD+N; high-resolution models quote >98 dB SFDR
- FFT as a *math channel*: FFT of A·B (instantaneous power) reveals converter harmonic signatures [3](https://gsasindia.com/blog/picoscope-7-software-deep-dive-math-masks-india)

**Performance/stability practices**
- On-device buffering keeps the display smooth on long timebases [4](https://en.wikipedia.org/wiki/PicoScope_(software))
- DeepMeasure: per-cycle parametric measurements over *every* cycle in deep memory (4 GS), searchable/plottable — the feature that justifies deep memory [3](https://gsasindia.com/blog/picoscope-7-software-deep-dive-math-masks-india)
- Persistence display with heat colouring; mask limit testing with pass/fail actions; segmented buffers
- Export: CSV, MATLAB, binary; PSDATA offline-analysis files shareable between users [2](https://www.picotech.com/library/knowledge-bases/oscilloscopes/waveform-display-and-analysis)

**What we adopt / avoid**
- ✅ Adopt: multi-instrument workspace, FFT windows + dB scaling + averaging/peak-hold, math channels incl. FFT-of-math, per-cycle measurement on deep memory, demo/simulation mode, light/dark, offline shareable capture files
- ⚠️ Differentiate: our spectrum *editor* (bin edit + IFFT round-trip) — none of these products let you edit a spectrum and reconstruct the signal; that is our FFTA library's unique angle
- ❌ Avoid: hardware-locked software (we're hardware-agnostic by design — protocol-first comes last)

### 2.2 Saleae Logic 2 — the UX benchmark

Free software, paid hardware; Python extension SDK for High Level Analyzers, digital measurements, analog measurements with user-editable settings (string/number/choices UI generated from `get_capabilities()`) [2](https://github.com/saleae/logic2-extensions).

**UI/UX patterns**
- Analyzers panel with per-analyzer settings; decoded data shown in-binary/decimal/hex/ASCII both inline above the waveform and in a tabular Data view [3](https://www.saleae.com/support/getting-started/protocols)
- Simulation mode without hardware ("Start Simulation") [5](https://www.jameco.com/Jameco/workshop/ProductNews/saleae-logic-analyzer.html)
- Hover measurements, right-click measurements, bookmarks/notes/timing markers/measurements as annotations [5](https://www.jameco.com/Jameco/workshop/ProductNews/saleae-logic-analyzer.html)
- Save/load whole projects (capture + analyzers + settings) [1](https://www.hardbreak.wiki/hardware-hacking/basics/tools/hardware-tools/logic-analyzer/saleae-logic-analyzer)

**Lessons (incl. negative)**
- Reddit thread: Logic 2 lost some Logic-1 directness — drag-to-zoom became a mode; analog features moved behind plugins [4](https://www.reddit.com/r/embedded/comments/o3qt37/appreciation_post_saleae_logic_2_software_is/). **Lesson: preserve direct manipulation; don't hide basic features behind extensibility.**

**What we adopt**
- ✅ Extension point design (our Phase-5+ decoder API), simulation-first development, annotation/bookmark model, project files bundling capture+settings
- ✅ Tabular + inline dual presentation of decoded data

### 2.3 Digilent WaveForms — the instrument-suite organization benchmark

14 instruments from one welcome screen: Scope, Wavegen, Supplies, Voltmeter, Logger, Logic, Patterns, Static I/O, Spectrum, Network, Impedance, Tracer, DMM, Protocol + Script editor; Win/Mac/Linux; free software + email registration; SDK in C/Python [1](https://www.meilhaus.de/en/digilent/waveforms/), [5](https://files.digilent.com/manuals/WaveForms/3.24.3/main.html).

**Architecture patterns worth stealing**
- **Workspace/project model**: saves instrument tabs, reference channels, custom waveforms, and optionally full buffered captures — the "with/without acquisition" save distinction is exactly our capture-file design [5](https://files.digilent.com/manuals/WaveForms/3.24.3/main.html)
- **Resource arbitration**: multiple instrument windows share device resources; the last-started one owns the resource, others show *Busy* — a clean, honest concurrency model for our multi-view scope/spectrum sharing one capture pipeline [5](https://files.digilent.com/manuals/WaveForms/3.24.3/main.html)
- **Cross-instrument triggering**: any instrument can trigger any other via external pins — for us: trigger the signal generator from a scope trigger event (stimulus-response workflows on the H7!)
- Per-instrument file types (`.dwf3scope`, `.dwf3spectrum`, …) + device calibration windows [5](https://files.digilent.com/manuals/WaveForms/3.24.3/main.html)
- Spectrum analyzer measures noise floor, SFDR, SNR, THD etc. [2](https://www.adafruit.com/product/4652)

### 2.4 REW (Room EQ Wizard) — the FFT-practice benchmark

Free Java audio analyzer; RTA/spectrum with **1 octave → 1/48 octave** resolutions, FFT lengths up to 4M samples, advanced window set (Rectangular…Dolph-Chebyshev 150/200 dB sidelobes, 9-term minimum-sidelobe cosine sum at 235 dB) [1](https://www.roomeqwizard.com/changehistory.html), [2](https://yabb.jriver.com/interact/index.php?topic=69725.0).

**Averaging machinery (the deepest we found)** [4](https://www.roomeqwizard.com/help/help_en-GB/html/spectrum.html)
- Modes: live, N-shot rolling, exponential (configurable retention), forever with stop-at-N
- **Coherent averaging**: phase-aligns to the fundamental before averaging — noise floor drops ~3 dB per doubling without longer FFTs; only valid for harmonic analysis (documented honestly!)
- Peak trace with reset; distortion panel computes THD, THD+N, N, N+D; AES17-compliant notch option for THD+N [1](https://www.roomeqwizard.com/changehistory.html)
- Impulse-response windows with draggable markers + live preview before applying; waterfall/spectrogram with "apply settings to all" [1](https://www.roomeqwizard.com/changehistory.html)

**What we adopt**
- ✅ Averaging taxonomy (N-shot / exponential / peak-hold / forever) — maps 1:1 onto FFTA's `ffta_average` module
- ✅ Honest metrology notes in the UI (what a mode is valid for) — anti-bug, verifiability culture the ENF brief demands
- ✅ Draggable IR window markers with preview — our STFT/spectrum-editor interaction model

### 2.5 ENF Serial Command Console (our Python app) — the console baseline

- Command buttons (the headline feature), profiles with import/export, bounded adaptive rendering (33 ms drain, oldest-drop with counting, render budget) measured at 8 Mbit/s = 34% UI thread, 411 tests
- Its architecture is already the skeleton of OcsFFT Phase 1 (C# port). The lesson to keep: **measured numbers in the README/roadmap, not marketing claims.**

---

## 3. Synthesis — requirements input for ENF OcsFFT

**A. Workspace model** (from PicoScope + WaveForms)
1. Tabbed/dockable instrument views (Console today; Scope, Spectrum, Generator, Logic later) sharing one capture pipeline with explicit resource ownership + "Busy" indication
2. Project/capture files that bundle settings + optionally raw data; versioned, corruption-safe (our ConfigStore patterns extended)
3. Light/dark themes, multi-monitor, annotations/bookmarks, rulers with tracking

**B. FFT/spectrum feature floor** (from PicoScope + REW)
1. Windows: Rect, Hann, Hamming, Blackman(-Harris), Flat-Top (+REW exotics later) — all present in FFTA
2. Scaling linear/dB; log-freq axis; display modes: instantaneous / N-average / exponential / peak-hold / forever
3. Measurements: fundamental, harmonics, THD, THD+N, SFDR, SNR, noise floor (FFTA: `ffta_harmonic`, `ffta_noise`, `ffta_metrics`)
4. Cursors/markers on spectra; drag-to-measure; export CSV/JSON (FFTA exporters)

**C. Performance & stability** (the ENF brief)
1. Performance profiles Low/Balanced/High/Maximum/Auto — **implemented in Phase 2 foundation** (`OcsFFT.Core/Performance.cs`), wired into the console; scope/FFT budgets defined per tier
2. Deep-memory strategy: capture decoupled from display (already true in the console); per-tier point budgets; streaming FIFO mode for live views
3. Benchmark harness with recorded numbers per tier (PicoScope publishes; we publish too)

**D. Development order** (the ENF decision)
1. **Synthetic sources first** — signal generators (sine/noise/sweep/multitone/arb) + file replay produce the data; no hardware protocol exists yet, none is designed yet
2. Protocol design (serial binary framing, then Ethernet for 1 MHz+) comes **after** the analysis stack is verified on synthetic + file data
3. H7 target use case: DAC arbitrary-waveform output + ADC capture; board-side FFT via FFTA — capabilities bounded by FFTA's feature set

**E. Licensing/pricing reference points**
- Free software + paid hardware (Pico, Saleae, Digilent) — not our model
- Per-feature licences (competing scope vendors charge per decoder) — Pico attacks this; we should too
- Free core + Pro upgrade (REW's new model) — closest to our Free/Pro tiering
- Our differentiators to price: spectrum editing + IFFT round-trip, signal lab, logic analysis, high-speed Ethernet capture

---

## 4. Sources

- [PicoScope 7 overview (partner page)](https://gsasindia.com/products/pico-technology/picoscope-7-software)
- [PicoScope waveform analysis KB](https://www.picotech.com/library/knowledge-bases/oscilloscopes/waveform-display-and-analysis)
- [PicoScope 7 deep dive (math/masks/DeepMeasure)](https://gsasindia.com/blog/picoscope-7-software-deep-dive-math-masks-india)
- [PicoScope (software) — Wikipedia](https://en.wikipedia.org/wiki/PicoScope_(software))
- [PicoScope FFT spectrum analyzer mode](https://www.picotech.com/library/knowledge-bases/oscilloscopes/spectrum-analyzer)
- [Saleae Logic 2 extensions SDK](https://github.com/saleae/logic2-extensions)
- [Saleae protocols getting started](https://www.saleae.com/support/getting-started/protocols)
- [Saleae review (Jameco)](https://www.jameco.com/Jameco/workshop/ProductNews/saleae-logic-analyzer.html)
- [Logic 2 UX criticism thread (Reddit)](https://www.reddit.com/r/embedded/comments/o3qt37/appreciation_post_saleae_logic_2_software_is/)
- [WaveForms overview (Meilhaus)](https://www.meilhaus.de/en/digilent/waveforms/)
- [Analog Discovery 2 (Adafruit)](https://www.adafruit.com/product/4652)
- [WaveForms 3.24.3 manual](https://files.digilent.com/manuals/WaveForms/3.24.3/main.html)
- [REW revision history](https://www.roomeqwizard.com/changehistory.html)
- [REW RTA window manual](https://www.roomeqwizard.com/help/help_en-GB/html/spectrum.html)
- [REW RTA usage guide (JRiver forum)](https://yabb.jriver.com/interact/index.php?topic=69725.0)
