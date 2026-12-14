# Explicit wired physical assembly — source checkpoint

## What changed in this round

The new assembly document is an editable electrical NODE GRAPH with independently placed physical bodies. It is not a dispatcher that merely chooses an old fixed fixture. Each actual pin is mapped exactly once to a named node; components share those nodes and are evaluated in one simultaneous nodal/internal-state solve. Changing the wiring changes those equations. Moving/rotating a body does not change connectivity.

Open **Wire physical components into an editable assembly…** in the existing Circuit Lab right-dock area, or **Place / wire physical components…** from the expanded component browser. The existing main top transport area and legacy wire-selection behavior are unchanged. The new window identifies selected components in its own upper selection text; it does not open another right dock.

This is a NEW assembly document/window/persistence path. It is NOT full migration into the legacy Lab project graph/value map/compiler/serializer. It does not complete all earlier standalone families or all requested manufacturer qualification. That distinction must remain explicit.

## Actual stamped device inventory

| Construction | Electrical network adapter | Physical view |
|---|---|---|
| R / C / L / finite-R voltage driver | Arbitrary two-terminal graph branches, actual C/L history, declared source/winding R and source waveform | Independent assumed primitive body dimensions/material evidence and explicit leads; representative coil/cap polarity cue |
| NTC / platinum RTD | Terminal voltage drives actual R(T) current and simultaneous implicit heat balance | Independent existing bead/film package, accepted temperature cue |
| Photodiode | Actual A/K current, junction-C history and collected-current state, imposed optical boundary | Explicit A/K leads/window/die and optical cue |
| Hall sensor | Actual VCC/GND/OUT, powered current return, internal response state and real external load graph | Existing plate/package and signed field cue |
| Mated connector | Independent path A/B current and thermal state; explicit prescribed depth boundary and hysteretic next-state engagement | Fixed and moving halves remain separate; exposed moving ends and visual wires follow endpoint depth |
| Linear regulator | Actual IN/GND/OUT, finite/current-limited pass law, simultaneous thermal state and next-interval shutdown/restart | Existing package/bonds/thermal cue |
| Synchronous buck | Actual VIN/GND/VOUT branch currents, internal L/C, explicit high/low PWM intervals and cycle-sampled PI/antiwindup; EN must explicitly share VIN | Representative module coil/cap/switch-state cue |
| Instrumentation amplifier | Actual loaded inputs, rails, REF and externally wired RG1/RG2 gain ports; pole/slew/current-limited state | Existing independent package/pins and representative three-stage internals |
| High-speed amplifier | Actual IN+/IN-/OUT/rails, two-pole state, finite gain/CMRR/slew/current limits; feedback MUST be an actual graph branch | Existing independent package/pins and two-stage representative internals |
| Electromechanical relay | Coupled flux linkage, armature position/velocity, finite coil/contact currents; electrically separate coil/contact port groups | Separate moving armature and fixed body/coil/contacts |
| SCR / TRIAC / DIAC | Distinct terminal contracts, actual gate/main currents where applicable, directional latch/holding/recovery memory | Existing distinct tabbed/glass packages; DIAC has no gate |
| Phototransistor optocoupler | Actual A/K junction/contact resistance and independent C/E charge-controlled circuit | Separate dies/bonds/barrier; no barrier conductance inserted |
| Protective fuse | Actual finite-R current, sensible/latent enthalpy and irreversible next-state opening | Existing link and irreversible visible gap |

No old standalone fixture supply, load, source resistance, feedback resistor, snubber or collector/output capacitor is secretly inserted. The exceptions are device-INTERNAL storage explicitly declared by a model: photodiode junction C and the buck module's own output C/L. Their histories are part of the network adapter. Other loads/capacitors/snubber branches must be actual assembly components.

Embedded old experiment records retain their old fixture metadata for lossless interchange. That metadata is NOT dispatched as another circuit. The construction ledger marks instrumentation `gainResistor` as standalone-fixture-only: actual external RG currents determine gain in the network. The ideal driven RG ports are an explicit educational macro, not a transistor-level three-amplifier saturation/power model.

