# Main physical operation and incremental runtime checkpoint

Later bench/contact integration is documented in [MAIN_PHYSICAL_BENCH_HANDOFF.md](MAIN_PHYSICAL_BENCH_HANDOFF.md). That later checkpoint supersedes this document’s earlier equipment-adapter limitations; neither document claims full family/manufacturer qualification.

This round extends the preceding main-project bridge with **operating controls, actual main-graph harness authoring, physical group manipulation, incremental main transport and represented measurement tools**. It does not certify that all requested manufacturer families/part numbers, mechanical layouts or electrical operating domains are complete.

## Normal Start / Pause / Reset

When the main graph contains retained physical definitions, the existing main **Start** dispatches to `ProjectPhysicalSession`, not the old builder that deliberately refuses those definitions. Actual simultaneous nodal/state equations advance incrementally in bounded worker slices. This is **not** precomputed animation playback.

`PhysicalAssemblySession` now owns the common accepted-step engine. Batch `PhysicalAssemblyRun.Solve` uses that same engine. Electrical storage, thermal masses, relay mechanical states, digital shift/register memory, protective states and PWM control memory survive Pause. A cancelled nonlinear trial cannot replace an accepted endpoint. Resume continues the same accepted history; Reset explicitly discards it. Terminal current at the initial row remains absent.

Main physical transport uses the retained physical settings for maximum step, finite record duration and initial conditions; it does not reinterpret the older legacy DC-equilibrium, continuous-run or ambient widgets as physical constitutive settings. Pacing still uses physical seconds per wall second. The UI states the finite-record limit explicitly. Mid-run model replacement is not allowed to silently reset stored state. Source/contact/environment schedules must be retained in the actual main document before starting; legacy session scheduling is disabled and explained for this trajectory type.

Accepted prefix snapshots can be shown on the normal main scene and exported separately. Their completeness flag is derived from their actual final accepted time, not their requested target. Prefix CSV filenames/header and balance reports explicitly say **accepted prefix only**. Failed trial states are never drawn. A full-record refinement comparison rejects prefixes. The initial row alone is not a current/work export.

## Operating controls, not hidden equivalents

Open **Operate MAIN physical part**, in the existing Component Library dock or shared physical analysis settings:

- Manual potentiometer position changes actual retained track/contact construction and independent actuator preview, without rewiring the terminals. It never changes the independent digital IC register.
- Mechanical contact plans accept explicit timed commands using the existing finite-contact, transfer, motion and bounce model. An empty plan preserves the retained rest state. Relays still require actual coil wiring; semiconductor gates/bases are still actual electrical terminals.
- Finite-output voltage drivers accept attributed constants/pulses/ramps/timelines, retaining output impedance and declared voltage support.
- Sensor ambient temperature, incident optical power and Hall magnetic field are actual external boundaries, not forced output/state measurements.
- Connector insertion depth requires finite prescribed motion for time-dependent mating; discontinuous teleportation schedules are refused. Contacts retain their engagement/hysteresis and thermal behavior.
- Thermal ambient controls remain boundaries; they do not force the device temperature or erase self-heating.
- Reversing a transformer winding swaps its **actual main-graph dot/end connections**. It is not a cosmetic polarity label or an automatic step-up/down preset.
- Attributed coefficient edits reconstruct and validate complete retained instrumented/coupled/semiconductor/transformer/manual-pot records. Unsupported atomic edits still require the complete strict record; they are not replaced by generic gain/resistance defaults.

Independent body resizing is provided only for explicitly declared primitive bodies, retaining all electrical coefficients. Canonical package-backed families require complete package records; resizing a generic box while leaving real pin geometry behind is refused. The physical terminal ledger exports local and transformed world endpoints with actual main pin/net IDs. These are declared geometry, not verified manufacturer CAD.

## Digital-pot operation through real wired sources

The digital frame panel targets an actual independent retained IC and **three existing finite-output main voltage drivers**. The caller must already wire driver P to CS/SCLK/SDI and N to the target's VSS. No source, hidden reference, supply rail, load or IC is inserted by the program operation.

The retained educational protocol frame compiler validates code inventory, timing and command support; it then writes real source edge timelines. Actual solved node voltages and supply state determine received logic. Undefined sampled logic levels and unsupported back-power/brownout behavior remain honest refusals. Commands are not injected directly into a register, and manufacturer SPI compatibility/asynchronous threshold localization is not claimed.

