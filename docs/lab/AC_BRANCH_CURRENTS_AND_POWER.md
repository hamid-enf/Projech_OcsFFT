# Local AC branch currents, complex power and numerical audit

## Scope

This continuation exposes current and complex power from the actual AC MNA solve,
not an independent transfer-function approximation. New analysis-panel run/export
controls use the existing single-frequency and peak-excitation fields. No schema
change or authored circuit edit. Production implementation: 521 new nonblank/
noncomment C# lines, excluding tests/docs and small integration edits.

`AcPowerAudit` compiles the authored passive equivalent circuit at ambient,
obtains supported diode/material DC tangents, assembles the existing AC matrix,
and calls the existing complex solver. Only the solver method's visibility is
widened to internal; its algorithm and existing AC callers are unchanged.

The report is for expanded solver primitive identities, including parasitic
branches. It does not infer authored-part grouping from name prefixes. Diode
zero-conductance opens may have no derivative primitive; no fictitious loss is
created. The captured excitation description is included in text and CSV.

## Conventions and branch reconstruction

- Voltage is NetA minus NetB; current flows from NetA to NetB, entering the positive
  terminal (passive sign convention).
- Phasors are peak, not RMS. RMS magnitude = peak magnitude / sqrt(2).
- S absorbed = 0.5 Vpeak conjugate(Ipeak). Positive real watts mean absorption;
  negative means supplied power. Imaginary var is positive for inductance and
  negative for capacitance under exp(j omega t).
- R current uses exactly the stamped conductance, including the existing 1e12 S
  finite-short convention. C current uses j omega C V. L and voltage-source
  currents come from solved MNA branch rows, not unstable voltage division.
- Current-source current uses the same explicit/legacy drive convention as MNA.
  Nonzero legacy current drives still refuse without an explicit excitation map.
- Optional current-source SeriesResistance metadata is refused by this audit,
  because the current-source AC stamping does not define that element's semantics.

Reported Vrms/Irms, real/reactive/apparent power and signed P/|S| PF refer to each
local primitive. PF is undefined at zero apparent power. Terminal V/I is undefined
at zero current or outside finite numeric support. This terminal ratio is not
always a passive load impedance.

Only when exactly one independent AC drive is active does its source row also
report external -V/I. Other independent sources are then zero-driven according to
the captured map (ideal voltage sources shorted, ideal current sources open, source
Rs retained). Multiple active phases suppress the driving-point interpretation.
The source-terminal load ratio excludes that source's own internal series Rs.

For a voltage source, Vterminal = Eideal + Rs I under the adopted current sign.
The report therefore decomposes terminal absorbed S into ideal-source absorbed S
plus Rs |Ipeak|^2 / 2. These are NOT extra rows added to the terminal power sum:
that would double-count internal power. DC source configuration remains separate
from the AC phasor map.

## Balance, KCL and consistency checks

The complex sum of terminal absorbed powers should approach zero for this solved
lumped network. Its normalized magnitude uses sum |S|, not a potentially cancelling
real-power denominator. Zero total excitation leaves normalization undefined.

Every reconstructed current is summed with sign at both terminal nets, including
ground. Relative KCL residual is |sum leaving I| / sum |I| where the scale is
nonzero. Declared unused nets have undefined voltage, not an invented 0 V solution.
Ground remains the actual zero reference. Node and private-net identities are kept.

Each complex MNA row is checked against the original unmodified assembled matrix:
r = A x - b. Row normalization is |r| / (|b| + sum |Aij| |xj|). Node equations have
ampere residuals and branch voltage equations volt residuals; no mixed-unit raw
norm is presented as a physical quantity. The maximum defined normalized row value
is reported. A zero row scale has undefined normalization.

Constitutive residuals also expose I-GV, I-j omega C V, V-j omega L I,
V-E-Rs I, and I-Idrive in their proper units. R/C/current-source currents were
reconstructed using those same equations, so these checks are not independent
validation of those models. Source/L equations and reconstructed KCL provide
additional consistency readbacks of the common solved state.

All intermediate report accumulations must remain finite; unsupported overflow
refuses the report rather than emitting a misleading finite balance or silent NaN.
Small residuals are backward consistency evidence only, not a condition number,
forward-error bound, manufacturer calibration or physical-accuracy certificate.

## Lifecycle, budgets and export

Before solving, the audit applies a conservative dense-order work score with
200 million cap and a nonlinear-bias allowance. It is not measured runtime or a
hard timeout. Existing solver/model validity checks remain active. Cancellation
is observed before/between expensive stages and branch reporting, not inside every
matrix factorization. No partial report is published after cancellation.

UI snapshots graph/primitives/values/diodes, ambient, probe load and source map,
uses existing generator/PSU policies and the shared analysis busy guard, and checks
runtime epoch/token before publishing. Runtime invalidation clears cached power
CSV and shared text. Export I/O failure is shown. Metadata uses existing domain
object sharing; concurrent external ParameterSpec validity edits are unsupported.

Multi-section CSV retains excitation, frequency/ambient, bias limits, terminal
phasors/powers/ratios/source decomposition, node KCL, matrix and constitutive
residuals. Numbers use invariant culture. Text is quoted with spreadsheet formula
prefix protection. Undefined is explicit; zero is not substituted for a ratio that
could not be defined. Text explains current orientation and double-counting limits.

## Physical exclusions

Local derivative-resistor dissipation of a diode is an incremental equivalent,
NOT junction DC heat, nonlinear conversion heat or a thermal noise resistor.
Likewise tangent storage and educational parasitic losses are not a calibrated
large-signal energy model. Numerical ideal-short loss is labelled. This analysis
contains no DC power total, finite-amplitude harmonics, thermal equilibrium,
electrothermal feedback, stochastic noise power, ratings/safety evaluation or total
efficiency certification. Reactive Q here is var, not resonance quality factor.

## Registered tests — NOT executed

`AcPowerAuditTests` is registered in SelfTestHost:

- peak/RMS factor, resistive source sign and exact source-Rs decomposition;
- terminal power balance and one-source load impedance;
- inductor/capacitor reactive signs and reconstructed ground-inclusive KCL;
- explicit current-source direction and suppression of load-ratio interpretation
  with multiple active sources;
- undefined zero-drive ratios, unused-net voltage and cancellation;
- report convention and residual metadata retention.

Only source inspection, changed C# syntax parsing, member-model/definite-assignment
scans, XAML XML/name/handler checks and diff whitespace checks were performed.
No build, CI, executable tests, Windows visual/input checks or runtime proof.

Full original scope remains open: calibrated material/semiconductor physics,
complete coupled uncertainty/equipment/thermal behavior, persisted mechanical
routing, exact PCB clearances, full graphics/reference review and integrated
Windows acceptance are not closed by this package.
