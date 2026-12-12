# Virtual workbench — user delivery contract and continuation record

This document records the user's latest requirements. It supersedes any suggestion
that the workbench is nearly finished. Do not equate line count, static checks, or
an attractive mock-up with acceptance. Each numbered task is a substantial delivery;
finish and review that task, rather than substituting small cosmetic increments.


## Current delivery floor — owner update, 2026-12-06

The owner raised the minimum output for every future Continue delivery to
**10000 useful net production-code lines**. This supersedes both the earlier
2000-line and 500-line thresholds. The minimum is per Continue delivery, not a
cumulative total from previously delivered packages. Review remaining original scope first and deliver coherent integrated
functionality, not arbitrary line-count expansion. Tests, documentation, comments,
blank lines, formatting, generated code, pure moves and repetitive padding do not
count toward the production floor. Tests must still be written separately where
appropriate; accuracy, integration and original scope must not be reduced to meet
this floor. Targeted owner-reported bug fixes are not Continue feature packages.

Owner verification checkpoint: Circuit Laboratory self-test section now reports
2806 checks passed, zero failed; 71 of 360 core cases ran, 289 core and 7 external
cases skipped. This is an owner-run section result, NOT a master-run pass or WPF
visual/physical calibration acceptance. No new agent build/test authorization was
provided by this update; standing source-only verification constraints remain.

## Latest continuation — Task 3 and the assembly-follow regression

The user observed improved board appearance but reported that the initial circuit
stayed behind when a board moved. Root cause: board movement followed only the
physical seat map, while the initial fixture had only off-grid visual placements.

Implemented in this continuation:

- Core `BreadboardAssembly` owns assembly transforms and validates the whole move
  before committing. Seated parts and explicitly mechanically mounted legacy parts
  both follow translation and rotation. No net changes are inferred from movement.
- Schema v8 persists `boardMounts` (component → board), independently of electrical
  contacts. Loading older files without this field infers unambiguous mechanical
  ownership once, without inventing contacts. Conflicting explicit mount/seat data
  is rejected. Snapshot cloning and component deletion retain/clean these parents.
- The built-in RC fixture uses Core insertion for all six leads. Its capacitor is
  horizontal, not accidentally shunted by placing both leads on one copper strip.
  The internal measurement marker is mechanically parented, not falsely seated.
- Pin-to-pin wire routes with both ends on a moved assembly transform intermediate
  anchors through the same board frame. Hole jumpers already follow their endpoints.
- Core `BreadboardInsertion` plans exact compatible hole pairs using the destination
  board's rotated local frame, independent of the active board selector. It checks
  package envelopes, pin/jumper occupancy, board bounds and continuous-strip shorts.
- New palette parts automatically insert both leads. Separate terminal-side nets
  are created only for previously unconnected pins; no ideal pin merge is invented.
- Dragging a seated part uses a temporary render snapshot. Original contacts, nets,
  mounting and placement stay unchanged throughout the preview. Releasing commits
  both leads together, or retains the entire original state. Esc/lost capture cancels.
- Lifted/snapped preview and exact target-hole rings: green for available, red for
  refused, amber for a deliberate-short confirmation. A 320 ms visual confirmation
  pulse never changes placement or solver state. This is a contact-confirmation
  animation, not a flexible-lead dynamics simulation.
- Cross-board seating of one component still blocks an ambiguous board assembly
  move; explicitly dragging that component can reseat both leads on a single board.

Added registered `BreadboardInsertionTests`: legacy fixture translation/rotation,
unchanged connectivity, carried wire bends, initial six-contact fixture, exact seat
validation after arbitrary rotation, collision rollback, occupied/invalid drop
atomicity, distinct terminal nets, explicit short permission, destination-board
inference, and schema v7 → v8 mechanical-parent persistence/migration.

Verification boundary: C# tests are added, not run. No build, CI or static_checks.py.
The user has now visually confirmed improved board appearance in the previous
revision; this continuation's new interaction/animation still needs Windows review.

