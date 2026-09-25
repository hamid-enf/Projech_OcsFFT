# ENF OcsFFT — The State Scan R187 (every claim re-verified against the code)

**Round R187 — 2026-09-25.** ENF confirmed **2159/0** (R186, commit `6ed8523`):
the R184 scan's Tier-1 queue is closed 2/2 on the headline rows (DSP filters,
mask actions). Per the accepted recommendation, a fresh scan before the next
commitment — and the precedent paid AGAIN: this scan's staleness catch is the
project's own **README.md** (§2 below).

**Method:** every claim below was verified in code THIS round (file paths
given), never from memory or roadmap claims. Baseline: `6ed8523`,
static_checks 51/51, struct_scan 221, self-test 2159/0 (ENF's machine),
workbench catalogue 22 (enumerated in `Core/Workbench.cs` + pinned by
`SelfTest.CheckEqual(22, WorkbenchInstruments.All.Length, ...)`).

---

## 1. The delivery ledger — three rounds since the R184 scan

| Round | What closed | Evidence in code |
|-------|-------------|------------------|
| R185 | The DSP filters wired: the formula language (`lp/hp/movavg/bandpass/envmax/envmin`, nesting, synthetic `__fN` channels) + the MATH-panel preset row | `Signals/MathEngine.cs` (ExpandFilterCalls, EnvelopeMax/Min), `Views/OscilloscopeWindow.xaml` (Filter row) |
| R185a | Catch #30: a raw BACKSPACE byte in the callPattern regex literal — the expansion silently never matched; fixed + guarded by static check #51 (no control bytes in sources) | `Signals/MathEngine.cs:312-321`, `tools/static_checks.py` (check_no_control_chars_in_sources) |
| R186 | The mask actions: on FAIL — stop run / save capture (auto .enfcap in `%APPDATA%\ENF\OcsFFT\mask-fails`) / log event; edge-triggered episodes; CSV-exportable archive | `Signals/MaskActions.cs`, `Core/AppPaths.cs` (MaskFailDir), mask panel in `OscilloscopeWindow.xaml` |

Check arithmetic: 2137 (R183b) + 10 (FilterFormulaTests) + 12 (MaskActionTests)
= **2159** — matches ENF's machine exactly.

---

## 2. The staleness record — the README is the rot this time

The R184 scan caught three stale table rows in the research docs. R187's scan
found the rot in the front door: **`README.md`'s Status table** still says —

- Phase 2 (SciChart deep-dive + competitor research): "**⬜ next**" — delivered
  years-of-rounds ago (SciChart v8 integrated; five competitor scans live in
  `docs/research/`).
- Phases 3–7: "**⬜ planned**" — while stages 3.7–3.9 · 4.3 · 5.2–5.5 are
  delivered (`BuildInfo.Stage`) and the workbench carries **22 instruments**
  (`Core/Workbench.cs`).
- `tests/run-tests.bat` → "core test suite (**~60 checks**)" — the suite this
  harness runs is the app's own self-test plus the licensing/transport
  integration tests: **2159 core checks** at R186, not ~60.
- The tagline names the five original modules; seventeen more shipped since.

**Fixed this round** (same-round fix, the R184 precedent): the Status table,
the build/test line and the tagline now state the delivered reality; the
phase-1 hardware-acceptance caveat and the private-repo note are kept
verbatim. Class of error, third occurrence (L5-at-birth, R184's rows, now the
README): tables rot faster than code — and nobody scans the front door.

---

## 3. The honest open remainder (ranked, grep-verified THIS round)

### What is left of the software, by appetite

1. **The decoder exotic tail — JTAG, PS/2, DMX512, NEC-IR.** Grep across
   `src/`: **zero hits** — still absent. The framework is warm and the pattern
   is proven eleven times over (`Signals/Decoders/`: Uart, I²c, SPI, Modbus,
   LIN, 1-Wire, ParallelBus, CAN, I²S, Manchester, SMBus = **11 families**,
   files verified). This is appetite, not gap: no competitor scan row ranks
   these above "nice to have".
2. **Responsive small-window polish** (the options rows) — cosmetic, parked
   by every scan since R176.
3. **NFC/USB protocol triggers** (S7's remainder) — the scope's trigger
   families number **12** in the UI (Edge → Video, `TrigTypeCombo`
   enumerated); no protocol-trigger entries exist. LA-decoder-adjacent;
   niche without hardware to capture from. Parked-leaning.

### The decision

- **Licensing / activation / release hardening.** `OcsFFT.Licensing` exists
  and is wired (licence-key sync guarded by static_checks); the open part is
  the MODEL decision (offline signed file / online / hybrid, machine binding,
  grace, trials) + installer + CI + semver. ENF's call, always was.

### The hardware epoch (the strategic frontier)

- **Transports 2.6 — THE boundary.** `OcsFFT.Transport` today: Serial +
  Loopback (the test wire). The whole workbench — scope, LA, generators,
  every analyzer — rides demo/simulated sources (`SimulationBackend`,
  `FileBackend`, the PAL demo source, the PRBS demo) until the STM32H7
  streaming + real AFE land. Everything software-side since R112 has been
  perfecting the software that waits for this.

**The honest headline: the software side is feature-complete against every
scan we have ever run.** What remains is appetite, a decision, and hardware.

---

## 4. The debt ledger (small, honest, none blocking)

- The filter preset composes `CH1` into the formula (the tooltip says so;
  the box is editable — the honest cheap form).
- The mask panel (segments, enable) never persisted in sessions; the R186
  action checkboxes follow the panel (documented in 3.283 — panel-consistent,
  no gold-plating).
- The mask event log is in-memory by design (CSV export on demand); the
  auto-saved .enfcap captures are the durable record.
- The mirrors (`mirror_r1xx.py`) live outside the repo (sandbox convention);
  the goldens they pinned are in the shipped tests.

---

## 5. Recommended build order — ENF's call

The queue is no longer forced by gaps; it is a choice between:

- **(a) Appetite:** the decoder exotic tail — small, familiar rounds
  (JTAG/PS-2/DMX512/NEC-IR, the ×11-proven pattern).
- **(b) The decision epoch:** licensing model + release hardening
  (installer, CI, semver) — makes the software SHIPPABLE as-is.
- **(c) The hardware epoch:** transports 2.6 spec + STM32H7 firmware
  skeleton — the strategic frontier; a different kind of round.

The scan recommends **(b)** if the goal is a product others can install, or
**(c)** if the goal is real signals on the bench — and (a) only as a palate
cleanser between epochs. Whatever ENF picks, the ledger above is the honest
map as of `6ed8523`.
