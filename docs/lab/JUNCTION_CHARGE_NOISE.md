# Junction charge / two-channel white-source noise

## Delivery and boundaries

2042 nonblank/noncomment new production lines across 15 files, excluding shared
integration, tests and documentation. Optional workflow; existing memoryless noise,
ordinary AC and transient solvers are unchanged. Schema24 unchanged. The shared
charge-network builder gains a no-capacitor option so both compared networks have
identical internal Rs/junction topology and a single accepted common DC bias.

This is **white low-frequency independent-carrier noise propagated through explicit
junction capacitance**, not calibrated broadband semiconductor noise. An explicit
user white-source ceiling is mandatory and independent of the charge-model ceiling.
Their intersection limits the band. Neither ceiling proves a manufacturer's device
is valid there. Every diode requires n exactly 1, including depletion-only models.
No recombination/Fano factor or high-frequency carrier correlation is invented.

Fresh common DC bias and analytic charge/h/h2 audit follow DIODE_JUNCTION_CHARGE_AC.md.
Charge parameters, Is and Rs remain user-attributed inputs. Configured diode model
temperature is fixed. Physical passive resistors use the configured ambient. Any
configured resistor thermal feedback requires explicit frozen acceptance or refuses;
there is no equilibrium solve, thermal fluctuation noise or electrothermal coupling.

## Internal independent sources

- Junction shot: 2q*(If+Ir) A²/Hz across internal gj||C, NOT 2q*abs(Inet).
- Diode internal Rs: Norton 4kT/Rs A²/Hz across the actual Rs branch at diode T.
- Physical compiled resistor: Norton 4kT/R at ambient T.
- Explicit voltage-source series resistance: series 4kTR V²/Hz via that source's
  mathematical unit voltage excitation. Other independent-source AC drives are zero.

Only physical sources are enumerated. No Johnson source is attached to diode or
nonlinear storage differential resistors. Do not add terminal-audit densities back
into the network: they are diagnostics of the SAME sources, not extra noise.
A source's same random fluctuation reaches both channels coherently; different
listed sources are assumed statistically independent. Reference and polarity are
explicit. Source-normalization phasors are mathematical 1 A/V, not physical large
signals, and no peak-phasor 1/2 factor belongs in a one-sided noise PSD.

At each sample both networks solve each independent source, with original unscaled
complex MNA residual <=1e-8. Charged network retains junction C; memoryless paired
network omits only that C. No terminal attenuation shortcut and no invented gmin.
Work estimate includes common DC and both sets of full source solves; <=2e8 dense
work units, <=256 sources, <=16384 retained source-frequency cells, <=64 diodes.
Limits are resource guards, not real-time or accuracy guarantees.

## Two-channel algebra / quadrature

Receiver A/B use independent ideal first-order poles (0 means unity), with COMPLEX
phase retained. Sab=Ha*conj(Hb)*S. Auto PSDs and cross PSDs sum over independent
sources. Differential PSD is computed from |Ha-Hb|²*S directly, not subtraction of
nearly equal auto/cross values. Check differential identity and positive-semidefinite
2x2 spectra. Coherence undefined at zero auto power; nonzero cross with zero auto
refuses numeric underflow. Tiny above-unity roundoff is capped only after checking.

Positive log grid, odd 3..257 samples. Trapezoidal integration is on LINEAR Hz.
Nested coarse integral uses every other point, including both endpoints. Fine/coarse
discrepancy is not a rigorous error bound or model uncertainty. Integrated complex
cross covariance/coherence are positive-frequency finite-band diagnostics, not an
estimator of sampled acquisition covariance, delay or global stochastic stability.

`JunctionNoiseBands` subdivides the retained piecewise-linear PSD/cross PSD and
integrates interpolated edges; subband sums close to the whole band. Interpolation
adds no frequency evidence. `JunctionNoiseQuantiles` locates frequencies containing
10/50/90% of that finite-band variance using the integrated linear PSD within each
interval; these are NOT amplitude probabilities or calibrated device bandwidths.
Zero-variance channel quantiles remain undefined.

`JunctionNoiseTrace` selects unique sources, an owner or kind, sums PSD/cross PSD
before calculating coherence/phase, and integrates a reusable public trace. No
averaging source coherence/RMS. Owner and kind attribution APIs retain independent
source counts and separate shot from internal Rs. `JunctionNoiseComparison` reports
relative/dB model differences and real channel correlation; zero denominators are
undefined, no invented dB floor. These differences are not calibration errors.

`JunctionNoiseTerminalAudit` computes each diode's local short-circuit Norton noise
with exact complex junction shielding. At exactly zero junction bias the source
pair must satisfy 4kT Re(Yterminal), including the Rs loss term. Under bias the
same thermal quantity is only a reference, not an expected identity. This audit
is not an additional independent source or a whole-circuit equilibrium certificate.

## Request

```
band|100|100000|33
outputs|n|n|g
receiver|0|0
white|n1-independent-carriers|1000000
audit|1e-6
thermal|refuse
basis|Synthetic low-frequency white independent n1 carrier assumption
diode|d|1e-9|1|0|0.5|0|-0.1|0.6|10000000|Explicit synthetic constant depletion capacitance
```

Requires existing output nets n/g and diode d. Equal A/B output nets are deliberately
allowed for common-channel cancellation checks. Different receivers then produce a
nonzero differential PSD. Pipe grammar and all singleton rows are mandatory. Diode
row matches charge AC: owner/Cj0 F/Vj V/M/FC/TT s/min V/max V/max Hz/basis. At most
128 input lines / 128 Ki characters. Load/save roundtrips explicit assumptions;
loading is not a circuit solve or calibration endorsement.

Workbench provides request import/export, solve, full CSV and actual-data viewer.
Shared busy/cancel/epoch rules prevent stale worker publication. Runtime changes and
request edits invalidate cached exports. Existing opened viewers are historical
snapshots, not live circuit predictions. Probe loading respects the selected mode
and request reference; dual receiver channels do not silently add a second probe.

Viewer supports each independent source or total: A/B/differential ASD, signed cross
real/imaginary PSD, coherence, principal cross phase, cumulative channel/differential
variance. Log frequency, linear ordinate; undefined values form gaps. Principal
phase may wrap and is NOT group delay. CSV retains all raw unweighted complex
transfer columns, source densities/units/temperatures/provenance, charge models,
derivative trials, fine/coarse integrals, source contributions, comparisons, local
terminal audits, variance quantiles and subbands. Free-text CSV cells formula-escape.

Gaussian/noise amplitudes are not bounded deterministically. This workflow makes
no peak-excursion/linearity guarantee from finite RMS. No transient recovery,
avalanche/flicker/excess/trap/quantum noise, calibrated receiver/acquisition chain,
white-source DC-to-infinity extrapolation or manufacturer RF qualification.

## Verification status

`JunctionNoiseTests` registered, NOT executed: complete zero-bias 4kT Re(Z) network
identity vs closed form; local 4kT Re(Y) terminal identity; identical-channel exact
cancellation/coherence; complex receiver phase and unequal-receiver difference;
white memoryless finite-band integral; interpolated subband closure; variance
quantiles; trace and owner/kind attribution; explicit request roundtrip; non-unity
emission refusal; source duplication refusal; retained phase tamper and cancellation.

Source-only C# syntax/member/definite-assignment scans, XAML XML/unique names/new
handlers/shared invalidation and whitespace checks performed. NO agent build, CI,
executable tests or tools/static_checks.py. Source scans do not establish successful
compilation, numerical correctness or WPF rendering. Owner prior run evidence does
not cover this package. Full original lab scope and Windows/master review remain open.