Amplifier signal-reference offsets/common-mode error are measured relative to the rail midpoint. Controlled input leakage/bias returns through V-. Output sourcing is routed from V+, sinking to V-, and idle current is a separate rail branch. This does not qualify the macro as a complete physical rail-current/noise/heat model. Unsupported output/REF terminal voltages are refused at acceptance.

## Graph, initialization and numerical boundaries

- `PhysicalAssemblyDocument` contains immutable node initial potentials, components, complete terminal mappings, independent poses, source/environment drives and retained model/package records.
- Node `0` is an explicit reference conductor. No coordinate, near-touch, wire crossing, visual route, hidden source or automatic grounding creates connectivity.
- Initial node potentials define initial capacitor histories. Inductor/relay flux, photo-base charge and fuse enthalpy start from the explicitly implemented zero states; thermal states use their declared ambient/material initialization. Amplifier internal sources initialize to their explicitly provided output potential relative to V-. Hall state initializes from the actual initial supply/field.
- Initial potentials are NOT a solved DC operating point. Initial current/power/interval-equation receipts are unavailable and exported blank, never guessed zero.
- The solver assembles all nodal KCL and internal state equations together. It uses a finite-difference Jacobian, dimensional row/column scaling, pivoted dense correction and domain-bounded damped Newton. A supported tangent rank check is performed even if a zero residual is found immediately; a zero-current floating island is not accepted as a unique solution.
- There is no gmin, invisible ground resistor, source-resistance guess or automatic topology repair. Floating islands/singular or ill-conditioned tangents can be refused. Structural path review is useful but not a rank or convergence certificate.
- Maxima: 64 nodes, 40 components, 160 nodal/state unknowns, bounded configured intervals and 40000 retained endpoints. This is a dense educational simple-circuit path, not a large-board solver performance claim.
- Configured maximum step is at least 1e-10 s. Known source/ramp/PWM edges split intervals. Actual representable partial/recovery intervals can be smaller than the configured step; clock-resolution-sized advances are refused/merged according to the common clock policy. State update adapters use the same implicit pole laws on those actual intervals rather than applying a configured-step guard to a rounded terminal sliver.
- Failed Newton/domain solves may subdivide an interval, with transactional state/mode rollback. This is NOT LTE control. Cancellation and finite iteration/history budgets are explicit; no truncated history is returned as complete.
- Hybrid contact/latch/holding/recovery/fuse/thermal transitions are observed at accepted endpoints and generally apply NEXT interval. Gate-conducting SCR/TRIAC paths immediately cease that nonlatched gate-only conduction when actual gate drive is absent; latching is not invented from an extra gate-off conducting interval. Hybrid threshold times are not continuously localized.
- The buck input is explicitly regenerative. There is no disabled-inductor path model, so EN must share VIN's node. No deadtime/diode recovery/gate-drive loss/current-protection/saturation/ESR guarantee is inferred.
- Fuse assemblies conservatively reject any inductor, buck or relay construction anywhere in the document, including isolated combinations not proved safe. There is no inductive-clearing/arc model. This is a refusal, not a guessed safe switch-off waveform.
- Optocoupler/relay port groups do not gain hidden cross-barrier conductance. If the USER connects both sides to node 0, those grounds really are connected. A truly floating island is not silently supplied a mathematical/physical reference.
- Device limits are checked on accepted numerical states, not certified interstep peaks. Coarse steps, macro-model omissions and sample-based limits are not continuous-waveform safety guarantees.

## Physical editing, display and measurements

The component placement dialog exposes all supported primitive/instrumented/coupled choices, explicit per-pin target nodes, initial potentials for NEW nodes, drives, environment, pose and independent primitive body dimensions. It never inserts a supply/ground/load automatically. Full attributed model/package/pin/path data remains editable via strict complete project JSON.

Terminal join/split, component add/remove and movement are immutable graph edits; they invalidate old solves. Node merge requires an explicit replacement initial potential because it changes capacitor initial conditions. Physical movement preserves the exact electrical model and terminal mapping. New unused nodes are not silently retained as fake solvable degrees of freedom.

