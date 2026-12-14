# Independent differential shared-bus transceiver — source handoff

Date: 2026-12-06. Round baseline: `eb986ff`. Branch: `arena/53376ff1-projech-ocsfft`.

## Scope and status

This round adds an **educational independent eight-pin differential transceiver**, not a commercial RS485/CAN profile. It does not complete all semiconductor/IC families. No manufacturer qualification was obtained. No build, test suite, CI, runtime solver, GUI render or performance experiment was executed in this round. Registered self-tests are **NotRun**.

Production additions: **3037 useful C# lines versus eb986ff**, using line multiset comparison after whitespace normalization, excluding tests, documentation, blank lines, brace-only lines, preprocessor lines and comment lines. Matched preexisting normalized lines are not counted. This is a source inventory, not evidence of runtime quality.

## Actual constitutive model

`DifferentialLinkModel` has its own law identity, exact attributed coefficient inventory and eight actual terminals: VDD, VSS, D, DE, REN, A, B, RO. REN is active low. The construction has exactly one independent constitutive model and a separately attributed fixed eight-lead package.

`AssemblyDifferentialLinkStamp` adds complementary finite A/B-to-rail conductances, including off leakage and actual crossover heat. An implicit slew-limited conduction-weight state changes conductance, **not forced bus voltage**. DE disables active conductance independently of residual weight. D/DE/REN are sampled actual pin-voltage Schmitt inputs. Receiver decision uses actual A-B plus independent offset, hysteresis and inertial candidate deadlines. RO is a finite loaded rail output; disabled means finite leakage, not ideal disconnection. Positive supply hysteresis and sampled thermal shutdown/restart gate operation. Real internal pin/differential capacitances and constant-capacity junction/ambient energy are explicit.

Initial weight, receiver bit, temperature and graph voltages are explicit assumptions. Hybrid memory initializes off and begins responding at accepted endpoints. Initialization is not a DC solution or current/power receipt. Endpoint NEXT memory applies to the following interval; reconstruction uses the previous endpoint memory.

## Actual external circuits and editing

Eight independent experiments: PointToPoint, Turnaround, Contention, BiasedIdle, OpenTermination, GroundOffset, EnableCycle, ThermalTrip. Two actual link devices share external finite A/B R/L branches, endpoint shunt C, differential C and optional passive termination/bias. Each board has actual finite supply/control sources, decoupling and RO loading. Ground offset is an actual finite source with signed work, not a display shift. The cable is a lumped network, not a distributed transmission line.

The physical assembly recipe chooser exposes all eight experiments. The designer edits external circuit assumptions and local/remote IC coefficients independently. The selected-device editor supports atomic coefficient inventory replacement, independent fixed body/lead geometry, exact model/package interchange, ambient edits and undo/redo. Generic graph editors support independent placement/wiring and this family’s lead geometry/ambient. The visualization shows explanatory die/rail paths and fixed terminals; it is not manufacturer CAD or calibrated field imagery.

Strict `DifferentialLinkJson` and `DifferentialBusDesignJson` preserve exact attributed inventories, reject unknown/duplicate/incomplete data and use bounded parsing. Nested analog format **seven** is required iff a differential-link model is present; downgrade cannot silently discard the law. Existing versions remain unchanged for other families.

## Retained analysis

- Independent interval reconstruction of all finite paths, internal displacement currents, all-eight-pin work/KCL, field increment, BE defect and thermal/ambient exchange.
- Device history, external R/C/L/source branch review and full two-board network energy/Tellegen review. Internal heat is not double-subtracted from junction + ambient accounting.
- Exact algebraic complementary-rail heat split into rail-divider circulating and squared bus-displacement terms. Neither is falsely labelled collision-only heat.
- All-eight-pin charge/work and absolute/own-return gauge audit.
- Snapshot, accepted event inventory, declared support margins and fixed package endpoint/radius spacing inventory.
- Independently reconstructed endpoint decision audit without calling production Commit.
- Actual shared-grid/source-edge/pending-deadline review, receiver threshold-to-bit delay brackets and user-selected signed differential threshold measurement. No fabricated continuous crossing times.
- Retained-only exact-shared-time refinement comparison. Only document step may differ; unmatched event-grid endpoints are omitted, never interpolated.
- Explicit state/voltage/current/heat/closure traces, initialization-receipt distinction, CSV and graph plotting.
- Lumped junction/ambient energy and entropy identities with separately labelled BE entropy remainder.
- **Separate frozen** local eight-port electrical matrix, complete peak-phasor excitation editor and frequency sweep. Weight/bits/temperature remain fixed; these are not live transceiver timing, transfer bandwidth, cable response or transient evidence.

Evidence inventory, generic operating review, physical audit and energy ledger have family-specific hooks. Generic variant enumeration includes the independent family.

## Source checks actually performed

- 53 changed/new C# files parsed without grammar errors using tree-sitter C#.
- 135 tracked XAML/project/props/targets XML files parsed as well formed.
- Project member/arity heuristic inspected 2234 source files. It reported preexisting namespace/type/tuple/framework heuristic findings (including the existing `AssemblyAnalogJson` params-tuple finding); no findings were reported in the new differential-family files. The full scan is **not clean** and is not a compiler.
- `git diff --check` passed.
- `DifferentialLinkTests.Construction` and `.RetainedTrajectory` authored and registered, **NotRun**. No assertions are reported as passed.

## Explicit limitations / next verification work

Compilation, actual numerical acceptance, Newton conditioning, event timing under refinement, current/energy tolerances, GUI layout/rendering and responsiveness remain unverified. Source grammar/member checks do not establish any of them. The authored long-window self-tests may need numerical tolerances or model-domain tuning after an authorized runtime round.

Absent physics include transistor switching, ESD/protection clamps, backpower/body diodes, reverse-supply support, physical current limiting, irreversible damage, die hotspots, distributed cable propagation/reflections, protocol framing/decoding/arbitration and commercial failsafe/short-circuit guarantees. Receiver gray differential holds state; external bias remains actual passive wiring, not a hidden failsafe rule. Source absorption is mathematical, not proof of hardware sink capability. Endpoint-spacing review is not full lead collision/CAD/creepage qualification. Broader families and commercial candidates remain incomplete/unqualified.
