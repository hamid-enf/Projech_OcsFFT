# Virtual Workbench — Owner-Directed Delivery Plan

**Last updated:** 2026-12-12  
**Repository:** `hamid-enf/Projech_OcsFFT`  
**Working branch:** `arena/53376ff1-projech-ocsfft`  
**Task 1 implementation checkpoint before this documentation update:** `785aa374bfceb3879671027dd35f864c59afa949`

This document is the continuation contract for the Virtual Workbench redesign. It records the owner's required task order. Each numbered task is a separate, substantial implementation run. Do not mix the later tasks into the current one and do not treat a prototype implementation as a completed instrument or physical model.

## 1. Owner's required sequence

### Task 1 — Virtual workbench environment and appearance

**Current implementation status: source changes committed; awaiting local build and visual acceptance.**

Scope:
- Give the virtual workspace a convincing, coherent electronics-lab appearance rather than a flat dark scene.
- Separate the physical bench/ESD surface from the 3D viewport environment.
- Supply 20 selectable desk/ESD-mat finishes and 10 selectable viewport backdrops.
- Permit user-defined HEX colours for the desk top, desk edge, ESD mat, mat trim, and both ends of the background gradient.
- Persist appearance preferences between application runs.
- Keep this entirely presentation-only. Changing a finish or background must not change the breadboard definition, physical contact network, CircuitGraph, MNA elements, component values, or simulation output.

Implementation decisions:
- The desk presets are curated low-glare engineering finishes, including carbon/graphite ESD, blue, teal, slate, wood, alloy, forest, olive, sandstone, copper, burgundy, cobalt, violet, pearl, concrete, and signal-accent variants.
- The ten backdrops use separate gradients and subdued repeating grid overlays. They are behind the transparent 3D viewport; they do not become 3D scenery or affect picking.
- The ESD mat has a small perimeter trim and a 50 mm registration grid. The grid is a single combined mesh rather than dozens of independently updated scene objects.
- Preset selectors include small colour swatches so users can compare finishes before applying them.
- Unknown preset ids from a manually edited or older config are repaired to valid built-in defaults during startup.
- Desk colours and the background are controlled independently.
- Built-in preset identifiers are stable strings. The application stores only ids and optional HEX overrides, not WPF brushes or materials.
- Appearance preferences are application-level settings under `circuit_lab_appearance`; they are not stored in a circuit project. This avoids polluting the electrical document with local display preferences.
- Applying a desk preset rebuilds only the cached static workbench root. It does not rebuild or mutate the circuit graph or solver. Applying a background preset changes only the 2D backdrop and grid brushes.

Files changed for Task 1:
- `OcsFFT_Solution/src/OcsFFT.Core/Settings.cs` — `CircuitLabAppearanceSettings` plus AppConfig serialization.
- `OcsFFT_Solution/src/OcsFFT.App/Lab/WorkbenchAppearanceCatalog.cs` — 20 surface presets and 10 backdrop presets.
- `OcsFFT_Solution/src/OcsFFT.App/Lab/LabScene3D.Workbench.cs` — selectable surface materials, mat trim/grid, and cached workbench-only refresh.
- `OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.xaml` — Studio flyout, preset selectors and HEX controls.
- `OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.Appearance.cs` — appearance loading, applying, validation and persistence.
- `OcsFFT_Solution/src/OcsFFT.App/Views/CircuitLabWindow.xaml.cs` — initialize appearance from application config at startup.
- `OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs` — config round-trip checks for selected presets, custom HEX overrides and backward-compatible defaults.

Task 1 acceptance checks — not yet executed:
1. Build locally with `dotnet build OcsFFT.sln -c Release`.
2. Open Circuit Lab and open the **Studio** flyout.
3. Switch through all 20 desk finishes. Verify that table top, edge, feet and ESD mat update; breadboards, components, instruments and camera position must remain in place.
4. Switch through all 10 backgrounds. Verify the gradient and fine grid are readable but do not compete with components or wire colours.
5. Apply custom HEX values to only one or two desk fields and verify unspecified fields continue to use the selected preset. Repeat for only the top or bottom background colour.
6. Select a built-in preset again and verify it clears the active custom override. Test the reset buttons.
7. Close and reopen the application. Selected preset ids and custom colour values must persist.
8. Run the same simple circuit before and after changing themes. Numerical results must be identical.
9. Review the running scene at isometric, top and close-up zoom levels. Visual quality is not accepted based on source inspection alone.

