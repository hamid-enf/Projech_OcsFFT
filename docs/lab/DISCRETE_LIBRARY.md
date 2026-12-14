# Discrete R/C/L/diode/LED library — scope and current limits

## Owner scope correction

This phase is about resistors, capacitors, inductors and diode families (including LEDs), not IC expansion. The placement flow is now family → supported physical technology/model → explicit parameter review → the existing graph/value/physical-seat placement transaction. Family/filter changes in the picker do not silently select a replacement. Cancel before placement leaves the circuit unchanged. Source modules bypass the discrete picker.

The new entries are **generic educational technology profiles, not exact manufacturer ordering codes or datasheet-calibrated parts**. Their finite coefficients and dimensions are explicitly declared estimates. This delivery does not complete the owner's exact-part-number/mechanical-and-electrical evidence requirement. The source-qualified IC CAD browser remains separate and does not satisfy that requirement for these passives.

## Implemented additions

13 selectable supported generic profiles were added alongside the original 10 definitions:

- Resistors: axial wirewound; rectangular cement-enclosed wirewound.
- Capacitors: class-1 ceramic disc; polyester film box; polypropylene film box; polarized tantalum bead.
- Inductors: radial drum core; toroidal wound.
- Diodes: silicon rectifier; Schottky rectifier forward approximation; glass-body switching diode.
- LEDs: green 5 mm and amber 3 mm electrical junction illustrations.

No Zener/TVS/avalanche part is advertised as supported by a forward-only junction. Reverse breakdown, reverse recovery, charge storage and optical calibration are not silently enabled by a family name. The generic material labels and declared geometries are not standards/manufacturer qualification claims.

Each R/C/L profile carries an explicit supported lumped equivalent into `PartValue`: series R/L, external-terminal C/R and capacitor dielectric-absorption branch. Profiles have distinct estimated coefficients, not merely renamed identical models. Existing definitions keep their original defaults and serialized identities. The explicit ideal choice still zeros parasitics. New definitions/coefficients use existing project serialization; no session-only model registration is required to reopen them.

A declared-equivalent impedance preview uses the same nominal linear topology and handles DC open/short explicitly, including capacitor inner leakage. It is not a full circuit solve, measured curve, frequency-validity certification, biased/thermal linearization or acquisition. Thermal/nonlinear/ambient laws must be handled by actual biased circuit analysis, not guessed by this preview. The ideal jumper preview remains ideal rather than acquiring estimated parasitics.

## Graphics and accepted endpoints

New package styles include axial rectangular enclosure, radial film box, radial bead, drum and toroid, with body shape, lead-exit side and insertion height using the same footprint record. Resistor bands are not fabricated on cement boxes; toroidal/drum windings are illustrative, not reverse-engineered turns or a magnetic design. Toroid winding/body extents are bounded by the declared envelope. Rounded disc/toroid lead exits meet the curved underside instead of stopping below the body with a visible gap. Generic dimensions are not toleranced manufacturer package drawings.

LED registration/accepted observation now covers all supported LED definitions, not only the original red entry. Lens body/emission uses the selected color; zero display level has no emissive contribution. It still uses the existing solved-data observation path, not a new wall-clock animation or optical model. Current and voltage overlays retain their persistent global switch, sign convention and original accepted endpoints.

Selected-component inspection adds family-specific interpretation: polarized capacitor reverse voltage, unknown versus exact zero current, terminal versus internal winding/capacitor quantities, and explicit absence of inferred magnetic flux/charge/temperature/calibrated light. Wire selection remains unchanged and does not open the right dock. Polarized-capacitor endpoint warnings cover the new tantalum profile as well as the original electrolytic.

## Local source capacitor model extraction

The passive capacitor editor can read a **local** numeric `.lib` file after explicit source publisher, HTTPS metadata URL, revision, permission basis and confirmation. It is not a general SPICE engine. There is no URL fetch, source execution, `.include` resolution, expression evaluation or automatic publisher authentication.

The accepted subset is an explicit two-terminal four-element network:

- `Rser`: terminal A to capacitor-positive internal node;
- `Lser`: terminal B to capacitor-negative internal node;
- `C1`: the two internal nodes;
- `Rpar`: the same two internal nodes.

Values must be finite positive literal SI decimal/scientific numbers. Suffixes, behavioral elements, arbitrary directives within the selected model, extra elements, changed topology and duplicate identities are refused rather than approximated. The selected source name is literal; no ordering code, suffix, manufacturer or package is inferred from it. The source byte SHA-256 and selected model/source metadata are retained in UserDefined parameter provenance. Importing a source does not grant manufacturer verification.

Series R/L may be commuted as a two-terminal linear equivalent; source internal-node identities are not preserved. Crucially, `Rpar` stays across the primary capacitor **behind** series parasitics, not across external terminals. This optional topology flag is preserved in the actual compiler, AC counterfactual/uncertainty clones and project save/reopen. The schema is now 26, so older builds reject a newer document instead of silently ignoring the changed topology. Earlier schema migration retains external-terminal leakage by default. Imported/editable values are displayed with roundtrip numeric precision so merely opening the editor does not round source coefficients.

Import returns staged values to the passive editor; normal Apply/place remains explicit. Imported source identity is electrical provenance only: the chosen generic mechanical package is NOT relabeled as the manufacturer's exact physical part. This distinction is intentional and leaves full source-qualified per-number placement unfinished, rather than fabricating package evidence.

## Source investigation receipt (not bundled model content)

Reviewed publisher-hosted repository metadata and native source:

- Würth Elektronik LTspice repository, pinned `1bee3b805fbf84138e07315c862fed2d44d68b33`:
  `https://github.com/WurthElektronik/LTspice-Library/tree/1bee3b805fbf84138e07315c862fed2d44d68b33`
- `sub/WCAP-ATG5.lib`: original-byte SHA-256 `4ff940f574dce2823bb0095c5b207b46930d75abafccdf6fcca83f536ae25e8f`; source header rev22b, 2022-11-18. Its literal capacitor network motivated the strict supported subset, not redistributed built-in coefficients.
- License terms PDF in that pinned repository: SHA-256 `fbc3c931b9d0fe687a9bd24e31a7428f0afb3846caab530bae4f25eca914fb49`. It grants a limited non-transferable/non-sublicensable license and contains as-is schematic/simulation-data requirements. Do not treat repository visibility as a permissive model redistribution license.
- Würth Elektronik EAGLE repository pinned `4092bba96627e81572d2171ac40e312768b9d9d0`:
  `https://github.com/WurthElektronik/Eagle-Library/tree/4092bba96627e81572d2171ac40e312768b9d9d0`
- `Passive Components/Capacitors/WCAP-ATG5.lbr`: SHA-256 `ba167b4b689b02e68d6a3584eb1b3d8b58f22b328de0902e2522c55d4b2c44c2`. Part-specific technology metadata and pin mappings were inspected. This is manufacturer-published CAD metadata, not newly reviewed primary datasheet evidence or a redistributed 3D model.

Original model/PDF/CAD bytes remain excluded cache research files, not committed assets. No extracted commercial coefficients are embedded in the new generic profiles. Source/license suitability remains a per-source matter, not something this importer grants.

