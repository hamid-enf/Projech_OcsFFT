# Oscilloscope software UX scan — feature extraction & gap analysis

**Date:** 2026-09-19 (ENF directive, phase-planning round)
**Purpose:** a fresh web scan of the best oscilloscope/logic-analyzer SOFTWARE, feature extraction, and an honest comparison against ENF OcsFFT today — the input for the Phase 7 (Workbench UX) and Phase 8 (Robustness & data-flow hardening) roadmaps. Companion to `COMPETITOR_SCAN.md` (pricing/product-level scan).

---

## 1. The contenders and what their software is loved for

| Software | Hardware | Reputation in the field |
| --- | --- | --- |
| **PicoScope 7** (Pico Technology) | USB scopes/MSOs | "Best in class" PC scope software; six instruments in one app; 40+ free protocol decoders |
| **Saleae Logic 2** (+ Logic MSO) | USB logic analyzers/MSOs | The gold-standard LA software: responsiveness, navigation, searchable decode tables, Python extensions |
| **Digilent WaveForms** (Analog Discovery 3 / ADP3450) | USB multi-instrument | Flexible windowing (separate / tabs / MDI / **docking**), instrument-per-module, script editor |
| **ADI Scopy** (ADALM2000) | USB multi-instrument | Realistic **knob-based** instrument panels, plugin architecture, theming; open source |

Bench-scope touch references (gesture vocabulary): **Keysight** (pinch horizontal = time/div, pinch vertical = V/div, drag waveform, flick), **Tektronix 4/5 Series MSO** (pinch-swipe-zoom, drag off edge to delete, swipe-in panels, Wave Inspector force-feedback navigation), **Teledyne LeCroy MAUI** (drag-drop descriptor boxes to copy setups, drag diagonal = zoom box).

Field verdict worth internalizing: *"Software quality is where USB scopes win or lose… cheaper brands often ship with clunky software that has not been updated in years."* Our differentiator must be exactly this: industrial software quality + Persian-language industrial market.

## 2. Feature extraction matrix

Legend: ✅ shipped · 🟡 partial · ❌ missing (in ENF OcsFFT today)

| Capability | PicoScope 7 | Saleae Logic 2 | WaveForms | Scopy | **ENF OcsFFT (R64)** |
| --- | --- | --- | --- | --- | --- |
| Scope + spectrum + generator + LA in one app | ✅ | 🟡 (scope via Logic MSO) | ✅ | ✅ | ✅ (8 instruments) |
| Protocol decoders included free | ✅ 40+ | ✅ 60+ (community) | ✅ | 🟡 | ✅ UART/I²C/SPI (self-written, mirror-verified) |
| **Knob-style controls (V/div, s/div, position)** | 🟡 (touch UI) | ❌ | 🟡 (sliders/cogs) | ✅ real knobs | ❌ **combo boxes** |
| Zoom: wheel + rubber band + fit | ✅ | ✅ X/Y/XY + marquee | ✅ | ✅ | ✅ (all chart facades) |
| **Zoom toolbar + smooth/animated zoom** | ✅ | ✅ | ✅ | 🟡 | ❌ (modifiers only, no buttons/animation) |
| **Overview minimap of long captures** | ✅ | ✅ | 🟡 | ❌ | ❌ |
| **Zoom-dependent decode density (LOD)** | ✅ | ✅ | ✅ | 🟡 | ❌ (bands cap at 400, no merge/LOD) |
| **Decode table ↔ waveform sync (click → jump/zoom)** | ✅ | ✅ | ✅ | 🟡 | ❌ (table is passive) |
| Search/filter decoded messages | ✅ advanced filters | ✅ search millions | 🟡 | ❌ | ❌ |
| On-waveform measurement indicators (decision points) | ✅ (7.2) | ✅ (shift-drag measure) | ✅ | 🟡 | ❌ (A/B markers only, LA window) |
| Per-cycle automatic stats (DeepMeasure-style) | ✅ 1M cycles + distributions | ✅ measurements API | ✅ statistics | 🟡 | 🟡 (RunningMeasurements live, no distributions) |
| **Options panel overlays the trace** (not pushing it aside) | ✅ (7.2 option) | n/a | 🟡 | n/a | ❌ (GroupBox rows stack and squeeze the chart) |
| **Detach chart into its own resizable window** | ✅ multi-monitor workspaces | n/a | ✅ separate/tabs/MDI/docking | 🟡 multiplot | ❌ |
| Responsive layout at small window sizes | ✅ | ✅ | ✅ | 🟡 | 🟡 (min sizes exist; options rows overflow) |
| **Touch: pinch horizontal/vertical, drag, flick** | ✅ | 🟡 | 🟡 | 🟡 | ❌ (mouse-only modifiers) |
| Coarse/fine adjustment (Shift+wheel etc.) | ✅ | n/a | ✅ | ✅ | ❌ |
| Math channels / filters | ✅ advanced | 🟡 committed | ✅ | ✅ | ❌ (deprioritized R21) |
| Mask limit testing + actions on fail | ✅ | ❌ | 🟡 | ❌ | 🟡 (spectrum masks exist; no actions) |
| Waveform overlays/persistence envelope | ✅ (7.2) | ✅ committed | ✅ | ❌ | ❌ |
| Capture/trigger timestamps, export | ✅ | ✅ | ✅ | 🟡 | ❌ |
| Scripting/automation API | 🟡 | ✅ Python + MCP | ✅ JavaScript | 🟡 | ❌ (self-test is the only automation) |
| Data export (CSV/MATLAB) | ✅ | ✅ | ✅ | ✅ | 🟡 (.enfcap + CSV paths exist per window) |
| Light/dark themes | ✅ | ✅ | ✅ | ✅ 3 themes | ✅ (2 themes) |
| Multi-language | ✅ 27 | ❌ | 🟡 | 🟡 | ❌ (English UI; FA planned in backlog) |