Important validation status:
- Source-level persistence cases have been added to the existing ConfigStore self-test suite, but they have not been executed.
- A static source audit confirmed that all 39 XAML Click/SelectionChanged handlers resolve to methods in the CircuitLabWindow partial classes. This is not a substitute for compiling the XAML or running the application.
- No local `dotnet build`, automated self-test, or interactive WPF visual review has been run by the assistant.
- Do not claim Task 1 is visually accepted until the owner runs the build and checks the application.
- If the owner reports build errors, fix those first on the same working branch before starting Task 2.

### Task 2 — Breadboards, workspace manipulation and wiring

Do not begin until Task 1 builds and the owner has reviewed the appearance.

Required scope:
- Left mouse button becomes selection and movement.
- Right mouse drag performs the normal camera orbit; Ctrl + left mouse drag controls zoom. Preserve useful wheel zoom if it does not conflict.
- Breadboards become independently movable, rotatable and placeable anywhere on the work surface. Users can put boards beside one another or separate them freely; no hard-coded Add Board slot is acceptable as the final placement workflow.
- Clicking a breadboard selects the physical board and opens its inspector/property dock.
- The breadboard graphics must be rebuilt to convincing physical quality, with correctly proportioned hole geometry, trench, terminal strips, rails, board edges, mounting/retention details and legible row/column references.
- Breadboard definitions must be customizable: length, width, hole count in both axes, pin pitch, terminal rows, trench, rail count, rail length/segments and relevant physical dimensions. Changes to geometry must be reflected in the electrical contact grouping; a visual-only resize is not acceptable.
- Do not assume every five-hole group must remain five holes. The definition determines its copper topology.
- Add a dedicated wiring tool/icon and selectable wire insulation colours. Use useful semantic defaults such as black for GND and red for positive supply, while keeping colour a presentation hint rather than the electrical source of truth.
- Wiring is independent of board selection and component selection. The engine resolves the nearest valid physical pin/hole/terminal and previews a route without forcing the user to focus or select a board first.
- Wire crossings do not create electrical junctions unless the user explicitly creates a branch/junction.
- Route geometry and colour remain separate from CircuitGraph connectivity. A visual wire path must never silently create an electrical connection.

Existing architecture constraints retained:
- One authoritative `CircuitGraph`.
- One stable identity per breadboard instance and per-board physical contacts.
- Board-local coordinates transformed to workspace/world coordinates for rendering and hit-testing.
- Geometry never implies connectivity by itself.
- The board geometry definition and copper/contact topology must derive from the same authoritative definition.
- Validate mechanical collision, hole occupancy, same-strip shunts and graph-level shorts as separate conditions.

### Task 3 — Component placement and physical seating

Do not combine with Task 2.

Required scope:
- Every component lead/pin must land exactly on the intended physical breadboard contact; no visual offset or approximate alignment.
- Placement must use the component's real footprint and the board definition's actual pitch/grid.
- Snap preview must show valid/invalid landing, occupied holes, package collision and same-strip risks before commit.
- Seating and unseating are explicit electrical operations unless an explicit safe auto-seat mode is introduced.
- Add a polished insertion/seat animation with clear final alignment. Animation is visual feedback only; electrical contact is committed by the validated domain edit, not by an animation frame.
- Support appropriate package orientations and make the footprint model extensible beyond the current two-terminal through-hole parts.
- Keep the rendered body, leads, pin identity and physical seat coordinates mutually consistent.

### Task 4 — DC bench power supply

A separate implementation run.
- Professional 3D power-supply body and faceplate, with readable controls and physical connector/probe appearance.
- Four independently configurable output channels.
- Each channel has one positive and one negative probe/lead endpoint that can be positioned on any valid breadboard contact or exposed terminal.
- The device editor opens on selection and exposes practical voltage/current ranges, output enable, current limit, output impedance, protections, display mode and channel state.
- The four output channels are not decorative. Their terminal connections and configuration must become actual circuit elements and influence the simulation.
- Include overload/current-limit and output-state semantics. Never model a current-limited supply as an ideal source with only a cosmetic limit indicator.
- Save/load channel settings and physical placements with the circuit project.

### Task 5 — Four-channel signal/function generator

