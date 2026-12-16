# 45-degree rotation — work in progress, NOT an acceptance certificate

This is an internal engineering checkpoint, not a completed increment or a
request for the user to start the next debugging round. The user's release
condition remains open. Do not present source inspection as actual execution.

## Change boundary

Baseline for this new increment: `3a57e0e7` on
`arena/53376ff1-projech-ocsfft`. Historical CAD and older rotation work must not
be counted again. Simulation engines and numerical component laws are unchanged.

## Authored changes

- Workbench Space/R and reverse-Shift steps are 45 degrees. The board rotation
  command uses the same angular increment; its mounted parts continue to move
  with the actual board transform.
- Instrument domain editing and JSON reading accept 45-degree multiples.
  Diagonal body bounds use the sine/cosine rectangular projection, not the old
  cardinal-only width/depth swap. Existing collision/boundary refusal remains.
  Orthogonal cable routing retains its correct 90-degree label.
- `PackageRotation.Exact` dispatches to the existing retained, native, or
  measurement-overlay authoritative movement contracts. It never silently
  detaches a package to make a diagonal heading appear successful.
- A failed seated body-centre rotation can prepare a separate `ToBench` plan.
  The UI discloses relocation coordinates, removal of real copper contacts,
  retained named wiring nets, invalidated readbacks, cancellation and Undo.
  Confirmation defaults to Cancel. The document is checked again before
  publication. The finite search refuses to fabricate a free position when
  every reviewed position is blocked.
- Configured film, oxide, double-layer, wound/constructed inductor, mechanical
  tuning and shared magnetic assemblies now have dedicated construction
  reserves. Each uses the actual validated construction geometry and original
  enclosure, not a generic package substitute. Paths, carrier offsets, full
  tuning travel/sweep and transformer winding/core inventory are included.
  Unknown definitions and missing construction values remain unsupported.
  These are conservative interaction guards, not manufacturer CAD clearance.
- Old tests which explicitly required those known constructions to remain
  unresolved were updated to require dedicated non-generic reserves instead.
  The rigid-centre test now transforms the actual local reserve centre: a
  correct carrier/actuator envelope need not be symmetric about its datum.

## Authored acceptance coverage (not executed here)

- Existing per-family WPF contracts now enumerate every actual AnalogCatalog
  family, preserving the thirteen explicitly requested family keys as mandatory
  inventory witnesses. They check eight preview headings and actual positive
  and negative 45-degree free rotation for each catalog row.
- `AllPackageHeadingTests` independently enumerates **all** PartLibrary templates
  including sources and **all** ProjectPhysicalCatalog rows without the
  analog-only discovery filter. Compatible carrier variants are exercised too;
  refusal to create an incompatible carrier is not counted as carrier success.
- `NativeCompoundRotationTests` independently samples actual construction
  geometry, checks containment in the rotated dedicated reserves, and exercises
  actual motion at all eight headings. Per-owner failures do not skip later
  library entries.
- `AllRetainedExteriorHeadingTests` renders all retained definitions, including
  discovery-hidden rows, with native and compatible carrier exteriors. It checks
  mesh indices, materials, finite eight-heading bounds and retained construction
  identity. It is registered in both the production self-test UI and standalone
  Windows acceptance runner.
- `PackageRotationTests` covers direction, full eight-step cycles, invalid
  inputs, immutable source/candidates, explicit seated detachment, no implicit
  unseating, contact/net identity and persisted diagonal documents.
- Instrument tests cover each instrument at every heading, reverse turns,
  persisted diagonal layouts and projected dimensions.

## Evidence actually obtained in this Linux workspace

- `python tools/test_package_rotation_wiring.py`: 12 source-integration checks.
- `python tools/test_family_package_contracts.py`: 8 checks.
- `python tools/test_package_assets.py`: 13 checks.
- `python tools/test_lab_user_access.py`: 8 checks.
- C# tree-sitter parsing of edited/new C# files: no syntax-error nodes.
- `git diff --check`: clean.

None of those commands compile or execute the C# changes. There is no local
.NET SDK/WPF runtime. The previously authored Windows runner has not returned
logs/results from the user's selected local Windows execution path. The previous
Actions attempt was blocked before jobs started by account billing/spending
limits; that is not evidence of a compiler error or a successful build.

## Open release gates

1. Compile every changed C# file with the actual .NET 10/WPF project references.
2. Execute all new and existing runtime tests; resolve actual failures rather
   than turning safety refusals into successful insertion claims.
