# Analysis-copy terminations with a recomputed common operating point

## Why a separate workflow

LOADED_TWO_PORT.md solves source/load loading of an already linearized Z matrix.
It intentionally cannot change the original DC bias. This package supplies a
separate terminated-circuit solve rather than relabeling that limitation away.
Source and load branches are stamped into an analysis-only copy of the original
unexpanded circuit, compiled with its material models, and included in a fresh
common DC operating point. That accepted point supplies both diode conductances
and nonlinear material charge/flux derivatives for subsequent AC analysis.
No authoritative graph, part values, project schema or rendered scene is edited.

## Stamped circuit

Input and output use the existing explicit positive/negative port terminal fields.
The source is an ideal voltage source at a private node, referenced to input
negative, followed by series R, optional L and optional C to input positive. Load
is series R, optional L and optional C from output positive to output negative.
Source/load values reuse the explicit termination controls. C=0 omits the
capacitor, L=0 omits the inductor, R is strictly positive. The additional source
DC is separately explicit (default 0 V, bounded +/-1e6 V).

Private names are collision-checked against existing net, primitive, diode and
value-owner identities. Missing port nets/null primitives are rejected. Passive
material expansion retains its own existing collision guards. A source/load
series resistor provides a physical branch-current readout, not a dummy zero-ohm
measurement short. DC readbacks require a real solved row or declared ground;
missing rows are never interpreted as zero volts.

DC capacitors are open and DC inductors short. Existing independent source DC
values remain active, so the additional source can load or oppose those drives.
Contradictory/floating operating points refuse instead of inventing gmin/leakage.
A required-bias option in BiasedAcCircuit performs this same accepted operating
point even in purely linear circuits, and retains its readback. Its default is
false, preserving ordinary AC-coupled linear analyses that need no DC solve.

## AC observation and normalization

A single added source has explicit unit AC phasor; all original independent AC
sources are explicitly zero. This is a one-volt RMS infinitesimal transfer basis,
NOT a large-signal physical drive. Four deterministic readout solves per frequency
measure Vinput, Vload, voltage across source R and voltage across load R. The latter
two yield branch currents directly. Both source and load RLC equations are checked
with relative residual <=1e-8. Full small-signal real-power closure is checked at
the same threshold. Negative net network absorption remains signed, not clamped.

Report includes terminated input/output DC voltage, both DC branch currents,
accepted residual, every diode bias/tangent, per-frequency RMS phasors, input/load/
source-R/network power, transducer gain and residuals. Pavailable=1/(4 Rsource).
The original small-signal circuit, including its suppressed source impedances,
is the network for power accounting; these powers are NOT total DC+AC dissipation.
Zero gain has undefined finite dB. Reference port resistances are descriptive and
do not substitute for actual source/load stamps.

## Bounds, UI and lifecycle

3..513 frequency samples use the existing sweep grid; topology <=8192 original
nets/primitives, <=64 diodes. Preflight work is (100+4*N)*order^3 <=2e8, including
expanded material nets/inductor and voltage-source branches. Existing assembly,
operating-point and model-validity refusals remain. Cancellation is checked around
bias and between bounded solves; the inner operating-point solver is not itself
interruptible. No time-based responsiveness guarantee is claimed.

The panel has a separate acknowledgement and run/export buttons. It uses current
port/RLC/sweep controls and new added-source DC, not a cached Z sweep. Existing
probe/generator/PSU policies, snapshot, shared busy, epoch and cancellation guards
remain in force. A DC failure blocks the whole result. Frequency failures retain
explicit rows with empty numeric CSV cells. Cancellation publishes no partial
new report. Invalidation clears the export. Schema24 remains unchanged; settings
are analysis requests, not new persisted physical parts.

## Limits and verification

Not a physical scene insertion or nonlinear transient source/load model. No source
regulation, self-heating/thermal iteration, added termination noise, calibrated
material coefficients, propagation, RF calibration or stability/causality claim.
DC readbacks and equation/power consistency do not establish model accuracy.
The full original laboratory work order remains open.

Registered RebiasedTerminationTests covers analytic terminated DC/AC dividers,
branch-current signs, RMS gain, input graph immutability, changed diode operating
point/derivative, series-C DC blocking with AC coupling, retained original DC and
suppressed original AC, default versus required bias, cancellation and qualified
export. Tests were written and registered, NOT executed. Source member/assignment
checks, changed C# syntax trees, XAML XML/name/handler inspection and diff checks
only. No build, CI, executable numerical or Windows acceptance was performed.
