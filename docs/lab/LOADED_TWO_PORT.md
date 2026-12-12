# Explicit source/load RLC termination of solved two-port matrices

## Scope

Adds a small-signal loading calculation to the current-circuit two-port sweep.
This is a real solve of the terminated 2x2 complex system, not a decorative load
setting or a matched-S21 approximation. The original Z matrices remain unchanged.
The external terminations are NOT inserted into the scene and do NOT change DC
bias. The UI requires explicit acknowledgement of this restriction and the
infinitesimal normalization. A physical termination that changes diode/material
bias requires a separate consistent operating point; this tool does not supply it.

## Model and equations

Both source and load are explicit series RLC impedances:

    Z(f) = R + j (2*pi*f*L - 1/(2*pi*f*C))

R must be positive, at most 1e12 ohm. L and C are nonnegative finite SI values
at most 1e6. C=0 means capacitor omitted, not an actual zero-farad part. L=0 means
inductor omitted. No ideal short source, purely reactive source or active
termination is silently assigned finite available power. The network itself is
not forcibly projected to passive, and negative absorbed power is retained.

With both port currents entering the network and a 1 V RMS open-circuit Thevenin
source at port 1:

    (Z11+Zsource) I1 + Z12 I2 = 1
    Z21 I1 + (Z22+Zload) I2 = 0
    V1 = Z11 I1 + Z12 I2
    Vload = Z21 I1 + Z22 I2 = -Zload I2

The 1 V basis is normalization only, not a physically permissible large-signal
diode drive. Results scale linearly in infinitesimal source voltage and
quadratically in power. All phasors are RMS, so power is Re(V conj(I)), with no
extra half factor.

Pavailable=1/(4Rsource), Pload=|I2|^2 Rload and GT=Pload/Pavailable. Operating gain
is Pload/Pin only if Pin>0. Zero GT has undefined finite dB. Loaded input impedance
and reflection against the original real port-1 reference are reported when
numerically defined; source/load reflections use their corresponding references.
No available-gain optimization, conjugate-match synthesis or stability-circle
claim is made.

## Numerical diagnostics and reporting

The matrix is normalized by its largest entry magnitude before determinant
calculation. Normalized determinant magnitude <=1e-12 refuses. The report retains
the normalized infinity-norm condition estimate; determinant alone is not a
condition-number certificate. Every successful result checks both complex source/
load equations and independently checks real/reactive power closure. Relative
residuals above 1e-8 refuse. Reactive closure is normalized by the combined absolute
real and reactive power scale to avoid a meaningless division by near-zero net
reactive power at resonance. These are consistency diagnostics, not physical
accuracy evidence.

Real power closure is Pideal_source=Psource_R+Pnetwork_absorbed+Pload. Reactive
closure includes source X, network and load X signed vars. Inductive absorption
is positive and capacitive absorption negative. Original failed frequencies,
missing Z, inconsistent observation metadata, near singularity and arithmetic
failures retain explicit per-frequency refusal rows. Aggregates describe only
successful sampled points, not a continuous-band extremum. A fully refused sweep
has no fabricated gain maximum. Cancellation publishes no partial new campaign.

The UI works from the current captured sweep with shared busy/cancellation/epoch
policies and a reference-identity guard. Circuit invalidation clears the loaded
export. Controls are analysis requests, not persisted circuit physics; schema24
is unchanged. CSV contains all solved/refused rows, source/load models, power,
complex phasors, conditioning and residual diagnostics, followed by the original
sweep/qualifications. Refused rows have blank numeric cells, not apparent zeros.

## Exclusions and verification status

No DC rebias, large-signal operation, instrument regulation, termination self-
heating/noise, cable propagation, RF calibration/de-embedding, broadband stability,
causality or passivity certification. Original probe/material/diode restrictions
remain in force. The full original work order remains open.

Registered LoadedTwoPortTests covers an analytic resistive Z network, entering-
current polarity, RMS power normalization, available-source gain, loaded Zin,
frequency-dependent L/C, complex power closure, zero coupling/dB, singularity,
partial original sweep failure, cancellation and unsupported zero-R termination.
Tests are written and registered, NOT executed. Source member/assignment checks,
changed C# syntax trees, XAML XML/name/handler inspection and whitespace checks
only. No build, CI, executable numerical or Windows visual acceptance was run.