## 3. UX pattern catalog (what we steal, and where it lands)

1. **The knob control** (Scopy/bench scopes): rotary dial with 1-2-5 detents for V/div & s/div, drag-to-rotate + wheel + keyboard + touch; value readout under the knob; Shift = fine. → Phase 7.0 (foundation control), applied in 7.1–7.3.
2. **Overlay options panel** (PicoScope 7.2): options open OVER the trace instead of squeezing it beside. → Phase 7.1; solves the "oscilloscope کوچک می‌شود" complaint directly.
3. **Tear-off / detachable chart windows** (WaveForms separate windows; Pico multi-monitor): drag the chart out into a big always-resizable window; dock it back. → Phase 7.0 framework + 7.1.
4. **Minimap + Wave-Inspector-style navigation** (Saleae; Tek): an overview strip under the chart; drag viewport; jump ends. → Phase 7.4 (LA) and 7.1 (scope deep-memory).
5. **Zoom-level-of-detail for decodes** (Saleae/Pico): when bands shrink below ~20 px, merge into "N frames" blocks, drop labels, keep errors red. → Phase 7.4 — the user's "دیکد کوچک می‌شود و زوم بد می‌شود" complaint.
6. **Decode table ↔ chart sync**: click a row → zoom to that frame; click a band → select row. → Phase 7.4.
7. **Touch gesture vocabulary** (Keysight/Tek): pinch horizontal = time/div, pinch vertical = V/div, drag = position/pan, flick = navigate; touch-mode hit targets ≥ 40 px. → Phase 7.0 foundation + 7.6 pass.
8. **On-waveform measurement indicators** (PicoScope 7.2): show WHERE a measurement was taken (decision points). → Phase 7.1/7.4 quick-measure chips.
9. **Coarse/fine + Shift-wheel** (PicoScope): every numeric control gets a fine mode. → Phase 7.0 knob.
10. **Search/filter in decode tables** (PicoScope advanced serial filtering; Saleae search): filter rows by content/kind; export the filtered view. → Phase 7.4.
11. **Per-cycle measurement distributions** (DeepMeasure): every cycle measured, histogram/min/max stats. → Phase 8.6 accuracy audit builds the engine; UI rides 7.1.
12. **Real-time stream fault injection** (no contender ships this publicly — it is our hardening differentiator): simulated transport with gaps/corruption/bursts/reconnects. → Phase 8.1, feeds Phase 9 transports.

## 4. Gap list — prioritized by ENF's explicit asks

