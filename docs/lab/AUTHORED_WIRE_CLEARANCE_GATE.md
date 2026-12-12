# Mandatory authored wire body/peer gate

## This continuation supersedes the earlier ungated Apply limitation

`PERSISTED_AUTHORED_WIRE_BENDS.md` delivered sampled persisted geometry but did not
gate body/peer checks. Apply now requires a complete checked candidate; there is
no UI override. Undo AND redo targets are independently rechecked against the
current captured scene before history mutation. A previously valid path is not
assumed valid after surroundings move. No project schema change (24).

## Explicit identity and captured data

The scene's authored-route reservation records the actual WireRoute ID alongside
its rebuild-local route-part ID. Only a unique explicit mapping with matching
source coordinates, point count and insulation radius can identify the original
path to exclude. Missing/duplicate identities, changed coordinates or changed
radius refuse; coordinate resemblance, common nets and coincident endpoints never
identify an original. Other mapped or unmapped path parts remain peers.

This mapping is supplied for the whole explicitly authored reservation path.
The edit still accepts Polyline only; angular routes with split capture parts or
smooth/automatic interpretations are not silently baked. Convert mode deliberately,
rebuild and prepare again. Peer lists include the existing rendered capture scope,
not an invented exact physical harness model.

`CableCandidateWorkspace` makes an immutable copy of <=1024 parts, <=200000 vertices
and <=10000 body envelopes. All coordinates/radii/access dimensions and bodies
are validated through existing domain rules. Live capture mutation does not change
the worker snapshot. CaptureComplete/Failure is preserved. Scene version and exact
source route/endpoints remain checked by the existing preparation/apply lifecycle.

## Targeted checking and shared budget

Candidate is checked against supplied conservative body AABBs and itself once,
then in isolated pair audits against every other captured part. Original path is
excluded only by validated explicit identity. Peer self warnings cannot consume
the full candidate witness space unnoticed: pair isolation and witness-cap checks
propagate incompleteness instead of inferring absence of collision.

One shared budget (default 250000, maximum 2 million) counts work consumed by body,
self and peer audits. Exhaustion, unvisited peers, incomplete capture, diagnostic
capacity exhaustion or ANY candidate witness blocks Apply. No truncation or
empty-list success. Peer-only warnings are not falsely attributed to candidate,
but their consumed work still counts toward budget. The gate can conservatively
refuse complex scenes; this is not a measured performance guarantee.

Surface margin defaults to 1 mm. Existing insulation radii, endpoint terminal-access
and shared-endpoint/local-arclength exclusions remain. Closed/contact exceptions
are therefore NOT certified collision-free. Checks are on the stored sampled
polyline, not an analytic arc tube, elastic wire, exact connector or PCB solid.
Conservative body AABBs may reject a physically clear route; there is no hidden
unsafe override. Improve geometry/capture or edit path explicitly.

## User-facing diagnostics

Prepared candidate report/CSV now includes complete gate result, explicitly excluded
capture, budget use, margin/access dimensions, each checked peer and all candidate
findings. Apply's checked-plan wrapper enforces the gate before route/history write.
The old low-level geometry change API remains a topology-independent transaction,
not an automatic clearance certificate; the user-facing workflow uses the wrapper.

Amber overlay remains a candidate, even when supplied checks pass. Up to 64 actual
witness locations receive red 3-axis crosses, with no electrical pick identity.
All witnesses remain in reports; additional markers are not silently equated with
additional object collisions. Clearing/rebuilding preview removes markers. Nothing
about mesh overlays creates graph pins, electrical primitives or contact identity.

New inventory actions show/export explicit authored mappings, ambiguous mappings,
part radii/access dimensions, bounds and lengths, exact captured vertices and
supplied body envelopes. Sum of captured PART lengths is explicitly NOT a unique
cable bill or electrical conductor length: capture parts can overlap/split.
Inventory export checks scene version again after choosing a destination.

## History and persistence

Apply validates current scene version/fingerprint/route/endpoints and complete gate.
History revalidation runs in a worker with existing cancellation/busy/version guards,
then rechecks selected route. Failed checks do not consume history or alter routes.
Undo can now refuse if its old path intersects the current captured surroundings.
This is intentional, not permission to bypass the check. Existing save/load retains
accepted interior controls; session undo is still not persisted in project files.

No authored connectivity, source values, conductor gauge or electrical R/L changes.
No build, runtime or visual acceptance is inferred from these edits.

## Registered tests — NOT executed

`AuthoredWireClearanceGateTests` is registered: unique identity/original exclusion,
immutable snapshot, no coordinate-based identity guessing, ambiguous-source refusal,
stale geometry refusal, crossing peer and body intrusion, incomplete capture,
mandatory Apply preserving route/history on failure, budget exhaustion and reports.

Only source inspection, changed C# syntax parsing, member/definite-assignment scans,
XML/name/handler and diff whitespace checks. No build, CI, executable tests,
Windows visual/interaction validation, mechanical proof or performance measurement.

Full original scope remains open: exact mechanical/PCB geometry, analytic arc
persistence, full graphics/reference acceptance and calibrated semiconductor,
material/equipment/thermal/uncertainty behavior are not completed by this gate.
