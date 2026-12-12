# Physics Completeness — the "99.99 % real" doctrine

**Status:** binding, 2026-12-06.
**Owner order:** *"می‌خوام ادعا کنم این آزمایشگاه معادل عملی ۹۹٫۹۹٪ واقعیته. پس نباید کمکاری بشه.
هر چیزی که در واقعیت بی‌تأثیر هم باشه باید لحاظ بشه، به‌صورت آپشنال پیش‌فعال."*

This document turns that order into something a compiler can enforce and a user can
audit. It exists because a claim of realism that nobody can check is the exact failure
this project has already suffered nine times: a class named after physics it does not
implement.

---

## 1. What "99.99 % real" can honestly mean

It cannot mean *every* phenomenon in the universe at 0.01 % error. It means something
narrower, and stronger, which is how we will word the product claim:

> **Every physical phenomenon that measurably affects a circuit of this class is
> modelled, and its contribution to the answer is reported.**
> **Nothing that matters is omitted. Nothing that is omitted is hidden.**

Two rules make that checkable.

### Rule 1 — the worst-phenomenon rule

The realism of a simulation is the realism of its *least accurate material phenomenon*,
not the average of its parts. A perfect MOSFET in a capacitor whose DC-bias capacitance
is off by 30 % gives a wrong answer, and the MOSFET's quality does not rescue it.

So accuracy is never quoted as one number for the whole laboratory. It is quoted for a
**phenomenon within a stated operating window**, and the simulation's error is the
maximum over the phenomena that actually contribute in that window.

### Rule 2 — the scope must be stated with the claim

"99.99 %" is meaningless without saying *of what, over what range*. Every model carries
a `ValidityRange` (handbook §2.3) and the claim is only evaluated inside it. Outside it,
the laboratory refuses or warns — it never extrapolates in silence (handbook §28).

---

## 2. Why per-phenomenon numbers, not one number

Take an ordinary, boring circuit: a 1 kΩ metal-film resistor and a 100 nF X7R ceramic
capacitor, on a breadboard, 100 mm leads, 5 V supply, 25 °C. This is the *simplest*
thing the laboratory will ever simulate. Compute what each real phenomenon does to the
answer:

| Phenomenon | Typical magnitude | Contribution at 1 kHz | Contribution at 10 MHz |
|---|---|---|---|
| R tolerance ±1 % | ±10 Ω | **1.0 %** | 1.0 % |
| R TCR 25 ppm/°C, ΔT 30 °C | 750 ppm | 0.075 % | 0.075 % |
| C tolerance ±10 % | ±10 nF | **10 %** | 10 % |
| C DC bias (X7R, 5 V) | −30 % of C | **−30 %** | −30 % |
| C ESR 5 mΩ | 5 mΩ | 0.0003 % | 0.003 % |
| C ESL 2 nH | 2 nH | 0.0000008 % | **79 %** |
| C dielectric absorption 2 % | 2 % | **2 %** (after a step) | < 0.01 % |
| C leakage 10 GΩ | 10 GΩ | 0.00001 % | 0.00001 % |
| Breadboard contact 20 mΩ | 20 mΩ | 0.002 % | 0.002 % |
| Wire inductance 100 nH | 100 nH | 0.00006 % | **0.63 %** |
| Resistor Johnson noise | 4.07 nV/√Hz | irrelevant on 5 V | irrelevant on 5 V |

Arithmetic for the two that surprise people:

- Capacitor self-resonance, from ESL 2 nH and C 100 nF:
  `f = 1/(2π√(LC)) = 1/(2π√(2e-9 · 100e-9)) = 11.25 MHz`. At 10 MHz the impedance is
  still capacitive (`1/(2π·1e7·100e-9) = 0.159 Ω`) but the ESL impedance is
  `2π·1e7·2e-9 = 0.126 Ω` — **79 % of the total**. A model with an ideal capacitor is
  wrong by four-fifths of the answer at 10 MHz and exact at 1 kHz.
- The same ESL at 1 kHz is `2π·1e3·2e-9 = 1.26e-5 Ω` against 1591 Ω: a part in 10⁸.
  Modelling it there is *free and correct*; omitting it there is also invisible. The
  right answer is to model it everywhere and **report** that it did not matter.

**The lesson that fixes the design:** the significance of a phenomenon is not a property
of the phenomenon. It is a property of the phenomenon *at this operating point*. A
static "which effects do we include?" checklist is therefore always wrong — it is either
too coarse (omits ESL, wrong at 10 MHz) or too heavy (models ESL and does not say it was
irrelevant, so the user cannot tell signal from noise). Which leads to Rule 3.

### Rule 3 — model everything, then report what dominated

Every phenomenon in the register (§5) is **modelled by default**. After each run the
kernel computes, per phenomenon, its contribution to the measured answer, and publishes
a **dominance report**:

