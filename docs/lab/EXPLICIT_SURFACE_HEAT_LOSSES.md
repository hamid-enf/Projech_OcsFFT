# Explicit gray-surface radiation and constant-h convection

## Physical model and required inputs

Mixed resistor/diode thermal workflows now optionally include explicit per-owner
surface losses to the node's existing fixed ambient:

    Qrad = epsilon*sigma*A*(T^4-Ta^4)
    Qconv = h*A*(T-Ta)
    dQsurface/dT = 4*epsilon*sigma*A*T^3 + h*A

sigma=5.670374419e-8 W/(m2 K4). Fourth-power difference is factored as
(T-Ta)*(T+Ta)*(T*T+Ta*Ta), retaining tiny near-ambient heat flow without subtractive
cancellation. Signed flux is outward; a colder body receives heat. Passive
surface derivative and exchange entropy production are finite/nonnegative.

Assumes a diffuse gray surface facing a large isothermal enclosure at node ambient,
unit view factor and constant emissivity. Convection h is an explicit constant,
not an airflow/orientation/fluid correlation. Area, emissivity, h and basis must
be supplied by the user, never inferred from visual geometry. These are generic
heat-transfer equations, NOT manufacturer-calibrated package coefficients.

CRITICAL: these are ADDITIONAL parallel heat paths beside configured theta.
If theta already includes measured/effective convection/radiation, adding them
will double-count loss. UI and reports warn explicitly; the user must justify
separate paths. No automatic subtraction/reinterpretation of theta is attempted.

## Three connected analysis paths

Mixed equilibrium now uses target=Ta+theta*(P-Qconduction-Qsurface), with analytic
surface derivative included in numerical diagonal scaling. Acceptance remains the
actual unscaled thermal residual. Node ambient heat and global energy bookkeeping
include theta plus surface paths; internal conduction stays separately conservative.

Local dynamic linearization includes analytic surface derivative on cooling
DIAGONALS, alongside ambient conductance and link Laplacian. It does not finite-
difference an already counted surface derivative into electrical dP/dT. Static
susceptibility consequently includes the additional cooling stiffness.

Quasi-static-electrical thermal pulse evolution evaluates surface loss at every
actual nonlinear trial and includes it in BE heat balance and iteration diagonal.
Accepted trajectory retains per-node surface flux. Separate audit recomputes
radiation/convection at every actual accepted temperature and partitions cumulative
ambient heat into radiative, convective and other sinks using the SAME BE endpoint
quadrature. This is algebraic/energy consistency, NOT independent truncation-error
or physical accuracy validation. Fixed zero-theta sinks at node ambient have zero
surface flux and still remove their remaining heat.

Empty surface list preserves previous behavior. Diode-only thermal and diode-only
thermal/noise comparison do NOT read mixed-mode surface settings; their independent
scope remains explicit. No automatic project/model/scene temperature changes.

## Requests and reports

Strict optional multiline request:

    owner|area_m2|emissivity|h_W_per_m2K|explicit basis

Area (0,1e6] m2, emissivity [0,1], h [0,1e9] W/(m2 K); both mechanisms zero rejected.
At most one boundary per configured mixed thermal owner and <=64 owners. Empty
basis, unknown/duplicate owners and nonfinite parameters reject. Temperature law
supports (0,3000] K; existing node validity bounds remain tighter where declared.
Text <=128 Ki characters, <=256 lines, exactly five fields and invariant SI numbers.
Blank/comment lines allowed; pipes/newlines inside fields unsupported. Canonical
formatter refuses lossy comment-leading/whitespace-padded owner encoding. Request
file byte cap 1 MiB, followed by parser limits. Loading checks syntax only; actual
owner membership is checked by analysis. No measured/evidence status is inferred
from successful file import.

Shared mixed UI snapshot/worker/busy/cancel/epoch/export machinery is reused for
all three paths. New request load/save buttons preserve assumptions separately;
no project schema change (24). Reports retain surface basis/parameters, per-common-
solve radiation/convection/total/derivative, flux/entropy audit, and full trajectory
mechanism energies/time series. Labels spreadsheet-safe and numeric formatting
invariant. No source coefficients are silently fabricated.

## Verification status and remaining limits

Registered ThermalSurfaceTests covers Stefan-Boltzmann law/analytic derivative,
near-ambient cancellation, colder-body signs/entropy, strict request roundtrip,
analytic convection-reduced equilibrium, local decay cooling coefficient,
trajectory mechanism energy partition, inert/duplicate model refusal and original
state immutability. Tests written/registered NOT executed. Only source member/
assignment, changed C# syntax, XAML XML/names/handlers and diff checks performed.
No build, CI, executable numerical or Windows acceptance.

No view-factor geometry/radiosity between surfaces, spectral or temperature-
dependent emissivity, near-field radiation, convection/CFD correlations, spatial
heat PDE, calibrated accuracy or stability proof. Quasi-static electrical and BE
step-error limitations remain. Earlier blanket radiation/convection exclusions
are superseded ONLY for these explicit additional boundary models in the mixed
paths; full original laboratory work order remains open.
