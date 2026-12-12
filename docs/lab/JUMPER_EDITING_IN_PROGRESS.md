# Saved jumper editing — OPEN implementation checkpoint

This is an intermediate checkpoint in an OPEN continuation, NOT a completed
10000-useful-net-line delivery. The owner's 10000-line minimum remains unchanged.
Do not count this checkpoint as acceptance or reset the open delivery's scope.
No compilation, executable tests, CI or tools/static_checks.py were run.

## Further open checkpoint: direct polylines and indexed draft commands

Schema 25 adds explicit `pathMode` to saved jumpers (`legacy` or `polyline`).
Missing mode in older documents retains the previous interpretation: zero anchors
means automatic routing; nonzero anchors means lifted, rounded presentation.
The v24 migration path preserves that default. Unknown mode values refuse rather
than silently replacing geometry. New polyline files are newer than v24 readers,
so an older supported reader refuses the schema instead of dropping path semantics.

In direct-polyline mode all retained intermediate anchors are connected without
injected terminal lifts or quadratic rounding. An empty direct polyline is a known
straight contact-to-contact segment, NOT automatic routing. Endpoint positions
still follow their physical boards, and intermediate anchors remain start-board
local. `ExactPolyline` describes interpolation semantics, NOT bitwise arithmetic,
world immobility, swept solids or a manufacturable sharp-cornered cable.

Typed capture can now stage an exact direct polyline from the ACTUAL displayed
centerline, singly or for an explicitly selected group. Every intermediate captured
vertex is retained; more than 258 total vertices refuses, without simplification.
Conversion compares every inverse/forward frame-transformed vertex with the source
using the existing 1e-10 m comparison tolerance and reports the maximum difference.
This tolerance is not a measured mechanical accuracy claim. Incomplete/ambiguous or
stale-source captures refuse. Nothing is applied until the normal prepare/check/
acknowledge/apply sequence completes. Coincident peers are still obstacles.

Full-value copy/equality, bend transformations, retarget/reversal, strict single and
batch drafts, profiles, renderer, typed clearance and selected-jumper metadata edits
retain representation mode. Clearance exports explicitly record original/candidate
mode alongside retained centerline vertices. No conductor parameter is inferred.

Indexed commands operate on the selected draft only: insert/replace/remove/reorder,
translate, height, planar rotation/mirror, reverse, local simplification, explicit
mode conversion and direct-segment splitting. Coordinates are always start-board-
local SI metres, even when the loaded draft had world rows. The UI lists both local
and world anchors in mm. Commands invalidate preparation/checks and do not mutate
saved geometry/history; the user still prepares and checks before Apply.

Added unexecuted JumperPolylineTests for actual captured vertices on a rotated/
elevated board, no second smoothing pass, mode preservation, schema/draft roundtrip,
real missing-mode v24 migration, invalid mode, direct zero-anchor route, split and
refusal cases. Extended the existing physical DC regression to freeze geometry,
rebuild/solve the actual contact/copper network, reopen the project, and undo model
geometry while asserting the same transfer. These are WRITTEN expectations, NOT
observed runtime results. No build/test/CI was run.

Still open: checked UI undo to a formerly automatic unknown destination continues
to REFUSE. Raw model history restores original mode exactly, but the UI must not
pretend a new automatic routing result is already checked. Users can first capture
an explicit polyline and then make subsequent geometry edits with checkable targets.
No claim that this completes automatic route planning/history semantics. Windows
interaction/rendering, owner test execution and full original lab scope remain open.
The 10000-useful-net-production-line floor is not reached; this checkpoint does not
reset it or constitute a complete Continue delivery.

## Additional open checkpoint: typed clearance and atomic batches

The continuation now wires a mandatory supplied-geometry check into the saved-jumper
Apply action. Every captured hole-to-hole path carries a separate JumperId, never
inferred from coordinates, nets or the pin-to-pin AuthoredRouteId. Exactly one
matching original capture may be excluded. Ambiguous/missing identities refuse;
coincident unrelated peers remain obstacles. Explicit original paths must match the
shared rounded renderer samples and resolved physical endpoints. Original automatic
paths use the actual captured centerline, not their hypothetical profile.