3. Inspect the actual scene, selection/hit testing, leads/labels, source controls,
   drag/rotation confirmation, Cancel and Undo/Redo on Windows for the complete
   inventory and all eight headings. Mesh finiteness is not visual acceptance.
4. Verify actual functionality under the existing models without modifying the
   simulation engine. Preserving serialized construction alone is not proof of
   electrically correct runtime behaviour.
5. Independently meet the requested useful-new-code threshold. Current change
   accounting against `3a57e0e7` was **858 useful added C#/Python lines**, excluding
   blank/comment-only/brace-only lines; it is **not 3000**. Do not pad, count asset
   data, or reuse historical increments to claim that requirement.
6. Do not announce completion, stable output, universal acceptance or a new
   deliverable until the user's conditions have actually been established.

## Additional unaccepted audit work (2026-12-06)

Actual package and instrument render paths now expose world-space mesh,
material, terminal identity and production WPF ray-picking audit records.
Authored eight-heading tests exercise the real package builders, instrument
controls and sockets, terminal covariance, immutable source documents and
reference-marker contact preservation. These tests have NOT executed here.
The standalone Windows runner can save fitted-camera PNG evidence with a
filterable inventory and bounded provenance records. Captured images alone do
not establish visual approval; source/binary correspondence is explicitly not
independently established. No evidence images were generated in this sandbox.

Publication failures no longer trigger a misleading detached-rotation offer.
An unverified rollback instead tells the operator to stop and reload a known
project. Whole-turn retained-package rotations are normalized to the same
no-op policy as native packages. Runtime semantics remain unverified.

Portable source-wiring suite: 55 tests passed (14 audit, 12 rotation, 8 family,
13 assets, 8 access). Tree-sitter parsed 18 changed/new C# files; this is NOT
compilation. A targeted namespace scan found zero issues in 15 App/Core files
before the last ray-picking additions. The independent useful-added-source
recount against 3a57e0e7 is 1889, excluding blank/comment/brace-only lines. The
3000-line condition remains unmet; previous increments are not recounted.
Windows compilation, WPF execution, manual per-part eight-heading visual and
functional acceptance, and redistribution-license review remain release gates.
The previously observed CI billing block has not been bypassed or mistaken for
a test result. This checkpoint is work in progress, not an accepted deliverable.

## Per-feature audit hardening (2026-12-06, continuation)

Added a per-mesh local-heading comparison alongside aggregate bounds. It checks
original selection tokens, pin identities, face topology, texture coordinates,
front/back finish content and bidirectional surface correspondence. It rejects
nonfinite authoritative poses, which must not pass through NaN comparisons.
Actual package and instrument heading contracts now invoke this comparison.
The new nearest-triangle hierarchy handles faceting without confusing distance
to a sparse vertex with distance to the rendered surface. Adversarial authored
fixtures cover stationary details inside unchanged bounds, swapped terminals,
missing finishes, degenerate sphere-pole faces, bounded queries and all eight
rigid coordinate frames. Material signatures serialize existing WPF material
content read-only; only frozen material signatures are cached. They do not load
XAML or replace the production renderer.

New unfiltered catalog history contracts author eight real publication steps,
whole-document Undo/Redo, no-op preservation of redo, original named-net
preservation, and opposite-direction history branching for native, retained
and compatible carrier assemblies. All these C# contracts remain UNEXECUTED.

Portable source-wiring suite: 59 tests passed (18 audit, 12 rotation, 8 family,
13 assets, 8 access). Tree-sitter parsed all 36 changed/new C# files against the
ongoing increment baseline; targeted namespace checks found zero issues in 12
currently changed App/Core files. Neither check establishes compilation.
Independent useful-added-source count against 3a57e0e7: 2600, still below 3000.
No Windows/WPF execution or visual/function acceptance is asserted. All earlier
release gates, including actual build and every-part manual inspection, remain.

## Pose assertions, actual insertion history and shaft controls (continuation)

Per-pose assertion scopes now attach failed nonthrowing SelfTestHost checks to
the exact component/heading PNG row. A successful PNG save cannot erase a failed
terminal, finish, covariance or picking assertion. Captures require their own
nonempty matching assertion scope; diagnostic text is bounded while the full
failed-assertion count is retained. Nested and independent worker isolation have
authored tests. Captured-with-contract-failures rows are explicitly identified
in both JSON and the gallery; no captured image is marked visually approved.

