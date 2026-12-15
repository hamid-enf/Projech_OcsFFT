# Circuit Lab: existing analog library usability integration

## Evidence boundary

The owner supplied a Circuit Laboratory result of **31,404 passed assertions, 0 failures**, with **132 of 426 core cases executed** and the stated section/external skips. This is evidence for the revision before this usability patch, not this patch and not the master suite.

Build, test execution, runtime previews, benchmarks, CI dispatch and `tools/static_checks.py` remain **NotRun** by owner instruction. Source grammar/XML inspection and diff/member inspection are the only checks performed here. Release readiness is not certified.

## What changed for an ordinary user

1. Open **Component library — all analog families**.
2. Select a family or type words into Search.
3. Select a row to see the package and named terminals.
4. Double-click the row, press Enter in the list, or choose **Place component**.
5. Wire the placed component and press the main Play control.
6. To change parameters, select the placed component and choose **Edit selected component parameters**.

There is no mandatory configure/review/preview chain for ordinary placement. Exact identities already imported into the session source shelf are selectable with their own values. Source import and evidence review remain an optional advanced workflow. No manufacturer authenticity is inferred from a user-supplied ordering number.

The quick RLC/discrete picker remains available in a collapsed quick-parts section. It also places defaults without opening parameter dialogs. The older detailed evidence browser and specialized workbenches are retained under Advanced; none of their model implementations is deleted.

## Existing models brought into the main selection surface

The new snapshot combines the existing `PartLibrary` and eligible entries of `ProjectPhysicalCatalog`; it is not a new electrical-model registry. All existing eligible physical catalog constructions are enumerated, including:

- NPN and PNP bipolar transistors.
- N-channel and P-channel MOSFETs, IGBTs and existing body variants.
- Positive/negative fixed and adjustable linear regulators.
- Existing synchronous-buck macro and autonomous charge pumps.
- Existing shunt references.
- Operational, instrumentation and high-speed amplifiers.
- Analog timers, comparators, bilateral switches and multiplexers.
- Analog track/hold constructions without ADC conversion.
- Contact switches, relay constructions and potentiometers.
- Transformers and existing winding variants.
- Thermistors, platinum RTDs, photodiodes and Hall sensors.
- Connectors, SCR, TRIAC, DIAC, fuse and optical-coupler models.
- Lamps, motors, moving-coil, thermoelectric, piezoelectric and electrostatic constructions.
- Photovoltaic and electrochemical cells.
- All existing native discrete material/construction models and session exact source identities.

Digital potentiometers, ADC/DAC, SPI/SRAM/logic functions and differential digital-link models remain deferred through the existing analog-scope policy. Fixed voltage-source templates remain outside the component list; use the bench supply/generator.

A full functional-circuit recipe is not relabelled as one component. The library exposes its existing constituent devices and the actual retained macro constructions. Reference-only catalog records do not become solver models.

## Default and datasheet semantics

- Generic rows use the exact existing `NewValue()` result.
- Retained rows use the existing full `ProjectPhysicalPart` construction.
- Exact source rows use the existing `DiscreteSourceDefinition.CreateValue()` result and its original source binding.
- Educational models are visibly labelled educational; they are not renamed as LM317, a particular MOSFET ordering code, or another commercial device.
- The optional parameter table is a read-only projection of model inputs. Exact scalar law values are not represented as newly measured manufacturer min/max ratings.
- Older scalar amplifier/lamp models receive read-only default projection; their electrical laws do not change.
- The capacitor subgroup classifier recognizes MLCC correctly without classifying every occurrence of “layer” as ceramic.

## Placement and circuit authority

Native models keep the existing breadboard insertion and graphics rollback path. The existing advanced editors are invoked only when explicitly requested.

Retained models use the existing main-project transaction, canonical physical record, terminal inventory and scene publisher. The planner first creates an isolated candidate document. It tries the existing rigid-endpoint breadboard-fit service, without moving individual leads or changing package geometry. Automatic candidate selection requires separate copper strips for the package pins, avoiding an automatic same-strip short within the new package.

If no compatible candidate is found in the bounded search, the package remains beside the board in a free visible staging position. The status explains that its named terminals can be wired directly. This is not falsely reported as breadboard seating, and no default ground is added.

Candidate planning runs on a worker. If the live project changes before the result returns, adoption is refused instead of overwriting those edits. Final graphics validation and adoption use the existing rollback-capable publisher. Optional pre-placement editing must preserve the selected catalog identity and external pin inventory.

The retained package does not become a nominal legacy resistor or a separate workbench demo. The existing main physical Play path evaluates the shared main circuit.

