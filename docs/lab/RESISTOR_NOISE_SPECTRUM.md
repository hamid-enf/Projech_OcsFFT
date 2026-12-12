# Finite-band resistor-noise spectrum and receiver weighting

Continuation after d27e6a3. This integrates the previous single-frequency Johnson
noise work into a reusable spectral path. Schema remains 24; controls are session
analysis fields. No executable testing/build/CI/Windows acceptance is claimed.

## Implemented path

`ResistorNoisePlan.Create` compiles the physical network at configured ambient and
solves the common diode/material DC operating point ONCE. It retains the linear
small-signal circuit and a separate list of physical noise generators:

- positive compiled resistor: one-sided Si=4*k*T/R A^2/Hz, unit Norton transfer;
- voltage-source series resistance: Sv=4*k*T*Rs V^2/Hz, unit series-voltage transfer;
- diode derivative resistances are NOT treated as physical Johnson generators;
- exact-zero ideal resistances do not acquire numerical-short resistor noise.

All original independent sources have zero AC in every noise-transfer solve.
Configured DC source values still determine diode/material bias. No unit AC noise
test source re-biases the circuit: it is a derivative transfer, not a finite-current
experiment. Wire/contact/probe/ESR/DCR/leakage/absorption resistances participate if
present in the supplied physical netlist, as in the previous whole-circuit audit.

The single-frequency audit now reuses this SAME kernel instead of maintaining a
second implementation. A zero-noise-source network is still solved/validated: an
invalid measurement or singular circuit must not become a successful zero-noise
result merely because the generator list was empty.

The plan copies its graph/list structures. Parameters/models are treated as the
existing immutable-value snapshot convention (validity metadata is not deep-frozen).
The caller must not concurrently mutate ParameterSpec validity fields while using
one plan. UI snapshots use parameter replacement rather than in-place field edits.
Synthetic transfer sources have unique owners and create no new electrical nets.
Transfer lists are generated as needed, not stored as N full copies of an N-element
network. No random numbers or invented waveform samples enter a scope acquisition.

## Spectrum and integration

`Integrate(start, stop, oddPoints, measured, reference, receiverPole)` samples an
odd logarithmic frequency grid (3..4097 points), retaining EXACT requested endpoints.
Each sample contains PSD (V^2/Hz), ASD (V/sqrt(Hz)) and cumulative in-band variance.

Variance is numerically integrated over LINEAR frequency:

    variance += (f[i]-f[i-1]) * (PSD[i]+PSD[i-1]) / 2
    output RMS = sqrt(variance)

Using a trapezoidal rule on log(f) without the Jacobian would have wrong units and
would under/overcount bandwidth; that is deliberately NOT done. Each physical
source's variance is integrated separately. Independent variances add; individual
RMS values do not. Sorted per-primitive integrated contributions remain available.

Receiver pole 0 means disabled. A positive pole applies ideal first-order POWER
weight 1/[1+(f/fc)^2] before integration. A reciprocal form avoids overflow for
large f/fc. This is analytic post-network weighting, not the actual scope receiver
pipeline, a calibrated instrument response, or extra loading. Loading already
comes from the supplied actual probe/scope circuit model. A scope receiver pole
must not be counted twice by passing a prefiltered electrical network uncritically.

Every second point also supplies a nested coarse quadrature. The report gives the
absolute fine/coarse VARIANCE difference in V^2. It is a diagnostic, NOT a guaranteed
integration error bound, automatic convergence certificate, physical model error
or accuracy percentage. BOTH grids can miss a narrow high-Q peak. Refine, inspect
band/resonances and compare when executable acceptance begins.

Only the finite requested band is integrated. There is no fabricated DC tail,
infinite-frequency extrapolation or assumption that unmodelled spectra vanish.
Model frequency validity is checked at every sample. Crossing it refuses the
whole spectrum rather than silently returning a truncated successful integral.

## UI / export / cancellation

Circuit Analysis now offers odd sample count and optional receiver pole alongside
its existing AC sweep bounds, a noise integration button and a CSV export button.
The existing Cancel audit button also cancels noise work. The same busy gate
prevents parallel audit/spectrum publication. Results/export are invalidated by
runtime/document epoch changes and are not published after cancellation. Checks
occur between frequency/source work units; LU/Newton itself is not interruptible.

Background work captures graph, primitive/value lists, diodes, ambient, measurement
and band before scheduling. A finite-band solve budget is checked before sweeps;
bias also has a dense-work guard. These estimates are NOT a performance guarantee.
No partial successful spectrum is returned after cancellation/refusal/nonfinite
integrals. The UI does not change circuit state, source settings, clock, thermal
history or accepted scope captures while calculating a spectrum.

Invariant CSV contains requested-band spectrum, cumulative variance, per-primitive
integrated variances/RMS, ambient, receiver pole, total RMS and quadrature diagnostic
with physical limitations. It is not a project file or complete reproducibility
bundle; save the circuit as well to retain source/model/bias parameter definitions.
Text IDs are escaped/quoted and formula-like IDs are prefixed for spreadsheet safety.

## Added verification specifications — registered, NOT executed

`ResistorNoiseSpectrumTests` specifies:

- white resistor finite-band variance = 4*k*T*R*(fstop-fstart), exact endpoints;
- first-order receiver analytic arctangent band integral and PSD power weighting;
- cumulative variance monotonicity and agreement with integrated primitive totals;
- RC finite-band arctangent solution and approach to kT/C as band is expanded;
- smaller coarse/fine differences and actual smooth-spectrum error on refinement;
- unchanged one-frequency RC PSD and shared audit/spectrum results;
- nonlinear dielectric + diode common bias with source Rs, without treating diode
  differential resistance as an independent thermal-noise resistor;
- original-document preservation, invariant export/units/limitations, cancellation,
  invalid/even point count, infinite band, negative pole and frequency-domain refusal.

No test was executed, no build/CI/static_checks.py was run. Source member/assignment
scans, changed-file syntax parsing, XAML XML/name/event-reference and whitespace
checks are source evidence only.

## Physical boundaries / unfinished original requirements

Uniform AMBIENT temperatures only. No electrothermal DC equilibrium or inheritance
of running resistor temperature. No shot/flicker/excess/dielectric/core/correlated/
quantum noise, time-domain stochastic transport or semiconductor charge/recovery.
No calibrated receiver, source bandwidth/control-loop noise or complete uncertainty
propagation. Generic diode/material frequency response remains a local implemented
model, not manufacturer validation. Hysteresis/losses/material data, complete routing/
graphics/reference acceptance and Windows verification remain open. This package
neither completes the full original request nor supports an overall realism percent.


## Optional electrothermal DC follow-up

`ELECTROTHERMAL_DC_AND_NOISE.md` adds an opt-in configured-resistor DC equilibrium
solve. Hot main-resistor temperatures and R(T) then feed noise/spectrum/export;
unbound resistors stay at ambient and temperature is frozen during AC. The
default path and old uniform-ambient assumptions above remain unchanged unless
this option is enabled. This is not dynamic electrothermal impedance/noise.