## Actual harness and physical groups

**Wire / group MAIN physical parts** stages complete undoable operations and adopts only on explicit confirmation:

- Batch terminal assignments use exact exported actual-pin spellings. Duplicate assignments, ambiguous spelling, unknown pins and undeclared destination nets are refused; new nets require explicit permission.
- Net merge retains the chosen destination and datum. Conflicting initial potentials require explicit discard authorization. Splitting moves a selected proper subset of actual terminals and never creates a hidden ground.
- Obsolete routes are removed on actual electrical reassignment. Route shape is presentation only.
- Net-tree authoring creates a deterministic shortest-chord spanning tree between **already electrically connected** physical terminals. It does not change topology or claim cable-optimality/clearance certification. The main cable router still determines rendered route geometry.
- Duplicate creates an independently identified retained construction. Electrical connections are copied only when explicitly requested.
- Rigid group motion transforms physical poses and internal authored route points. Boundary routes are returned to automatic endpoint routing. Movement never changes connectivity. Physically seated parts are refused rather than torn out of a contact network silently.
- Free-body placement above an explicit plane includes body envelope and exposed terminal extrema. It is not board insertion/contact seating.

Topology review distinguishes actual graph connections from incomplete saved visible-route coverage. It never traverses a multi-pin transformer/opto/relay as though all terminals were galvanically connected. Route length reports are explicitly authored-control polylines/chords, not the rendered automatic routed length or a guessed electrical parasitic model.

## Accepted measurements

- Every accepted actual main pin contributes its signed into-component current to an actual main-net KCL receipt.
- Component terminal work uses endpoint voltage times accepted-interval current. Positive absorption is not automatically heat; network cancellation is bookkeeping, not an energy/manufacturer certificate.
- Refinement discrepancy integrates joined endpoint states/voltages and interval-held currents over the union of both actual clocks. No nearest-sample matching or guessed convergence order is used.
- A main probe plot retains the declared linear/held representation, supports zoom and represented-value cursor inspection, and never invents initial current.
- Explicit-window statistics and threshold-exposure integrals operate on the declared representation. Analytic representation crossings are **not** localized physical threshold events or continuous-time peak/dwell certification. User-entered thresholds are not manufacturer limits.

## Source review / unexecuted verification

Authored and registered `ProjectPhysicalOperationTests` covers immutable actuator operations, independent geometry, actual harness roundtrips/refusals, merge/split/group behavior, explicit schedules, union-clock measurement identities, represented exposures, conservation inventory and incremental Pause/cancel/resume versus batch history. **None of these tests was executed.** No build, CI or `tools/static_checks.py` was run.

Manual member inspection also found and corrected two pre-existing analog switch package references from `Material` to the actual `BodyMaterial` member. Syntax/member scans cannot establish compilation, WPF rendering or numerical correctness.

## Still not complete

This round does not add qualified manufacturer ordering codes/datasheets or certified CAD. Full original C/L/diode manufacturer acceptance remains open. Nonideal legacy material/junction states, actual breadboard seats/copper/jumpers and attached bench source/probe/scope networks still need lossless shared-state adapters. The main physical compiler continues to reject such complete networks instead of omitting their loading or replacing them by ideal wires.

Owner-run combined compilation, numerical/UI verification, dimensional/polarity review and safety/operating-limit acceptance are outstanding. The presence of Start/controls/rendered geometry is not a claim that every requested family or operating domain is finished.

### Final source-only checkpoint for this round

- Fourteen newly added production C# files: **2,631 nonblank/noncomment lines**. Excluding brace-only lines leaves **2,029**; changes in existing production files add the normal-transport dispatch, selector invalidation/refresh and operator integration. The moved accepted-step implementation is not counted as a new electrical model. Tests/docs are excluded from these production totals.
- Twenty-three changed/new C# source files parsed with the source-only tree-sitter parser: zero syntax-error files. Changed XAML parsed as XML. `git diff --check` clean.
- The optional source-only member scanner reported nineteen findings, identical in count to its earlier baseline; none was in the new project-physical/session files. The manual switch member correction demonstrates why that heuristic is not semantic compilation proof.
- No build, CI, executable tests, numerical runs, GUI execution or `tools/static_checks.py` invocation occurred.
