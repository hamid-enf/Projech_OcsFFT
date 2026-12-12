# Workbench routing, rotation, finish and keyboard navigation

## Scope (2026-12-06)

User requested these four corrections before stabilization/new architecture:
smarter physical-looking wires, Space rotation of all three instruments, another
visual upgrade, and arrow/WASD camera navigation at high zoom. No intelligent
assistant/network integration or new electrical solver is introduced here.

## Shared cable routing

`Core/Lab/Domain/BenchCableRouter.cs` is a presentation geometry algorithm with no
WPF or connectivity/solver ownership. One router session is created per scene
rebuild. Inputs are exact cable endpoints, estimated geometry envelopes and prior
routes, not electrical graph edits. UI transforms instrument sockets/strain relief
with the same transform as the body before asking for a route.

- Deterministic 8-neighbour A* over a bounded 201 by 141 grid, 10 mm cells, across
  the two-metre bench. No random jitter or per-frame stochastic placement.
- Cost combines length, bend preference and proximity/congestion of previous
  cables. Diagonal corner-cutting through blocked cells is forbidden.
- Instrument bodies are blocked inflated footprints. Quarter-turn rotation swaps
  extents. Fixed strain relief exits each instrument's rotated front before search.
- Boards and component bodies are soft height envelopes. Cables rise over them,
  then approach the exact tip position. Component footprints include rotation.
- Short visibility-checked shortcuts and small sampled tangent fillets reduce the
  grid staircase without applying an unconstrained spline through an obstacle.
- Previously reserved cable heights raise later crossings; 4 mm gap plus current
  diameter is requested at the reserved grid columns. Vertical slope propagation
  forms crossing ramps rather than assigning arbitrary fixed layers per channel.
- Near endpoints the path approaches exact socket/tip positions. At congested
  connector/terminal access regions, spacing cannot be guaranteed by this coarse
  grid; it is NOT contact-level mechanical collision certification.
- Search arrays are reused within the scene session; search work is bounded.
  Actual Windows rebuild/drag latency has NOT been profiled here.
- If the planar search cannot find a route within its budget, an explicitly
  elevated fallback is produced. Endpoints outside the bench use an elevated
  presentation fallback too. An amber viewport note reports the fallback count;
  it is not silently presented as successful obstacle-free routing.

Automatic breadboard jumpers, unbent automatic explicit routes and automatic
logical-net wires use the same router as supply/generator/scope cables. Authored
polyline/bend geometry is preserved instead of overwriting user intent. Manual
circuit paths are pre-reserved; manual breadboard jumpers are reserved before
instrument cables. Later automatic paths account for these reservations. Manual
paths can still conflict with other manual paths; the router does not rewrite
saved bends or their topology. Existing wire picking and endpoint identities stay.

This is a sequential heuristic, NOT a proof of globally shortest routing, a cable
mechanics simulation, bend-radius/length/tension/elasticity solver or continuous
mesh collision detection. Obstacle envelopes and spacing are conservative visual
estimates. A body containing an endpoint is exempted from planar blocking so that
terminal access is not impossible. Moving bodies over boards/contacts remains a
user-placement responsibility. Electrical cable resistance/contact/copper models
are unchanged; a longer drawn wire does not silently alter resistance.

## Instrument rotation and persistence

Select a scope/generator/supply body, then Space rotates +90 degrees; Shift+Space
rotates -90 degrees. R remains a compatibility shortcut. Existing part rotation
is retained when no instrument is selected. Device body, screen, labels, sockets,
parked unattached tips and cable exits use the same pivot/rotation transform.
Connected tips/grounds remain on the actual board-local holes, even when the
instrument is rotated. Scene redraw does not clear a captured scope frame.

`BenchInstrumentLayout` validates quarter turns, rotated desk bounds and rotated
body separation. Invalid rotations are refused atomically with a status message.
Translation still supports Esc/lost-capture rollback, now including orientation.

Schema13 serializes each layout row as x,y,angle-degrees. The reader accepts the
schema12 x,y rows with angle zero; v12 is in the migration path. v11 and earlier
without layout use the side-by-side defaults. These positions/angles are purely
presentation state, not a change to ground references or physical contacts.

