# Persisted authored polyline bend edits

## Delivered scope

Previous circular bends were captured-render-path previews only. This package
adds an explicit persisted edit for a selected **authored Polyline WireRoute**.
It prepares sampled circular-bend chords, draws an amber candidate, requires user
acknowledgement, and writes interior points into the existing WireRouteMap only
on Apply. Existing project snapshot/save/load already stores these control points;
no new schema or electrical primitive is introduced. Schema stays 24.

This does NOT persist analytic arcs or turn every captured route-part preview into
an authored route. Smooth/automatic/45-degree/orthogonal route modes must be changed
deliberately to Polyline first. No implicit rendered-curve baking or ID guessing.
Controls in the saved-route panel use radius/tolerance from the existing geometry
panel. No loop of small hidden edits; each apply is one validated replacement.

## Preparation and representation

Scene resolves both actual pin positions using the renderer's existing pin resolver
and the exact existing 0.45 mm endpoint lift. Pins must still share a declared net.
Start/end remain dynamically resolved pin endpoints, never inserted as saved
interior controls. Existing authored controls form the source polyline.

Core preparation refuses duplicate/zero-length legs, absent authored corners,
non-Polyline modes, nonfitting/unrounded corners, target radius <= insulation
radius, or any candidate exceeding the existing 64 interior-control limit. No
silent decimation, tolerance relaxation, partial corner application or topology edit.
Circular construction reuses the existing tangent/sagitta bounded algorithm.

Saved points approximate the target circular arcs as a **polyline**. Requested
radius/analytic target arc metadata remain in the report; no continuous-curvature
or flexible-cable mechanics claim is made for the persisted piecewise chords.
Endpoint coordinates, pin identity, route ID, colour and insulation radius remain.

A bounded nonlocal self-clearance audit checks the candidate stored chords at
original insulation radius. Incomplete checks or witnesses refuse preparation.
It uses existing local-arclength exclusions, no terminal access exception. This is
not an exact swept-solid, analytic-arc tube, body or peer collision certificate.
After Apply, normal scene rebuild recaptures routes and clearance diagnostics;
body/peer warnings must still be reviewed. Overlay is always amber and enlarged
15% for visibility, never a green certified candidate.

## Transaction and history

`WireRouteGeometryChange` holds immutable before/after route snapshots and resolved
endpoints. Apply/Undo validates exact route ID, pins, mode, appearance and every
control coordinate against the expected state; terminal displacement >1e-10 m
refuses. No deleted or interveningly edited route is overwritten. State changes
only after validation; duplicate Apply/invalid Undo refuse.

`WireRouteGeometryHistory` is bounded (32 default; core 1..128), changes stacks only
after successful route mutation, clears redo on a new commit and drops oldest undo
when full. UI requires selecting the history entry's route before undo/redo. This
is session-only history, not a project-persisted undo log. Loading/replacing the
project or built-in fixture explicitly clears it, preventing cross-document undo.

Preparation also captures scene version and electrical fingerprint. Publication
checks window/cancel/version/current-route guards; Apply rechecks version, route,
fingerprint and newly resolved endpoints. Scene rebuild invalidates preparation
and candidate CSV. Document close cancels preparation through existing geometry
lifecycle. Generic and authored preview workers share a mutual busy guard to avoid
competing overlays. Long individual geometric checks can delay cancellation.

Apply never rebuilds electrical stamps or infers net membership. Scene refresh is
a separate step: if rendering fails after the map edit, UI explicitly reports that
the edit succeeded and session Undo remains available, rather than falsely calling
the transaction unapplied. Runtime/graph topology is unchanged by route coordinates.

## Reports and export

Prepared report retains route/pins, original and replacement counts, chord and
analytic lengths, radius/tolerance, arcs and bounded self-check results. CSV keeps
all before/after interior points, identity and self-check status. It describes a
prepared candidate, not a clearance certificate or proof the file was saved.
Numbers are invariant; text uses existing spreadsheet-safe quoting.

After applying, use the existing project Save action to write the project; normal
route serialization retains the replacement points. No autosave or hidden disk
write is added. Export candidate CSV before applying because scene rebuild clears
its prepared-state export cache.

## Registered tests — NOT executed

`AuthoredWireBendTests` is registered in SelfTestHost: bounded quarter-turn chord
construction, identity preservation and candidate self-check; apply/undo/redo exact
route restoration; stale appearance and moved-terminal refusal without mutation;
non-Polyline/invalid tube radius rejection; cancellation; incomplete self-check;
qualified before/after export and clearing history. Existing route persistence
code is reused; no new executable serialization round trip was performed.

Source inspection, C# syntax parsing, member-model/definite-assignment scans,
XAML XML/name/handler and diff whitespace checks only. No build, CI, executable
tests, Windows visual/input/persistence acceptance or mechanical runtime proof.

## Remaining original acceptance

Automatic authored baking for other routing modes, body/peer revalidation gating,
analytic persisted arcs, conductor physics, exact PCB solids/DRC, calibration of
material/semiconductor/equipment/thermal models, full reference/graphics review
and integrated Windows acceptance remain open. This is not full project completion.
