# ENF OcsFFT — The Post-Arc State Scan, Refreshed (every claim re-verified against the code)

**Round R184 — 2026-09-25.** ENF confirmed **2137/0** (R183b, commit `435cd46`):
the R176 scan's entire Tier-1 queue AND two parked rows (S7, S8) are closed.
Precedent demanded a fresh scan before choosing the next round — and the
precedent is live: this scan found the R176 tables **wrong in three places**
(the staleness record below).

**Method:** every ✅ below was verified in code THIS round (file paths given),
not from memory or roadmap claims. Baseline: `435cd46`, static_checks 50/50,
struct_scan 220, self-test 2137/0.

---

## 1. The delivery ledger — seven rounds, seven closures

| Round | What closed | Evidence in code |
|-------|-------------|------------------|
| R177 | Decoder wave 2 (I2S/PCM, Manchester, SMBus) — L1's headline targets | `Signals/Decoders/I2sDecoder.cs`, `ManchesterDecoder.cs`, `SmbusDecoder.cs` |
| R178 | The script editor (G13 / D4 / roadmap 3.7) | `Views/ScriptLabWindow.xaml` (the last open generation gap) |
| R179 | The console tail: XMODEM (C4) + expect-macros (C3) | `App/Services/XmodemTransfer.cs`, `Automation/TestSequence.cs` |
| R180 | The micro-closures: LA session (L9) + trigger coupling + dock-layout persistence | `Capture/LaSessionFile.cs`, `Signals/EdgeTrigger.cs` (coupling), `Ui/DockLayoutStore.cs` |
| R181 | Free-SKU polish (A5/A10): multi-monitor finished + the keyboard map | `Ui/ScreenMath.cs`, `Dialogs/KeyboardMapWindow.xaml`, three detachable charts |
| R182 | S7's software half: the video trigger + the PAL demo source | `Signals/VideoTrigger.cs`, `Signals/PalVideoSource.cs` |
| R183 | S8's software half: the eye diagram + TIE jitter | `Signals/JitterAnalysis.cs`, `Views/EyeJitterWindow.xaml` |

**The R176 Tier-1 queue is 5/5 delivered. The parked tail lost S7 and S8.**
What remains of it is hardware-gated (transports 2.6, D1/D2, D11/D12), a
decision (licensing), or by-directive (packs, CI/installer).

---

## 2. The staleness record — what the old tables get wrong NOW

1. **UX matrix row 43, the math half: STALE.** "Math channels / filters ❌
   (deprioritized R21)" — the MATH half shipped years-of-rounds ago as R104:
   `MathFormulaBox` + `DrawMath()` draw a free-formula channel (line 5) over
   CH1..CH4 (`OscilloscopeWindow.xaml.cs:1347`, `:1909`). The FILTERS half of
   the row stands (see §3 item 1). Same class of error as L5-at-birth (the
   R176 scan's own finding #1) — tables rot faster than code.
2. **The R176 decoder count: 8 → 11.** L1's "8 families" is now eleven
   (UART, I²C, SPI, Modbus, LIN, 1-Wire, parallel, CAN + I²S, Manchester,
   SMBus). The exotic tail (JTAG, PS/2, DMX512, NEC-IR) is grep-verified
   absent — the honest remainder.
3. **R176's own re-score was optimistic on one row.** It credited "mask
   testing with actions (R119/R123/R162)". The verdict + fail markers are
   real (`MaskStatusText` PASS/FAIL, `DrawMaskBands`, R123), but
   grep-verified ZERO configurable on-fail actions (no stop-run, no
   save-capture, no log entry). Half a row, honestly reopened in §3.

---

## 3. The honest open remainder (ranked)

### Tier 1 — software-only, real value

1. **DSP filters as first-class scope presets** — moving average, low-pass,
   high-pass, envelope (min/max). The true remainder of UX row 43: the math
   channel is pointwise formulas only (`ExpressionEvaluator.cs` has
   sin/cos/pow/min/max/clamp/sinc… but NO array functions — no avg, no
   smoothing, no envelope). Every competitor ships one-click filters; ours is
   a formula away. Substrates: `ExpressionEvaluator` (array builtins) + math
   line 5 + the Tone/SignalGenerator engine for verification.
2. **Mask-test ACTIONS** — on FAIL: stop the run / save the capture / log to
   the console. The verdict engine and markers exist (R123); the actions are
   a small UI + hook round (grep: zero today).
3. **The decoder exotic tail** — JTAG, PS/2, DMX512, NEC-IR. The framework
   is warm and wave 2 proved the pattern, but the headline targets shipped;
   this is appetite, not gap.
4. **NFC/USB protocol triggers** (S7's remainder) — LA-decoder-adjacent;
   niche without hardware to capture from. Parked-leaning.
5. **Responsive small-window polish** (🟡, the options rows) — cosmetic.

### Tier 2 — parked by ENF's standing directives / hardware (listed for completeness)

- **Transports 2.6 + the STM32H7 firmware** — THE boundary: the whole
  workbench (scope, LA, generators, every analyzer) rides demo/simulated
  sources until real hardware streams land. Everything above is perfecting
  the software that waits for it.
- Licensing / activation / release hardening (a decision).
- E4/E5 packs (Power, Motor, Education, Audio, FRA growth, impedance) —
  spec'd, parked. D1/D2 sensor/probe profiles — hardware epoch.
- CI on windows-latest + installer/semver; C5 port sniffing (driver-level);
  G14 RF/IQ; L7 streaming deep capture; L8 custom-decoder API (the Python
  SDK grows instead).

---

## 4. Recommended build order

**R185 = DSP filters** (Tier-1 item 1 — the last headline software gap;
mirror-first on the array builtins, then the scope presets) → **R186 = mask
actions** (a small closure) → beyond that: the decoder tail by appetite, and
then the product's software side is feature-complete against every scan we
have ever run — the frontier moves to hardware (transports) and decisions
(licensing).

**ENF's call — pick any row, any order; the ledger above is the honest map.**
