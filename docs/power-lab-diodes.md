# Power Lab — diode families (run-3 infrastructure)

Round-30f builds the DIODE INFRASTRUCTURE: the physics and behaviour
shared by ≥95 % of the catalog's diode rows, with no specific part
numbers (the LED run goes into optics next). The census is
`external/chila_db.csv`: `diode.SchLib` 135 rows (schottky 80,
zener 35, bridge 19, fast 14), `led(diode).SchLib` 78,
`protect_tvs_esd_fuse` TVS rows.

## The device (engine)

`StampDiode` linearizes exactly like `StampBjt` — from the previous
solution, as a Norton equivalent (conductance + history current):

* **Forward:** Shockley `I = Is·(e^(Vd/nVt) − 1)`; the linearization
  exponent is capped at **45** (finite exp, conditioned matrix), and
  the cap scales with `n·Vt` so every family's operating point —
  0.3 V schottky to 2.1 V LED — is reachable by the sub-step walk.
  `nVt = n·kT/q` uses the part's live temperature (the BJT's law).
* **Reverse:** leakage ≈ −Is; **beyond the breakdown knee** a
  piecewise-linear clamp region (slope `1/Rdyn`) is the zener/tvs IV
  — the clamp voltage IS their rating.
* **Bulk Rs** stamps as a real series `ElR` behind an internal node
  (the contact's precedent): the junction law stays pure.
* **Depletion capacitance:** `Cj = Cj0/(1+|Vd|/Vj)^m`, backward-Euler
  companion on the terminal-voltage history (committed with the L's).
  Diffusion capacitance of a strongly conducting junction:
  documented-deferred (with the LED optics of run-4).
* **Emission (LED):** `DiodeLight = clamp(If / IfRating, 0..1)`,
  written live every stamp; 0 when reverse or burned.
* The junction joins the **island graph** like any two-pin element
  (the BJT skips it because its pins are label-wired by the pin law).

## Burn laws (`DetectBurns`)

1. **Reverse overvoltage** — `Vd < −Vr` on a NON-clamp family
   (std/signal/schottky/led/bridge) punctures instantly. Zener/tvs
   are `clamp` kind: breakdown is their function, so they die of
   **heat** instead.
2. **Fuse-style power** on `|If·Vd|` vs `DiodePowerW` (0 = never
   chosen = never burns): 20 ms EMA average held over the rating for
   10 ms, or `1000×` in one instant (the R law's semantics).
3. **Gross overcurrent:** `|If| > 50×IfRating` in one instant.

## Readbacks

`ComponentVoltageV` = pins[0] − pins[1] (A−K; bridge P−N) through
the generic path; `ComponentCurrentA` returns the junction's stamped
current entering pin 1 (a bridge sums its four at the + pin by KCL).

## Families (`ApplyDiodeDefaults`, class values not part numbers)

| Part | Kind | Is / n | Vf @10 mA | Reverse rating | If / P | Cj0 |
|---|---|---|---|---|---|---|
| `diode` | std | 1e-12 / 1 | ≈0.60 V | 600 V (burn) | 1 A / 1.5 W | 25 pF |
| `d-signal` | signal | 1e-14 / 1 | ≈0.72 V | 100 V (burn) | 0.2 A / 0.5 W | 4 pF |
| `d-schottky` | schottky | 1e-7 / 1 | ≈0.30 V | 40 V (burn) | 0.3 A / 1 W | 50 pF |
| `d-zener` | zener | 1e-12 / 1 | ≈0.60 V | **5.1 V knee, clamp** | 0.05 A / 0.5 W | 50 pF |
| `d-tvs` | tvs | 1e-12 / 1 | ≈0.60 V | **5.0 V knee, ≈1 Ω** | 0.1 A / 5 W | 100 pF |
| `d-led` | led | 1e-19 / 2 | ≈1.90 V | 5 V (burn) | 0.02 A / 0.1 W | 30 pF |
| `d-bridge` | bridge | ×4 std | ≈0.65 V | 600 V (burn) | 1 A / 1.5 W each | 25 pF each |

Pins: `[A, K]` for junctions; the bridge is `[P, N, AC1, AC2]` and
stamps four junctions (`AC1/AC2 → P`, `N → AC1/AC2`). Netlist: the
two-pin template `D{ref} A K {value}`; the bridge's first junction
rides `{n3} → {n1}` and NetlistBuilder appends the other three
(`D…b/c/d`, unique ref suffixes). `ComponentCurrentA` on a bridge
reads the + pin's KCL sum (negative while it supplies the load).

## Symbols

Standard triangle+bar; the zener's bent cathode, the TVS's
double-hooked cathode, the schottky's S-serif, the LED's two emission
arrows, and the bridge's diamond with four drawn junctions.

## Tests (`DiodeFamiliesBehave`)

Forward drop ≈0.65 V (9.3 mA load) · reverse isolation < 1 µA ·
zener clamp −5.1 V feeding 6.9 mA without burning · LED lit at
24 mA (`DiodeLight > 0.5`) · 60 V reverse punctures the 40 V
schottky · the bridge feeds its load through two parallel junctions
· family parameters land per family.

## Documented-deferred (run-4 / later)

* **LED optics** (spectra, brightness curve, colour families, RGB /
  bicolor packages) — the emission hook is in place.
* Diffusion capacitance of a forward-biased junction.
* Surge-current ratings (Ifsm half-sine) — the power law covers the
  thermal side; the sub-cycle surge envelope is not modelled.
* Tunnel / varactor / photodiode rows (2 + 1 + 0 rows in the
  census) and MOV/ESD arrays — < 5 % of the diode rows.