Candidate destination paths MUST have explicit bends. Automatic future paths are
not known and cannot pass. Captured intermediate samples can be copied as editable
local anchors, but legacy lift/rounding is reapplied: this is NOT an exact freeze.
Undo to a formerly automatic destination consequently refuses rather than granting
unknown geometry a clearance pass. Exact freezing/routing representation is open.

JumperClearanceWorkspace owns bounded copied paths/body boxes and compares each
candidate against body envelopes, distant self-segments, unchanged peers and other
batch candidates. The shared comparison budget, route/body and peer-pair ledgers,
witness-retention caps and capture completeness all participate in refusal. Retained
original/candidate coordinates and route identities are included in CSV. Existing
terminal-access, coincident-endpoint and local-arclength exclusions are disclosed;
passing supplied checks is not swept-solid, bend-radius or electrical certification.

WPF checks run on a captured model snapshot off the UI thread, with cancellation,
scene-version/runtime-epoch/generation checks before publication. Apply also checks
workspace identity, all board poses/definitions/profiles, jumper values and seats;
contact occupancy is validated live. Radius is fixed to the rendered 0.55 mm,
not an editable diagnostic value that could manufacture a pass. History replay
rechecks the requested target against the CURRENT captured scene before mutation.

Atomic batches support 1..64 existing identities, explicit selected-id draft
readback/import/export, staged overlays, whole-batch check, explicit Apply and
session undo/redo. Final contact assignment is validated together, permitting
intentional swaps without transient occupancy conflicts. Workspace replacement
validates and allocates before replacing any member. Electrical changes require
acknowledgement in both directions. No-op, stale, occupied or incomplete batches
refuse without consuming history. Single/batch histories share model state and
refuse intervening changes; they are not a unified persisted project timeline.

Added and registered JumperClearanceTests and JumperBatchEditTests; NOT executed.
Coverage written for identity ambiguity, coincident peers, source staleness,
capture/budget/cancellation refusal, unknown automatic destinations, atomic endpoint
swaps, acknowledgements, live occupancy, draft boundaries and stale batch undo.
Source scans do not establish any of those runtime results.

The text below describes the earlier checkpoint; this section supersedes its
absence-of-clearance-gate statement. The >=10000 useful net production-line minimum
is STILL NOT reached by this open package. This remains an incomplete checkpoint.

## Implemented at this checkpoint

Core editing separates the jumper's full attributed electrical data from its local
bend geometry. JumperEditValue deep-copies mutable ParameterSpec validity data;
provenance is immutable. Snapshots compare resistance/conductor metadata including
uncertainty and declared ranges, not just typical values or object references.

JumperEditChange captures a specific workspace instance, exact before/after value
snapshots and supporting board pose/immutable definition guards. It revalidates
physical holes and live seat/peer/instrument occupancy before any replacement.
Electrical contact/model changes require acknowledgement both forward and backward.
No-op edits refuse. Stale/deleted wires and moved/resized/replaced supporting boards
refuse rather than overwrite intervening work. Bounded session undo/redo updates
stacks only after successful model mutation. New edits clear redo only on success.
Project/fixture adoption clears the session history, not saved jumper data.

JumperBendOperations supports indexed insert/replace/remove/reorder, translation,
height, planar rotation/mirror, frame rebase, retarget, reversal and local collinear
simplification. Simplification's tolerance is a local removal diagnostic, NOT a
global deviation/clearance guarantee. Start-board changes can preserve WORLD bend
positions by explicit inverse transform into the new start-board frame. Reversal
rebases and reverses intermediate controls. Geometry never changes electrical cut
length, metal diameter, R(T), L or contact identities by inference.

JumperAuthoredPath now supplies saved-bend presentation centerlines to both the
renderer and editor profile. The pre-existing quadratic corner rule and eight
subdivisions are retained. Removing renderer duplication is not new delivery line
credit. Profiles report endpoint separation, control polygon, 8/16-subdivision
chord lengths, refinement difference, coordinate bounds and explicit cut length.
The refinement difference is NOT an error bound. Quadratic presentation rounding
is NOT a minimum bend radius, elastic cable model or calibrated conductor shape.

Zero-bend jumpers still use the existing obstacle router. Their profile/preview
explicitly describes a hypothetical lifted path, NOT the actual automatically
routed centerline. This limitation must not be silently removed from the UI.

