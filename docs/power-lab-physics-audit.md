# Power Lab physics audit — round-29 (the 0→100 review)

Scope: every component implemented so far — **resistor, capacitor,
inductor, wire, sources, ground** (plus probes/BJT as context). The
owner's brief: walk each model from 0 to 100, close its gaps, and
push physical accuracy past the 95 % floor — "more where possible,
never less."

Method: model-by-model comparison against real device physics, with
every claim checked against the code that actually stamps the matrix
(`PowerLabSimulationEngine.cs`) and the state commit that follows it.

---

## 1. Gaps found & closed in this audit

| # | Gap | Why it mattered | Fix |
|---|---|---|---|
| 1 | **Resistor TCR missing** — the value never changed with body heat (cap tempco and coil DCR tempco existed; R had none) | A film resistor drifts +1 % over 100 K; heating circuits without it makes every hot-value readout a lie | `SchematicComponent.ResTcrPpm` (default **100 ppm/°C**, ref **25 °C**) scaled through ONE shared helper `ResEffectiveOhm` — used by the **stamp** and the **state commit** (IPrev + P = V²/R), so matrix and thermals cannot drift apart. At the 25 °C power-up state the factor is exactly 1: no steady-state bar moves. |
| 2 | **Inductor DCR tempco absent from the solve** — the thermal path and readback already applied `(T−25)·3900 ppm`, but `LCompanion` (the matrix) used the COLD DCR | Copper's +39 % DCR rise at 100 °C never reached the solution: a hot coil kept solving like a cold one | `LCompanion` now applies the identical law where the matrix is built. Same reference (25 °C), same field (`IndTempcoPpm`), one behavior everywhere. |
| 3 | **Wire had no parasitics** (the round-21 pending RLC cluster) | A wire was an ideal short at every frequency — no HF roll-off, no resonance, no honest EMI path | Per `WireSub`: series **L = 1 nH/mm** (loop inductance) and shunt **C = 0.1 pF/mm** (to surroundings), constants in `PowerLabWirePhysics`, stamped as the same backward-Euler companions the resistor's series-L / body-C use, history refreshed in `AdvanceThermal`. **DC-invisible by construction** (L/h → 0, C/h → 0 at lab steps) — the meter bars' parity (`IdealMetersReadTheCircuit`) cannot move. |

New self-test: `PowerLabSelfTest.TemperatureCoefficientsReachTheSolve()`
— (1) cold 10k/10k divider holds its nominal 5 V (wire RLC proves
DC-invisible), the same arm at 125 °C moves to 5.0249 V (TCR in the
solve); (2) cold coil solves 0.5 A, the same coil at 100 °C solves
~0.436 A (DCR tempco in the solve).

---

## 2. What each component already models (verified, unchanged)

| Component | Modeled today | Since |
|---|---|---|
| **Resistor** | Ohm's law; **model-driven** series L (1 nH/mm THT pitch, 0.5 nH chip) + body C (0.15–0.7 pF by package); Johnson–Nyquist noise (hot body hisses louder); burn law = 20 ms/5 ms waveform-aware average + 10 ms hold + 1000× arc class; body heat Rth 60 °C/W, τ 8 s, memory (Pause keeps / Stop resets); tolerance-derated rating; power derating tables; **+ TCR (round-29)** | r21–23, **r29** |
| **Capacitor** | Charge state (backward-Euler, honors charge/discharge); **ESR** (ohmic heat), **ESL** (self-resonance — above SRF it turns inductive), **leakage** (humidity-scaled), **tempco** (150 ppm/°C default), **tanδ** dielectric loss as heat; dielectric **puncture → honest few-ohm short** at `RatedVoltageV`; burn → open; repair contract | r24–26 |
| **Inductor** | DCR in series; **soft saturation** `L/(1+(I/Isat)²)` with floor; **winding CpF → SRF** (above it the coil behaves capacitive); DCR copper tempco (thermal + **now the solve**, r29); enamel burn over `IndMaxTempC`; 38-family model shelf (DCR/Isat/Irated/MaxT/CpF per model, graphics-matched) | r25–28, **r29** |
| **Wire** | Copper resistivity with **temperature + humidity** (19.77 mΩ/10 mm @ 25 °C, 10 mil); melt law (τ 30 s, `MeltStress`, spike-absorbing hold); broken = physical open drawn on the sheet; **+ series L / shunt C (round-29)** | r9–21, **r29** |
| **Sources (V/I)** | Series output R (pos/neg), differential output C, white noise, output tempco, DC ripple (+ Hz), terminal leakage, **current-limit CC clamp** (row replacement, bench-supply style), variable/sweep sources, sine waveforms | r14–17 |
| **Ground** | Ideal 0 V datum with **gnd-wins** node merge (SPICE convention — a bond impedance would be project-specific and unmeasurable here) | r9+ |
| **Probes (CH1–3)** | Physical 1 MΩ // 10 pF load per channel, differential tip-minus-clip readback, lead-wire ElR to the net | r28 |

---

## 3. Honestly deferred (with the reason, not silently skipped)

| Item | Why not now |
|---|---|
| Inductor **core loss** (eddy/hysteresis) | A correct model is frequency-domain; a naive parallel resistor across L draws DC current and would corrupt every steady-state bar. Needs a flux-derivative branch — next inductor round. |
| Capacitor **DC-bias derating** (X5R loses ~50 % at rated V) | Needs per-dielectric k tables tied to `CapType`; inventing a universal curve would be less honest than none. |
| Dielectric **absorption** (soakage) | Second-order RC memory — real but small next to ESR/ESL/leak, which are already in. |
| Wire **loop geometry** (return-path inductance) | The scalar 1 nH/mm is a documented ballpark for a bench loop; a field-solved inductance needs the whole layout. |
| Ground **bond impedance** | Ideal ground is the SPICE standard; the datum law (`gnd-wins`) is what every meter bar depends on. |

---

## 4. Gate

His Windows run is the authority: the suite grows by one case
(`TemperatureCoefficientsReachTheSolve`) and every pre-existing bar
must stay green — the TCR factor is exactly 1 at the 25 °C reference
and the wire RLC collapses to the old pure-R stamp at DC, so the
steady-state contract is preserved **by construction**, not by
loosened tolerances.
