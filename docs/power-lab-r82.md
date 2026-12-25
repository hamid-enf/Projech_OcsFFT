# Power Lab — Round 82: the frozen-matrix fast path — the 19 never-conducts

Branch: arena/f63e114d-projech-ocsfft
Scope: post-R81 owner section re-run (770 pass / 20 fail). Two
mechanisms, both replay-proven against the owner's dumps. Minimal
engine fix; no regulator/PWM/opto law touched.

## The run before this round

770 pass / 20 fail. RG-D and RG-I are green — the R81 class-1
quiescent-return fix landed exactly as predicted (22 → 20).

Remaining 20, grouped:

- **SW-A/B/C/D/F/G/H/I/J/K/L/M/O (13)** — every switching part:
  `sw=0 isw=0`, duty railed or wandering, `fscale` at the 0.07
  foldback floor, quiescent-only input current (`iin` = IqOp + Iq,
  e.g. 0.0175 + 5e-3 = 0.0225 ≈ SW-A's 0.02306), output = leakage
  dust (`7.679e-05 V = 1.25 µS × 12.003 V × 5 Ω` — SW-C at 1 Ω:
  `1.716e-05 ≈ 1.25 µS × 12.003 V × 1 Ω + LP dust`).
- **RG-M (TL431), RG-O (B0505S), RG-Q (AC-DC module), RG-R/S
  (UC3843 flyback), RG-T (PC817)** — every controlled/isolated
  feedback loop: the pass/shunt/LED never enters the matrix.
- **RG-H2 (LM7805 reversed rail)** — a separate one-line law defect.

## Root cause 1 (the 19): the sub-step-1 factorization is never allowed to change

Round-46 introduced the matrix fast path: within a sub-step series
whose `h` repeats, the matrix `a` is reused and only the rhs `b` is
rebuilt (`_stampMatrix = false` skips the matrix half of Stamp).
Validity drops on: Step start (h changed), limit clamps, burns and
wire breaks, every 1024 sub-steps, and the Round-58 `SwitchStampSig`
when a *mechanical* switch/TRIAC/SCR decision flips. The Round-72+
nonlinear stamp families — diodes, linear/switching regulators,
optocouplers, BJT/MOSFETs, lamps, fuses — fingerprint **nothing**,
so for any sheet containing one, sub-step 0 (a full stamp taken at
t = 0 with `SwOn = false` and junction conductance at the 0 V point)
stays the factored matrix for the entire Step() call — and the
orientation of every Newton iteration and every subsequent sub-step.

Consequences, all matching the owner's dump field-by-field:

- the pass never enters the matrix → iL never ramps → vout pinned at
  the off-leakage dust (the arithmetic above, per fixture);
- vfb never moves → the PI error never shrinks → Integ rails to
  1.05 → `duty = 1`;
- one overcurrent peak folds `fscale` to the 0.07 floor via
  `sevV = VTGT / max(vSenseOut, 0.05) → 100`;
- `faultNow` (duty ≥ 0.98 ∧ vfbEff < 0.5·vfb) latches `FaultT`;
  hiccup arms (hic=0 at the 12 ms final sample for lm2596's hiccup
  timing — the fold itself is enough for the dump signature);
- MarchIters = 2, d ≈ 0 — the fast-path solve is trivially
  "converged" against a stale matrix.

A faithful numpy replay of the stamp + commit laws with the matrix
frozen at sub-step 1 reproduces the SW-A dump: vout = 7.49e-05
(owner 7.679e-05), duty = 1.000, fscale = 0.070, iout/isw ≈ 0 —
and the same laws replayed with the matrix honestly re-stamped every
sub-step regulate to **vout = 5.00 V, duty ≈ 0.45, iL ≈ 1.1 A**
(two different h values, 470 ns and 15 ns, both converge to 5 V —
the sub-step size is NOT the defect).

### The fix (Round-82, one gate + one line)

In `Step()` the per-call gate computes `_sheetHasNonlinear` from the
assembled element lists (`_ds / _regs / _optos / _qs / _ms / _gs /
_lamps / _ops / _xfs / _fuses`). The fast path now requires
`!_sheetHasNonlinear`. Nonlinear sheets route through the existing
full-stamp + `MatrixMatchesFactored` path, which already re-factors
only on an actual matrix change (bit-compare) — identical matrices
reuse the factorization, changed ones factor. No stamp law, threshold,
regulator or PWM behavior is modified; mechanical-switch sheets keep
their Round-58 `SwitchStampSig` behavior untouched.

Effect on the failing families: every one of the 19 sheets contains
an element in the gate list (SW/buck/boost/iso/flyback/AC-DC/TL431/
PC817 — all `ElReg`/`ElOpto`; the catch diode is `ElD`).

### Perf note for the owner

The gate costs the matrix compare (`MatrixMatchesFactored`) in place
of the fast path's skip — power sheets always re-stamp, refactored
only when the stamp actually changes. Pure-linear sheets and
mechanical-switch sheets are unaffected. Wall time per section case
is expected to grow (the honest march does real work); the 641052 ms
section timing should not be read as a regression either way until
the owner re-measures.

## Root cause 2 (RG-H2): the body-diode companion anchors at Vin

The reversed-rail fixture (LM7805, −12 V in, 24 Ω) expects the
pass body diode to clamp OUT at Vin + Vdrop ≈ −11.3 V (band
−11.6…−9.8). The companion anchor was `iHist += gr * vin` — a
Norton degenerated to a near-short to the rail; owner read −11.87 V
(≈ Vin, no drop). Anchored at the junction offset,
`iHist += gr * (vin + 0.7)`, the clamp lands at ≈ Vin + 0.7…1.0 V
(≈ −11.3…−11.0, inside the band). One line; the negative-parts
mirror and the `StampRegOff` companion are untouched (the off-path
gr anchor inherits the same defect pattern — recorded here, NOT
changed: it is dead code for the current suite, and minimal scope
wins).

## What is NOT claimed

- The SW family will be *honest* now, not automatically green: the
  current-limit / frequency-foldback / hiccup laws themselves
  (including the startup-rail path `duty ≥ 0.98 ∧ vfbEff < 0.5·vfb`
  → hiccup) were not modified; whether each SW fixture now lands
  inside its band is the owner's re-run to decide. If `fscale`
  still pins at 0.07 or `vout` still sits at leakage dust with an
  honest matrix, the next round owns it.
- RG-R/RG-S (UC3843; owner: burned=True, isw=33.96): the frozen
  matrix explains the dead switch; whether the transformers'
  saturation engages correctly with an honest matrix is unknown —
  re-run will tell.
- RG-M (TL431 ~11 nA readout), RG-O (vout = 8e9 open-loop), RG-T
  (PC817 vled ≈ 0): all die of the same frozen junction/shunt
  stamps; expected to recover or move to a law-level defect, which
  the re-run will expose.
- No commit of SW or regulator *laws*; only the solver gate and the
  RG-H2 anchor changed.

## Verification

No dotnet in the sandbox; the owner's Windows build + self-test is
the gate. Expected movement vs 770/20, all by mechanism:

- SW-A…M, RG-M, RG-O, RG-Q, RG-S, RG-T → honest matrix;
  outcome is data, not prediction.
- RG-H2 → expect ≈ −11.0…−11.3 V, inside (−11.6, −9.8).
- Linear RG-A/B/C/E/G/K/L/M(logic) — untouched paths, should
  stay green (no element in the gate list changed semantics).

Round-82 rule stands: no law changes until this re-run reports.

## Addendum (2026-12-25, R83)

The re-run this document was waiting for came back still 770/20 with the
SW family reading the pure leakage signature (`vout = vin·1.25e-6·Rload`,
`duty=1.0`, `fscale=0.07`). A local faithful replica of the engine's laws
(see `docs/power-lab-r83.md`) regulates SW-A to ~5 V with the R82 gate
active — the gate cannot coexist with that failure mode. The re-run's
binary did not contain this commit. Verification must move to a
verified-fresh build; see R83 for the exact discriminator.
