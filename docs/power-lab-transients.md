# Power Lab — Transients, spikes and the burn laws (round-28)

Owner brief (round-28): «اسپایک‌ها و نویزهای فرکانس پایین و بالا …
باید تشخیص داده بشن» — every part has an instantaneous threshold,
but a rating burns only on SUSTAINED stress. Spikes, numerical
glitches («جمع و ضرب ایدئال»), HF noise samples and brief LF
excursions must never cook a healthy part; a genuine continuous
excess must. This document is the contract for the resistor, the
capacitor, the inductor, the wire — and every future part.

## The law (>= 95 % real, never less)

**Resistor (`DetectBurns`, round-28):**

| Stage | Rule |
|---|---|
| Average | `p_avg += (p_inst − p_avg) · min(1, h/τ)` — **τ = 20 ms** while the terminal voltage has flipped sign recently (alternating waveform: a sine's crest is 2× its mean, the body feels the mean), **τ = 5 ms** on steady DC (short enough that the marginal DC burn fixtures still burn inside their `Step` windows) |
| Hold | the average must stay **over the rating for 10 ms** (`HoldS`) — one sub-step of glitch, one crest train shorter than the hold, resets it to zero |
| Instant | `p_inst > rating × 1000` in ONE instant = arcing-class catastrophe — burns immediately, no hold |
| Limit | `rating × (1 − tolerance/100)` — unchanged |

Why this separates the cases he listed:

* **HF noise / one-sub-step spike** — the average moves by
  `(spike − avg)·h/τ` and the hold needs 10 ms of simulated time:
  a glitch in one sub-step dies instantly.
* **LF noise** — a slow wander that keeps the average over the
  rating for 10 ms IS sustained stress (a real part cooks on it
  too); a wander that dips resets the hold.
* **AC sine** — judged on its TRUE average: 10 V / 1 kHz into
  1 kΩ (0.05 W average, 0.1 W crests) runs forever against a ¼ W
  part; a sine whose average genuinely exceeds the rating burns —
  physically correct.

**Capacitor** — dielectric puncture `|v| > RatedVoltageV` stays
**instantaneous**: the breakdown of a field stress is genuinely an
instantaneous threshold (his «آستانه لحظه‌ای»), duration is not
part of that physics. Thermal failure (`CapMaxTempC`) is already
integrated (τ = 8 s body) and therefore spike-blind.

**Inductor** — burn is the **thermal law** (`i²·DCR(T)` into the
τ = 8 s body against `IndMaxTempC`): an inherent seconds-scale
integrator, so current spikes are absorbed exactly as a real
winding absorbs them. Saturation (`L_eff`) is instantaneous
because core physics is.

**Wire (`PowerLabWirePhysics.ThermalStep`)** — the melt stress is
`target = (i/rating)²` moving with **τ = 30 s**: the i²t law
itself. A current spike contributes `(i/rating)²·h/30` — a 30×
spike for 10 ms adds 0.3 of the 1.0 melt threshold and heals; a
sustained 3× melts inside one time constant (the round-6 contract).
Round-26's Thevenin step-sizing keeps the sub-step honest when
τ_RC ≪ h (the LC inrush case that used to over-integrate).

**BJT (`Q` loop)** — still instantaneous `Vce·Ic` this round: a
DC-dominated part whose fixtures pin the exact law; documented
here so the divergence is deliberate, not accidental.

## Noise model (where LF and HF come from)

* `SourceRipple` — deterministic LF (its set frequency, the bench
  ripple);
* `SourceNoise` — white per-sub-step draw (HF by construction);
* Johnson–Nyquist on every resistor — thermal HF;
* temperature drift (`SourceTempcoPpm`, copper tempco) — the slow
  wander.

The burn laws above are the DETECTOR for all of them: the average
stage filters HF, the hold stage meters duration, the alternating
flag tells a waveform from a level.

## Tests

`PowerLabSelfTest.SpikesDoNotBurnButSustainedDoes()`:

1. 10 V / 1 kΩ / ¼ W healthy, one sub-step at 400 V (640× rating,
   under the 1000× arc class) → **survives**;
2. the same part held at 40 V (6.4×) → **burns** (the rating law);
3. 10 V / 1 kHz sine into 1 kΩ (0.05 W average) → **crest-proof**;
4. a 30× wire current spike for 10 ms → **no melt** (the sustained
   3× melt stays `WirePhysicsHoldsTheContract`'s contract).

## The wire is an RLC line (round-29)

The round-21 pending cluster is closed: every wire sub-edge now
carries **series L ≈ 1 nH/mm** (loop inductance) and **shunt
C ≈ 0.1 pF/mm** (to its surroundings), stamped as backward-Euler
companions — the same shape as the resistor's series L / body C:

* **DC:** L/h → 0 and C/h → 0 at lab steps, so the pure-R stamp is
  recovered exactly — `IdealMetersReadTheCircuit` and every
  steady-state bar are untouched **by construction**;
* **HF:** the wire stops being an ideal short — edges get their
  finite rise time, and a fast current step develops the real
  inductive kick the burn detectors already know how to classify;
* history: `WireSub.IPrev` refreshes every sub-step in
  `AdvanceThermal`, mirroring the resistor's companion law.

Constants live in `PowerLabWirePhysics.InductanceHPerMm` /
`.CapacitanceFPerMm` — one place to tune when a real geometry
measurements disagree.
