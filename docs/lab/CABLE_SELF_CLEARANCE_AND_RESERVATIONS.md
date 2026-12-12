# Cable self-clearance and continuous radius-aware reservations

Continuation after a36c008; schema remains 24. Implementation/source-check status
only. No build, CI, executable geometry tests or Windows/performance acceptance.

## Distant portions of the same cable

The prior clearance audit compared bodies and separate paths but explicitly did
not examine self-clearance. It now checks distant segments of each supplied
polyline with the same finite 3D closest-point calculation. A loop crossing itself
can generate a signed insulation overlap witness even if it intersects strictly
inside two long segments, not at a vertex. A first self-clearance witness is kept
per supplied path. It never moves the path or changes wiring/connectivity.

Adjacent segments and a local arclength neighbourhood are deliberately excluded:
local connected tube sections naturally touch each other. The excluded separation
is max(2 mm, 2*(2*radius+requested gap)) in centreline arclength. For a geometrically
closed cable, bounded existing terminal-access zones also apply at both ends.
These exclusions are NOT mechanical clearance or bend-radius certification. A
tight local fold may be inside the unexamined neighbourhood; this is not a full
curvature, self-contact or flexible-tube simulation. No claim of knot-free paths.

## Spatial candidate search, still bounded

A 10 mm 3D hash grid indexes segment bounds; gap-expanded segment queries retrieve
candidate segments. Separate-route comparisons now use it too. Exact segment
proximity is tested after broad-phase retrieval and duplicate candidate IDs are
suppressed within each query. Sparse long segment bounding boxes can cover many
cells; the grid is conservative, NOT point sampling. Crossing segments that share
no sampled vertex can still be candidates and be detected continuously.

The SAME global audit budget now counts grid-cell insertion/query work AND candidate
comparisons. This bounds broad-phase work too, instead of hiding quadratic work
outside a comparison counter. Existing ComparisonCount API is retained but now
means work units; report text labels it accordingly. Default 250000 units, maximum
configured 2000000, and 256 witness cap remain. Any exhausted limit marks INCOMPLETE,
not a false all-clear. Large sparse 3D diagonal segment boxes may exhaust the
budget conservatively; no globally optimal broad-phase performance is claimed.

Nearby centreline samples are not separately treated as disconnected wires. Dense
straight paths should not produce artificial self-collisions or quadratic complete
all-pairs work. Actual rendered-scene rebuild latency remains unprofiled.

## Continuous reservations and actual radii

`BenchCableRouter.Reserve` formerly reserved only the supplied vertices. Core callers
passing a long manual segment as two endpoints could leave its entire interior
unreserved; the scene worked around this by pre-sampling paths. The core now
reserves every supplied segment with <=3 mm samples. The scene passes its actual
polyline directly, avoiding a second independent sampling implementation.

A reservation also now retains insulation TOP height (centreline + old radius).
A later route requires top height + 4 mm requested gap + its OWN radius. This
correctly includes both different radii. The old current-diameter formula could
under-clear a thick old cable when the new cable was thinner. Scene-authored route,
jumper and instrument radius values flow into this path; .7 mm remains the default
for compatible old Core calls that omit a reservation radius.

All coordinates/radius/path and interpolation work counts are validated BEFORE
traffic/height state is changed. An invalid late vertex must not leave half a
reserved route behind. Support: 1 um..5 mm radius, finite coordinates within +/-10 m,
2..100000 input vertices, at most 200000 interpolation intervals per reservation.
Routes themselves use the same lower radius support check. Out-of-bench reservation
XY is still clamped to the existing bounded routing grid; this is NOT an expanded
bench or proof of valid off-bench routing. Existing elevated fallback semantics
and warnings remain. Reserved heights are still a grid heuristic, independently
checked by the diagnostic; this is not continuous collision-free routing proof.

## Added verification specifications — registered, NOT executed

`CableSelfClearanceTests` specifies:

- an internal bow-shaped self-crossing with negative insulation gap;
- 1001-point straight polyline without false self-collision and with bounded work;
- shared-terminal closed loop versus a real distant interior intersection;
- projected crossing with real vertical separation;
- sparse two-vertex manual reservation detected at its unsupplied interior;
- thick-first/thin-second crossing using both insulation radii and requested gap;
- late malformed reservation rejected without any traffic/height mutation.

The earlier inter-cable/body/endpoint/budget tests remain registered as regressions.
Only source member/definite-assignment scans, changed-file syntax, XAML XML/name/
event references and whitespace checks are used. No compiler/runtime/visual proof.

## Still open

Local bend-radius/curvature/elasticity, tension/slack, continuous curved-tube mesh
certification, exact connector/hole/rotated solid models, electrical insulation
ratings and actual PCB layers/vias/trace DRC remain unsupported. No authored route
is automatically rewritten. The full original material/semiconductor/uncertainty/
reference/graphics/Windows acceptance request is still open, not declared complete.


## Controlled bend/profile follow-up

See `CABLE_BEND_PROFILES_AND_PREVIEW.md` for actual 3D length/corner analysis and
circular tangent candidate geometry, captured-peer validation and visible overlay.
These do not turn the previous local-clearance heuristic into mechanical certification
or change persisted routes/electrical conductor length.
