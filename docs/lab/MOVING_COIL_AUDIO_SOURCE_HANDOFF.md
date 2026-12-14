# Moving-coil audio path — source-only implementation handoff

Date: 2026-12-06. Round baseline: 265583b.

## Implemented construction

Independent two-terminal moving-coil transducer, separate from the prior rotating
brush motor and from amplifier IC models. Its five solved state coordinates are
winding current I, diaphragm displacement x, velocity u, coil temperature T and
back-volume gauge pressure p. Electrical source voltage and diaphragm motion are
never assigned from an ideal desired waveform.

Continuous laws represented with shared backward endpoint integration:

- v = R(T)*I + Bl(x)*u + L*dI/dt
- M*du/dt = Bl(x)*I - K*x - K3*x^3 - (Bs+Ba)*u - Sd*p
- dx/dt = u
- Cth*dT/dt = R(T)*I² + v²/Rins + Bs*u² - G*(T-Tambient)
- Ca*dp/dt = Sd*u - p/Rvent, with Ca=Vback/(rho*c²)

Parallel terminal capacitance remains a real current path. Bl(x) rolls off
symmetrically with excursion and appears identically in force and back EMF.
The suspension is convex, with exactly integrated quadratic+quartic potential.
Cavity pressure stores compressive energy and feeds back mechanically. Acoustic
viscous damping and resistive cavity leakage export energy externally; they are
not secretly deposited in the coil thermal lump. Coil heat includes only winding,
insulation and suspension dissipation. Ambient export can be signed.

The energy ledger keeps electric, magnetic, compressive, kinetic, suspension and
sensible increments distinct from numerical field/inertia/convex-spring defects.
Residual work explicitly includes electrical, mechanical, kinematic, pressure-flow
and thermal equation residuals. No numerical defect is renamed heat or sound.

## Physical graphics and graph integration

Fixed basket, magnet, frame/terminal geometry and back-volume shell are separate
from the moving cone/coil mesh. The latter is translated by the actual accepted
signed displacement in metres without automatic waveform normalization. Coil
color uses actual temperature and fixed cavity shell tint uses gauge pressure.
Coil turns, spokes and cone profile remain explanatory, not measured CAD.
Effective piston area and back volume are independent attributed coefficients,
not inferred from the display envelope or decorative turn count.

Nine source/initial-condition recipes cover pulses, alternating drive, ring-down,
hot coil, weaker force factor, convex suspension, acoustic load, chamber pulse and
finite weak electrical source. A composed recipe deliberately removes the speaker
source and wires its P node directly to an existing finite-rail amplifier OUT in
the SAME graph solve. The amplifier remains its existing limited general op-amp
macro, not a newly qualified audio power amplifier. Strong attenuation into a
low-ohm load is possible and is not hidden by nominal voltage replay.

Designer, independent complete-model/package editor, actual trace and inspector
are reachable in physical assembly and selected graph editing. Model registration,
constitutive stamping, common step cap, evidence, operating/audit reports, generic
energy paths, strict nested analog format 13 and the fuse inductive-refusal policy
include this construction. No new digital command memory is required.

## Evidence and diagnostic boundaries

Independent reports reconstruct electrical winding/insulation/capacitive work,
reciprocal mechanical transfer, mass force-work, cavity pressure-flow, coil heat
and entropy, store inventories and pin/gauge charge/work. Analytic local drive
partials have separately authored central-difference comparisons. Actual trace
projections use retained nonuniform endpoint quadrature and are explicitly NOT
FFT/THD or calibrated distortion evidence. Near-rest windows have explicit
thresholds and are right-censored observations, not settling certification.

Separate centered small-signal RMS AC curves include finite source R, winding L,
mechanical mass/spring, cavity compliance/leak, terminal field and insulation.
Separate force and cavity curves state their fixed/idealized boundary assumptions.
None is substituted into actual transient stamping or labelled an executed test.
Conditional amplitudes outside nonlinear support are not silently installed.

No calibrated SPL, room pressure field, microphone response, directivity, cone
breakup, port inertance/Helmholtz tube resonance, eddy-current loss, magnetic
hysteresis, hard stops, contact wear, spatial hot spot, insulation failure or
manufacturer Thiele-Small/sensitivity/power rating is claimed. Linear acoustic
support refuses declared pressure beyond 10% of rho*c²; this is a chosen model
scope, not proof of real gas accuracy. A coupled physical state model does not
by itself establish temporal accuracy, experimental agreement or safe hardware.

## Source inspection record

- **3006 useful production C# additions versus 265583b**, occurrence-aware and
  whitespace-normalized; blanks, comments and brace-only lines excluded.
- 60 changed/new C# files parsed without source grammar errors after final edits.
- Member inspection of 2538 C# files returned 58 existing heuristic findings;
  the changed-file finding was the known AssemblyAnalogJson `params` artifact.
  Final later edits added explicit state-limit/audit/graphic expressions and
  were grammar-inspected, not compiled.
- 69 project/XAML XML files parsed; git whitespace inspection passed.
- No build, test execution, CI, tools/static_checks.py, application, solver,
  numerical fixture or runtime substitute was run. No executable regression
  success or new executed coverage is claimed. Compilation, convergence,
  residual tolerances and rendered appearance remain unverified.

## Overall status

All requested families are **not complete**. In particular, educational family
coverage does not turn the 124 commercial research candidates into verified
physical/electrical profiles. This round advances the audio load/transduction
path and a real amplifier composition; it does not certify all audio ICs or
other remaining semiconductor/control/material phenomena. Minimum code volume
is reported separately from fidelity, verification and overall completeness.
