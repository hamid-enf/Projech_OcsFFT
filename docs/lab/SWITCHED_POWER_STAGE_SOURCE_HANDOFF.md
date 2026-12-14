# Independent switched power stages — source-only checkpoint

Date: 2026-12-06. Round baseline: `591dacd`. This checkpoint does not complete the power/general-IC phase or qualify a commercial PN.

## Delivered source

- Two educational finite-terminal laws: EN-delayed bilateral floating switch and piecewise dissipative rectifier. Signed power-terminal support is separate from control-pin support. They participate in the shared graph's pin capacitance, current receipts, junction state and heat accounting. No target output is imposed.
- Independent external buck, boost, inverting buck-boost, four-switch buck-boost, charge-pump inverter, charge-pump doubler and common-return coupled-winding flyback constructions. Inductors, capacitors, resistive loads, finite sources and clamp parts are actual independently wired components.
- Additional boost experiment uses external resistor feedback, finite reference, external staircase ramp, current-sense shunt, controller, load step and reset. The controller's GATE terminal drives the separate switch's EN terminal through actual graph wiring.
- Design/control coefficients are editable and attributed; strict complete JSON refuses duplicate, unknown or missing fields. Graph construction retains source provenance for mapped transfer/control coefficients rather than rewriting user assumptions as manufacturer evidence.
- Designer and inspector integrate with the physical assembly/workbench. Terminal graphics and retained-position node/pin overlay expose actual connectivity, selected voltage and terminal power. Physical package construction is independent of electrical law. Neither node fanout nor these educational package pictures are manufacturer PCB routing/CAD.
- Reports/export cover source and terminal work, external fields and signed thermal-reference offsets, BE method defects, startup brackets, cycle windows, finite switch exposure, reservoir charge/flux linkage, source absorption, actual timeline boundary receipts, independently reconstructed feedback/shunt/fault decisions, selected pair commutation, placement, construction inventory and support envelopes.
- Local derivative probes independently compare analytic voltage/temperature current/heat derivatives. A separate whole frozen-stage complex solve and sweep retain actual finite sources, C/L, winding coupling and junction response. No PWM-averaged or closed-loop stability claim follows from a frozen endpoint.

## Source review corrections

Reviewed transformer `winding-N` state names, internal `AssemblyAnalogStamp.Inductance`, junction state identity, source edge time and retained source observation APIs. Local rectifier heat slope uses I + V*dI/dV; prior linear resistor paths retain 2*G*V. Pin-current support now includes supply/return pins and never fabricates initialization currents. Existing peripheral network tests exclude the new transfer functions because the latter have their own dedicated network receipt cases; coefficient/graph interchange inventory still includes them.

## Validation status — NOT runtime proof

No build, executable test, CI, numerical solve, manufacturer-model execution or `tools/static_checks.py` was run. All new and existing executable regression expectations are **NotRun**. The authored `SwitchedPowerStageTests` is registered in `SelfTestHost`; it covers full design/graph persistence, signed rectifier law, delayed/supply-off switch state, actual feedback wiring, and owner-run network conservation/support/frozen-response checks. These are expectations to be evaluated by the owner, not measured results. Numerical tolerances and default construction support have not been confirmed by execution.

Source-only checks performed:

- 48 changed/new C# files parsed with tree-sitter: no grammar errors.
- 69 project/XAML XML documents parsed: well formed.
- Member-name/arity heuristic over 1,406 source files: two findings in changed files, both parser limitations inspected in source (local function `Following`, tuple-return drawing method parsed as `private`). This is not a C# compiler or framework/API validation.
- `git diff --check`: clean before final staging.
- Conservative added production-line tally versus `591dacd`: **3,058**. Excludes SelfTest, documents, blanks, comments, directives and brace-only lines; additions only, not a claim that every line is independently validated. Previous rounds are not counted.

## Remaining limits and next work

The 124 commercial candidates remain Unknown/unqualified. No original manufacturer datasheet revision/page/table, lifecycle, pinout/CAD or executable vendor-model adapter was verified in this round. Educational coefficients are not commercial specifications. The existing nine evidence/library exports are retained without promoting any evidence status.

The flyback has a common return: it is not galvanically isolated or HV/offline safety qualified. There is no creepage/clearance, saturation/fringing/core-loss calibration, insulation breakdown, surge/EMI or damage certification. The staircase ramp and sampled latch are not an exact continuous PWM controller, cycle-by-cycle current limiter or compensated-loop stability model. Source overlap and accepted switch-pair overlap are separate observations; neither certifies shoot-through safety.

Crossings remain accepted-sample brackets. Initial node potentials/currents/temperature are explicit assumptions, not a DC operating-point solve. Signed thermal offset is not absolute available energy. Power tint is not temperature. Work ratios are not steady-state efficiency. Placement checks do not certify manufacturing clearance. Whole-stage local solve refuses unsupported/singular networks and has a 32-unknown bound rather than silently grounding or reducing the circuit.

Next authorized runtime work must be the owner's combined build/regression and examination of default support/energy/negative-output expectations. Until then no runtime success, manufacturer accuracy, all-family completion or replacement of a validated model is claimed.


## Subsequent external functional circuit checkpoint

See [FUNCTIONAL_CIRCUITS_SOURCE_HANDOFF.md](FUNCTIONAL_CIRCUITS_SOURCE_HANDOFF.md) for the additive round based on `98014e0`: ten actual externally wired educational timer/comparator/logic/mux/conversion/audio/reference constructions, independent lead/source/graph editing and retained-run signal/thermal/bus receipts. Executable tests remain NotRun; no commercial PN evidence was promoted and the phase remains incomplete.
