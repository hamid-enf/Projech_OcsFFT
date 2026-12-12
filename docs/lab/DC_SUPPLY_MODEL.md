# Circuit Laboratory — four-channel DC source contract

## Ownership and integration

- `Core/Lab/Domain/DcPowerSupply.cs`: four immutable setting records in independently
  mutable channels, board-local endpoints, readback validity, latched protection,
  deep snapshots and shared hole-occupancy validation.
- `BreadboardPhysicalNetworkBuilder.Build(..., supply)`: the same contact/strip
  network used by parts and jumpers. Each attached tip has an estimated 0.02 ohm
  cable plus its board's configured contact resistance. Copper segments and rail
  split semantics remain authoritative; colours never merge nets.
- `Core/Lab/Solver/DcSupplyNetwork.cs`: static regulator active-set solve, existing
  MNA/Newton kernel, post-trip solve, no view-owned equations.
- `DcPowerSupplyJson` / `LabProject`: schema9 settings, endpoints and protection;
  no saved result masquerades as a fresh measurement. Old schemas default OFF.
- `LabScene3D.DcSupply.cs`: presentation and hit identities only. Reads Core state
  but does not infer circuit connectivity or compute current/voltage.
- `CircuitLabWindow.DcSupply.cs`: atomic settings, select/attach/unplug, explicit
  analysis validity refusal and Core-sourced readback. The normal DC action and
  probe-error diagnostics both include the source; diagnostics use deep snapshots.

## Equations and accepted states

Let v = V(positive socket) − V(negative socket), and i be delivered current before
OFF leakage. Output resistance R is configured independently per channel.

- CV: v = Vset − R i, with 0 ≤ i ≤ Ilimit.
- CC: i = Ilimit, with v ≤ Vset − R Ilimit.
- Reverse blocked: i = 0, with v ≥ Vset.
- Disabled/tripped: no regulator source; output leakage remains 1 Tohm.

Each fully attached, enabled, non-tripped output has three candidate active sets.
At most 3^4 = 81 linear/nonlinear circuit solves are attempted per protection pass.
Each goes through the ordinary diode-aware DC solver. Candidate terminal voltages
must be finite and satisfy the inequalities within 1e-7 absolute V/A tolerance.
No accepted state means an explicit failed analysis, not a plotted guess.
No source output is silently grounded. An explicit negative-to-reference bond
stamps 1 milliohm to the existing circuit ground, including while output is OFF.
That is a circuit bond, not protective earth or a safety certification.

OVP trips if the requested enabled output already exceeds its threshold, or an
accepted active output's socket voltage exceeds it. Optional OCP trips on entry
into CC instead of allowing sustained limiting. Protection is latched in Core and
saved. After trips the source stamps are removed and the circuit is solved again;
only the final post-trip answer may be presented. No implicit reset on edits/OFF.

An attached single tip still contributes its physical cable/contact, but no source
is stamped until both tips are attached. Zero tips contributes no source or load.
Unused floating islands are not stabilized by an invisible leak to global ground.
Open/isolated circuits can therefore explicitly fail as unreferenced.

## Validity, deliberately not hidden

This is an idealized STATIC DC, single-quadrant bench source model. Nominal virtual
ranges are 6 V/3 A, 30 V/3 A and 60 V/1.5 A PER channel, not specifications copied
from a commercial product. User setpoints have UserDefined provenance; cable,
leakage and bond assumptions are marked Estimated. Actual board copper/contact
parameters preserve their existing provenance.

No ripple/noise, mains coupling, thermal drift/OTP, calibration accuracy, slew,
startup ramp, control-loop transient, small-signal impedance, RF parasitics, energy
storage/discharge or hardware safety model is claimed. Ideal reverse-current
blocking is provided, NOT a real supply's reverse-energy survival guarantee.
Negative terminal voltage on an active output is rejected as reverse-polarity drive
outside this model; no reverse clamp or destructive behavior has been invented.

AC and transient UI analyses are blocked whenever any tip is attached, including
OFF outputs, because their connected loads and bonds must not be silently omitted.
Future support must integrate the regulator into transient iteration and derive a
small-signal model around the actual operating mode; copying setpoint voltage into
an independent ideal transient source is NOT an acceptable implementation.

## Verification boundary / next work

C# regressions are registered in the existing Circuit Laboratory section. They are
source additions, not executed test evidence. The user compiles. No CI/build or
`tools/static_checks.py` was run. Syntax/lexical/structural checks cannot establish
correct types, numerical convergence or WPF visual quality. Use the Task4 Windows
checklist in `WORKBENCH_DELIVERY_CONTRACT.md` before marking runtime acceptance.

Keep Task5 generator and Task6 integrated four-channel scope separate. In particular,
do not reuse these static sources as pretend RF generators. The 100-example online
review is still outstanding and must not be reported as completed.