## Graphics changes

- All three main chassis now use real chamfered extrusion meshes instead of
  sharp six-face shell boxes, with metal front rails, recessed fasteners/slots,
  side grips, top insets and a subtle presentation-only contact patch.
- Warm key, cool fill and rear/rim directional lighting affect the entire scene,
  including parts, copper wells, board plastic, metal and cable insulation.
- Tube meshes use parallel-transport cross-section frames and explicit smooth
  radial normals. This removes reference-axis ring flips/twisted highlights near
  vertical cable ramps; it applies to existing tube-based wires as well.
- Boards retain actual hole apertures/recessed contacts; mould seams, inset base
  and restrained center-trench Circuit Laboratory silkscreen refine the finish.
- Physical LCDs still show actual records/source previews with existing labels;
  no decorative acquisition waveforms were introduced.

This is WPF procedural geometry/material/lighting, not PBR/ray tracing or real
ambient-occlusion/contact-shadow simulation. No Windows screenshot/visual review
was possible in this environment. The owner judges the visual result after build.

## Navigation

With the viewport focused, arrows or WASD move the CAMERA TARGET along the desk
plane relative to camera heading. The step scales with zoom distance; keyboard
repeat allows continued movement. Shift moves three times faster. These keys no
longer unexpectedly move a selected component by default. Ctrl+arrows retains
precise part nudging. Textbox editing is unaffected because the handler belongs
to the viewport, not a global keyboard hook. Right orbit, middle pan, Ctrl+left/
wheel zoom and F fit remain. Fit includes rotated instrument extents.

## Verification and stabilization checklist

Agent did NOT build, execute C# tests, run CI or run tools/static_checks.py.
Targeted member/assignment/literal/structure/value-null/syntax-tree and XAML XML
checks are only source evidence, not semantic compilation or performance proof.

Registered source regressions:
- BenchCableRoutingTests: body detour, finite geometry, deterministic rebuild,
  exact endpoints, height clearance at a reserved crossing, explicit elevated
  fallback when a planar wall blocks the bench, invalid coordinate refusal.
- BenchInstrumentLayoutTests: quarter-turn acceptance, invalid-angle refusal,
  rotated desk-bound refusal without mutation, schema13 orientation persistence,
  schema12 two-coordinate rows and pre-layout schema11 migration.

Owner's Windows acceptance before declaring stable:
1. Build and run all registered regressions, including legacy lab/source suites.
2. Attach all instrument contacts around multiple rotated/moved boards. Move and
   rotate each instrument; inspect socket exits and exact hole attachment.
3. Deliberately cross bundles; inspect spacing/ramps and narrow corridors at low
   camera angles. Test manual bends and red/black/ground conventions unchanged.
4. Close a corridor/put parked leads outside the bench; verify the amber fallback
   message. Distinguish heuristic routing from a collision-free guarantee.
5. Check Space/Shift+Space for every instrument, desk/body overlap refusal, Esc
   drag rollback, save/reopen schema13 and an actual schema12 project.
6. At high zoom, navigate all four directions with arrows/WASD/Shift; ensure the
   selected circuit component stays still. Check Ctrl+arrows, textboxes and F fit.
7. Inspect highlights/normals/chamfers, board legends and LCD readability at high
   DPI, dark/light desks and several camera angles. Profile dense routing/drag.
8. Confirm scope held data, operating points and contact IDs do not change from
   camera movement, visual rerouting or instrument-only translation/rotation.

The requested 100-example reference study and previous electrical model limits
remain open. The next intelligent/new architecture phase has NOT started.


## Continuous-clearance follow-up

See `CABLE_CLEARANCE_DIAGNOSTICS.md`: supplied displayed polylines are now tested
for continuous segment/body-envelope and inter-cable proximity witnesses. Viewport
shows witness/incomplete counts separately from elevated fallback. This is bounded
conservative geometry diagnostics, not electrical DRC or collision-free routing.