A separate implementation run.
- Professional generator model and editor.
- Four independently configured channels.
- Each output has a signal lead and reference/ground lead placed on physical circuit contacts.
- Support relevant analog and RF workflows: sine, square, triangle, pulse, ramp, DC, noise and arbitrary waveforms as appropriate; amplitude, offset, frequency, phase, duty cycle, modulation, burst/sweep, output impedance, load and output enable.
- Define realistic frequency/amplitude limits per waveform and model; do not imply arbitrary RF performance beyond the supported solver bandwidth.
- The configured output must feed the solver/transient engine. Phase continuity and state transitions must be deterministic and tested.
- Save/load settings, channel identity, output connections and probe placements.

### Task 6 — Four-channel oscilloscope integrated into the workbench

A separate implementation run.
- Add a new embedded oscilloscope instrument to the virtual workbench; do not force the user to open a second unrelated oscilloscope window.
- Four channels, each with a signal probe and an independent ground/reference connection.
- A compact scope display opens when the instrument is selected. It should include timebase, vertical scale, coupling, probe attenuation, trigger source/mode/level/slope, run/stop and channel controls appropriate to the modeled system.
- Display traces from actual circuit analysis/acquisition data. Do not fabricate a waveform from pin position or create an unrelated chart engine.
- Reuse OcsFFT's existing chart/measurement infrastructure where possible. Clearly distinguish solver transient traces from hardware-acquired signals.
- Model the channel loading and probe characteristics that materially affect the circuit.
- Persist channel settings, probe connections and window/display preferences.

## 4. References and design constraints used for Task 1

The appearance-management model follows established CAD/PCB viewer conventions:

- Autodesk Fusion separates the application theme from the design-canvas environment and allows users to choose or follow a theme: https://www.autodesk.com/support/technical/article/caas/sfdcarticles/sfdcarticles/How-to-change-fusion-360-colour-background-to-dark-mode-theme.html
- Autodesk Fusion provides selectable design-workspace lighting environments: https://www.autodesk.com/support/technical/article/caas/sfdcarticles/sfdcarticles/How-to-choose-different-lighting-environment-in-design-workspace.html
- KiCad's 3D Appearance Manager supports per-object/layer colour and opacity controls and reusable appearance presets: https://docs.kicad.org/master/id/pcbnew/pcbnew.html
- Microsoft documents WPF `DiffuseMaterial`, `SpecularMaterial`, `MaterialGroup` and `DrawingBrush` for 3D surface appearance and patterned materials: https://learn.microsoft.com/en-us/dotnet/desktop/wpf/graphics-multimedia/3-d-graphics-overview

Scope limitation: the current implementation uses procedural WPF colours, gradients and a fine surface grid. It does **not** yet implement HDR environment maps, physically based rendering, ray-traced reflections, global illumination or photo-textured desk materials. Those require a separately assessed rendering/asset pipeline and must not be implied by the presence of multiple colour presets.

## 2. Cross-phase engineering rules

1. **One source of truth:** domain and solver logic own electrical meaning; the WPF scene owns only presentation, interaction proposals and rendering.
2. **No visual shortcuts that lie:** a coloured wire is not a net, a placed lead is not a contact, an instrument shell is not a functional instrument, and an animation is not an electrical commit.
3. **Project persistence:** persist circuit-owned geometry, instrument placement and instrument connections with the circuit. Persist user-only display preferences in application config unless they are explicitly part of the project.
4. **No hard-coded limits disguised as design:** board dimensions, rail segmentation, holes and channel settings should be data-driven and validated.
5. **Incremental delivery:** each task is a separate implementation and review unit; do not start a later task while the current one has a known build failure.
6. **Same branch only:** continue on `arena/53376ff1-projech-ocsfft`. Do not create a branch.
7. **Ignore CI:** do not invoke GitHub Actions/CI. The owner performs the local solution build and returns the output.
8. **Verification honesty:** report exactly which build, self-test and visual checks were or were not performed. Never state a feature is validated just because its source was committed.

## 3. Continuation instruction for a new chat

Read this document first, then inspect the current branch head and the files listed under Task 1. The next action is **not** to start Task 2 immediately: ask for or use the latest local build result from the owner, fix any Task 1 build errors, and obtain visual acceptance of the Studio presets. Once the first task is accepted, start Task 2 as its own large implementation run.

The owner expects complete, careful engineering work, not a token UI mock-up or a generic high-level plan. At the same time, do not manufacture arbitrary code volume targets; use implementation size only when it serves the required functionality, data model, validation and test coverage.
