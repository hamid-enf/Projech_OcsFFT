# Cable length profiles, circular bends and guarded scene previews

Continuation after 1341f31. This implements a coherent >=500-line production-code
batch; tests/documentation/blank/comment lines are not used to satisfy that floor.
Schema remains 24. Nothing below implies executable, WPF or physical acceptance.

## Remaining-work review and chosen batch

At entry the route system had continuous body/peer/self proximity checks, but no
length/bend profile or controlled-radius geometry candidate. Existing Catmull-Rom
and sampled smoothing were not minimum-radius cable mechanics. Other outstanding
work includes semiconductor charge/recovery, measured materials/hysteresis/losses,
complete uncertainty, actual PCB-specific DRC if required, the unfinished reference
study and Windows graphics/runtime acceptance. This batch addresses geometry
analysis and a concrete visible preview, not those unrelated open physical models.

The production implementation is grouped into four connected responsibilities:

1. Geometry math and profile: 3D/XY/chord lengths, bounds, duplicate normalization,
   turn angles, triple circumradius diagnostics and invariant coordinate export.
2. Circular tangent bend generation in arbitrary 3D planes, radius/fit/sagitta
   checks, analytic arc lengths, bounded sampling and explicit unrounded corners.
3. Captured scene workspace, peer/body revalidation, incomplete-state propagation
   and candidate export with its qualifications rather than bare approved-looking
   coordinates.
4. Actual scene overlay and UI part selection, preview cancellation/version guards,
   summary and CSV controls. The overlay is not a document/solver edit.

Line counts are an aggregation threshold, NOT a laboratory completion or physical
accuracy percentage. Code was not expanded with repeated implementations or test/
document lines to meet it. Source changes remain uncompiled, per standing constraint.

## Profiles have units and explicit limits

`CablePathProfile` snapshots actual supplied presentation vertices. It calculates
3D polyline length, desk-plane XY length, endpoint chord, excess over the chord,
length/chord ratio, axis bounds, duplicate count and normalized-corner diagnostics.
Coincident endpoints give an UNDEFINED length/chord ratio, not an infinite/correct
installed slack value. Consecutive duplicate vertices are ignored for corner math
but retained in the exported source coordinates and counted.

A triple-point circumradius is only a sampling diagnostic. An actual polyline has
sharp vertices, and its continuous tube curvature cannot be certified from that
number. A collinear reversal has zero diagnostic radius; a straight continuation
has unbounded radius. Corner indices refer to duplicate-normalized path vertices,
not persisted authored controls. Bounds/points are snapshots, not mutable UI state.

Excess over endpoint chord is NOT free slack, tension, installed wire cut length,
conductor gauge/length or electrical parasitic data. A physical cable can consist
of several captured fragments; summing them is not a certified cut-length audit.
No R/L/circuit graph values are inferred from these presentation measurements.

## Circular candidate geometry

`CableCircularBends.Create` replaces each eligible normalized interior corner by
a tangent circular arc in its incoming/outgoing plane. For turn angle theta:

    tangent cut = requestedRadius * tan(theta/2)
    arc length = requestedRadius * theta
    candidate analytic length change = arc length - 2*tangent cut

The requested radius is NEVER silently reduced to make a short segment fit.
Each corner may consume <=45% of either adjacent original segment. Therefore two
neighbouring tangent cuts cannot overlap. If there is too little straight length,
the original corner remains and is explicitly listed as unrounded. Near-reversal
corners and closed-path endpoint joins are also marked unrounded. Tiny angular
turns below numerical tolerance are treated as straight, not claimed as finite
material-curvature certification. Original first/last endpoints remain exact.

Sampling bounds each circular chord sagitta by the requested tolerance, additionally
limiting angular steps to <=10 degrees. Output is capped at 10000 vertices; an
unachievable tolerance/budget fails explicitly with no partial candidate. The plan
retains each analytic arc's radius, sweep, centre, entry/exit, tangent cut, number
of chords and achieved sagitta, plus analytic and sampled-chord length separately.
This is deterministic geometric construction, not an unconstrained smooth spline,
flexible-lead mechanics, gravity/sag/tension or manufacturer bend-radius data.