3D star/raised wire routes are VISUALIZATIONS of explicit node identities, not a manufacturing route/clearance/conductor-resistance solver. Wire crossings do not connect nets. Body collisions, wire clearance, bend radius, insulation and main routing acceptance are NOT qualified by this display. Internal geometry remains representative educational construction, not manufacturer CAD. Primitive body/material evidence is separate from its electrical coefficient.

Accepted endpoint selection drives actual retained physical state visuals, including relay motion, connector half position and fuse opening. Next-state hybrid graphics can differ from the current of the immediately preceding accepted interval; those are separate semantics, not retroactive current removal. History sorting is disabled so selected row index cannot accidentally select another state's geometry.

The probe layer extracts actual node DIFFERENCES, into-device physical PIN currents, total component terminal power, internal state variables or named observations. It provides endpoint-held accepted-interval mean/RMS/integrals and a separately labeled linear plot representation. Missing initial interval current is blank. Threshold results retain the actual accepted bracket and label interpolated time as a representation, NOT a continuously localized transition or propagation-delay certificate. This is not yet automatic integration into the legacy instrument graph.

Independent receipts reconstruct every actual node KCL (including reference), component current sums and power from node potentials/terminal currents. Primitive C/L work identities separate physical storage/copper loss from BE numerical defects. All-component terminal power sum is a network Tellegen receipt, not proof of heat calibration. Smaller-step comparison retains the EXACT same graph/models/initial conditions and compares represented node histories only. Known edges can dominate both grids; equal results do not prove convergence.

## Persistence and evidence files

New format: schema 1 with explicit `explicit-physical-node-state-assembly-v1` law marker. Required fields, unmapped/duplicate/numeric-enum rejection, bounded nested construction strings, independent source/page/revision records, primitive physical materials and exact primitive validity are retained. No accepted solution is loaded as trusted saved state. Export refuses documents larger than the corresponding strict import budget. The legacy main project schema is unchanged.

`AssemblyConstructionLedger` exports independent package/terminal/model/boundary sources and mappings. Its exact assumptions are NOT manufacturer min/typ/max or a purchasable part-number BOM. Missing manufacturer qualification remains missing.

## Source inspection and unexecuted tests

This round adds **18 new production C# files**, measured at **2085 nonblank/noncomment/nonbrace lines**. Existing launcher changes, tests, documentation, comments, blanks and generated files are excluded. This quantity is not readiness evidence.

Source-only tree-sitter scan: 21 changed/new C# files, zero syntax-error nodes. Changed XAML parses as XML. `git diff --check` clean. The source member-name scan reports the same 18 prior findings (17 historical plus the preceding round's tuple-params parser false positive), with NONE in assembly files. This is NOT compilation or runtime evidence.

`PhysicalAssemblyTests` is authored and registered, NOT EXECUTED. Coverage includes strict roundtrips, immutable wiring/pose edits, driver source-R/current direction, actual capacitor history, represented probes, zero-residual floating-island refusal, the same instrumentation law with a changed external RG branch, structural construction of supported recipes, and a shared connector/regulator/Hall supply graph. Numerical tolerances, presets, WPF behavior and performance are unverified until the owner's combined run.

No build, CI, executable tests, `tools/static_checks.py`, or scripts importing that runner were executed. No WPF runtime/layout check was performed.

## Remaining full-scope work

This checkpoint does NOT mean all requested work is finished. The new arbitrary graph stamps cover the NINE instrumented and SIX coupled constructions above plus four primitives. Earlier BJT/MOSFET/IGBT, mechanical switches, transformers, digital potentiometers, lamps, general op-amps and other specialized constructions have NOT all been ported into this new assembly path. Their earlier delivered capabilities/limitations remain as documented. Earlier full potentiometer integration in the legacy project remains distinct.

Still required: complete legacy project catalog/value/persistence/compiler/instrument integration where missing; remaining authorized subtypes; original-manufacturer datasheet/CAD and min/typ/max/conditions/revision/page verification for actual requested PNs; all previously open C/L/diode qualification and broader RLC/material/equipment/graphics/routing acceptance; and the owner's combined compilation/runtime/physical review. No all-scope completion or readiness claim is made.