```
Run: RC divider, 1 kHz, 25 C
  C DC bias (X7R, 5 V)     -30.1 %   <<< DOMINANT
  C tolerance              ±10.0 %   (uncertainty, not error)
  dielectric absorption      2.0 %
  R tolerance               ±1.0 %
  R TCR                      0.075 %
  ESL 2 nH                   0.0000008 %
  ...
  omitted: none
```

This is better than a per-run "omission ledger", because there is nothing to omit. It is
also the only form in which "optional pre-enabled" is honest: the user sees the
phenomenon is on, and sees it did not matter, instead of guessing.

The dominance report is cheap for the vast majority of phenomena (analytic sensitivity
for tolerances, one extra Newton solve for nonlinear bias effects) and is produced at a
coarse level on every run, with a full sweep available on demand.

---

## 3. The three default tiers

The order said "optional, pre-enabled". That is a real requirement with a real
consequence, so it is defined precisely:

| Tier | Meaning | Default |
|---|---|---|
| **Always on** | Phenomenon that is part of the device's physical identity. Cannot be switched off without the model becoming a different, unphysical device. | on, no toggle |
| **Pre-enabled** | Phenomenon that is real but whose significance depends on the operating point. Shipped **on**; can be switched off to show the idealised answer, and the run header records that it was off. | **on** |
| **Opt-in** | Phenomenon whose cost is heavy and whose relevance is narrow (multi-physics coupling, Monte Carlo, aging over decades). Shipped off, one click away, never silently applied. | off |

Nothing is in tier "Always on" unless the physics demands it. Nothing real is in tier
"Opt-in" merely because it is expensive — cost is not a licence to omit. If it is too
expensive, it goes pre-enabled with a cheaper approximation and the approximation is
named in the dominance report.

---

## 4. What the dominance report cannot do — the honesty clause

A dominance report that is computed by the same code that computes the answer cannot
prove that code correct. It shows *internal consistency*, not truth. So:

- a model is **Validated** only against an external reference (datasheet figure,
  manufacturer model, or measurement) — handbook §22.2;
- a dominance report on an unvalidated model says so at the top: `model quality:
  ESTIMATED — dominance report is indicative only`;
- the word "99.99 %" may appear **only** next to a validated model inside its stated
  validity range, never as a general property of the laboratory.

This is the clause that keeps the claim from becoming a lie, and it is enforced by the
computed quality tier (architecture Law 3).

---

## 5. The completeness register

The living list of every phenomenon the laboratory must cover, by family. Each entry
carries an id so tests, the dominance report and the gap register can refer to it
unambiguously. A phenomenon is `MODELLED` only when a self-test proves it — a comment
does not count.

### Passive

| Id | Phenomenon | Tier | Status |
|---|---|---|---|
| P-R-01 | nominal value, tolerance | always | planned |
| P-R-02 | TCR, self-heating ΔR | pre-enabled | planned |
| P-R-03 | voltage coefficient | pre-enabled | planned |
| P-R-04 | ESL / parasitic C | pre-enabled | planned |
| P-R-05 | Johnson noise | pre-enabled | planned |
| P-R-06 | excess / flicker noise | pre-enabled | planned |
| P-R-07 | pulse power rating, derating | pre-enabled | planned |
| P-R-08 | aging drift | opt-in | planned |
| P-C-01 | C(V) DC bias, per dielectric class | always | planned |
| P-C-02 | C(T) | pre-enabled | planned |
| P-C-03 | ESR(f,T) | pre-enabled | planned |
| P-C-04 | ESL, self-resonance | pre-enabled | planned |
| P-C-05 | leakage / insulation resistance | pre-enabled | planned |
| P-C-06 | loss tangent / dissipation factor | pre-enabled | planned |
| P-C-07 | dielectric absorption (multi-branch RC) | **always** (memory) | planned |
| P-C-08 | aging, Class 2 ceramics | opt-in | planned |
| P-C-09 | piezoelectric / microphonic | opt-in | planned |
| P-C-10 | ripple current, self-heating | pre-enabled | planned |
| P-L-01 | L(I) saturation, permeability | always | planned |
| P-L-02 | DCR(T), winding loss | pre-enabled | planned |
| P-L-03 | skin / proximity effect | pre-enabled | planned |
| P-L-04 | inter-winding capacitance | pre-enabled | planned |
| P-L-05 | core hysteresis, remanence, minor loops | **always** (memory) | planned |
| P-L-06 | core loss (Steinmetz, waveform-aware) | pre-enabled | planned |
| P-L-07 | eddy current, excess loss | pre-enabled | planned |
| P-L-08 | thermal network, core + winding | pre-enabled | planned |

### Semiconductor