## Verification and remaining work

`DiscreteLibraryTests` are authored and registered for the owner's combined run: family identity/defaults, generic-versus-ordering-code boundary, nominal/ideal equivalents, constrained synthetic source refusal, actual inner-shunt compilation, schema/provenance roundtrip, and original endpoint polarity/unknown-current cues. These fixtures were not executed. No build, CI, executable tests or `tools/static_checks.py` was run.

Outstanding: primary per-number datasheet acquisition and extraction for R/C/L/diode families; documented model validity and physical tolerance envelopes; manufacturer-qualified per-number physical/electrical binding; supported reverse/switching diode physics where needed; Windows layout/mechanical interaction and integrated owner execution. No whole-lab balance/readiness or manufacturer-calibration claim follows from this delivery.

## Extended conduction and educational assemblies (2026-12-06 checkpoint)

This checkpoint adds educational family rows, not qualified commercial ordering
codes. Schema 28 stores every junction-extension ParameterSpec, including its
provenance/value/frequency validity, explicit terminal interval and symmetric
clamp flag. Schema 27 documents remain migratable without invented extensions.

The optional conduction extension supports a monotone reverse exponential knee,
an explicit linear knee temperature coefficient, and externally imposed DC
photocurrent calculated from owner-provided incident W and responsivity A/W.
The symmetric TVS option replaces the forward PN law; it is not two paralleled
rectifiers. Analytic derivatives include series resistance. Beyond exponent 40
the reverse law uses explicit C1 linear continuation; the preview/export records
this numerical continuation rather than calling it measured avalanche behavior.
Accepted Newton/transient endpoints and biased AC respect terminal model bounds.

Junction operating sweeps partition Vterminal*I into I²Rs and Vjunction*I.
The latter is electrical power, NOT an optical/thermal heat ledger. Optical
energy, photon spectra and self-heating are not solved. Forward-only charge,
noise and thermal-derivative paths refuse unsupported extensions rather than
reusing incompatible Shockley-only derivatives. Extension coefficient frequency
bands are carried into biased-AC tangent resistors. Uncertainty does not silently
vary unsupported extension coefficients.

New package geometry includes air solenoids, ferrite rods, bobbins, laminated
cores, axial cans, coin cans, air-variable plates, ceramic trimmers and a dark
photodiode window. Ceramic bias and selected core saturation defaults use the
existing reversible Q(V)/flux(I) and energy integrals, not C(V)*V or L(I)*I.
Those numerical curves are educational estimates, not dielectric-grade or core
material certification. Variable components are edited electrically; their
mechanical angle does not silently control the electrical value.

Surface-mount examples in this checkpoint are explicitly **complete generic
SMD-on-leaded-carrier assemblies**. Their visible board, traces, pads and two
bottom pins explain breadboard insertion. Dimensions describe the assembly,
not a standardized bare SMD package. Source-definition schema 1 rejects using
one as a manufacturer-qualified bare commercial package. These assemblies do
not satisfy the remaining request for independent bare SMD mounting/routing.

Still unfinished: manufacturer-datasheet qualification of the requested part
numbers, bare SMD insertion infrastructure, multiwinding/coupled/common-mode
inductors, RGB multijunction LEDs, specialized varactor/PIN charge laws and
reverse recovery. Neither catalog size nor a new silhouette establishes those
capabilities. No builds or executable tests have been run by the agent.

## Reverse depletion and explicit material/bias views (schema 29)

The educational axial and SMD-on-carrier varactors now carry an attributed
reverse-depletion model (Cj0, Vj, M, minimum reverse voltage, frequency ceiling).
C(V)=Cj0*(1-V/Vj)^(-M), Q(V) and integral V*dQ/dV field energy share one law.
Near-zero charge/energy use cancellation-safe expansions. Forward trial
continuation keeps Newton finite and differentiable; accepted V>0 is refused.
This is NOT a PIN, diffusion-lifetime, forward-injection or recovery model.

The supported varactor requires explicit zero internal Rs. An external resistor
can model resistance; capacitance is not incorrectly placed across hidden Rs.
CircuitBuilder emits a typed charge primitive alongside conduction. Its required
law is recovered by passive compilation, transient launch and biased AC, even
when a caller omits an external binding list. Direct linear AC refuses an
unlinearized intrinsic charge primitive. Biased AC uses dQ/dV at solved bias and
retains the explicit charge frequency ceiling. Terminal bindings and accepted
readback sum conduction plus displacement; a diode-only current is not labelled
as complete varactor terminal current.

Schema 29 stores the full optional attributed depletion record; schema 28 remains
migratable without invented charge. The right junction editor preserves/edits
these coefficients, and library tabs expose reverse C/Q/energy, passive material
curves, and conditional impedance under explicitly imposed internal/terminal
bias. Constitutive previews do not claim to solve bias-source connectivity,
signal excursion, source/probe loading, hysteresis, self-heating or manufacturer
frequency/voltage ratings. Saved bare ideal C/L primitives are shown as ideal,
not silently assigned educational parasitics.

Additional physical families: aggregate two-cell supercapacitor module, downward
radial PET/PP film cylinders, explicit-bias X7R-like disc and ferrite toroid with
reversible saturation. Module C/ESR/leakage are aggregate parameters; no cell
imbalance/balancing electronics are inferred. Axial coil paths now reach both
lead stubs, and rotated package-box normals follow their geometry.

Still not complete: source-qualified requested commercial PNs, independent bare
SMD mounting, coupled/common-mode/multiwinding magnetics, RGB multijunction LED,
PIN carrier dynamics and reverse recovery. Educational varactor support does not
establish any of these missing capabilities. No agent build or executable tests.

## Four-terminal educational RGB (schema 30)

`led.rgb.common-cathode.educational` and `led.rgb.common-anode.educational`
now declare four ordered physical pins: red/common/green/blue. Adjacent spacing
is 2.54 mm, with a 7.62 mm outer span. The 8 mm lens, four lead roots, visible
color/index details and four insertion-target rings share this placement axis.
All four destination holes, occupancy and package envelope are checked. Commit
and rollback cover all four seats/nets; saved-seat validation accepts this exact
implemented topology rather than arbitrary multi-pin packages.

The compiler atomically creates independent `$rgb.{owner}.{color}` nonlinear
junctions. An unused color remains open; missing common is refused. Red retains
the main Is/n/Rs fields, while green and blue have separately attributed fields.
A direct single-diode evaluation refuses the four-terminal value. The RGB editor
reviews all three laws plus independent resistor-load fixture roots. A four-node
incremental conductance matrix and externally loaded tangent demonstrate shared
terminal KCL without creating an earth bond or claiming a solved bias network.

DC/transient lens display uses actual branch current per color. Endpoint CSV
retains accepted currents separately from retained-voltage-knot reconstruction;
the latter explicitly labels fixed-temperature law inference and trapezoidal
retained-knot summaries, not an adaptive-step work ledger. The relevant right
panel opens a read-only endpoint/trace view without advancing the bench clock.
Missing evidence clears the RGB emission instead of retaining old brightness.