### Windows acceptance additions

1. Without editing anything, drag and rotate the initial board: V1, R1, C1 and the
   measurement marker must follow; wire bends must not remain on the desk.
2. Drag a seated resistor to another free location and another rotated board.
   Green rings must match actual holes; release seats both leads. No board selection
   step should be required.
3. Drag onto an occupied hole/body or off all boards, and cancel with Esc mid-drag:
   confirm the original two contacts, mounting and circuit remain unchanged.
4. Rotate/drop a part so both leads share continuous copper. The warning must default
   to No; cancelling must not unseat the old part.
5. Save/reopen and repeat assembly movement; repeat with a pre-v8 project.

## Standing architecture

- Name: Circuit Laboratory. Keep true WPF Viewport3D, one large workspace, narrow
  scrollable left column. Preserve the external agent's architecture.
- Core owns mechanical definitions, connectivity, parameters and solver elements.
  Scene code consumes those models; inspector fields change the document.
- Never implement a wire as a purely visual tube. Never infer ground or voltage
  from an insulation colour. Explicit physical contacts retain finite resistance.
- Every physical dimension is in metres internally and labelled mm in inspectors.
- No compiler/CI/static_checks.py execution by this agent; the user compiles.
  Static evidence must not be described as a successful build or a visual test.
- Commit and push to the current Arena branch. Do not switch branches.

## Task 1 — environment (external-agent baseline retained)

User asks for a realistic, pleasant desk/workspace, 20 desk finishes, 10 backgrounds,
custom colours and user control. Existing appearance catalogue and settings remain.
This pass does not claim that their visual quality has been accepted by the user.

## Task 2 — boards, navigation and independent wiring (this delivery)

### Implemented in this pass

- Left mouse selects/moves a part or board; empty-space left drag no longer orbits.
- Right drag orbits; Ctrl+left drag dollies; wheel zoom and middle pan remain.
- Board pick models have unique instance identities, including identical boards.
- Board drag uses ray/board-plane projection; no fit-camera jump during dragging.
  The horizontal WPF camera FOV is respected on non-square viewports.
- Existing seated parts follow board transforms. A part spanning multiple boards
  still prevents ambiguous board transforms. Existing seat validation is retained.
- Board collision uses Core oriented-rectangle SAT and each definition's actual
  dimensions, not a fixed standard-board AABB.
- Click a board to populate the inspector. Width, depth, thickness, pitch, terminal
  columns, contacts per strip, rail count and holes per rail are editable.
- Invalid dimensions, overlapping rails/boards, broken seat geometry and rail
  splits beyond the resized rail length are refused, with the old definition kept.
- Rendering consumes the actual immutable definition: apertures in the top sheet,
  recessed bevels, dark wells, contact metal, trench, body thickness, rail legends,
  column numbers, row letters and a selected-board perimeter. Cached batches replace
  the fixed 830-point-only mesh. This is procedural geometry, not downloaded art.
- Jumper toolbar: wire glyph and ground / positive-supply / signal presets.
- Click any two free holes, including holes on different boards, without selecting
  an active board or requiring a component. Empty-space clicks add bends. Esc
  cancels; a click on the start hole cancels. A green marker identifies the start.
- Jumper endpoints store board/strip/position, not guessed global coordinates.
  Bends use the start board's local frame. Ends follow their respective boards.
- Click an existing jumper for colour/resistance inspection; Delete removes its
  electrical branch and geometry. User-entered resistance has UserDefined provenance.
- Core stamps the wire resistor plus both contact resistors and the required copper
  spans. Insulation role does not alter source voltage or the circuit ground.
- Schema v7 persists complete per-board geometry, independent jumpers, roles,
  colours, resistance/provenance and bends. v6 and older files retain their standard
  board fallback. Snapshot cloning retains the independent jumper collection.

### Explicit boundaries — do not quietly declare these complete

