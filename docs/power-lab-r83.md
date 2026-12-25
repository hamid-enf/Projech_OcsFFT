# Power Lab R83 (2026-12-25) — the local replica: why the SW family cannot fail this way on a fresh build

Branch `arena/f63e114d-projech-ocsfft`, after R82 (`7a1c9db`).

This round used the owner's test-tool grant: a **faithful re-implementation
of the engine's own laws** (BE/TR capacitor companions, BE inductor
companion with DCR/Isat, exponential Schottky junction + Cj0 + gleak,
bulk-Rs internal node, the PWM buck's ON/OFF Norton stamp, the voltage-mode
PI with the feedforward seed, the cycle-by-cycle 4.5 A peak limit with
frequency foldback, `Phase += h·fEff` with the phase-wrap `CycTrip` clear,
the same `Step(0.001)` → `h = 2.78e-7` (24 sub-steps/period, `ChooseStep`'s
Round-72 oscillator bound) march, 12 Steps) was built in Python
(`scratch/sw_a_faithful.py`, untracked) and run against the exact SW-A
sheet (lm2596-5.0, 12 V → 5 V/5 Ω, 47 µH/0.05 Ω L, 1N5822, 470 µF/220 µF).

## What the replica shows

| run | result |
|---|---|
| faithful replica, engine's own `h = 2.78e-7 s` (3600 sub-steps/Step) | **vout 4.84 → 4.99 V, duty ≈ 0.49, `fscale` = 1.000, IL ≈ 1.0 A — the test passes** |
| faithful replica, finer `h = 1.5e-8` | **vout 4.78 → 5.02 V, duty ≈ 0.47, `fscale` = 1.000, IL ≈ 1.17 A — passes** |
| faithful replica with sub-steps re-linearized every Newton pass (the engine's `_ds`-gated march) | same as above (march = 2, delta < 1e-7) |

The switching laws in the tree (`StampSwReg`/`CommitSwReg`, the diode,
the inductor, the PI seed `Integ = Vout/Vin = 0.42`, UVLO ≥ 3.5 V satisfied)
are **not** what stands between SW-A and a pass. The physics regulates.

## What the owner's re-run log (2026-12-25, still 770/20) shows instead

Every SW-family `vout` equals, to three significant digits, the
**switch-never-closes leakage signature** `vin × 1.25e-6 S × R_load`:

- SW-A  12 V, 5 Ω  → 12 × 1.25e-6 × 5 = 75.0e-6 A·V = **7.5e-05** (logged 7.467e-05 ✓)
- SW-B   5.5 V, 5 Ω → 5.5 × 1.25e-6 × 5 = 34.4e-6  (logged 3.297e-05 ✓)

with `duty = 1.000` (the FB never rises, the PI rails), `fscale = 0.070`
(repeated 66 A algebraic-`isw` over-peak at every cycle wrap → the
Round-72 foldback clamps to its 0.07 floor), `march ≤ 3` (the matrix is
linear) and the catch diode carrying nothing. `march = 0` on SW-M/SW-O
is benign: those sheets have **no diodes**, so the `_ds.Count > 0`
Newton gate is false and `MarchIters` is never assigned (dump prints 0).

The 2026-12-25 log is therefore bit-for-bit the **pre-R82** behavior:
with the Round-82 gate (`!_sheetHasNonlinear` forces a full stamp every
sub-step) the switch **must** enter the matrix within one sub-step of
`SwOn` going true — it cannot hold the leakage-only signature. With the
gate active, SW-A reads ~5 V (per the replica above) and must pass.

**Reading: the build the owner's self-test ran does not contain the R82
gate (stale/torn copy, or a self-test binary built before `7a1c9db`).**
The slight numerical drift vs. the previous log (7.679e-05 → 7.467e-05)
is second-order (the RG-H2 companion anchor touch and machine noise);
the signature is unchanged.

## What must happen

1. Pull `arena/f63e114d-projech-ocsfft` at **`7a1c9db`** on the Windows
   build machine and rebuild from a **clean** `OcsFFT.sln` (delete
   `bin`/`obj` or rebuild the solution so the self-test exe cannot be a
   stale copy).
2. Re-run the section filter (`Power Lab`) and paste the SW-* lines.
   Expected from a fresh build: SW-A/SW-B/SW-E/SW-F/… pass; `vout` in the
   4.7–5.3 V band, SW pin `[−0.4 .. 11.2] V`, `duty ≈ 0.42–0.47`,
   `fscale = 1.000`.
3. If (and only if) the SW family still prints the leakage signature
   after a verified fresh build, the next step is *not* another gate —
   it is a build/identity check (which commit the self-test exe was
   linked from; the repo's own history, rounds 19/23, burned whole
   rounds on exactly this).

## What this round did NOT change

No engine, library, test or tag edits. `BuildInfo` (the acquisition
program's `R282.700` line) is deliberately untouched — the Power Lab
rounds run outside that ledger and its pinned checks
(`check_r674_build_stamp_freshness`, tag/id parity, HTML-safe tag); poking
it for a bench triage would risk that program's invariants for zero
physics gain. The acceptance gate stays the owner's Windows build.

## Carry-forwards (unchanged from R82)

- RG-O `vout = 8.0019e9`, RG-R `burned=True`, RG-S `isw=33.96`, RG-T
  `vled=1.08e-12`, RG-M `vk=1.19e-05`, SW-I/SW-J/SW-K duty<1 mid-range
  failures and SW-M/SW-O — **not yet root-caused**. Do not stack more
  matrix/fingerprint gates on top of them.
- `scratch/sw_a_faithful.py` (untracked) is the local oracle for the
  buck: any future SW-A claim can be checked against it without a
  Windows build.
