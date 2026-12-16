# S23 native rotation and exterior leads — incomplete work in progress

Baseline: `d16219a783b4a61675f23b34c09f41fdf64123fc` (published S22).

This is NOT the requested completed 3000-useful-line increment. Current independent
source accounting: **645 useful C# additions**, 269 production and 376 authored
regression lines. Blank/comment/brace-only lines and documentation are excluded.
Remaining minimum: **2355 useful additions**. Do not recount S22 or describe this
checkpoint as acceptance of the owner's request.

## Implemented source changes

- Native rotation now prepares a private exact-pose draft rather than calling the
  nearest-fit drop route. Body-centre rotation preserves XYZ. A planner proposal
  with a different centre, height, heading, or board is refused rather than
  silently adopted. Existing physical seating, occupancy and mixed-body checks
  still decide whether a seated destination can be accepted.
- Core terminal-pivot preparation is also available, with named-owner validation
  and explicit saved-aperture retention. This mode is not yet exposed as a UI
  gesture. The UI continues to use the body centre.
- No-op/full-turn preparation retains the original document. UI publication uses
  expected-before state and the existing atomic adoption/history path. No camera
  fitting was added.
- Exterior native leads now start at package exits, include axial horizontal
  stubs and remain package-relative when free. They no longer stretch to the
  fixed global Z plane when raised or moved off-board.
- Actual-seat rendering requires the exact saved board, hole XY and expected
  insertion height. Misaligned or raised saved-seat previews get a non-contact
  visual mode. Shaft and tip carry the exact named terminal pick identity.
- Legacy bb.* display compatibility remains explicitly labelled as ideal, not
  an actual seat. Geometry preparation never writes the graph or seat map.
- Measurement overlays without native packages retain local terminal glyphs.

## Authored regressions

Three newly registered suites: `NativePoseGeometryTests`,
`NativeLeadGeometryTests`, `NativeRotationDraftTests`. These cover rigid transforms,
wrapped headings, terminal inventory, raised free legs, closed-body lead exits,
actual-seat evidence, detached previews, private snapshots, stale guards and
journal undo/redo. They have NOT been executed.

The seated quarter-turn regression permits a physically refused outcome: not
all two-terminal spans can rotate around their midpoint onto this lattice. It
checks exact pose if accepted; it is not evidence that any particular family can
always rotate in place. Never weaken insertion or fabricate adapters to make it
pass. An explicit selected-terminal rotation UI could address some midpoint
parity refusals, but requires further user-facing design and tests.

## Validation limits and next work

No .NET SDK is installed. C# syntax-tree parsing and `git diff --check` are source
checks only: no compilation, self-test execution, Windows/WPF interaction,
solver acceptance, mesh appearance or performance acceptance is claimed.
Simulation implementation is unchanged.

Remaining S23 work should include precise user-facing refusal diagnostics,
family-specific placement/rotation regressions (Class2/X7R, LED, pot), legacy
lead-mode boundaries, additional transaction failure/history composition tests,
and real owner execution. The minimum source increment is still unmet.

Reproduce accounting: `python tools/count_native_rotation.py`. It deliberately
returns exit status 1 until at least 3000 useful additions exist against S22.