Added authored seated-package heading tests for compatible native resistors,
ceramic capacitors, LEDs, all three educational potentiometer packages, and
retained primitive/IC carrier fixtures. They distinguish accepted exact turns
from independently confirmed clear-bench alternatives and verify actual contact
restoration through whole-document Undo/Redo. They do not treat detachment as a
breadboard insertion pass. Added unfiltered native/retained potentiometer tests
for normal/fine bidirectional shaft commands at all eight package headings;
body rotation must preserve shaft position and shaft commands must preserve
body placement. These are document/control contracts, not solver execution.

Portable suite before the final missing-assertion capture guard: 61 source-wiring
tests passed (20 audit, 12 rotation, 8 family, 13 assets, 8 access). Namespace
scan: zero findings in nine changed/new App/Core files. Syntax parse: 40 C# files
against 3a57e0e7, not compilation. Useful-added-source recount before the final
three-line capture guard: 2940; the requested 3000 threshold remains unmet.

Windows run 49857853391 for pushed 300d7451 was inspected without retrying it.
Job/check 153634302528 has no executed steps; its annotation explicitly says
recent account payments failed or spending limit must be increased. Thus there
is still no Windows compilation, WPF test execution, image evidence, manual
per-part eight-heading approval or stable-release acceptance from this work.

## Response to the supplied Windows run: 79 failures and excessive duration

The user supplied an actual Circuit Laboratory result of 635870 passed / 79
failed, with the real render case taking 336714 ms, catalog history 271675 ms,
and the heading inventory 107741 ms. This supersedes the earlier lack of any
runtime feedback. The corrected code below has not been rerun on Windows here.

Mapped the reported failures to six underlying defects:

* Three invalid-angle assertions still treated newly supported 45 degrees as
  invalid. They now use 22.5 degrees; production support is unchanged.
* The drum inductor appended flange vertices to a frozen CylinderZ mesh. Its
  per-instance append target is now a deep mutable clone.
* Air/frame winding builders intentionally supply no central solid. Do not
  publish their empty placeholder as an actual pickable mesh; their existing
  winding/core finish geometry remains mandatory and still audited.
* Exposed analog terminal pads and leads were registered as the body. On the
  three reported packages, a pad obscured the smaller named endpoint sphere.
  Bind the existing pad/lead meshes to their original named terminal instead.
  No endpoint, case appearance, simulation model or nearest-hit policy changed.
* The adversarial NaN fixture threw in Placement's validating constructor before
  reaching the comparator. Use explicit public-field initializers to exercise
  the intended corrupt-pose guard.
* Carrier fixture net names included '+' from real terminal labels. Generate
  separate legal indexed net IDs while retaining the original PinId mapping.

Added focused authored Windows regression contracts for winding rebuilds and
visible terminal selection, plus portable source-wiring guards. Existing
all-entry/eight-heading render and picking tests remain registered and strict.

Performance changes (not yet benchmarked on Windows):

* In-app compact logging is the default: all assertions execute and count, all
  failures/case boundaries remain, but successful assertions generate a progress
  line per 1000 rather than hundreds of thousands of TextBox log entries. The
  checkbox "Log each passed assertion (slower)" restores detailed logging.
* All-part document heading inventory now visits each of the eight distinct
  physical poses once, alternating positive/negative requests, instead of
  strict-serializing both equivalent directions for every pose (16 -> 8).
* Every catalog entry still tests diagonal publication/Undo/Redo/no-op/branching;
  full eight-entry journal cycles are representative native and retained cases
  rather than repeated for every catalog row. Every part's full eight-heading
  geometry remains covered separately. This is an explicit reduction of
  redundant history permutations, not an assertion of identical check counts.
* Solid exterior finishes use an explicit content signature for material kind,
  colours, specular power, brush opacity and transforms. Complex drawing/gradient
  or animated brushes retain the WPF serialization fallback. No finish property
  is replaced by a mere non-null check.
* Reuse the genuinely built zero-heading render for its zero-heading assertions
  rather than building the same baseline twice.

Portable suite: 70 tests passed before the final additional material-scalar
fixtures; changed C# syntax and self-test XAML parsed, targeted namespace audit
had zero findings. These are not proof that the reported 79 runtime failures
have disappeared, nor a measured promise of any particular run time. A new
Windows result is required. No engine changes or universal acceptance claimed.
