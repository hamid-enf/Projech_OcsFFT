# Power Lab — Round 73: regulator weakness review and fixes

Round 73 reviews the whole regulator set shipped in R71/R72
(16 linear parts, 4 LM2596 switching parts) for model weaknesses
and fixes the confirmed ones. No new parts; three new lock-ins
(RG-H1, RG-H2, SW-E, SW-F) plus four behaviour changes.

## Weakness W1 — starved or reversed linear input (FIXED)

With the input below the dropout ceiling the Norton pair's
target clamp pushed the rail to `vceil = vin - vdrop`, i.e.
~-1 V at a 1 V input, held stiffly against the load through
`gOut` — an unpowered 78xx output does not sit at -1 V; it
sits at ground through whatever loads it, and a reversed rail
backfeeds through the pass body diode (the classic behaviour
that kills a downstream 5 V logic rail from a 12 V backfeed).

Fix: the effective target is floored — class 2 floor is the
return node (`gndV`); class 1 floor is `vadj - 0.7`. A deep
reverse (`vout - vin > 2 V`) takes the shutdown stamp
exactly: only the body diode `0.02*exp((back-0.7)*4)` and the
Iq leakage speak. Lock-in RG-H1 (1 V in → output at ground)
and RG-H2 (-12 V rail → backfeed at ~-11 V, not burned).

## Weakness W2 — floating ADJ on adjustable linear parts (FIXED)

An LM317/lm1117-adj/lm2596-adj whose ADJ pin is wired nowhere
(the vertex exists but has no row) previously solved as if
ADJ sat at its own potential — the loop effectively regulated
`Vout` to the target as though the feedback node were sensed.
Real silicon: the error amp sees no feedback and saturates
the pass toward the input; the output rails at the dropout
ceiling.

Fix: `adjFloat` (class 1, ADJ vertex rowless) overrides the
target rail to `vceil`, exactly the saturation behaviour.
(Works for any vertex the bench leaves unwired; a grounded
ADJ keeps the `vadj - 0.7` floor path and regulates normally.)

## Weakness W3 — no rail tempco on the 78xx family (FIXED)

The 78xx classes ship a temperature coefficient of about
-0.8 mV/degC (LM7805 line/load/tempco tables, TI): at 125 C
junction a 5.0 V rail sags ~80 mV. The model had no tempco
path at all.

Fix: `RegVoutTcV` field (V/degC) consumed in `StampReg`:
`vrefRail += RegVoutTcV * (Tj - 25)` for fixed (class 0)
parts. Defaults: -0.8 mV/degC on lm7805/lm7809/lm7812 and the
generic fixed regulator; 0 elsewhere (LM1117 family and the
LDOs carry their own tighter bands; the MCP1700 tempco is
not published as a single number).

## Weakness W4 — LM2596 ON/OFF pin missing (FIXED)

The R72 switching model had no shutdown pin: the data sheet's
ON/OFF input (threshold typ. 1.32 V @ 25 C, open pin = ON,
shutdown current ~80 uA @ Vin 10 V) could not be wired at all.

Fix: a fifth pin `onoff` on all four LM2596 catalog parts
(position (-3, +4), template extended to `{n5}`). The engine
resolves it opportunistically at intercept (`ElReg.OnOff`,
-1 when absent). `sdOff` (pin > 1.3 V) forces the OFF stamp
(leakage only), standby draw 80 uA in both stamp and commit
accounting, and gates the alive/interlock path — the
integrator freezes, duty EMA decays into the standby draw
through the existing alpha law. Lock-ins SW-E (ON/OFF at
5 V: output ~0, `sw=0`, not burned) and SW-F (ON/OFF grounded:
normal regulation). The RBUCK example now documents the pin;
its ground return was rerouted around the new pin cell so
the example itself leaves ON/OFF open = ON, per the data
sheet.

## Reviewed and kept as-is

- `lm1117-adj` foldback-on: AMS1117-family practice (foldback
  limiters are common in that lineage); LM1117 proper is
  flat — noted, not changed (the generic foldback flag is
  user-editable via the field row).
- LM2596 frequency foldback severity shape (R72): retained.
- Linear reverse-diode cap 5 S and the `vadj - 0.7` adj floor:
  retained.
- The generic `regulator` part's 1.7 mA minimum load and
  0.30 A short-circuit floor: retained (LM7805-class values).

## Self-tests

- RG-H1/RG-H2 (R71 suite): starved/reversed linear input.
- SW-E/SW-F (R72 suite): ON/OFF shutdown and grounded-ON.
- Counts: 759 + 4 = 763 checks expected (owner Windows run is
  the verification criterion, as usual).

## Known simplifications (unchanged)

No ON/OFF threshold hysteresis or temperature drift, no
open-pin pull-up modeling (an unwired vertex reads 0 V = ON,
which matches the data sheet's open-pin law), no tempco on
class-1 adjustable rails (Vref tempco folded into the field
for class 0 only).