- No actual WPF image or interactive visual acceptance was obtained here.
- Existing wire routes between component pins retain their older editor. Independent
  hole jumpers currently support bends while drawing; dragging individual saved
  jumper bend handles and undo/redo are not implemented in this pass.
- Jumper default is an estimated 0.02 ohm ±100% resistive low-frequency model,
  NOT a measured wire, RF transmission line, skin effect or a coupled parasitic model.
- In the Task 2 revision, automatic seating and insertion animation were not delivered by
  merely rendering wire ends or by changing the board inspector.

## Task 3 — mechanically exact placement (latest implementation described above)

Every supported part lead must land at the exact physical hole centre, with
footprint-aware snapping and intelligent board detection. Placement should commit
all contacts atomically, reject occupancy/invalid geometry and give visible insertion
feedback/animation. A visual snap alone is not electrical seating. Preserve deliberate
fault experiments and short-circuit warnings. Do not hide failed insertion.

## Task 4 — DC power instrument

Professional in-scene DC bench supply. Four independently configurable output
channels, each with positive and negative placeable probe terminals (eight contacts).
Click the instrument to edit each channel. Settings must affect Core's actual run;
include explicit current/voltage limits, output enable and protection/model validity,
not a decorative screen. Do not silently assume all negative leads are common.

## Task 5 — signal generator

Professional four-channel generator, each with positive/negative terminals placed
on the board. Click for per-channel editor. Waveforms, ranges, source impedance and
bandwidth must be real solver inputs. Analog/RF claims need quantitative validity
limits; do not claim unlimited RF support from a sine-wave graphic.

## Task 6 — integrated oscilloscope

A new workbench-local four-channel scope with four probe tips and four ground
contacts, not a second external application window. Click opens an embedded mini
scope with traces and required channel/time/trigger controls. Reuse authoritative
measurement/acquisition facilities; show actual simulated signals, never dummy traces.
Keep probe loading and ground relationships explicit.

## Research evidence / honesty

See WORKBENCH_REFERENCE_REVIEW.md. Several primary product documents were reviewed;
100 independently inspected laboratories have NOT been reviewed. Do not inflate the
count by counting search snippets, circuit examples or repeated pages as laboratories.

## Verification performed in this pass

- Tree-sitter syntax parsing of changed/new C# files: no syntax error nodes.
- Structural, value/null, literal, definite-assignment and XAML-handler checks used;
  these are not compilation and do not prove WPF appearance.
- Added WorkbenchBoardTests to the registered Circuit Laboratory self-tests:
  oriented collisions, 132 exact custom holes under rotation, custom geometry +
  jumper/bend round-trip, workspace clone isolation, invalid endpoints, v6 migration,
  and actual cross-board DC voltage including all four contacts and two copper spans.
  These C# tests are added, NOT executed here.
- Independent seven-node resistor-chain calculation: 9.997780492730532 V vs analytic
  9.997780492730614 V (absolute difference 8.2e-14 V). This validates the expected
  regression number, not execution of the C# implementation.

## Windows acceptance checklist

1. Open Circuit Laboratory; confirm all boards render and camera presets still work.
2. Right-drag orbit, Ctrl+left-drag zoom, middle pan; confirm plain left-empty drag
   never changes the camera. Check wide and tall viewport aspect ratios.
3. Add two identical boards. Click and drag each independently. Check the selected
   outline and inspector refer to the board clicked, not the other instance.
4. Move a board with seated parts; verify contacts remain exact. Bring board edges
   together, rotate a board, and verify overlap is refused without camera jumps.
5. On an unpopulated board edit 17 columns, 3 contacts/strip, 2 rails, 15 holes/rail,
   width 50 mm, depth 45 mm, thickness 8 mm, pitch 2.54 mm. Expect 132 holes.
6. Inspect apertures/trench/labels at oblique and top views. Compare bright and dark
   desk finishes. Record actual screenshots; do not use a concept image as evidence.
7. Wire two free holes without selecting a board; repeat across boards, add bends,
   cancel with Esc, try an occupied hole, click the jumper and change its settings.
