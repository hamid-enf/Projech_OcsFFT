# Power Lab — Round 76: controller-level flyback, LS loss, crest shaping, UI completion

Round 76 closes the R75 remainder list: a controller-level
flyback (user-wired MOSFET + transformer + sense resistor)
beside the R75 module, the synchronous LS-FET loss in the
thermal readback, capacitor-input crest shaping on the
module, and the last UI fields (soft-start / UVLO / sync).
One new part (uc3843-fly; 33 regulator rows, 195 catalog
parts), one new example (RFLYC; 55 total), two new lock-ins
(RG-R, one DC-example row). Expected suite: 785/0
(owner-run).

## Class 10 — UC3843 flyback controller

Pins vin/fb/gnd/gate/cs (cs optional). The controller stamps
a DRIVEN gate: a stiff 2 S Norton to its return holding
~10.5 V on, 0 V off — the user's external MOSFET (nmos part,
body tied to source) does the switching in the transformer
primary, exactly like hardware. Commit law:

- Voltage-mode PI on the raw FB pin (2.5 V ref), duty clamped
  at 48% (the silicon's max-duty clamp), soft-start ramp on
  the reference, ki scheduled by VCC.
- The CS pin truncates the cycle when the sense-resistor
  drop crosses RegIlimitA volts (0.9 typ) — at the customary
  0.1 Ω sense that is a 9 A peak; the bench example uses
  0.47 Ω (~1.9 A). Behind the truncation sits the buck's
  frequency-foldback shape.
- Below the 8.5 V UVLO the gate is held down and the part
  draws ~0.5 mA startup current; running it draws RegIqA
  (15 mA typ). VCC abs-max 30 V burns on the 10 ms law.
- ChooseStep bounds class 10 like the bucks (65 kHz →
  ~640 ns); cycle-skip stays denied with one present.

The energy transfer is the R69 magnetics law's job: the
example/test re-field the generic transformer (Lm 220 µH,
Isat 2.5 A, ratio 1:8, DCR 0.35/0.02 Ω, leakage 2 µH) — the
field set is the knob, per the part's ModelNote. RG-R locks
150 V bus → ~12 V into 12 Ω with the MOSFET and controller
both unburned. Example RFLYC wires the full mains bench
(bridge + 47 µF bulk + controller + NMOS + transformer +
Schottky + divider); its FB divider crosses the barrier
directly for bench convenience — production boards isolate
with an optocoupler + TL431, noted in the description.

## LS-FET conduction loss (sync readback)

CommitSwReg now adds the low-side FET's off-fraction loss
`frac*(0.1·Vls·ÎL + Rls·ÎL²)` with ÎL estimated from the
switch-current EMA / duty. The MP1584's junction march now
sees both switches.

## Crest shaping (flyback module input)

The class-9 input conductance is shaped by the tracked
line peak (instant attack, ~2 s decay in the commit):
`shape(u) = (0.35 + 1.3u⁴)/0.84`, u = |vac|/peak — power
concentrates near the line peaks like a capacitor-input
rectifier, normalized so cycle-average power still equals
the demand. RG-Q (output-only assertion) is unaffected.

## UI completion

Third regulator row: Soft ms and UVLO V boxes plus the
sync-rect checkbox, same sync/parse discipline. Every
engine-live regulator field is now reachable from the panel
(Vout/Rth/Ilim/Vdrop, Iq/Isc/Tc/τ/foldback, Soft/UVLO/sync).

## Still missing (honest list)

Optocoupler-isolated feedback as a modeled component (the
divider crosses directly today, by convention); burst-mode
light-load behaviour and DCM ringing on the switching
classes; compensation-network instability (loops stay
ideal — a gain knob that fakes oscillation was rejected);
the remaining datasheet curiosities (hiccup restart timing,
gate-drive UVLO hysteresis).