## Switching-circuit usage

For an external discrete switching circuit, use existing MOSFET/IGBT, rectifier, inductor/transformer, capacitor, resistor and feedback/control models. Supply/generator settings remain in the existing instruments. Wire the actual named pins and intentional return paths; the library does not guess gate-drive or feedback wiring.

For the existing synchronous-buck macro, choose **Regulators and power → Switching regulators**. Its displayed terminal contract is VIN/GND/VOUT/EN. The existing model requires EN wired to VIN; disabled inductive operation is outside that macro's supported domain. This requirement is shown in the beginner wiring hint.

Neither route certifies an arbitrary switching frequency or power level. Existing model frequency, voltage, current, thermal and numerical support checks remain active. Owner execution must validate the intended circuit.

## UI responsiveness and performance work

- Base catalog constructors are cached once in a thread-safe immutable snapshot.
- Per-session exact source overlays do not enter the global cache.
- Model constructors/serialization do not run on every search keystroke.
- Plain multiword search uses cached metadata and deterministic ordering.
- Search refresh is debounced; a pending filter cannot place a stale selected row.
- The component grid uses recycling row virtualization.
- Preview creation is delayed during fast selection changes.
- A bounded eight-entry cache holds only freezeable completed package meshes.
- Preview uses existing actual component body/pin builders, not a fabricated silhouette.
- No complete bench mesh is built for each library preview.
- Worker tasks never create WPF Freezables; package graphics stay on the dispatcher.
- Closing the window stops timers and releases the preview cache.
- Breadboard endpoint candidate lookup uses spatial bins plus the unchanged exact tolerance predicate, instead of allocating a LINQ result array for every lead/pose.
- Dense elimination uses contiguous row arrays and independent-lane `Vector<double>` division/subtraction when hardware acceleration is available. Scalar tails/fallback remain. Pivoting, rank refusal, scalar back-substitution order, residual acceptance and strict physical checks remain unchanged.

The dense kernel uses additional row-array objects in exchange for contiguous SIMD-friendly storage; it is not claimed to reduce matrix allocation count. No benchmark was run. These are source-level workload/allocation improvements, not a measured speedup claim. The owner's reported approximately 28-second functional-circuit case is a baseline for later comparison, not evidence that this patch is faster.

## Authored, registered regression coverage — NotRun

Five new cases exercise:

1. Complete native/eligible physical catalog inventory, grouping, search, defaults, dimensions, pins, evidence and beginner guidance.
2. Direct retained placement, reference uniqueness, independent snapshots, no hidden bench wiring, model identity and project persistence.
3. Dense row SIMD/scalar arithmetic, tails, unaligned slices, neighbor preservation, extreme values and invalid inputs.
4. Exact-source overlay identity, values, geometry, search, snapshot isolation and refusal of ambiguous keys.
5. Indexed aperture lookup against the original exhaustive predicate, including ambiguity, negative coordinates and tolerance boundaries.

Existing analog cases are retained. No test was run, removed or newly deferred by this patch.

## Owner acceptance checklist

- Open the library in both application themes.
- Confirm that the listed transistor, regulator, amplifier, sensor and protection families appear.
- Search `MOSFET`, `linear regulator`, `regulator linear`, `رگولاتور` and an actual source part number if imported.
- Confirm the correct package replaces the previous preview while moving through the list.
- Double-click column headers and blank grid space: no component should be placed.
- Press Enter while searching: focus should move to the results, not place an unseen stale match.
- Double-click a result: one selected component should be placed, without configuration dialogs.
- Place two instances: references and body positions should remain distinct.
- Place a package that cannot fit the breadboard: the status must explain the bench-terminal route.
- Cancel the library and any optional editor: the circuit must remain unchanged.
- Open optional parameter editing from the placed component inspector.
- Save/reopen a circuit containing a transistor, regulator and ordinary discrete components.
- Build and run the intended switching circuit with explicit supplies, load and feedback.
- Rerun Circuit Laboratory, including the five newly registered cases, after compiling locally.
- Compare functional-circuit time on the same machine/settings before making performance claims.

## Line-count accounting

Counting only brand-new C# files, excluding empty lines and line comments: **2,116 production lines + 923 authored-test lines = 3,039 source lines**. Modifications to existing files are additional and not needed for this threshold. Documentation, the old downloadable patch, caches and generated assets are excluded. No claim is made that all 3,000 lines are production implementation.

Final source-only inspection: 25 changed/new C# files parsed without grammar errors; the changed XAML parsed as XML; `git diff --check` clean. These inspections are not a semantic compilation or execution guarantee.