These are educational electrical models, NOT manufacturer-qualified RGB parts.
The display's 20 mA reference is not a safe current rating. Spectrum, colorimetry,
white balance, luminous flux, optical power, shared junction heating, diffusion
charge and recovery are unavailable. PIN/recovery and coupled/common-mode/
multiwinding magnetics still require separate actual implementations.

## Shared-core magnetic assemblies (schema 31)

The coupled-inductor, common-mode-choke and three-winding educational entries
have four/six actual terminals, ordered w1.dot/w1.end, w2.dot/w2.end, optionally
w3.dot/w3.end. Their complete inline footprint, core yokes, multiple copper
windings, lead-root connections and dot markers follow the declared package.
Insertion checks every lead, all occupied holes and the whole package envelope.
Reversing the secondary convention changes mutual signs and the rendered coil
end connections without renaming document pin identities.

The constitutive matrix is Lij = Lprimary*ri*rj*k*si*sj off diagonal, and
Lii = Lprimary*ri^2. It is a rank-one shared magnetizing term plus strictly
positive diagonal leakage (0 <= k <= .9999). Secondary ratios share one explicit
coefficient. No ideal k=1 regularization or independent-inductor substitution is
performed. Each winding DCR is an actual resistor on a private derived node;
physical user nets are not mutated. Complete-group/marker/DCR checks refuse
partial or altered assemblies. The standard passive compilation stage is
required before solving these marked primitives.

BE/TR MNA adds cross-current companion terms, including mutual history. AC adds
signed off-diagonal j*omega*M terms. DC retains the existing solver's declared
inductor-short representation, not an invented transformer DC voltage ratio.
The transient energy total uses the complete shared quadratic field energy,
not the sum of independent self-inductor energies. Per-winding branch storage
readouts split shared energy equally ONLY for aggregate bookkeeping; local
winding work defects include reversible interwinding transfer and must not be
misread as independent losses. DCR dissipation remains in the resistor ledger.

Dedicated configuration exposes primary L, k, turns ratio, winding DCR and dot
orientation, with explicit imposed current/derivative, full impedance matrix,
isolated loaded-secondary fixture and open/short frequency comparisons. The
load fixture includes secondary-to-secondary mutual terms and uses RMS phasors.
Null secondary loads are open; zero loads are external shorts, with DCR retained.
None of these previews connects sources/loads to the bench or advances time.

The right dock shows/exports immutable accepted winding currents, inductive and
copper voltage drops, flux linkage, shared field energy and copper power. A
single-step witness is available only when two retained publications bracket
exactly one accepted step without a law boundary. It checks integrated flux and
the method-specific endpoint-power quadrature identity. BE defect is
0.5*deltaI^T*L*deltaI; TR endpoint-power defect is dt/4*sum(deltaI*deltaV), NOT
generally zero. Neither numerical quantity is core heat or physical loss.

These are linear educational equivalents, not manufacturer-qualified cores or
chokes. Saturation, hysteresis, frequency-dependent core loss, interwinding
capacitance, shared thermal evolution, material geometry calibration, insulation
withstand and mains safety remain unavailable. Common-mode versus differential
response depends on external current directions, not the selected family label.

## Explicit quasi-static PN injection storage (schema 32, source-only)

Two additional educational definitions, `diode.switching.diffusion.educational`
and `diode.rectifier.diffusion.educational`, attach an explicit attributed
`JunctionDiffusionModel` instead of inferring dynamic behavior from a name.
They use different generic axial body dimensions, glass/moulded finishes,
physical cathode bands, lead spacing, TT and background capacitance. Existing
footprint-driven lead formation and insertion checks remain authoritative.
These are not manufacturer package drawings or qualified ordering codes.

The actual compiler emits parallel conduction and intrinsic nonlinear charge
primitives on the same physical terminals. The model uses
`Q=Cbase*V+TT*Is(T)*(exp(V/nVt)-1)` and its analytic differential. Accepted
states must be inside the declared voltage interval AND below the conduction
law's true-exponential ceiling. Numerical forward continuation is available
only as a trial constitutive continuation, not accepted device physics. Internal
Rs must be exactly zero across its attributed bounds; use explicit external
resistance. Breakdown, optical drive, RGB and reverse-depletion extensions are
currently mutually exclusive with this law. The existing nonlinear-storage
BE-only contract remains; there is no silent TR approximation.

`DiffusionChargeEvidence` reports accepted conduction, displacement and total
terminal current, signed zero-reference charge, positive absolute mobile charge,
and the electrical constitutive storage integral. Unknown initial displacement
current stays unavailable. Terminal graphics use both compiled branches.
`DiffusionStepWitness` requires exactly one accepted unchanged-law BE interval;
it separates charge-equation residual, electrical storage change, conduction
work and the convex BE numerical work defect. Numerical defect is not heat.

The right settings dock opens a read-only inspection window containing explicit
imposed-bias tables, infinitesimal AC tangents, local coefficient derivatives,
accepted endpoint, one-step witness, original-step extraction and prescribed
periodic-voltage evaluation. Preview modes are labeled imposed, not solved.
Periodic evaluation uses analytic dV/dt, actual nonlinear Cdiff and conduction;
cycle summaries are sampled quadrature, not accepted solver history or datasheet
recovery tests. Each mode supports distinct CSV/report export without advancing
physical time or expanding the top transport dock.

`ReverseChargeExtraction` accepts only retained consecutive original BE step
indices and exact retained timestamp bounds. It checks physical conduction and
charge-voltage histories agree and reconstructs endpoint current by delta-Q/dt.
Integrated reverse terminal charge includes background displacement and leakage;
it is not exclusively mobile-carrier removal. Explicit tail thresholds describe
observed endpoints only: no invented interpolated crossing, future settling,
calibrated trr/Qrr, oscilloscope bandwidth or parasitic test fixture is inferred.

Schema 32 strictly persists all five attributed diffusion coefficients, rejects
unknown/duplicate/missing fields, and preserves earlier schemas without adding
charge to existing definitions. Junction editors preserve/configure the law.

Still absent: independent PIN carrier-population/lifetime state, intrinsic-layer
spatial transport and conductivity modulation, high-level injection, trapping,
snappy recovery, avalanche, temperature-dependent lifetime, and primary-datasheet
manufacturer qualification. A quasi-static PN model does **not** complete those
requirements. `DiffusionStorageTests` is registered but has not been executed;
this section describes source implementation, not compilation/runtime acceptance.

## Independent lumped PIN carrier control (schema 33, source-only)

`diode.pin.carrier.educational` now has a separate, explicitly configured
intrinsic-region population. It is not the previous quasi-static PN Q(V) law.
The compiler creates a private normalized carrier state `u=Q/Qscale` and a
coupled physical terminal law. No private state node is added to the document.

- `dQ/dt = Itransport - Q/tau`, with Q >= 0 and attributed maximum charge.
- Junction potential: `phi(Q)=nVt*ln(1+Q/Qeq)`.
- Neutral-region conductance: `Gbulk=Gseed+(mu_n+mu_p)*Q/Wi^2`.
- In reverse overdrive, multiply bulk conductivity by `Q/(Q+Qcut)` before
  combining it with explicit contact resistance. This smooth cutoff is an
  educational boundary/extraction regularization, not a calibrated tail shape.
