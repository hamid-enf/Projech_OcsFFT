# Circuit Laboratory — readiness for the intelligent phase

## Latest user decision

User approved the integrated scope's appearance, reported scope/generator placed
one behind the other, requested movable instruments, and asked what two objects
in front of the PSU were and what remains before a new intelligent phase.

## This correction

- Generator now starts to the LEFT of scope; PSU stays right, same front-facing
  row rather than a second instrument hidden behind another.
- Body left-click selects/opens editor; left-drag (>4 pixels) moves scope,
  generator or supply on the desk plane. Channel labels retain editing behavior;
  individual sockets/leads retain their existing probe attachment gestures.
- Esc or unexpected loss of capture restores the complete pre-drag layout.
  Ctrl+left zoom/right orbit remain existing gestures. Position refusal handles
  instrument BODY overlap and desk bounds; this is not 3D collision simulation
  with boards/components, nor cable length/tension physics. Rotation is not added.
- Contacts remain board-local and electrically unchanged. Cable starts follow
  sockets; attached tips stay in their holes; unattached parked tips follow the
  body. This movement only rebuilds presentation, not the circuit solver/capture.
- Core BenchInstrumentLayout owns validated presentation positions; no WPF types
  or electrical state are included in that model. Schema12 persists the layout.
  v11 and earlier use side-by-side defaults without changing contacts/settings.
- Camera Fit includes actual instrument positions instead of removed props.
- The two confusing objects were a purely decorative handheld DMM and parts tray
  (BuildInstruments/BuildPartsTray). Both renderers/calls were removed. No working
  voltmeter or circuit part was deleted; a functional DMM is future scope if wanted.

## Verification status

Registered BenchInstrumentLayoutTests cover default alignment, a valid move,
atomic overlap/nonfinite/desk-bound refusal, independent snapshots, schema12 round
trip and v11 migration. Tests have NOT been compiled or executed by the agent.
Targeted C# member/definite-assignment/syntax checks and diff whitespace checks
are structural evidence ONLY. User still builds/runs Windows acceptance:

1. Verify all three devices face the same direction and no body obscures another.
2. Drag each body, click to edit, select channel labels, move individual tips.
3. Move a device with probes connected, including AC scope and multiple returns:
   attached tips stay on their holes, socket ends follow, circuit values/held
   samples remain unchanged. Move/rotate the connected board afterwards.
4. Reject overlapping/off-desk drops; cancel with Esc and lost capture.
5. Save/reopen all positions; open an actual v11 project; reset/new circuit.
6. Fit camera after moving a device to a distant desk corner.
7. Check all three devices and controls at several camera angles/high DPI.

## What remains from the six-task redesign

The six requested implementation areas now have code and source regressions, but
that is NOT equivalent to completed acceptance. Remaining explicitly:

- User's Windows compile plus registered regression and visual/input acceptance.
- The requested 100 online examples have NOT been reviewed. The reference review
  is a small documented set; this research requirement remains open.
- Current bounded generator/transient model is not RF or calibrated hardware.
  Any static-only PSU contact still prevents mixed generator/PSU transient runs;
  a real regulator transient model would be a separate engineering task.
- Probe front ends are estimated; common ground is intentionally not isolated.
  No calibrated acquisition uncertainty/ADC noise/jitter/bandwidth is claimed.
- Body placement is translation only with device/device/desk guards, not a full
  mechanical collision/cable dynamics simulator. Functional DMM not delivered.

## Recommended next phase: inspect → explain → propose → confirm → execute

Proposed intelligent circuit assistant, NOT implemented in this correction:

1. Read a bounded snapshot of graph, seats, physical contacts, instrument settings
   and solver diagnostics from Core, not geometry colours or screen scraping.
2. Produce evidence-linked diagnostics: missing return, conflicting sources,
   disconnected contacts, misplaced rails, common-ground short risk, out-of-band
   settings, sampling/resource refusal and component model validity.
3. Suggest a measurement plan: where to place each probe/return, which stimulus,
   safe source limits, timebase/trigger and what circuit response to expect.
4. Present a preview/diff and explicit confirmation before modifying connections,
   instrument outputs or settings. Suggestions are not permission to energize or
   short nodes. Apply through existing domain editors/validation and support undo.
5. Execute the SAME existing solvers, then compare predicted versus actual data;
   label simulated evidence, uncertainty, refusal and unsupported physics honestly.
6. Persist an auditable action/diagnostic record, never credentials or fake
   measurements. Test refusal/no-op/undo and out-of-model cases as first-class paths.

Start with a deterministic Core diagnostics/measurement-planning contract and a
single in-workbench assistant panel. Optional language-model integration can later
explain validated results, but must not replace connectivity, solver physics or
safety/confirmation rules. Provider choice and external-data privacy need explicit
scope before any network-enabled assistant is implemented.

## Pre-stabilization routing/rotation/finish correction — schema13

The user asked to defer the new/intelligent architecture and first improve wires,
instrument rotation, overall graphics and high-zoom navigation. These corrections
are implemented in source; see [WORKBENCH_ROUTING_AND_FINISH.md](WORKBENCH_ROUTING_AND_FINISH.md).
That document supersedes earlier translation-only/no-rotation layout notes.
Shared deterministic bounded A* cable presentation now considers body envelopes,
congestion and prior cable heights; explicit manual bends remain authored state.
Space/Shift+Space rotate the selected instrument by quarter turns, with rotated
footprint guards and schema13 orientation persistence (schema12 rows still load).
WASD/arrows navigate the camera, Shift speeds up, Ctrl+arrows nudge parts.
Chamfered instrument shells, detail hardware, studio lighting, smooth transported
cable normals and board finish are updated without new electrical physics.

Source checks are not compile/runtime/visual validation. The agent did not build,
run C# tests, CI or tools/static_checks.py. Windows acceptance/performance profiling
remain with the user. No global routing optimum or continuous collision-free
mechanical guarantee is claimed; visible elevated fallback marks routing limits.
Do not start the new architecture until the user describes it after stabilization.

## Task1 revisited — Studio / environment refresh

User requested a professional refresh of the original Studio/desk/viewport before
new architecture. See [STUDIO_ENVIRONMENT.md](STUDIO_ENVIRONMENT.md) for changes,
accessibility/lifecycle rules, persistence and Windows acceptance. All existing
controls are preserved in one330px scroll column with a large right Viewport3D;
the toolbar wraps. Studio retains20 finishes/10 backdrops/custom HEX, adds four
light profiles, artistic exposure/accent, detailed textured surfaces and subtle
optional ambience. Motion never drives physics or acquisition and respects OS
animation preferences/window lifetime. Config keys are additive; LabProject is
still schema13. Registered source tests and targeted static checks are not a
Windows build/runtime/visual proof. The100-example study is still incomplete.
No intelligent/new architecture has started.
