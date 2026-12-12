# Explicit diode junction charge / paired small-signal AC

## Scope

Optional, separately requested electrical AC analysis. Ordinary AC/noise/transient
paths are unchanged. One fresh common DC bias supplies all nonlinear storage and
diode derivatives. Compare conduction-only output against a charge-enabled network
at that SAME DC bias, with exactly one explicitly driven independent source.
All phasors are PEAK V/A, not RMS. Other source AC drives are suppressed, not their
DC operating-point values. Configured diode temperature is fixed; passive ambient
is taken from the workbench. This is not an electrothermal equilibrium/AC solve.

No manufacturer coefficients are inferred. Supply explicit per-diode parameters,
attribution, voltage interval and frequency ceiling. Cj0 and TT are not populated
with generic guesses. TT>0 requires n exactly one. The unchanged diode validity
window and exponential-region/vcrit restrictions still apply.

## Constitutive law

Below FC*Vj, Cdep=Cj0*(1-V/Vj)^(-M). Integrate analytically with Qdep(0)=0.
Above FC*Vj, continue capacitance linearly and charge quadratically, matching Q,
C and dC/dV. This continuation is explicit user-selected constitutive behavior,
not an avalanche or high-injection model, and not the solver's vcrit limiter.

Qdiff=TT*Is(T)*expm1(V/nVt); Cdiff=TT*If/nVt. Stable small-argument expm1/log1p
paths preserve small charge differences. Q is a signed relative coordinate, not
absolute minority-carrier inventory or a calibrated stored-energy/heat model.
Analytic capacitance is checked against h/h2 charge differences, central where
possible and one-sided at bounds. Maximum relative disagreement <=1%; no absolute
capacitance floor hides a small real capacitance. This is a diagnostic heuristic.

Expand each diode to its actual internal Rs followed by gj || Cjunction. Synthetic
nets/owners are collision checked. Terminal Y=(gj+jwC)/(1+Rs*(gj+jwC)); attaching
C directly across the terminal DC differential resistor would be incorrect.
Frequency validity intersects explicit charge ceilings and conduction parameters.
No gmin/stabilizer is invented. Original unscaled complex MNA residual, internal
voltage/current closure and terminal/allocated complex power are checked.
Average perturbation dissipation uses 1/2 Re(V conj I); capacitor vars are negative.
This quadratic AC diagnostic is NOT fed back as extra DC thermal heating.

## Request grammar

Pipe-delimited, invariant numeric SI units; required singleton rows:

```
source|drive|0.001|0
band|100|100000|33|1e-12
audit|1e-6|0.01
thermal|refuse
basis|Synthetic exploratory model, not calibrated
# Requires an existing diode named d and independent source named drive:
diode|d|1e-9|1|0.5|0.5|0|-0.1|0.6|1e8|Explicit synthetic depletion coefficients
```

`band`: start/stop/points/output phase and relative-comparison floor in volts.
`audit`: voltage derivative step and allowed actual junction peak perturbation.
`thermal`: refuse configured resistor thermal feedback (default mandatory row),
or explicitly accept `frozen` coefficients. Neither setting solves thermal feedback.
`diode`: owner/Cj0 F/Vj V/M/FC/TT s/min V/max V/max Hz/basis.
One specification per existing diode. Bounds apply at the internal junction.

At most 64 diodes, 16384 retained diode-frequency cells, 128 input lines, 128 Ki
characters and a conservative common-bias/paired dense work estimate <=2e8.
Bounds are defensive resource limits, not an accuracy or real-time guarantee.
Load/save validates grammar; it does not validate calibration or solve the circuit.
Request edits and circuit runtime changes cancel/invalidate retained results.
The shared worker publishes only complete epoch-matching reports. Open plot
windows are immutable historical snapshots and are not live circuit predictions.

## Readback and APIs

- `DiodeChargeAc.Run`: explicit source, same-bias paired sweep and branch ledger.
- `DiodeChargeAcText`: strict parse/format; no silent omitted model defaults.
- `DiodeChargeAcReport.ToText/ToCsv`: validated replay of charge, derivative trials,
  phase, power, current and sampled extrema. CSV protects free text cells.
- `DiodeChargeDiagnostics`: disjoint groups of retained samples (not integrals),
  current ratio wC/g, Rs attenuation, effective terminal capacitance, impedance,
  internal equal-current and series-shielding characteristic frequencies. These
  frequencies are local algebraic diagnostics, NOT a calibrated device bandwidth.
- `DiodeChargeCharacteristic.Sample`: bounded constitutive Q/C curve with retained
  derivative disagreements. Does not certify those voltages as circuit bias points;
  direct mathematical evaluation does not waive conduction-model validity.
- `DiodeChargeLocalSensitivity`: analytic derivatives of terminal Y at FIXED DC
  junction bias with respect to C, g, Rs, Cj0 and TT. Normalized real parts are
  magnitude elasticities, imaginary parts phase radians per fractional change.
  Optional central-difference audit is callable but not invoked by the agent.
  Not total circuit sensitivity or uncertainty: changed coefficients normally
  require a new DC solve. No coefficient distributions/covariances are inferred.

Workbench request controls include load/save, solve, sampled response viewer and
CSV export. Viewer has actual-data log-frequency plots for paired output magnitude,
complex/relative delta, phase difference, maximum junction excursion, total AC
perturbation dissipation and original MNA residual. Floor-undefined values are
plot gaps. No line through gaps and no invented zero/dB floor. Principal phase
can wrap: this plot makes no unwrapped group-delay claim.

Peak budget, declared charge window and existing conduction window are separate
checks. Violations are retained and visibly flagged, never clipped. Even passing
all three is not proof of small-signal nonlinear accuracy. Relative response change
is a model comparison, not calibration error. Sampled extrema are not continuous
band maxima. No adaptive convergence/error-bound claim is made.

No reverse recovery, charge transient, avalanche, flicker/trap noise, distributed
transit dynamics, high-level injection, thermal fluctuation feedback, geometry
scaling or temperature-dependent charge-coefficient calibration. Existing
memoryless diffusion-noise results do not automatically extend to this network.

## Verification status

2003 nonblank/noncomment new production lines in 14 files; excludes shared
integration, tests and docs. `DiodeChargeAcTests` registered for owner execution:
closed-form depletion/integral/continuation, TT derivative, endpoint/join audit,
constitutive replay, request roundtrip, ideal voltage driven exact internal-Rs
current, complex power sign/closure, local sensitivity finite-difference identity,
phase tamper detection and explicit bound refusal.

Agent performed source syntax parsing, member/assignment scans, XAML XML/unique
names/new-handler checks and whitespace diff checks only. NO build, CI, executable
tests or tools/static_checks.py. These scans cannot establish compilation, runtime,
UI rendering or numerical correctness. Existing owner run evidence predates this
package. Full original laboratory scope and Windows integration review remain open.
