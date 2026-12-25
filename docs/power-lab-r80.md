# Power Lab — Round 80: linear-regulator starve-out — the Newton ceiling-crawl root cause

Branch: arena/f63e114d-projech-ocsfft
Scope: one root cause for the post-R79 owner-run RG regressions
(LM7805 / LM317 / LM337 / AMS1117Class-0/1 fixtures all read vout in
the milli-volt band despite a stiff input rail), found and verified
by replay of the StampReg Norton math against the owner-run dump.

## The two defects

**1. The current-ceiling companion carried the gOut = 1/Rout slope.**
`if (iAtPrev > ilim) { iHist = ilim + gOut * voutPrev; }` —
iAtPrev is ~555 A at the 7805's 9 mΩ Thevenin, so this branch engaged
at EVERY sub-step from v=0, and its map contraction a = gOut/(gOut+1/Rload) ≈ 0.9996 made Newton crawl at ≈ 2 mV per pass. A replay of the stamp at ~30 solves reproduces the owner's failed dumps to three decimals for RG-A/RG-B/RG-E/RG-J-class:

| fixture              | predicted | owner dump |
|----------------------|-----------|------------|
| RG-A 7805 12V/24Ω | 0.0617    | 0.0595     |
| RG-B 7805  6V/24Ω | 0.231     | 0.2227     |
| RG-E 7805 20V/4.7Ω| 0.060     | 0.0778     |
| RG-J AMS1117 5.6V/10Ω | 0.64   | 0.565      |

The companion now carries a near-flat ~1 mS slope (a current ceiling is
an ideal source, not a conductance), so Newton lands on the fold
manifold in one jump; the branch is re-decided on the next pass, which
is exactly how the exponential diode companion behaves. RG-C's
"green" was the same mechanism, not a working regulation.

**2. The linear classes hard-coded `rGnd = 0` (vertex 0), which is not
SPICE node 0.** This engine builds its datum PER ISLAND (round-12/67
law) and vertex 0 is an arbitrary sheet cell — for the
label-wired fixtures it is the source's INP pin (vin = 12.003 V), so
`gndV` read 12.003 V instead of 0: targets computed off-by-12 V,
`vinG ≈ 0` killed the Iq frame and absolute-max checks, and the
reversed-rail test (RG-H2) pulled OUT straight onto the −12 rail with
≈0 V drop instead of sitting behind the body diode (≈ −10.6 V, inside
the expected window). Linear classes now anchor rGnd to the part's own
reference pin (ADJ), which both the fixed parts (ADJ tied to the rail
ground) and the adjustable parts (VREF divider node) satisfy as their
own reference.

Also: the foldback `t` is now clamped at −1 so the current limit can
never blow up unbounded for negative vd (defensive, both signs of the
slope axis).

## What green tests meant

- RG-F (45 V burn) passed because vout never left 0 V — differential
  45 V > 37 V puncture. With regulation working, the puncture law
  still asserts (45 V in is past the 35 V abs-max differential).
- RG-N/P-type catalog rows were never simulation-dependent.

## Verification

No dotnet in the sandbox; the owner's Windows build + self-test is
the gate. Expected: RG-A/B/D/E/H1/H2/I/J/K/L/M/O and the thermal
cycle all regulate; SW classes untouched (their PWM path never used
this companion); the R77/R79 optocoupler paths unchanged.

Known and untouched: the isolated flyback (class 9), isolated
DC-DC (class 8), inverting pump (class 4) and shunt (class 7)
manifolds already used small-g companions (≤ 2 S, one sub-step to
the manifold); the PWM buck's current-limit is a switched peak-hold
law, not a Norton ceiling.
