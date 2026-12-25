# Power Lab — Round 81: the class-1 quiescent-return anchor — RG-D/RG-I

Branch: arena/f63e114d-projech-ocsfft
Scope: one mechanism, proven by replay of the StampReg/CommitReg laws
against the owner's post-R80 section-filtered self-test (768 pass /
22 fail). Minimal fix; no SW-family behavior touched.

## The failing pair

- RG-D: LM317, 15 V in, 240 Ω / 1.5 kΩ divider, 100 Ω load —
  expected Vload 8.8…9.5 V, owner read **13.057 V** (dropout
  ceiling), i.e. the pass device railed, not regulated.
- RG-I: LM337, the mirror fixture (−12 V in, same divider, 47 Ω
  load) — expected −8.8…−9.5 V, same saturation signature.

Both are class 1 (floating-reference) parts with the divider wired —
the only adjustable class in the linear suite. Every class-0 fixture
(lm7805/lm7806/lm7905, ADJ hard-tied to the rail ground) kept its
R80 green, which localised the defect to what is different about
class 1: the ADJ pin is NOT the ground — it is the VREF node.

## Root cause (R80's ground anchor, applied to a pin that is not a ground)

R80 (`64c57a7`) re-anchored the linear classes' `rGnd` from the
arbitrary vertex 0 onto the part's own reference pin
(`int rGnd = rAdj` for classes 0/1, PowerLabSimulationEngine, the
`ElReg` wiring block; comment: "the ADJ pin IS the part's reference
node … adjustable parts ride as VREF"). For class 0 that is exactly
right — the fixtures and examples hard-tie the fixed part's ADJ pin
to the rail ground. For class 1 it breaks one law:

**StampReg's quiescent-path stamp,**

```
if (c.RegIqA > 0.0 && r.Gnd != r.In) {
    double gq = c.RegIqA / Math.Max(Math.Abs(vinG), 0.5);
    StampG(a, r.In, r.Gnd, gq);   // R80: In -> ADJ on class 1
}
```

injects `RegIqA` (5 mA for the lm317/lm337 catalog rows) from the
input straight into the **ADJ divider node**. The divider then sees:

```
vadj = (vout/R1 + Iq) / (1/R1 + 1/R2)   (R1=240, R2=1500)
     ≈ 0.862*vout + 1.03 V              (Iq = 5e-3 A)
```

so `vtarget = vadj + 1.25 ≈ 0.862*vout + 2.28` is above the
dropout ceiling `vceil = vin − (1.9 + 0.35·Iout) ≈ 13.05` for any
vout above ~12.6 V. Once the clamp binds, the Norton simply pins the
output to the ceiling — regulation never engages. Checks:

- R80 as committed (replay of the stamp sequence, 30 sub-steps of
  `Step(0.01)`, decisions from the previous solve): **vout = 13.094 V**
  (owner: 13.057 V; delta ≈ 0.04 V — MNA branch vs pinned-rail
  simplification in the replay), vadj 12.33 V, output railed at
  `vceil = 15 − 1.9 − 0.35·Iout`.
- The mechanism is frame-agnostic — the neg path only mirrors Volts()
  values, never vertices — so the LM337 fixture saturates the same
  way in the mirrored frame (RG-I).
- The pre-R80 anchor (vertex 0) masked this by accident: vertex 0 was
  electrically inert there, which is why R79 ran 789/0.

The quiescent law itself was always intended as "ground-return draw
from IN". The LM317/LM337 have **no ground pin** — their quiescent
current joins the output path (like every 3-terminal floating
reference) — the ADJ pin sources only Iadj (50 µA, already modelled
separately, `OUT->ADJ`, capped at 10 mS).

## The fix (two hunks, one law)

`StampReg` — class 1 stamps its quiescent path `In -> Out` (it joins
the output current, exactly like the pass device and unlike an
ideal-source IN->OUT conductance — no double count, the Norton on OUT
is untouched):

```
if (c.RegIqA > 0.0) {
    double gq = c.RegIqA / Math.Max(Math.Abs(vinG), 0.5);
    if (c.RegTopologyClass == 1)
        StampG(a, r.In, r.Out, gq);          // no ground pin (round-81)
    else if (r.Gnd != r.In)
        StampG(a, r.In, r.Gnd, gq);          // classes with a true ground pin
}
```

`StampRegOff` (tripped / deep-reverse pass-off path) gets the identical
treatment at its 0.1× quiescent magnitude, so an over-stressed class-1
part leaks down the same path it used live.

Post-fix replay: **vout = 9.132 V, vadj = 7.883 V** (band 8.8…9.5), and
the mirrored fixture follows by the same frame math.

## What this does NOT touch

- SW family (class 2 buck / class 3 boost PWM): untouched — the PWM
  path never used this companion (as R80 documented) and no SW
  behavior change is made without proof. The owner's SW fails
  (including SW-M / SW-O, the 2 extra vs the 20-run) remain open
  and are NOT claimed fixed by this round.
- RG-R / RG-S (UC3843 flyback, class 10; owner: burned=True over=10,
  isw=33.96 A): not reproduced as an R80-causal class-1 mechanism;
  untouched this round and still expected to fail until diagnosed
  separately.
- Class-0 anchor (rGnd = ADJ = rail ground), the foldback t ≥ −1
  clamp, the ~1 mS ceiling companion — all R80 laws unchanged.
- Negative class-1 mirror frame (mirrored about the ADJ/VREF node):
  unchanged by design — that frame is what makes the floating
  reference regulate in the mirrored coordinates.
- CommitReg power accounting: `iin = iout + Iq + Iadj` already counted
  the quiescent path; pPass does not include it (≈ 29 mW at the
  operating point — recorded, deliberately not gold-plated).

## Verification

No dotnet in the sandbox; the owner's Windows build + self-test is
the gate. Expected after this fix: RG-D ≈ 9.13 V and RG-I ≈ −9.1 V
(back inside their bands) → the failure count drops by exactly the
class-1 pair (22 → 20) if and only if the section filter still runs
the same selection. No other check's expectation moves. If any SW
check changes value, that is a real signal and not noise — report it.

Round-81 rule stands: nothing else lands until the owner's re-run
confirms this mechanism on the real build.