| Id | Phenomenon | Tier | Status |
|---|---|---|---|
| S-D-01 | Shockley I-V, series resistance | always | planned |
| S-D-02 | junction capacitance Cj(V) | pre-enabled | planned |
| S-D-03 | diffusion capacitance, charge storage | **always** (memory) | planned |
| S-D-04 | reverse recovery (Qrr, trr, softness) | **always** (memory) | planned |
| S-D-05 | breakdown, leakage, avalanche | pre-enabled | planned |
| S-D-06 | self-heating, thermal runaway | pre-enabled | planned |
| S-D-07 | shot noise | pre-enabled | planned |
| S-Q-01 | forward/reverse active, saturation | always | planned |
| S-Q-02 | beta(Ic, T), Early effect | always | planned |
| S-Q-03 | junction capacitances | pre-enabled | planned |
| S-Q-04 | transit time, storage, turn-off delay | **always** (memory) | planned |
| S-Q-05 | leakage, breakdown, SOA | pre-enabled | planned |
| S-Q-06 | self-heating, thermal feedback | pre-enabled | planned |
| S-M-01 | Shichman-Hodges transfer/output | always | planned |
| S-M-02 | Vth(T), Rds(on)(T), gate dependence | always | planned |
| S-M-03 | Cgs/Cgd/Cds charge curves, Miller plateau | pre-enabled | planned |
| S-M-04 | body diode, reverse conduction | always | planned |
| S-M-05 | avalanche, gate limits | pre-enabled | planned |
| S-M-06 | package parasitics | pre-enabled | planned |
| S-M-07 | electrothermal network | pre-enabled | planned |

### Board, wiring, environment

| Id | Phenomenon | Tier | Status |
|---|---|---|---|
| B-W-01 | wire R, L, C to ground | pre-enabled | planned |
| B-W-02 | contact resistance, connector loss | pre-enabled | planned |
| B-W-03 | crosstalk, mutual coupling | pre-enabled | planned |
| B-W-04 | ground return, loop area | pre-enabled | planned |
| B-W-05 | transmission line beyond λ/10 | pre-enabled | planned |
| B-B-01 | breadboard contact R, path L/C, f limit | **always** | planned |
| B-B-02 | PCB trace geometry, via, plane | pre-enabled | planned |
| B-P-01 | package pin L, lead R, package C | pre-enabled | planned |
| B-P-02 | package thermal path | pre-enabled | planned |
| B-E-01 | ambient T, airflow, heatsink | pre-enabled | planned |
| B-E-02 | thermal coupling between neighbours | pre-enabled | planned |
| B-E-03 | humidity → leakage (scoped) | opt-in | planned |

### Instruments

| Id | Phenomenon | Tier | Status |
|---|---|---|---|
| I-P-01 | probe R, C, bandwidth loading | **always** | planned |
| I-P-02 | ground lead inductance | pre-enabled | planned |
| I-P-03 | instrument noise floor | pre-enabled | planned |

---

## 6. The gap register

Every physics item that is **not yet modelled**, ranked by the danger it creates. This
is the list an agent works down. It is not a wish list; it is a debt ledger, and a debt
that is not written down is a lie by omission.

| Id | Gap | Why it is dangerous | Blocking |
|---|---|---|---|
| G-01 | No state variable of any kind exists | Every memory phenomenon in the register is unbuildable | Phase 1 |
| G-02 | No C(V) model; every capacitor is ideal | −30 % error on the first realistic ceramic | Phase 2 |
| G-03 | No dielectric absorption | The "can a capacitor remember?" claim is unsupported | Phase 3 |
| G-04 | No hysteresis with state | Handbook §28 red line; the existing `tanh` cannot be reused | Phase 3 |
| G-05 | No thermal network | Self-heating and thermal runaway absent | Phase 3 |
| G-06 | No reverse recovery | Switching results wrong at exactly the frequencies that matter | Phase 2 |
| G-07 | No probe loading | Every measurement is ideal; handbook §16.3 forbids it | Phase 1 |
| G-08 | No package or board parasitics | The 10 MHz answer is 79 % wrong without them | Phase 2 |

---

## 7. Acceptance: when may the 99.99 % claim be shown?

A build may display the claim for a **named circuit family** only when all of these hold.
This is the checklist that converts a slogan into a test:

- [ ] every register item that contributes > 0.01 % in the family's window is `MODELLED`
      and proven by a self-test;
- [ ] the contributing set was found by the dominance report, not by assumption;
- [ ] each model's worst parameter is at least `Datasheet-calibrated`;
- [ ] the family's window is stated and enforced (`ValidityRange`);
- [ ] a validated external reference exists for at least one member of the family, and
      the measured error is printed next to the claim;
- [ ] the gap register has no open `G-` entry with that family as `Blocking`.

Until then the UI says "physics-complete for the modelled phenomena, N gaps open" and
lists them. An honest "not yet" is worth more than a badge that a user will eventually
discover is false — and he is selling this on exactly that trust.


## Nonlinear material integration follow-up

Implementation note: an illustrative reversible nonlinear storage model is now present for C/L, but this does NOT satisfy the full per-phenomenon completeness/validation doctrine above. Hysteresis, measured fits, nonlinear losses, full uncertainty and global dominance coverage remain open. See `NONLINEAR_STORAGE_MATERIALS.md` for exact semantics and unexecuted-test status.