- `Itransport=(V-phi)*Geffective/(1+Rc*Geffective)` and terminal current adds
  explicit ohmic leakage. A depleted state blocks carrier extraction but does
  not silently remove the declared leakage branch.
- Positive injection, reverse extraction, recombination and conductivity
  modulation depend on the retained independent Q, including in Newton's full
  terminal/state cross-Jacobian and its line-search residual. Scalar Shockley
  current is explicitly refused for this definition. Is is inactive; n sets
  the carrier-potential scale. It is not fitted to a manufacturer PN model.

The linear numerical state capacitor is NOT a physical capacitor. Its artificial
voltage/current/energy are excluded from physical branch KCL/work reports.
Physical diode carrier storage is instead
`U=nVt*((Q+Qeq)*ln(1+Q/Qeq)-Q)` with cancellation-safe small-Q evaluation.
Continuous terminal power separates carrier storage power `phi*dQ/dt`, contact
loss, bulk loss, recombination and leakage dissipation. Mixed storage/dissipation
work accounting now subtracts the explicit dissipative term before assigning the
BE convex storage defect. Numerical defect is not thermal heating.

Only BE state histories are supported. Live planning refines the maximum step
to minimum attributed tau/20; low-level fixed-step requests above that ceiling
are refused. This is a recombination sampling guard, not an accuracy certificate.
Adaptive step-doubling compares actual physical charge, using an absolute charge
tolerance derived from Qeq/Qcut, independent of numerical Qscale. Rejected trials
never change accepted carrier history, accepted clock or exported reports.

Circuit biased AC retains the complete carrier pole and terminal/state
cross-couplings. Dedicated imposed-DC preview independently solves bounded
carrier equilibrium and evaluates `Y=Iv+Iq*Fv/(j*omega-Fq)`. Raw numerical-state
capacitors cannot be passed off as AC electrical capacitors. Unstable/nonsteady
carrier bias and the empty-population zero-bias cusp (different one-sided
injection/extraction slopes) have no invented two-sided AC response. Circuit AC
with a zero fixed-Q conductance is explicitly refused rather than adding gmin.

Placement opens a dedicated carrier-coefficient editor; existing right-dock
junction settings use the same editor. A separate right-dock evidence window
checks configured values, compiled binding, physical terminals and accepted
carrier/terminal histories before export. Original-step history separates
extracted carriers, recombination, reverse terminal charge, electrical
dissipation, carrier energy and BE work/charge residuals. It cannot certify
recovery outside the retained window. No top transport area is expanded.

The generic ceramic axial package has metal end seals and a physical cathode
marker. The outer casing/lead footprint is not scaled from the microscopic Wi
coefficient. No body glow or synthetic spatial carrier-density picture is used.
Schema 33 strictly persists all fourteen attributed coefficients, including
an explicit low-field validity ceiling EmaxPIN. Accepted intrinsic drop/Wi must
remain below that ceiling; velocity saturation and avalanche are not extrapolated.
Previous project schemas migrate without silently giving old diodes PIN storage.

**Still not implemented/qualified:** a spatial drift-diffusion/Poisson solution,
nonuniform intrinsic-layer profiles, field-dependent mobility/velocity saturation,
trapping, high-field avalanche, lifetime temperature dependence, electrothermal
PIN feedback, microscopic contact physics, datasheet-calibrated timing, or a
manufacturer-qualified ordering-code model. This is a passive lumped low-field
charge-control approximation, not completion of those stronger requirements.
`PinCarrierTests` covers intended derivatives, passivity, compiler/private-state
isolation, coupled AC, carrier extraction, persistence and refusal paths, but has
only been written/registered, not executed.

## Literal multi-branch passive sources (project schema 34)

A source definition may now explicitly replace the seven-coefficient equivalent
with a finite native R/C/L topology. Source-definition schema 1 is unchanged;
schema 2 requires the `network` object. Positive literal branch values, exact
ports, connected topology, unique names, original-byte SHA-256 and an explicit
positive frequency interval are mandatory. Supported budgets are 96 branches,
48 nodes and 2048 inventoried local two-terminal subcircuits in an 8 MiB UTF-8
file. Definitions remain owner assertions, not authenticated manufacturer data.

The session source shelf provides **Attach literal native R/C/L topology**.
The selected local file must match the electrical-source digest already bound
to that exact identity. Select a native model exactly, extract/review, then
explicitly approve replacement. Legacy equivalent coefficients become zero;
the declared primary remains an identity label, not an extra electrical branch.
The importer does not evaluate expressions, follow includes, infer dependencies,
execute analysis commands, flatten subcircuits or reduce unsupported elements.
Global text/directives outside explicit subcircuits are refused. Only blank
lines, full-line star comments and semicolon trailing comments are ignored.
SPICE's case-insensitive `M` means milli; mega must use `meg`. Unknown suffixes,
behavioral elements, semiconductors, sources and mutual coupling are refused.
Original native source bytes are not bundled into the project or redistributed.

Compiled internal nodes are private solver-only nets. A native node named `0`
is NOT silently grounded. Native branches own all electrical storage and loss;
the normal terminal binding provides accepted current/voltage readback through
the existing passive result path. A zero-current owner marker adds no physical
energy or loading. The source's body dimensions, footprint style, lead diameter,
placement pitch and two external physical pins are unchanged. Changing a nominal
label cannot silently scale a distributed network; compilation refuses modified
legacy values. Existing placed instances are not rewritten by shelf adoption.

**View native topology** draws a connectivity diagram with distinct parallel
branches and exact-name/value tooltips. It is explicitly not a package drawing
or spatial field plot. The source receipt also lists structural DC observations:
capacitor-open paths, all-inductor port shorts, floating internal DC nodes and
inductor-constraint cycles. These do not manufacture missing leakage/current
splits or establish independent dynamic order or assembled-circuit solvability.

**Native branch power / storage** uses a strictly positive-frequency nodal solve
with exactly one RMS ampere as mathematical normalization, not an allowed current
rating. It reports complex terminal impedance, each branch's RMS phasors, complex
power, resistor loss and average C/L storage, plus KCL/power residuals. CSV rows
include exact native identity, source-byte digest, frequency and declared bounds.
Singular/nonfinite points are refused; no epsilon frequency or gmin is inserted.
The existing logarithmic source impedance table uses this literal topology too.
A scalar main-value Q(V)/flux(I) material plot is refused for a multi-state network.

Positive-frequency branch validity is carried into solver parameters. Exact DC
uses the mathematical R/C/L limit for operating-point initialization, not a claim
that a vendor fit characterizes physical leakage/bias behavior at DC. Pulse
bandwidth, fitting accuracy, tolerances/correlations, temperature/bias dependence,
core saturation, safety ratings, high-field effects and primary-datasheet/package
qualification are not supplied by the native parser or the one-ampere preview.

`DiscretePassiveNetworkTests` is written and registered, not executed. It covers
intended literal parsing/refusals, native source receipts, non-grounded internal
node `0`, no double-stamped main label, a hand-derived RC/RL impedance comparison,
RMS power/KCL checks, source geometry retention, stale shelf replacement and
project persistence. No build, executable tests, CI or `tools/static_checks.py`
was run. This increment does not finish the full physical/manufacturer acceptance
scope or establish Windows UI/runtime readiness.