| # | Gap (ENF ask) | Severity | Lands in |
| --- | --- | --- | --- |
| G1 | V/div & s/div as **knobs**, graphical selectors everywhere | High (explicit) | 7.0 + 7.1 |
| G2 | Options squeeze the scope screen → overlay drawer + collapse | High (explicit) | 7.1 |
| G3 | Detach/tear-off the chart into a bigger window, responsive resize | High (explicit) | 7.0 + 7.1 |
| G4 | Easy zoom in/out/pan everywhere + zoom toolbar | High (explicit) | 7.0 |
| G5 | LA decode at small scale unusable → minimap + LOD + table sync | High (explicit) | 7.4 |
| G6 | Touch support (knobs, selectors, pinch/drag chart) | High (explicit, "ناتوانم لمسی") | 7.0 + 7.6 |
| G7 | Real-time simulated data-flow stress tests (audit-grade) | High (explicit) | 8.1 |
| G8 | Decoder algorithm audit (fuzz, adversarial, invariants) | High (explicit) | 8.2 |
| G9 | Overlap/switch hang & crash hunting | High (explicit) | 8.3 |
| G10 | Error resistance + crash-safe UX | High (explicit) | 8.4 |
| G11 | UI-freeze prevention, responsiveness budgets | High (explicit) | 8.5 |
| G12 | Accuracy audit (displayed = computed, golden vectors) | High (explicit) | 8.6 |
| G13 | Search/filter decode tables; export | Medium | 7.4 |
| G14 | On-waveform measurement indicators; per-cycle stats | Medium | 7.1/8.6 |
| G15 | Keyboard shortcut map; EN/FA localization | Medium (backlog) | cross-cutting |

## 5. Sources

- PicoScope 7 overview + feature table (six instruments, DeepMeasure, multi-display, touch): https://gsasindia.com/products/pico-technology/picoscope-7-software
- PicoScope 7.2 release (waveform overlays, advanced serial filtering, measurement indicators, timestamps, coarse/fine, overlay options panel): https://www.electronicspecifier.com/products/test-and-measurement/pico-technology-announce-upgrade-to-picoscope-7-software/
- PicoScope 7 enhanced performance (DeepMeasure speed, options-panel-over-trace, wheel zoom): https://www.picotech.com/library/news/product-news/enhanced-performance-in-picoscope-7-streamlined-workflows-faster-results
- PicoScope 7 next-gen announcement (touch, 30+ decoders, math channels): https://www.picotech.com/library/news/product-news/picoscope-7-next-generation-oscilloscope-software-for-enhanced-performance-and-user-experience
- Saleae Logic MSO page (scope experience: fixed mode, X/Y/XY/marquee zoom, cursors, timeline, searchable data table, terminal view): https://www.saleae.com/logic-mso
- Saleae Logic 2 extensions (HLAs, measurements, shift-drag measure): https://github.com/saleae/logic2-extensions
- Saleae Logic MSO datasheet (60+ analyzers, automation APIs): https://downloads.saleae.com/specs/logic_mso_data_sheet.pdf
- Digilent WaveForms tour (window modes: separate/tabs/MDI/docking, in-trace zoom buttons, cog options, multi-window views): https://community.element14.com/members-area/personalblogs/b/gough-lui-s-blog/posts/digilent-adp3450-in-depth-ch4-tour-of-digilent-waveforms
- WaveForms manual (instrument window modes, cursor views, busy-state resource arbitration): https://files.digilent.com/manuals/WaveForms/3.24.3/main.html
- Analog Discovery Studio features (cross-triggering, math channels, script editor, SDK): https://digilent.com/reference/test-and-measurement/analog-discovery-studio/features
- ADI Scopy releases (plugin architecture, themes, multiplot): https://github.com/analogdevicesinc/scopy/releases
- Keysight touch enabling (pinch horizontal/vertical semantics): https://docs.keysight.com/kkbopen/how-can-i-enable-touch-screen-on-my-oscilloscope-dsos054a-601773700.html
- Tek 4 Series MSO datasheet (pinch-swipe-zoom, drag-off-to-delete, Wave Inspector): https://www.tek.com/en/datasheet/4-series-mso
- LeCroy MAUI with OneTouch (drag-drop setups, diagonal zoom box): https://www.rs-online.com/designspark/getting-the-most-out-of-your-oscilloscope-setup-1
- Field comparison threads (software quality wins; Saleae responsiveness vs WaveForms): https://www.reddit.com/r/embedded/comments/14gyv5w/saleae_vs_analog_discovery_3_logic_analyser/
- USB scope buying guide (PicoScope 7 "best in class software"; WaveForms the other strong contender): https://microcontrollerslab.com/best-usb-oscopes-for-pc-based-signal-analysis-buying-guide/
