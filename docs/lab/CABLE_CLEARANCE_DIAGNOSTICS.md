# Continuous cable-clearance diagnostics in the rendered workbench

Continuation after ee91bb6. Presentation geometry only; schema remains 24.
NO compilation, executable tests, Windows screenshots or visual acceptance.

## What changed

The existing heuristic A* cable router is now followed by an independent bounded
Core geometry diagnostic. This is NOT a collision-free router claim. It reports
witnesses where supplied cable polylines approach/intersect conservative body
envelopes or previously supplied cables. Detection does not edit authored bends,
wire endpoints, nets, component seating, solver elements or contact resistances.

`CableClearanceAudit` snapshots axis-aligned obstacle boxes and supplied polyline
paths/radii. It tests finite 3D SEGMENTS rather than just sampled route vertices:

- exact segment/slab clipping against each expanded body envelope;
- finite segment/segment closest points, including parallel and zero-length cases;
- surface gap = centreline distance minus both cable radii;
- requested pair gap uses the larger of both cables' explicit requirements;
- broad-phase coordinate bounds skip unnecessary closest-point calculations.

For bodies the radius+requested gap expansion is an axis-aligned box expansion,
NOT an exact capsule-vs-rotated-solid test. Rounded corners, holes and rotated-body
voids are not resolved; warnings near such features may be conservative false
positives. Cable/cable distance uses the supplied piecewise-linear centrelines,
not the surface triangulation of a rendered tube, elastic deformation or knots.
Numerical parallel/degenerate tolerances apply; supported radii are 1 micrometre
through 10 mm and coordinates/body envelopes are within +/-10 metres.

## Endpoint access is local and explicit

Only bounded arclength terminal zones are excluded from relevant checks:

- a body containing a cable endpoint may exclude the first/last 8 mm by default;
- a shared exact cable endpoint may exclude that cable's configured access length;
- the instrument socket strain-relief fragment uses an explicit 40 mm access zone;
- each cable retains its OWN access length, not the last cable's length;
- the rest of a route is still tested even when its endpoint starts inside a body.

These exclusions allow connector entry/exit without falsely declaring the ENTIRE
route exempt. They do NOT certify connectors, breadboard holes or contacts. Short
paths entirely inside endpoint-access zones may be wholly unexamined. Approximate
board/component envelopes can still warn around intentional inserted lead geometry;
inspect the witness instead of treating every envelope warning as a real collision.
No arbitrary nearby endpoints are merged: shared endpoint recognition is <=0.1 um.

## Scene integration

A new audit is built per scene rebuild from the same body envelopes used by the
router. Automatic cable routes, cached authored smooth wires, manual jumpers and
instrument strain-relief fragments are recorded as their displayed polylines.
Explicit route radii and jumper radii are supplied rather than one universal wire
thickness. Angular authored legs already route/record separately; cached paths are
not registered a second time. Rebuild-local route-part IDs and mm witness positions
are diagnostic geometry identities, NOT electrical component or persisted wire IDs.
A physical cable may have multiple route-part entries (e.g. connector + free lead).

Previously the viewport warned only about elevated fallback. Its amber note now
also reports clearance witnesses and incomplete audits. The Circuit Analysis panel
has a Cable clearance report action. Merely viewing that report does not stop or
advance electrical runtime. The report states exactly which pair/body and witness
position was checked; a negative reported surface gap indicates insulation overlap
in the supplied centreline/radius model. Zero findings is NOT a safety certificate.

Invalid/unsupported diagnostic geometry is reported INCOMPLETE rather than crashing
the rendering pipeline or silently declaring it clear. Existing router input
validation remains independent. Elevated fallback and clearance status are separate:
an elevated path can still intersect another cable or enter a body near an endpoint.
This package does not auto-reroute manual wires or pretend an elevated fallback is
mechanically valid. No new materials, electrical connections or implicit ground.

## Bounded work and reporting

Default budget: 250,000 segment/body or segment-pair comparisons per scene audit,
configurable 1..2,000,000. At most 256 witness records; exhausting either limit
marks the audit INCOMPLETE. A single witness is retained per route/body or route
pair, not every overlap segment and NOT the global minimum clearance. Input paths
allow 2..10000 points. Input validation finishes before altering diagnostic state.
Subsequent routes still count as supplied but are not falsely marked checked after
the work budget is exhausted. Actual Windows rebuild/drag latency is unprofiled.

## Added specifications — registered, NOT executed

`CableClearanceAuditTests` specifies:
- finite-segment interior crossings, parallel spacing, point/segment degeneracy
  and endpoint-clamped skew closest points;
- long unsampled crossing segments with signed insulation overlap;
- truly separated 3D crossing versus a false planar-only collision;
- continuous thin-body intersection and immutable obstacle capture;
- local own-body/shared-endpoint access and refusal to exempt a whole body traversal;
- stricter pair clearance independent of reservation order;
- exhausted budget marked incomplete, malformed input atomicity and duplicate IDs.

Only source member/assignment scans, changed-file C# syntax, XAML XML/name/handler
reference checks and whitespace checks are performed. No build/CI/static_checks.py
or executable/visual/performance testing.

## Still not implemented/certified

Self-intersection of one polyline; exact connector/hole/rotated mesh geometry;
continuous curved-tube vs body certification; cable mechanics, bend radius, tension,
minimum slack and elasticity; voltage-dependent insulation clearance; actual PCB
copper layers/vias/net trace DRC; global routing optimality or collision-free proof.
The broader material/semiconductor/uncertainty/reference/Windows acceptance gaps
remain open. This is an actionable diagnostic addition, not completion of the full
original workbench request or a realism/accuracy percentage.


## Self-clearance / reservation follow-up

`CABLE_SELF_CLEARANCE_AND_RESERVATIONS.md` supersedes the self-intersection omission
above for distant portions of supplied polylines (local tube/terminal zones remain
excluded). Candidate search now uses bounded spatial-hash cells; the old comparison
counter now includes grid work. Reservations cover polyline interiors and retain
actual insulation top height rather than only sampled vertices/centreline height.