The relevant right dock also offers **Native passive accepted branch endpoint**.
This reads the last successful paused publication, not the one-ampere preview.
It checks current compiled branch identities/values, terminal ownership, exact
endpoint timestamps, R Ohm law, C/L stored energy, internal KCL, voltage-loop
closure, zero-loading owner readout and instantaneous terminal/branch power.
The original accepted branch table and CSV expose signed voltage/current,
instantaneous absorbed power and stored energy. No time is advanced. This is
explicitly an endpoint/current-configuration compatibility audit: an endpoint
alone does not prove unchanged source coefficients over a previous trajectory,
original-step work balance, integrated heat, temperature or manufacturer ratings.
Missing/undetermined/mismatched endpoint branches are refused, not replaced with
analytic previews. Authored tests include endpoint storage, missing branches and
mismatched publication timestamps; they have not been run.

## Static mechanical tuning (project schema 35)

The educational air-variable capacitor, ceramic trimmer and adjustable ferrite
slug coil now have an explicit **static mechanical setting linked to both
rendering and solver values**. New placements open the dedicated editor through
the usual family picker. The existing right-dock **Configure selected passive
model** action uses the same editor. Its primary control is a travel slider /
exact position field; geometry/material inputs and equivalent branches are in
expanders. Review and acknowledgement precede Apply. The top transport is not
expanded, and selecting a wire does not open this editor.

For a sector capacitor, `angle = pi * position` and
`C = Cstray + Ngaps * epsilon0 * epsilonR * (R²-r²) * (pi-angle)/(2*gap)`.
The explicit model is interleaved annular semicircle electrodes, uniform
surface-to-surface dielectric spacing, and a constant stray. Position zero is
maximum overlap; one is zero overlap with the positive explicit stray remaining.
Air requires epsilonR=1; ceramic-trimmer dielectric permittivity is an explicit
estimated input. Fringing, a manufacturer's rotor shape and shaft-dependent
stray are not inferred. Plate thickness affects fit, not capacitance when the
surface gap is independently held fixed.

For the slug coil,
`L = N² * mu0 * A / (path - insertion + insertion/muR + fixedGap)` and
`insertion = stroke * position`. This is one uniform series-reluctance
approximation with effective return path/permeability, not a 3-D ferrite-rod
field solution. Winding radius/length, bare metal diameter, insulated outside
diameter, resistivity at 25 C and additional conductor length are explicit.
The physical series DCR is computed as rho*l/A from the helical centreline and
bare metal area. It is not allowed to remain an unrelated tiny catalog number
when the displayed winding would require thin, long wire. Core motion leaves
wire length/DCR unchanged. Temperature drift, skin/proximity effect and winding
self-heating are not inferred; DCR is a fixed 25 C reference approximation.
Other existing lead/shunt/absorption/linear-loss branches remain separate.

The shared SI geometry builds exactly Ngaps+1 capacitor electrodes with distinct
stator/rotor layers and the actual configured single-layer turn inventory for
the coil (bounded at 128 turns). The 3-D renderer uses actual plate thickness,
surface gaps and wire outside diameter without exaggerating them to look larger.
The air rotor and trimmer adjustment orientation follow the same saved angle;
the core/shaft follows insertion inside the declared envelope. The ceramic
trimmer includes dielectric between the electrodes. The tuned bobbin is hollow,
not an opaque solid that intersects/hides its inserted core. Physical body
coordinates remain independent of pin seats: there are still two electrical
terminals, no shaft terminal, and no change to routed breadboard connections.
Packing, bore, core travel, plate stack and body-fit violations are refused,
not silently rescaled or clamped. The editor's SI projection and 3-D meshes share
that geometry; projections are not spatial field-density images.

The geometry owns an exact deterministic primary setting. Independent nominal
or tolerance edits are refused; deterministic inputs do not mean manufactured
parts have zero uncertainty. The geometry/material inputs retain attribution,
and generic estimated examples are never manufacturer ordering-code models.
Optional existing ambient and reversible nonlinear storage laws remain explicit
separable approximations. Nonlinear shape parameters are not magically fitted
versus position. Compiler/DC/biased-AC/transient paths receive the computed static
primary before those existing laws are applied. AC uncertainty holds prescribed
mechanical geometry fixed and discloses that limitation; ablation remains an
explicit counterfactual, not an achievable mechanical design.

A conditional sweep exports static C/L, differential storage, charge/flux,
field energy, coenergy and the coenergy derivative at fixed imposed INTERNAL
voltage/current. Torque/force uses integrated nonlinear coenergy when enabled,
not half differential C/L times state squared. Local analytic design sensitivities
are labelled as such; integer plate/turn counts use a legal neighboring integer
design instead of a fictional fractional inventory. Conductor DCR derivatives
separate bare metal area, insulation packing and fixed core position.

The right-dock **Static tuning / accepted electrical endpoint** action reads
original accepted physical main-storage voltage, current, power and energy after
checking current compiled value, terminals, timestamp and nonlinear readback.
Its force/torque is clearly a CONDITIONAL static diagnostic, not an accepted
mechanical observable. Endpoint compatibility cannot prove unchanged geometry
through an earlier trajectory or mechanical work balance.

Applying a setting invalidates the electrical run and starts a new initialization
on Play. There is no continuously moving capacitance/inductance stamp, motional
current, driven rotor, shaft inertia, backlash, friction, mechanical work history
or actuator energy ledger. Old saved fixed-value parts do not silently acquire
mechanical laws during schema migration; they can be explicitly converted by
reviewing/applying geometry. Exact-source definitions retain their own declared
numbers and do not receive generic tuning by name. Schema 35 persists attributed
settings, strictly rejects unknown/duplicate/missing tuning fields, and preserves
legacy schemas without inventing geometry.

`MechanicalTuningTests` is authored/registered only. Intended fixtures cover
travel/analytic derivatives, geometric gaps and turn inventory, wire packing,
geometry-owned DCR, integrated energy/coenergy, static compiler stamping,
accepted endpoint/refusal paths, schema persistence and fixed-value migration.
No build, executable tests, CI or `tools/static_checks.py` was run. Actual Windows
rendering, interaction and whole-library manufacturer/mechanical/electrical
qualification remain unverified; this is not a completion/readiness declaration.
Internal winding terminations are explicitly drawn to the two package exits.
The return runs outside the winding, rather than through the core or across
adjacent turns. Additional conductor length must cover those physical paths;
any excess is labelled termination reserve, not rendered as invented microscopic
loops. External formed breadboard lead resistance is not extracted by this
static winding model.

## Stationary spectral photodiode collection (schema 36)

New educational windowed photodiodes retain an explicit dark spectral setting.
The dedicated placement/right-dock editor accepts at most 32 discrete spectral
lines, each with wavelength, pre-window normal-plane irradiance, quantum
efficiency and transmission. The declared active circular aperture, incidence
and package-relative azimuth are separate from exterior body dimensions. The
scene silicon disk uses the same area used by current collection. Direction
marks in the editor are explanatory; the scene does not animate invented
photons or infer illumination from the window's color.

