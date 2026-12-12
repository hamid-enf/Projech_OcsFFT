# Circuit Laboratory — Studio / virtual workbench refresh

## User scope

User approved tasks2–6 and subsequent wiring/rotation/navigation corrections, then
asked to professionally revisit the original task1: desk, viewport, Studio and
workspace should feel alive rather than dry. This refresh preserves accepted
instrument/circuit architecture. The future intelligent/new architecture phase is
NOT started. No electrical analysis or project schema change (still schema13).

## Layout and Studio UX

- One 330px scrollable left column consolidates all existing library, selection,
  analysis, board, wire/property and environment cards. Selection is first.
- One large right Viewport3D, no second persistent right inspector column.
- The workbench toolbar wraps rather than running beyond the available width.
- Existing bottom analysis chart/report remains, with original controls/names.
- Studio is a bounded scrollable overlay; instrument editors and Studio close one
  another instead of obscuring each other's controls.
- Existing 20 surface presets, 10 backdrop presets and custom HEX overrides remain.
  Selector swatches now depict a desk/mat or backdrop perspective, not a flat chip.
- New light/atmosphere card: Precision daylight, Warm workshop, Nocturne blue hour,
  Gallery neutral; exposure .65..1.45, accent/rim 0..1, ambient motion and full-detail
  choices. Apply explicitly updates the studio and saves application preferences.
  Exposure is an artistic light gain, NOT calibrated photometric/camera exposure.

## Surface and spatial presentation

`LabScene3D.Studio.cs` owns only presentation lighting and cached bench geometry:
- deterministic vector wood grain/plank seams for walnut/maple, brushed streaks
  for alloy/titanium/copper finishes and quiet fine-grain texture for other desks;
- an actual layered ESD mat and subtle fine texture, visual registration ticks
  and Circuit Laboratory imprint;
- corrected existing 50mm mat-grid offset so it sits inside the displaced mat,
  not across the unprotected rear tabletop;
- machined front lip, cable-management grommet representations at the rear, subtle
  under-edge accent strip. These are non-pickable environment details, not added
  functional instruments, sockets, grounding connections or circuit geometry.

A normalized architectural backdrop gives the viewport recessed wall panels,
horizon/perspective lines, a vignette and two diffuse peripheral light pools.
This is intentionally screen-space atmosphere, NOT a solved physical room or a
second 3D scene. All overlays ignore hit testing; physical picking still uses the
original meshes. Background/top/bottom custom colours continue to work.

Lighting uses an independent mutable Model3DGroup: ambient, warm/cool directional
key/fill/rim and one local softbox analogue. Changing lights does not rebuild
circuit/board meshes, solve physics, move contacts or clear scope captures.
Changing a surface rebuilds the cached environment only. Texture drawings and
materials are frozen/cached; random seeds are fixed and do not shimmer per frame.

## Liveness, accessibility and lifetime

Ambient motion consists ONLY of slow 24/29-second peripheral glow drift and a
small 24-second local-light position drift. No camera drift, blinking LEDs, fake
waveform animation, moving circuit parts, solver loop, dust/confetti or fake
measurement status is introduced. Animation requests are capped at 20fps via WPF
Timeline; this is not a frame-rate/performance guarantee.

Motion runs only when the window is loaded, visible, not minimized, full details
and ambient motion are enabled, and Windows ClientAreaAnimation permits it.
Window visibility/state and OS animation preference changes re-evaluate this.
Closing removes animation clocks and unsubscribes from the static system event.
Rebuilding a circuit reuses the existing light group instead of starting another
animation/timer. There is no per-frame circuit rebuild/solver work. A short Studio
panel fade follows the ambient-motion/Windows preference as well.

Full-details OFF removes architectural/halo embellishments, grommet/LED accents,
local softbox illumination and reduces texture detail. Motion also stops. The
underlying work surface, controls and all actual circuit geometry remain.

## Persistence and ownership

`CircuitLabAppearanceSettings` remains application-level ConfigStore state,
separate from LabProject/contact/capture state. New keys: studio_lighting,
studio_exposure, studio_accent, studio_motion, studio_details. Older configs receive
valid defaults while their existing finish/HEX overrides are preserved. Unknown
profiles and nonfinite/out-of-range numerical values are repaired. No application
configuration version or circuit project migration is required for additive keys.

Core settings contain no WPF brushes/animations. Domain connectivity/solvers never
read the animation state. The App view owns controls/backdrop animation lifecycle;
the scene owns geometry/materials/light objects, not electrical state.

## Verification and Windows acceptance

Agent did NOT build, execute C# regressions, run CI or tools/static_checks.py.
Allowed targeted checks: member model, definite assignment, literal terminators,
structure and value-null scripts; changed/new C# syntax trees; XAML XML/named-control
preservation/unique names and textual event resolution; git diff --check. These
are NOT semantic compilation, GPU performance profiling or visual acceptance.

StudioAppearanceSettingsTests is uniquely named and registered. Source regressions
cover JSON round trip, preserving legacy surface/background/HEX choices, missing-key
defaults, unknown profile/NaN/infinity repair, bounds on save and all four profiles.
Existing original settings regressions were preserved.

Owner should build/test on Windows and inspect:
1. Minimum supported size and high DPI: 330px column, toolbar wrap, Studio scroll,
   instrument editors, all previous controls, bottom chart/report and keyboard nav.
2. All20 finishes/all10 backdrops, especially light finishes and custom transparent
   HEX colours; check readable LCDs/holes and no texture z-fighting.
3. All four light profiles and exposure/accent extremes while holding a scope frame;
   ensure capture/contacts/solver outputs remain unchanged.
4. Ambient ON/OFF, details OFF, Windows animation disabled, minimize/restore,
   hide/show and close/reopen. Verify slow atmosphere, not camera/object motion.
5. Move/rotate boards and instruments and wire densely while motion runs: ensure
   picking stays exact and there is no added scene-rebuild loop or input jitter.
6. Save/relaunch application preferences and open an older config/project.
7. Profile GPU/CPU under software rendering/remote desktop. This is WPF procedural
   shading, not PBR/ray tracing, calibrated illumination or actual ambient occlusion.

No screenshot or runtime appearance proof is claimed. The requested100-reference
online study remains incomplete; this refresh does not pretend to complete it.

## Windows build feedback — preview cache scope fix

Owner's Release build after 0da7409 compiled Core and reported App CS1023 at
WorkbenchAppearanceCatalog.cs:126 plus CS0103 for drawing at127/135. The background
preview's former single-statement if was expanded without braces. Added braces
around the complete lazy-initialization block, restoring drawing scope and ensuring
the cached preview is only generated when null. No appearance behavior redesigned.
A targeted tree-sitter embedded-declaration scan of989 source files found no
remaining instances of this pattern; member/assignment/diff checks also passed.
These source checks had missed the original semantic error and are not a compiler.
The agent did not build or execute tests; the corrected Windows build is pending.