8. Save/reopen; verify geometry, endpoint holes, colours, resistance and bends.
   Move each end's board and confirm attachment. Delete jumper and verify DC changes.
9. Try shrinking a populated board and invalid dimensions. Confirm rejection is
   explicit and the original geometry/seat map survives.
10. Run the registered Circuit Laboratory self-tests on the user's Windows build.


## Task4 — four-channel DC instrument (2026-12-06)

Implemented as an original procedural WPF instrument, replacing the decorative
PSU: stepped face/bezel, machined-colour shell, ventilation, handles/feet, four
colour-coded readback tiles, eight binding posts and flexible routed cables with
channel-banded metal tips. No vendor assets, trademarks or fabricated traces.
Click its body to reveal the inspector; click a post/cable/tip to arm that exact
channel/polarity, then click a free hole on any board. Esc cancels a move without
unplugging the previous endpoint. Board-local endpoints follow board movement.

Core owns settings, endpoints, occupancy validation, regulation, protection and
readbacks. Four independent settings: 6 V/3 A, 30 V/3 A or 60 V/1.5 A range;
voltage/current/OVP/output resistance, enable, OCP policy and explicit negative
bond. Ranges are virtual design limits, NOT claimed manufacturer specifications.
Settings apply atomically. Readbacks are invalidated on electrical edits, then
updated from the actual DC solve only. OFF/all-off/settings edits never clear a latch; reset is an explicit action. Schema9 persists all channels, physical endpoints and trip states;
older projects obtain four disabled/unplugged channels.

Static single-quadrant CV/CC complementarity is solved in Core by enumerating
at most 81 active sets, each through the existing MNA + diode Newton path. CC
changes the matrix/current stamp; no post-solve voltage clipping. OVP/OCP latch,
remove the output and re-solve before accepting a reading. Read `DC_SUPPLY_MODEL.md`.
The instrument is not connected to a second simulation engine.

**Explicit limitation:** this is a static DC source, not a transient regulator or
small-signal model. AC and transient commands are deliberately refused while any
supply tip is attached. No ripple/thermal/loop/reverse-polarity clamp or damage
simulation. Reverse-current blocking is idealized; reverse-polarity drive is
rejected, not claimed to be safely absorbed. Floating islands require a reference.

Registered C# regressions cover analytic CV, CC, short, OCP/OVP and reset, four
mixed-load outputs, external reverse-current blocking, finite physical contacts/
leads/copper, occupancy, malformed persistence and round trips. They have NOT been
compiled or run here. Allowed syntax/structural/member/literal/value-null/assignment
checks were used; these are NOT type checking, numerical execution or WPF visual
acceptance. No build, CI or `tools/static_checks.py` was run.

Windows acceptance still required:
1. Build normally and run the registered Circuit Laboratory self-tests.
2. Click body and each of eight terminals; check correct inspector channel/polarity.
3. Attach on two rotated/custom boards; reject occupied holes and invalid resizing;
   move boards and confirm cable tips remain exactly in their saved holes.
4. Load 5 V/0.1 A into 100 ohm (CV) and 10 ohm (CC, about 1 V before contact drops).
   Verify four channels independently, including explicit floating-reference failures.
5. Exercise OCP latch, OVP, reset, all-off, external back-drive and unplugging.
6. Save/reopen attached and tripped channels; verify measurements say NOT RUN until
   a fresh solve. Verify old projects load with every supply output disabled.
7. Confirm AC/transient refusal explains how to unplug, rather than ignoring supply.
8. Inspect actual Windows screenshots at multiple camera angles, DPI and desk themes;
   procedural geometry is not proof of graphical quality until visually accepted.

Tasks5 (generator) and6 (integrated scope) are still pending, separately. The user's
100-example reference review remains incomplete; do not represent this delivery
as having met that research requirement.

## User-feedback fix + Task5 — generator (2026-12-06)