Strict bounded text drafts use invariant SI metres and explicit coordinate frames:

```
id|jumper.1
start|board.main|<actual-strip-id>|0|terminal
end|board.main|<actual-other-strip-id>|0|terminal
frame|start-local
basis|Explicit geometry/contact edit; preserve electrical wire parameters
bend|0.01|0.01|0.008
```

The example's strip placeholders must be replaced with real definition strip IDs;
use Read Selected to get authoritative IDs. `frame|world` converts all bend rows
once into the destination start-board local frame. Mandatory id/start/end/frame/
basis rows; <=256 bends, <=280 lines, <=128 Ki characters. A draft imports no
resistance/material defaults: Build preserves the current selected wire's attributed
electrical model. Loading does not apply or select a different wire.

Workbench inspector supplies read/import/save, prepare/amber preview, discard,
explicit Apply, session undo/redo and candidate CSV. Changed circuit epoch/scene
version invalidates prepared application/export. Non-pickable tube preview leaves
the saved branch unchanged. Explicit limitations acknowledgement is required;
contact/model edits additionally require electrical acknowledgement. Post-model
render/refresh errors are reported as such, not falsely called transaction refusal.

Read/prepare exposes pickable amber bend handles. Dragging projects onto the chosen
bend's horizontal plane at its original height; Shift quantizes local X/Y to board
pitch. Pointer anchoring avoids jumping a bend to the clicked sphere surface. During
drag only the moving handle is redrawn. Release stages a text draft and prepares it,
never applies it. Esc, lost capture, scene/epoch change or invalid coordinates cancel
without touching saved data/history. Mouse wheel cancels before camera zoom; other
mouse-down gestures cannot start over an active bend drag.

Start/end contact picking uses the actually hit board's rotated local frame, exact
hole-center snapping and live component/jumper/supply/generator/scope occupancy.
Changing start board preserves world bend positions. Retargeting stages a draft
only. Same physical hole twice refuses. Role/colour never imply voltage or ground.
All modes cancel competing wire/instrument attachment gestures before taking input.

Existing project serialization already persists endpoints/local bends; no schema
bump or history persistence is introduced by this checkpoint.

## Still open before a full continuation delivery

- Reach the required >=10000 useful net implementation lines through actual integrated
  remaining functionality, not padding, generated code or repeating infrastructure.
- Finish exact automatic-route freezing/authoring and its history semantics. Typed
  identities and mandatory supplied body/peer gates are now integrated in source,
  but automatic destination paths deliberately refuse and runtime acceptance is open.
- Complete direct manipulation/tool-state review, batch transaction/route operations,
  per-bend insert/delete controls and richer routing diagnostics as coherent work.
- Add save/reopen and actual physical-network regression coverage for topology-
  preserving geometry edits and deliberately changed contacts, without running it.
- Reconcile the delivery contract's older unimplemented-bend statements only when
  the full package is ready; owner Windows interaction/master review remains open.

## Source-only evidence

JumperGeometryEditTests registered, NOT run: full-value geometry undo/redo, snapshot
isolation, workspace identity, electrical acknowledgement, occupied replay refusal,
board movement staleness, intervening edits, rotated cross-board rebase, reversal,
draft roundtrip, duplicate rows, endpoint centerline invariants, insertion/removal,
explicit conductor-length preservation and automatic-path qualification.

Changed C# syntax trees, member model, definite-assignment scan, XAML XML/name
uniqueness/new-handler declarations and whitespace diff checked. These do not prove
compilation, numerical correctness, WPF rendering or interactive behavior.

## Independently discovered prior charge-network defect

DiodeChargeNetwork derived primitives previously started frequency validity at 0,
but ParameterSpec.ValidWithinFrequency requires a strictly positive minimum. Source
inspection therefore exposed an unconditional refusal for the usual derived band.
Use double.Epsilon as the positive lower boundary, intersect with declared
conduction bounds, and reject an empty/non-range intersection. This is a positive-AC
model, not a new DC-limit validity claim. Added a regression asserting that real
expanded primitives have positive lower bounds and the requested upper ceiling.
The test was written, not executed. Earlier source scans did not establish runtime.