For each supplied line the static law is
`Iphoto = E * area * max_front(cos(theta),0) * transmission * QE * q*lambda/(h*c)`.
At exactly grazing incidence projection is exactly zero. QE <= 1 excludes
avalanche/photoconductive gain. The input is a supplied line spectrum, not
interpolated spectral sensitivity or lux. Collected current is derived and
cannot be overridden independently. The collection-current ceiling is a hard
validity boundary, not an invented saturation model. Net photovoltaic
conduction power is checked against transmitted optical input at accepted
Newton solutions, transient readback and operating-map inspection. This is an
inequality, not a complete thermal/optical energy ledger.

The stationary DC map includes internal-Rs conduction, short circuit, bracketed
open circuit and conditional maximum photovoltaic power. Optional reverse-only
depletion Q(V) instead requires zero internal Rs, Vmax=0 and its explicit reverse
interval; this mode does not pretend to optimize forward photovoltaic power.
A separate stationary intensity sweep evaluates real illuminated conduction
at imposed V and reports internal-Rs feedback and analytic local sensitivity;
it is not a time waveform or modulation response. Spectral photon/electron
budgets, SI input derivatives and CSV exports remain separate from accepted
electrical endpoint evidence. The right-dock accepted-endpoint action requires
a paused run, matching compiled inputs, oriented accepted branch and timestamp;
optional displacement current is never confused with generated photocurrent.

Schema 36 strictly persists geometry and each attributed spectral line. Older
imposed-current files keep that behavior until explicitly converted by review.
No optical transit dynamics, shot-noise spectrum, spatial transport, light-source
circuit, calibrated spectrum, manufacturer mechanical drawing, thermal model,
avalanche, damage rating or qualification is supplied by this increment.

## Physical single-layer winding linkage (schema 37)

New `inductor.air.solenoid.educational`, `inductor.ferrite.rod.educational`,
`inductor.ferrite.toroid.educational` and `inductor.powder.toroid.educational`
values retain explicit complete turns, conductor/enamel dimensions, reference
resistivity and core/winding dimensions. The declared geometry owns reference
small-signal L and series DCR. The air law is the long-solenoid mean-field
approximation with length/radius >= 10. The rod uses an explicitly supplied
**effective** permeability including demagnetization/return-path approximation,
not a claimed bulk-material extraction. The ungapped rectangular toroid uses
`L = mu*N*N*h*ln(ro/ri)/(2*pi)` and does not replace its radial field integral
with the exterior package circumference. Default catalog nominal labels now
match these geometric values; exact configured settings are not manufacturing
tolerances or a claim of exact physical inductance.

The toroidal winding follows rounded rectangular core cross sections with
explicit corner clearance; an elliptical winding that passes through the
rectangular core is not used. All complete turns, two package terminations,
bare/enamel dimensions and package-fit constraints feed the same geometry used
by the 3-D scene. Air coils do not retain a phantom solid bobbin. DCR uses the
smooth centerline (analytic axial helix / numerical toroid arclength integral)
and explicit internal lead allowance divided by **bare** conducting area.
The difference between drawn terminations and that allowance is labeled as
internal reserve, not silently inserted into the visible lead. External
breadboard leads, contacts and skin/proximity effects are not extracted.
The explicit conductor law `R(Tambient)=R25*(1+alpha*(Tambient-25))` is stamped
into the actual series resistor, with retained temperature limits and refusal
of extrapolation. This is imposed ambient, not self-heating or a solved wire
temperature. Reference and ambient I^2R are reported separately. Input frequency bounds intersect onto derived L/DCR; overlapping
bands and physical support remain distinct from manufacturer qualification.

A dedicated placement/right-dock editor stages conversion/review, physical
preview, reference loss, integrated flux/energy and legal integer-turn design
alternatives. Optional existing reversible saturation and ambient-L laws remain
separate retained coefficients; geometry does not magically calibrate Bsat,
hysteresis or thermal feedback. The independent conductor alpha controls
ambient resistance, not the magnetic temperature coefficient. Conditional field
readback leaves radial B blank for nonlinear saturation, since the lumped
current law is not a spatial local B-H curve. Reference I^2R is explicitly not
heat or a safe current rating. The paused accepted-endpoint inspector separately
validates actual main-storage and DCR branch inventories, orientation, timestamp,
selected law, flux/energy compatibility and resistor V=IR / P=I^2R. Storage and
copper currents are independently retained instead of assumed equal.

Schema 37 strictly stores winding identity/law/settings. Older fixed-equivalent
files retain their values and drawings unless the owner explicitly reviews and
accepts conversion. Native source topologies cannot be overwritten by this law.
Ideal / series-R ablation deliberately drops geometry ownership for the
counterfactual; other analysis copies retain it. These four laws do not imply
physical extraction for bobbins, laminated chokes, SMD assemblies, multiwinding
cores or the separately modeled adjustable slug.

## Physical two-foil film rolls (schema 38, source-only)

Six generic/educational PET/PP box, axial and radial definitions now retain
explicit integer turns, mandrel radius, active width, film and foil thickness,
relative permittivity, foil resistivity, total termination resistance and an
explicit low-frequency use ceiling. New defaults derive their main C and ESR
from these settings instead of independently assuming 100 nF and a family ESR.
Existing saved fixed equivalents remain fixed equivalents; loading never fits
invented geometry. Explicit editor conversion must be reviewed before acceptance.

The shared geometry supplies two continuous Archimedean foil spirals, separate
outer-end tabs and N / N-1 dielectric interfaces. Both drawing and scene use
retained SI dimensions; the box shows an illustrative cutaway shell. Omitted
display sectors do not remove electrical area. Package clearance rejects an
oversized roll rather than rescaling the enclosure. Thin foil transitions connect
to external routing without drawing a thick contact through neighboring layers.
Generic body dimensions are not manufacturer mechanical drawings.

Storage uses epsilon0 * epsilonR * activeWidth * interfaceLength / filmThickness,
where the two integrated spiral interfaces overlap N and N-1 turns. It is a
local parallel-field approximation, not a spatial Maxwell solution. Thickness /
minimum radius and pitch / minimum circumference are limited to .02. ESR uses
(RfoilA + RfoilB)/3 + explicit total termination resistance under one-end,
uniform distributed charging. The declared frequency ceiling must not exceed
.01/(2*pi*RfoilSum*C). Input frequency intervals intersect into the derived C
and ESR bands; the existing primitive AC parameter guard enforces those bands.
The analytic preview also checks the explicit roll boundary. Transient edges
are not automatically band-limited or qualified by this approximation.

The physical editor includes a shared-section drawing, independent imposed
voltage/charge/energy/field-proxy rows, conditional capacitive AC loss rows,
neighboring integer designs and centered local C/ESR design sensitivities with
CSV exports. Sensitivities hold all other settings fixed and reject illegal
perturbations; they are not manufacturing tolerances or confidence intervals.
The selected-component right dock opens an accepted electrical endpoint view;
main and series currents remain independent, and undetermined initial main
current/power stays unavailable. Accepted timestamp, branch identity/orientation,
C/ESR, energy, Ohm's law and series I-squared-R are checked before publication.
Compatibility is not proof that historical inputs remained unchanged.

