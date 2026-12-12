# Local AC two-port characterization

## Source-delivered behavior

The analysis panel now accepts two differential ports by exact positive/negative
net IDs, with one real positive reference resistance per port. A helper fills
port 1 from measured/reference nets. Run uses the existing single-frequency and
ambient settings; normal source AC amplitude/phase fields are deliberately NOT
used. CSV export preserves ports, normalization, matrices and solver qualifications.
No schema change or authored topology edit.

The original configured source DC values remain active when supported diode/
material operating points are solved. Original independent AC drives are then
suppressed. Two normalized 1 A test-current basis solves produce Z columns:
V_i = sum_j Z_ij I_j, currents entering each port's positive terminal. The injection
primitive points from negative to positive net to inject into the network. Its ID
is chosen collision-free. The unit current is algebraic normalization, NOT a claim
that a nonlinear device can physically tolerate a 1 A finite-amplitude excitation.

The other external port has zero imposed current. Original circuit components,
probe loading and zero-driven source output impedances remain. In particular an
ideal voltage source left across a port shorts that port in AC; disconnect it in
the authored circuit if that is not the intended device boundary. Reference
resistors normalize S and are NOT extra stamped loads in the Z experiments.

## Outputs

- Actual complex Z11/Z12/Z21/Z22 in ohms and per-experiment solved voltages.
- Y = inverse(Z), when numerically supported, in siemens.
- For real positive R1/R2, normalized Zn = R^-1/2 Z R^-1/2 and
  S = (Zn-I) inverse(Zn+I). S is dimensionless power-wave normalization, not
  open-circuit voltage gain. Unequal real references are supported.
- Input impedance with the opposite port terminated by its reference resistance:
  Zii - Zij Zji / (Zjj+Rload). This is a matrix-derived termination, not another
  external load added during the basis solve. Near-cancelling denominators refuse
  that derived result without fabricating a finite impedance.
- Return loss -20 log10 |Sii|, transmission 20 log10 |Sij| and VSWR for |Sii|<1.
  Exact-zero S has undefined **finite** dB rather than an arbitrary floor.
  Unity/active reflection does not get clipped to a finite passive VSWR.
- Relative reciprocity mismatch |Z12-Z21| / max |Zij|, undefined for zero scale.
- Smallest eigenvalue of Hermitian(Z) at this one frequency. Negative values may
  indicate local incremental non-passivity or numerical error. No automatic
  physical pass/fail tolerance or broadband stability certificate is invented.
- Maximum normalized matrix residual for each test solve, using the original
  assembled complex matrix. A small residual does not prove conditioning,
  forward accuracy or manufacturer calibration.

Matrix inversions use scaled entries and a conservative 1e-12 scaled-determinant
refusal threshold; it is a numerical policy, not a physical singularity theorem.
Unsupported inverses leave Y/S undefined, not gmin-regularized or silently matched.
An open-circuit Z experiment itself can be singular even when another network
representation would exist; that refuses the entire report with an explicit reason.

## Validation, lifecycle and bounds

Ports must name distinct nonempty existing nets, cannot be identical/reversed
copies, and must have finite positive references <=1e12 ohm. Shared return nets
and other distinct differential pairs are allowed. Current-source series-resistance
metadata is refused because the underlying AC current-source stamp has no such
semantics. Existing source/model frequency validity checks remain active.

The dense/topology order with nonlinear-bias allowance is checked against a
200 million work score before solving. This is a conservative heuristic, not a
measured timing guarantee. Cancellation is observed around the solve stages and
before publication; current matrix factorizations are not individually interrupted.

The UI uses existing generator/PSU policies and physical probe loading, captures
inputs before worker dispatch, shares the analysis busy guard, and checks runtime
epoch/token before publishing. Runtime invalidation clears cached CSV. Metadata
follows existing domain sharing; concurrent external ParameterSpec validity edits
are not supported. Export I/O failures are displayed. CSV is multi-section,
invariant numeric culture, quoted text with spreadsheet-prefix escaping.

## Registered tests — NOT executed

`AcTwoPortTests` is registered in SelfTestHost. Analytic three-resistor bridge
checks actual Z columns, inverse Y, equal-reference S, single-frequency Hermitian
and reciprocity metrics, and reference-loaded input impedance. Additional source
covers unequal-reference power normalization, suppression of nonzero configured
DC current source in AC, experiment residuals, duplicate ports, invalid reference,
cancellation and qualified export.

Only source inspection, C# syntax parsing, member/definite-assignment scans, XAML
XML/name/handler checks and diff whitespace checks were performed. No build, CI,
executable tests, Windows UI validation or numerical runtime proof.

## Physical limits and remaining full scope

No complex-reference waves, mixed-mode conversion, fixture de-embedding, cable
propagation, radiation/distributed EM, junction charge/recovery/avalanche,
large-signal harmonic/noise-wave model, electrothermal feedback or RF calibration
is added by a Z-to-S conversion. No broadband passivity/stability or 99.99% claim.

Full original acceptance still includes calibrated materials/semiconductors,
complete coupled uncertainty/equipment/thermal behavior, persisted mechanical
route application, exact PCB geometry, full graphics/reference review and
integrated Windows acceptance. This package does not silently reduce that scope.
