# Power Lab R84 (2026-12-26) — two SW-family mechanisms: PI gain + the boost pass-through law

Branch `arena/f63e114d-projech-ocsfft`, after R83 (`b9bf109`).

Fresh owner log (2026-12-26, rebuild of the Round-83 tree): **775 pass / 15 fail**.
The 15: SW-A, SW-C, SW-I, SW-J, SW-K, SW-M, SW-O (switchers) · RG-H2, RG-M,
RG-O, RG-Q, RG-R, RG-S, RG-T (regulator models) · the DIA relaxation example.

This round fixes **two** of the fifteen, with the mechanisms verified only in
the reduced numpy replica (`scratch/sw_family_faithful.py`). The owner's
rebuild remains the sole gate; if either re-test fails, the patch is to be
reverted, not stacked on.

## State-of-tree note

This sandbox holds the round's cumulative work as **uncommitted working-tree
changes on the Round-59b base (`9e823c6`)**; the tracked-file content matches
the remote branch tip `b9bf109` exactly (verified: `git diff FETCH_HEAD` is
empty for the engine, the self-test, BuildInfo and the resistor-fields doc;
the untracked additions are the round docs and `scratch/`). No local commits
exist here; the owner's rebuild should be taken from this working tree.

## The two mechanisms

### 1. MP1584 (class-1 synchronous buck): the 1.4 MHz loop needs real gain

`CommitSwReg` gains via the shared `1600 / max(Vin, 2)`; at 12 V in that is
133 /s. The integrator climbs to its 1.05 clamp inside the 3 ms the SW-I/SW-M
checks allow, but far too late — the owner logs **vout 1.745 V at 3 ms**
(in-band is 2.6–3.8). The replica march (`buck <steps> <kr>`):

| kr | vout @ 1 ms | @ 2 ms | @ 3 ms (checkpoint) |
|----|-------------|--------|---------------------|
| 1  | (owner: 1.745) | | |
| 4  | 0.827 | 2.233 | **2.962** (in band) |
| 8  | 1.117 | 2.685 | **3.165** (in band) |

kr = 8 additionally settles at 3.198 V on a 220 Ω light load with no runaway
(burst windows observed, PI below vref). SW-I and SW-M run the same fixture
(SW-M omits the catch diode — the sync LS-FET stamp covers it), so one row
covers both.

Patch: new per-part `RegKiMult` (default 1.0; <= 0 reads as 1.0), applied as
`ki = 1600 * RegKiMult / max(Vin, 2)` in `CommitSwReg` (the class-1 law
shared by LM2596/LM2576/TPS5430/MP1584). **Only the `mp1584` row sets
`RegKiMult = 8.0`** — LM2596-5.0, LM2576, TPS5430 and XL6009 keep the legacy
gain bit-for-bit.

### 2. MT3608 (class-3 boost): the rail never stops switching above target

SW-J (5 V → 12 V, 6 ms checkpoint) logged **6.894 V**; SW-K (12 V in, pass-
through, 4 ms checkpoint) logged **13.228 V** — both outside (9.5, 14.0) and
(10.6, 12.6). The output cap charges through L + diode above the 12 V target;
the PI cannot back the duty off enough because the integrator stays wound and
the proportional term still pushes duty = 0.05·err (err is small but the
check happens at 4–6 ms, not at settle).

New per-part `RegZeroAboveRef` (default false): in `CommitBoostReg`, after the
0..0.92 duty clamp and **before** the round-78 PFM burst block,
`if (c.RegZeroAboveRef && alive && vfb >= c.RegVfbV) duty = 0.0;` — no
switching while FB is at/above the reference. Only the `mt3608` row sets it.
The toggle cannot fire below the reference (err < 0 impossible there), and the
PFM reseed branch (`vfb <= 0.99·ref`) cannot re-enable the switch while
`vfb >= ref`, so the law is self-consistent with the burst band.

Replica (`boost5` = SW-J twin, `boost12` = SW-K twin; `z` flag = law on):

| run | @1 ms | @2 ms | @3 ms | @4 ms (SW-K chk) | @6 ms (SW-J chk) |
|-----|-------|-------|-------|------------------|------------------|
| boost12 kr=4 z | 11.85 | 11.65 | 11.65 | **11.65** (in band) | 11.82 |
| boost12 kr=8 z | 11.65 | 11.65 | 11.65 | **11.66** (in band) | 11.92 |
| boost5  kr=4 z | 5.29 | 4.78 | 5.60 | 7.75 | **11.81** (in band) |
| boost5  kr=8 z | 4.90 | 4.85 | 6.55 | 10.03 | **11.82** (in band) |

The MT3608 row also sets `RegKiMult = 4.0` (the loop runs 1.2 MHz; 4× is
enough in the replica and gentler on the boost's soft-start).

## What this round does NOT claim

SW-A, SW-C, SW-O (switcher family) and all seven RG failures plus the DIA
example are **not fixed and not understood yet**. The replica does not
reproduce any of them (lm2596 foldback floor ≈ 3.8 V with the absolute-vfb
severity variant; the burst/PFM band never engages in the SW-O march; the DIA
relaxation march gives vpk ≈ 30.2 V / 26 fires vs the engine's ≈ 33.4 V /
borderline 7-of-8 count). Awaiting the owner's exact DeviceDebug detail lines
from the failing checks before any further engine edit. No patch is to be
stacked on this round until the rebuild result is known.

## Rule kept

No engine edit without a reproduced mechanism; the reduced model is a compass,
not a proof. BuildInfo (R282.700) untouched by request.