## Revalidation and capture status

`CableGeometryWorkspace` captures up to 1024 route parts/200000 vertices alongside
the same conservative scene body envelopes used by cable routing. IDs and 1-based
indices identify rebuild-local route parts (not persisted electrical components).
Unknown/duplicate IDs and unsupported geometry cannot silently enter a snapshot.
Capture limits/errors set INCOMPLETE; such a snapshot cannot certify a candidate.

The selected original path is excluded from the peer set; its candidate is checked
against captured peers, conservative body boxes and distant self-clearance. The
clearance margin includes twice the largest achieved chord sagitta to account
conservatively for approximated circular arcs. The existing terminal-access/local
self-neighbourhood exclusions and comparison/witness budgets still apply. If peer
processing exhausts a budget before reaching the candidate, status remains
incomplete even with no selected-candidate witness. Peer-only existing witnesses
are not mislabelled candidate failures, but may consume the shared finite budget.

CandidatePassesSuppliedChecks requires complete capture AND complete clearance,
zero candidate clearance witnesses and no unrounded issues. It means exactly that,
NOT that a cable is mechanically safe, electrically rated, globally collision-free
or manufacturable. Body envelopes can conservatively warn at corners/holes. Actual
connector/hole/solid geometry, local folds, physical material ratings and mesh-level
continuous tube clearance remain outside these checks.

## Visible preview, not an invisible setting

Circuit Analysis now offers route-part index, requested bend radius in mm and chord
tolerance in mm, a geometry summary, circular-bend preview, clear/cancel and candidate
CSV export. The default 4 mm/0.05 mm are USER PREVIEW SETTINGS, not a cable-material
specification. They are session-only; no schema/default model migration is claimed.

The preview draws a real tube overlay at the candidate coordinates. Green denotes
supplied checks passed; amber denotes unrounded/witness/incomplete state. Its tube
radius is visually enlarged 15% for readability; checks use the original insulation
radius. The original geometry remains visible and unchanged. The overlay has no
pick/graph identity and cannot steal electrical contact selection. Clear removes
it; a scene rebuild resets it. No authored route, runtime clock, contact, scope
capture or electrical value is committed. It is intentionally not an Apply button.

Core candidate work runs off the UI thread. Cancellation is polled between corners
and peer work units; individual bounded clearance-audit Add calls are not themselves
interruptible. Scene version changes/window closure suppress stale publication.
Export checks the captured scene version as well, so a stale preview cannot be
exported after a rebuild even if an earlier rendering failure skipped an event.

CSV includes candidate-only status, source ID, capture/clearance flags, unrounded
count, analytic/chord lengths, coordinates/arclength and arc metadata. Formula-like
IDs are escaped for spreadsheet safety; numeric output is culture invariant. An
amber/incomplete candidate does not lose its qualifications when exported. This
is analysis data, NOT a replacement project or a persisted route-application action.

## Added verification specifications — registered, NOT executed

`CableBendProfileTests` specifies:
- analytic quarter-circle tangent points/centre/length and sampled sagitta;
- arc vertices on the target circle, exact endpoints and deterministic construction;
- vertical 3D bend plane; insufficient-length refusal without radius reduction;
- reversal/closed cusp qualification; output budget and cancellation refusal;
- independent 3D/XY/chord lengths, duplicates, radius diagnostics and undefined ratio;
- invariant/spreadsheet-safe coordinate export;
- a fillet entering a body that the original sharp corner avoided;
- captured body immutability, original-route preservation and incomplete export flags.

Only source member/definite-assignment scans, changed-file C# syntax, XAML XML/name/
event-reference inspection and whitespace checks are performed. No build, CI,
static_checks.py, executable test, Windows interaction or performance proof.

## Remaining original delivery

This closes the absence of geometric bend/length analysis and a concrete guarded
candidate preview. It does NOT complete cable mechanics/installed cut-length,
automatic collision-free repair, persisted candidate application, exact solid DRC,
PCB layers/vias/net trace rules, semiconductor dynamics, calibrated nonlinear
materials, complete uncertainty, reference study or Windows/runtime acceptance.
No completion/realism/accuracy percentage is asserted for the whole laboratory.