Family comparison explicitly retains geometry-owned primary values rather than
fabricating a geometry to match a requested common nominal. Rows expose whether
normalization was actually applied. Separate equivalent lead inductance,
absorption and leakage remain separate; their currents are not silently folded
into imposed main-capacitance loss rows.

No manufacturer winding calibration, dielectric dispersion/loss spectrum,
end-spray/metallized film extraction, temperature-dependent foil resistance,
self-heating, edge-field breakdown, mains safety, ripple/pulse rating or lifetime
qualification is established. This checkpoint is not completion of all physical
capacitor/inductor/diode families. FilmRollTests and updated library/presentation
fixtures are authored and registered, not executed. No build, executable test,
CI or tools/static_checks.py was run; source scans are not runtime evidence.

## Parallel-gap ceramic/mica construction (schema 39, source-only)

Eight generic/educational definitions now retain physical layered construction:
C0G-like ceramic disc, X7R/X5R/Y5V-like discs, silver-mica-style rectangular stack,
and three C0G/X7R/X5R-like MLCC carrier assemblies. These remain explicit generic
examples, not manufacturer internal constructions or dielectric-grade approvals.
New defaults derive their zero-field capacitance and sheet/contact ESR; existing
fixed-equivalent documents are not automatically fitted to a physical stack.

The model stores integer parallel gap count, actual dielectric/electrode
thickness, active disc radius or rectangular overlap, reference permittivity,
electrode resistivity, explicit total contact resistance, ambient coefficient
and interval, and a declared use ceiling. Class-two examples also retain knee
field, residual differential permittivity and maximum accepted-law field. Knee
and maximum voltages are field times the retained dielectric thickness; changing
thickness does not leave an unrelated voltage-knee label behind. The material
law integrates differential capacitance into Q and field energy. It is reversible
and separable in imposed ambient temperature, not hysteresis, aging, dielectric
breakdown, piezoelectric motion or a measured manufacturer bias/temperature curve.
Class-one/mica examples do not receive invented class-two storage curves.

C0=epsilon0*epsilonR*area*N/d; all N gaps see the same internal voltage. N+1
alternating electrodes carry outer-sheet current I/N and interior-sheet current
2I/N. Rectangular full-edge uniform charging gives per-sheet loss resistance
rho*length/(3*width*metalThickness), weighted by (4N-2)/N^2. The one-gap disc uses
ideal full-perimeter face collectors and rho/(8*pi*metalThickness) per electrode;
this is not a point-lead spreading-resistance extraction. A separate explicit
contact resistance remains separate from the drawn collector shape. The sheet
RC use ceiling budgets the maximum zero-field capacitance over the entire
retained ambient interval. No AC extrapolation outside declared/input bands is
allowed; a transient spectrum is not automatically qualified by this model.

Shared SI inventory drives the section drawing and pickable scene layers,
alternating edge tongues/collectors or separate face rings, carrier orientation
and terminations. MLCC active area does not equal the adapter board area. A
carrier stack must fit the vertical chip allowance after rigid axis permutation;
upright stacks/discs must fit their own package axes. The scene omits a common
display corner/sector to expose internal layers; electrical area/count stays
complete. Disc terminal bridges remain thin until outside both collector rings,
so a thick displayed lead does not visibly short neighboring face electrodes.
The carrier finish dispatch precedes the generic opaque SMD chip decoration.

The physical editor reviews actual construction/material inputs and independent
lead-inductance/leakage/absorption branches before acceptance. Imposed Q, dQ/dV,
Q/V, energy and V/d proxy rows, infinitesimal main-field AC tangent/loss rows,
and independent integer-gap designs remain distinct from circuit observations.
CSV exports retain that distinction. A legacy conversion explicitly replaces
independent nominal/material-law inputs; cancel retains the old part. Preview
ambient does not silently change the bench ambient. Accepted endpoint inspection
checks compiled geometry/ambient/material ownership, accepted timestamp and
orientation, stored energy, optional nonlinear Q/differential readback and
separate ESR V=IR and I-squared-R. Main and ESR currents are not conflated.
Compatibility is not proof of unchanged historical input settings.

Selected-component evidence/configuration actions are now shown only when
applicable to the selected component; selecting a jumper/instrument does not
expose unrelated PN/PIN/RGB/physical-capacitor actions or open the right dock.
The top transport layout is unchanged.

### Parameter-constraint persistence repair

Source inspection found that the shared pre-39 parameter writer/reader omitted
value/frequency validity and precise page/revision attribution. This could make
physical winding/film records reject their own saved derived parameters and
silently lose constraints on ordinary records. Schema39 now writes/restores
separate dimensional validity records and optional provenance page/revision.
Frequency ranges require explicit frequency/Hz dimension and finite strictly
positive increasing endpoints. Malformed, incomplete and duplicate range fields
or duplicate parameter fields are rejected, not defaulted. Old ordinary records
without metadata still mean no stored metadata; no missing historical interval
or manufacturer receipt is fabricated. Previously written physical documents
that already lost required validity may still be refused; this repair cannot
recover information that the old file never stored. Preserve original sources
and reconstruct such settings explicitly rather than treating load success as
proof of recovered qualification.

LayeredCapacitorTests are authored/registered for owner execution: inventory and
collector conservation, C/ESR laws, field scaling, nonlinear integral identities,
frequency/ambient/package guards, nested round trip/rejections, retained legacy
fixed equivalents, attribution/validity round trip and synthetic accepted states.
No build, executable tests, CI or tools/static_checks.py run by the agent.
Source parser/member scans are not compilation, solver or Windows display proof.
Remaining non-layered families and manufacturer qualification are not declared
complete by this checkpoint.

## Effective oxide construction (schema 40, source-only)

Seven existing identities now support explicit effective oxide construction:
radial generic aluminium electrolytic, axial aluminium electrolytic, snap-in can,
SMD aluminium-can carrier, tantalum bead, molded tantalum carrier and polymer
tantalum carrier. New instances derive C/ESR/internal leakage from retained
construction/material settings. Existing fixed equivalents are preserved on
load; an explicit reviewed editor conversion is required to replace them.

Aluminium construction retains two separate complete foil spirals, actual foil
and conducting separator thicknesses, mandrel radius, active width, integer turns
and supplied anode area enhancement. C uses both anode faces times integrated
foil arclength/width/enhancement. The return is assumed nonlimiting in storage,
not treated as a second equal series oxide capacitor. Tantalum uses a retained
pellet envelope and supplied effective surface density; visible pore/channel
markers do not count toward active area. These are homogenized approximations,
not manufacturer etch reconstruction or spatial pore/electrochemistry extraction.

C=epsilon0*epsilonR*effectiveArea/oxideThickness. Internal oxide leakage uses
R=rhoOxide*oxideThickness/effectiveArea. The actual compiler puts this resistor
behind series ESR/inductance across the internal main field. Effective conducting
phase resistance uses rho*tortuosity*transportLength/(conductingFraction*transport
crossSection); aluminium adds a one-end uniformly charged two-foil collector estimate
(RanodeFoil+RreturnFoil)/3 using separate integrated arclengths. Contact resistance
is an explicit total. Polymer and conventional
tantalum examples differ through retained conducting-phase inputs, not just color.
Oxide coating-volume, package fit and uniform transport RC guards refuse invalid
configurations. Declared/input frequency intervals propagate to C/ESR/leakage;
the default low-frequency ceiling is an approximation interval, not bandwidth
qualification. No transient spectral qualification is inferred from a step run.

