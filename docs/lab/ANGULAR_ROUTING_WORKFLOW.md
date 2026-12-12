# PCB-style / orthogonal workbench wire geometry

## Implemented, 2026-12-06

Two new saved `WireRoutingMode` values extend, not replace, existing modes:

- Pcb45: XY segments use horizontal, vertical or 45-degree directions.
- Orthogonal: XY segments use horizontal/vertical directions only.

They are **3D cable presentation styles**, not fabricated PCB copper, net-class
routing, electrical transmission lines or design-rule-checked PCB layouts.
Vertical height ramps still separate crossings and reach exact endpoint heights.
The angular constraint is in the workbench XY plane, not in 3D slope angles.

BenchCableRouter first tries the two shortest allowed elbow arrangements. If
blocked, bounded A* uses allowed grid directions (cardinal-only for Orthogonal).
Off-grid endpoint connections are themselves converted to allowed elbow legs.
Whole-path shortening only accepts shortcuts with allowed angles and obstacle
visibility. Spline/fillet rounding is disabled for these angular modes. Exact
start/end XYZ is preserved; endpoint/body exemptions and explicit elevated
fallback remain as documented for the base router, so this is still a heuristic
and not a universal 3D collision guarantee. Out-of-bench emergency fallback also
retains the existing explicitly warned behavior, not an angular-routing guarantee.

The workbench top bar now has Clean cables / PCB-style45 / Orthogonal90 for
**automatic** routes, including unconstrained instrument leads and free-hole
jumpers using the automatic router. The already-existing Top camera button is
the plan-like view for angular placement/bend editing; it was not newly invented
or replaced by an unrelated camera implementation.

Saved pin-to-pin routes have their own style in the right-side wire editor.
Their existing draggable saved control points remain exact anchors. Each interval
is routed in the selected angular style. Computed intermediate elbows are derived
geometry, not silently saved editable pins. Saved manual SmoothCurve/Polyline
behavior and explicit free-hole bend paths are retained. Automatic routing mode
never changes circuit connectivity, pin identity or crossing/net semantics.

Prepared manual wire paths are cached for each scene rebuild. The geometry used
for cable reservations is exactly the geometry drawn, so an angular wire does not
reroute around its own reservation on the second pass or double-count warnings.
No physics/cache persists across topology by way of this presentation cache.

## Save/load

Schema **19** persists new per-wire modes and the workbench automatic cable style.
Older files retain Clean/SmoothCurve defaults. Loading validates styles; save/load
updates the top selector without firing an intermediate rebuild against a partially
loaded project. Old applications reject the newer schema rather than discarding
unknown angular geometry. Physics/topology/schema values otherwise unchanged.

## Regression source additions, not executed

Registered AngularCableRoutingTests: clear and blocked routes in both modes,
allowed XY directions, obstacle avoidance, exact off-grid endpoint XYZ, per-wire
style/control-point and global-mode round-trip, unchanged graph connectivity.
Changed-file C# parsing, member/definite-assignment checks, XAML XML/name/handler
checks and git diff checks were run. No build, CI, static_checks.py, executable
self-test or Windows runtime was run. No intermediate owner test requested.

## Still outside this delivery

No trace-width/clearance DRC, via/layer stack, copper fill, board fabrication,
global multi-net optimum, generated-elbow dragging, new orthographic camera engine
or guaranteed no-collision result. Existing manual point editing is retained.
The broader nonlinear passive/material/aging/reactive-breadboard/full-equipment
and runtime persistence requirements are still unfinished.