User liked the PSU appearance but could not find channel voltage/current settings
and found probe relocation too difficult. Addressed with explicit instrument
settings buttons, a 330px in-workbench editor, screen-to-channel picking, primary
voltage/current/enable/apply controls, advanced settings expander, and visible
SET/LIM labels on the physical PSU. Current LIMIT is not a forced load current.
Editors collapse while attaching to leave the board unobstructed. Both instruments
now have larger tip hit targets, click-click and drag-release, a channel/polarity
banner and green/red destination ring. Board-target picking ignores visual lead
helpers; unpickable rings no longer swallow scene hits. All require Windows input
acceptance, not merely syntax checking.

Task5 implementation: original four-channel waveform instrument and eight actual
board tips, persistent settings and finite source/lead/contact loading. Waveforms:
sine, square/pulse with finite edges, triangle, ramp, DC and periodic arbitrary.
Modes: continuous, counted burst, linear/log sweep, sine-carrier AM/FM. Includes
Vpp/offset/phase, duty/edge timing, source impedance and honest High-Z/50-ohm display
semantics. The programmed source preview is clearly NOT a measured waveform.

Core's existing transient solver now accepts synchronous independent source drives,
retains capacitor/inductor histories and uses the existing diode Newton path when
required. Run plots the selected part's circuit response or four loaded socket
voltages; it does not feed a setpoint preview directly into the result chart.
Schema10 persists applied settings/contacts; older projects get disabled/unplugged
channels. Contacts are guarded against parts, jumpers, PSU and other generator tips.

**Validity:** ideal mathematical source preview up to 10 MHz, not RF circuit
fidelity. Circuit runs bounded to 100 kHz configured maximum, sampling and storage/
dense-work budgets. Unsupported source/mode combinations, coarse sampling and
out-of-band requests fail explicitly. No DAC jitter/quantization/filtering, RF
wiring, external trigger, noise, FSK/PM/PWM simulation. DC supply transient behavior
is still missing, so generator runs refuse any attached PSU tip (even OFF). AC
phasor commands refuse attached generator tips; DC labels generator as t=0 snapshot.

Read `SIGNAL_GENERATOR_MODEL.md` for ownership, equations, exact limitations and
Windows acceptance steps. New generator C# regressions are registered but NOT run;
no compile, CI or tools/static_checks.py. Targeted member, syntax, structural,
value/null, definite-assignment, literal and XAML XML/event checks have been used.
They cannot prove the numerical implementation, WPF input handling or appearance.
Task6 integrated scope is next; 100-example reference research is still incomplete.

## Task 6 — integrated bench scope (December 2026)

Implementation and registered source regressions: [BENCH_SCOPE_MODEL.md](BENCH_SCOPE_MODEL.md).
Schema11 stores scope settings/eight physical contacts, never stale captures. The
old decorative scope renderer is removed; the new physical LCD and in-workbench
NativeScopeChart show the same solver-derived frame. Four channels have common
returns (can short circuit nodes), explicit reference bonding, estimated passive
×1/×10 loading, real AC coupling, GND input switching, edge trigger, offline Hold/
Single, and sample-window measurements. Existing MeasurementAdapter now provides
a validated native-time window path; uniform CaptureBuffer resampling/export stays
with its existing ToTrace/AppendTo path, not a false uniform-time assertion. No new
solver or separate scope window. PSU transient restrictions remain explicit.

No build, C# regression execution, CI or Windows visual acceptance performed by
the agent. Targeted static checks are not semantic compilation. User must build
and run acceptance steps in the model document. The 100-example study is still
incomplete; do not report it as completed.

### Instrument placement follow-up

Schema12 now persists validated positions of the three working bench instruments.
Drag the body (not a lead) to move it; click opens settings. Esc cancels. Default
placement is side by side, and camera Fit uses the current positions. The two
nonfunctional props (DMM/parts tray) have been removed to avoid ambiguity.
Device/desk body guards are not a claim of full board collision/cable simulation.
Acceptance and intelligent-phase proposal: INTELLIGENT_PHASE_HANDOFF.md.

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