Shared SI construction drives a cutaway scene and drawing, axial/radial/carrier
orientation, separated foil endpoints and contact routing. Foil contacts remain
thin until clear of the active axial face before external thick leads begin.
Both anode oxide faces are represented; conducting separators leave those oxide
coatings space. Pellet anode and return-coat contacts remain distinct. Body/cell
orientation and terminal pitch retain the existing insertion/seating contract.

The physical editor reviews effective geometry/material inputs and independent
lead/shunt-capacitance/absorption branches. It exposes imposed voltage, charge,
field energy, oxide-field proxy, internal leakage, conditional AC losses and
independent one-setting design perturbations with CSV exports. AC capacitive and
internal leakage currents combine in quadrature; independent absorption and
terminal-shunt currents are not smuggled into the preview. An additional isolated
main-C/oxide-R analytic relaxation table uses tau=epsilon0*epsilonR*rhoOxide;
its voltage/energy decay explicitly excludes external loads, ESR redistribution
and absorption, and is not a connected-network energy balance or life prediction.

Accepted endpoint inspection separately checks main, series and internal leakage
branch identity/orientation/time, geometry-owned C/ESR/leakage, internal topology,
field energy, V=IR and dissipation. Main and ESR currents remain independent;
undetermined main current/power remains unavailable. Reverse voltage is flagged
as an observed model-limit warning, not validated reverse operation, formation or
simulated damage. Compatibility with current inputs is not proof of their prior
trajectory or of integrated connected-network energy closure.

No temperature dependence, self-heating, electrolyte drying/depletion, formation,
surge/breakdown, reverse safety, ripple/current rating, lifetime, manufacturer
calibration or certified mechanical drawing is established. Supercapacitors and
remaining physical inductor/diode extraction are not declared complete here.
OxideCapacitorTests authored/registered for owner execution, including geometry,
C/R/leakage relations, transport/material guards, strict persistence, conditional
relaxation and synthetic accepted endpoint cases. No executable tests, builds,
CI or tools/static_checks.py run; source scans are not runtime evidence.

### Matched reference double-layer construction (schema 41)

The educational coin, cylindrical and two-cell module now retain explicit double-layer construction. Each complete metal collector has carbon coating on both faces and a separate integrated spiral length. Supplied accessible-area enhancement, effective interfacial length and permittivity determine each opposing interface capacitance. Those interfaces are in series inside a cell; the module then places two identical cells in series. At unchanged inputs the module has half the single-cell C and twice its ESR/internal leakage resistance. Ionic conductivity contributes series transport, never an invented DC short circuit through the separator. Leakage instead uses a separate effective conductance/accessible-area input.

The right-side component configuration opens a review/accept construction editor with package-fit and conservative uniform transport bandwidth guards. It retains independent lead L, terminal shunt C and absorption equivalents. SI settings and their provenance/frequency intervals persist under `matched-double-layer-v1`; legacy fixed equivalents are not silently converted. Cutaway graphics expose both coated collectors, separator inventory and the module's internal series link. Display resolution/texture does not determine microscopic active area. Independent complete-turn designs, imposed storage-voltage characteristics, conditional AC losses and isolated leakage relaxation are inspectable/exportable. Accepted endpoint evidence validates aggregate main/ESR/internal-leakage publications and reports conditional equal-cell/interface voltages without inventing accepted midpoint states.

This remains a linear homogeneous reference model: no independently initialized or mismatched cells, balancing, pore diffusion spectrum, faradaic/pseudocapacitive chemistry, electrochemical stability window, thermal/aging/lifetime law or manufacturer calibration. Reverse voltage is a warning, not validated reverse use. Low-frequency RC qualification does not automatically qualify arbitrary transient spectra. Isolated analytic relaxation is not the connected network's work/energy balance. Source fixtures were authored and registered, **not executed**; no build or CI was run for this checkpoint.

### Constructed closed-return and printed-stack inductors (schema 42)

Five more educational identities now retain geometry-owned low-current L and reference DCR: ferrite bobbin, laminated choke, ferrite/composite shielded carrier and nonmagnetic multilayer RF carrier. The first four use an explicitly approximate common-flux reluctance circuit comprising a centre limb, complete outer return, two mean-path yokes and a small explicit centre gap. Cylindrical and square laminated constructions have their corresponding retained areas; iron stacking fraction changes the laminated iron inventory rather than merely drawing stripes. Composite permeability is a supplied homogenized input, not a reconstructed microscopic distributed gap. The explicit gap is bounded to a small-gap/no-fringing scope.

The printed identity is a **long axial nonmagnetic stack**, not an arbitrary short planar spiral or a reconstruction of a commercial chip. Each nearly complete planar arc connects through two half-pitch vias and a bridge halfway between neighboring conductor planes. This avoids shorting successive turns through repeated coplanar bridge landings. The loop's enclosed projected area and active axial span enter the long-solenoid approximation; integrated arcs, bridges, vias, rectangular conducting area and explicit internal lead allowance determine resistance. Packing guards retain via-to-via and bridge-to-plane insulation clearance. The declared use interval is also bounded by a conservative nonmagnetic-metal skin-depth criterion at the minimum retained conductor temperature; it does not establish proximity/core dispersion accuracy.

A right-side review/accept editor exposes attributed SI dimensions, material inputs, imposed current/ambient curves, independent integer-turn designs and exports. Existing independent reversible saturation and magnetic ambient laws remain separate; they are not silently extracted from the core. A linear MMF/energy partition is available only without an empirical nonlinear law or changed magnetic ambient permeability. Otherwise its report explicitly says unavailable rather than manufacturing local gap/yoke fields from an aggregate saturation curve. Nonmagnetic printed conversion explicitly discards incompatible legacy magnetic laws only on reviewed acceptance.

Cutaway graphics retain full winding/printed conductor inventory, core gap, separate return/yokes, laminated return sampling and carrier seating. Removed display material does not remove electrical magnetic material; the visible lamination count is not an eddy-current model. Endpoint evidence validates actual selected storage/copper publications, bounded ambient resistance and the owning terminal/optional independent lead-L series path. Local field, current rating, heating, eddy/hysteresis/skin/proximity loss spectra, aging, manufacturer calibration and full-library readiness remain unestablished. New source fixtures are registered but were not executed; no build, executable tests or CI was run.

The older generic axial wirewound, radial drum and toroid identities also now use complete retained `WoundInductorModel` inventory instead of independent default nominal L/DCR. The drum rotates the actual conductor path and terminal routes vertically and exposes drum end flanges; its magnetic law remains an explicitly supplied effective open-return rod approximation, not a closed magnetic circuit or a flange-derived permeability. The generic toroid uses dimensions fitting its smaller envelope. Existing saved scalar equivalents are not silently fitted into these constructions. Their authored winding fixtures were extended but not executed.
