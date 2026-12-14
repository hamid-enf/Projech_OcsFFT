# General IC actual finite-pin hybrid/thermal integration checkpoint

Baseline: `59046b2`. This round adds actual common-network educational IC behavior and physical state visualization, not additional commercial catalog-only entries. It is **not** an all-family completion declaration.

## Execution status

The owner reaffirmed source-only work in the preceding round. No build, executable test, CI, numerical example, manufacturer model execution or `tools/static_checks.py` was run. `GeneralIcHybridTests` is registered but **unexecuted**. Any statements below about accepted values describe the implementation's actual-run data contract, not a trajectory executed in this session.

## Actual supported educational constructions

`GeneralIcModel` has twelve independently selectable function contracts:

- Timer latch with actual TRIG, THRESH, RESET, CTRL and finite DISCH path.
- Open-drain comparator with independent offset, hysteresis, input common-mode support and external pull-up requirement.
- NAND, NOR, AND, OR, XOR and Schmitt inverter functions.
- D flip-flop with complementary finite output paths and sampled active-low SET/RESET priority.
- Eight-bit serial shift bank with separate storage latch, output enable, asynchronous shift clear and serial output.
- Finite bilateral analog switch and four-channel analog multiplexer.

These are **not** NE555/LM393/74HC/CD4000/HC595 commercial profiles or manufacturer package pinouts. A one-gate macro is not a whole multi-gate commercial IC. Commercial candidate data, unknown lifecycle/datasheet fields and existing regulator/buck models remain unchanged.

## Real common-node current and state behavior

- Every macro has actual VDD/VSS, exact independently retained terminal names and independent physical pin geometry. No hidden supply source, output load, timer capacitor, comparator pull-up or logic driver is inserted into an IC.
- Finite source/sink resistor branches connect outputs to actual rails. Their current and dissipative heat depend on the actual loaded output voltage. Open-drain comparator has no source transistor.
- Disabled outputs retain explicit finite leakage. Analog switch/mux branches are bilateral resistors with independent R(T), explicit off leakage and actual signal-node loading. Inputs retain declared leakage and pin capacitance.
- Timer CTRL is an actual loaded divider node. TRIG compares against half actual CTRL and THRESH against actual CTRL. RESET dominates, then threshold reset, then trigger set. Oscillation/timing must emerge from the actual external circuit; no fixed frequency or hidden RC is used.
- Junction temperature is solved from actual branch/idle heat, thermal capacity and prescribed interval-midpoint ambient exchange. Thermal shutdown/restart is accepted endpoint hysteresis. It is not a continuous-time thermal-event localization or damage law.
- Pin capacitor terminal work, stored field increment and backward-Euler defect are independently reconstructed. Numerical defects do not become material heat. Digital/control memory is not an invented electrical energy reservoir.
- Power-off/thermal disable explicitly resets volatile state and cancels pending decisions. Physical input/divider/leakage resistor branches remain, so disabled does not mean certified zero current.
- Initial driven/shift words and temperature are explicit educational assumptions, not manufacturer startup guarantees. Initial field/thermal-reference reservoirs are reported separately. No initial current/work receipt is fabricated.

## Accepted-event timing semantics

`GeneralIcHybrid` uses a dictionary copied from accepted memory by the existing hybrid clock. Failed solver trials never update authoritative memory. A commit refusal prevents publication of that endpoint.

- Digital thresholds use the actual supply. Below VIL the sampled state becomes low; above VIH it becomes high. Inside the gray band, the prior sampled state is retained and an ambiguity witness is recorded. This is explicit uncertainty handling, not analog metastability/noise simulation.
- Output requests carry declared rising/falling inertial delays measured from the **accepted sampled decision**, not an unresolved analog input crossing. A new request may cancel/replace an earlier request.
- A multi-bit word is bundled at the maximum applicable rising/falling delay. No calibrated per-bit skew or break-before-make sequence is fabricated.
- Pending deadlines are inserted into the common event clock. Conductances for the preceding accepted interval use its prior driven word; the committed event affects the next interval. Report fields distinguish these states.
- DFF captures only represented rising CLK edges. Active-low SET/RESET dominate; simultaneous SET/RESET is refused rather than assigned a fabricated valid complementary state.
- Shift register rising SCLK shifts SER toward bit 7. CLEARN clears only shift contents. RCLK transfers shift contents to separate storage. OEN tri-states parallel outputs but not serial output. Coincident represented shift/storage edges are refused because ordering is unresolved.
- Shift driven word bits 0–7 represent parallel storage outputs, bit 8 delayed serial output and bit 9 output-disable control. Initial words are bounded explicit integer assumptions.
- Represented data setup/hold and active clock separation are checked; violations are refused. Data changes during reset still update the last represented data-change timestamp. Reset clears an active hold obligation.
- Sampling interval is capped by retained maximumStep and checked against the existing run budget before solving. This does not prove that hidden pulses, gray-band excursions, clock skew, async recovery/removal or metastable behavior are resolved.

## Physical/operational UI

- New actual starting documents are registered in the common physical workbench for each function. Components are also selectable via stable function variant IDs for actual MAIN placement.
- Starting graphs contain independent supplies, finite input source resistances, actual RC timer network, comparator pull-up, logic loads, shift/storage clocks and analog signal/load branches.
- Digital high source examples use 4.5 V against a loaded nominal 5 V rail, avoiding an unsupported above-supply pin caused by real supply droop. No clamp/ESD protection was invented to mask invalid wiring.
- `GeneralIcVisual` renders retained macro geometry, actual accepted pin potentials and junction temperature. Explanatory die cells display next committed logical memory, not the preceding interval's currents or microscopic transistor activity.
- The selected-pin/history inspector is opened from existing side controls, not an expanded transport dock. It exposes interval current/work, next committed memory, gray-band inputs, scheduled events, threshold decisions, represented setup/hold evidence, dimensional support, physical snapshots, original attribution and CSV.
- Fifteen plots expose actual selected pin voltage/current/displacement, temperature/supply, interval/next register words, gray inputs, heat, field/thermal increments and numerical closure. Plots explicitly hold accepted evidence over represented intervals and do not invent precise crossings.
- Physical geometry/pin-state CSV shares the Core snapshot used by rendering. Geometry is explanatory, not original manufacturer CAD/pin numbering or measured thermography.

## Independent actual evidence and refinement

- `GeneralIcInterval` independently rebuilds each resistor branch, all pin currents, pin-C displacement/field/defect, actual terminal work and junction/ambient work from accepted node/state data. It compares branch heat to accepted stamp observations.
- Common analog energy reconstruction, all-terminal audit, operating review, coefficient evidence and physical family description have explicit general-IC adapters; there is no fallthrough to an unrelated opamp or regulator.
- Whole histories report complete/partial status, actual represented intervals, initial field/thermal reservoirs, signed ambient export, physical internal heat and numerical defects separately.
- Event ledger distinguishes accepted input decisions, scheduled requests, cancellations, driven commits and state changes. It records brackets, not fabricated exact input crossing times.
- Timer/comparator decision review independently reconstructs priority and voltage margins from actual accepted pins. DFF/shift timing review independently reconstructs represented data/clock separations and reset conditions.
- Dimensional support audit derives bounds from retained domain coefficients, with explicit dimensional comparison tolerances, not arbitrary pass percentages or manufacturer ratings.
- Refinement accepts only two already-retained identical documents differing in solver maximum-step override. It pairs shared actual endpoints without interpolation, distinguishes exact discrete-word mismatch from continuous-value disagreement, and reports whether actual intervals were reduced under existing caps/events.

## Strict persistence and editing

- New `AssemblyAnalogFamily.GeneralPurposeIc` retains one independent `GeneralIcModel` with a matching independent package; it does not overwrite any previous family/model.
- Strict nested analog format 4 retains the new model. Formats 1–3 remain supported and absent extension fields remain omitted, so old constructions are not rewritten as a different law. Version downgrade cannot silently discard hybrid behavior.
- General IC JSON requires complete original attributed coefficients, finite optional validity limits and known exact law/function/version; duplicate/unknown/incomplete fields are refused.
- Existing actual coefficient editors preserve full model construction and require new UserDefined attribution for changed assumptions. Atomic full-record edits preserve coupled constraints and package pins.

## Explicitly separate LOCAL response

`GeneralIcFrozenResponse` and frequency samples are separate from MAIN operation:

- Actual interval driven word, powered/thermal state, selected analog channel, timer/comparator decisions and event schedule are frozen.
- VSS is local AC reference; **every** other actual pin needs an explicit open or finite Thevenin termination. There are no hidden ideal supply clamps or implicit output loads.
- Linear response includes actual resistor/output paths, pin C, active analog-channel R(T), Joule derivatives, junction capacity and ambient exchange. Isothermal and electrothermal port Y are both inspectable/exportable.
- A singular local thermal elimination is refused rather than emitting finite fabricated admittance. Local KCL/thermal residuals are reported separately.
- Frequency sweep uses explicitly bounded logarithmic samples at one actual endpoint with the same boundaries. No manufacturer bandwidth, -3 dB crossing, PSRR, logic propagation spectrum, timer oscillation transfer, hidden-event response or stability certificate is inferred.
- Perturbations are infinitesimal peak phasors. Large normalized numbers do not authorize leaving rail/logic/thermal support. DC bias-to-small-signal electrothermal power cannot be certified by a naive AC-only balance.
- Inspector exports recompute current selected fields/endpoint/terminations rather than reusing stale local results. No local control changes MAIN topology, clock data, state or accepted history.

## Known remaining scope

This checkpoint does not complete the requested commercial library:

- No original manufacturer datasheet/CAD/model/lifecycle retrieval or calibration was established. The sandbox network restriction and Unknown candidate status from the prior checkpoint remain.
- No original commercial multi-channel packages, NE556 independent timer pair, full HC/CD/LS electrical profiles or commercial pinouts were fabricated from these macros.
- No ADC/DAC conversion/protocol engine, motor/mechanical load driver, communications transceiver, memory protocol/storage model, shunt/reference or audio amplifier family has been added by this round.
- No newly requested boost/buck-boost/inverting/charge-pump/PWM/offline power controller behavior has been implemented by registering these general ICs. Existing educational buck and signed linear macros are unchanged.
- ESD/back-power/clamp diodes, charge injection/crosstalk, transistor-level propagation, continuous-time metastability, noise, async recovery/removal and manufacturer thermal/fault/damage behavior remain unmodeled.
- Owner-run build/binding/WPF/serialization/numerical/refinement/manufacturer validation and real regression acceptance remain necessary. Source parsing and energy identities are not execution or hardware fidelity proof.

## Source-only inspection and production count

Final source-only results and counts are appended at commit checkpoint. Tests/docs/blanks/comments and all previous rounds are excluded from new useful production additions.

Checkpoint source inspection: 40 changed/new C# files parsed with tree-sitter with zero grammar errors; 59 App XAML files parsed as XML; `git diff --check` clean. The source-only member heuristic scanned 51 selected files and reported 11 known namespace/`params`/tuple-return-parser findings; it is not a compiler/binding check and does not establish missing-member absence. New production additions against `59046b2`: **2004** noncomment identifier-bearing lines (2474 nonblank/noncomment additions including brace-only lines). Excludes SelfTest, documentation and all prior checkpoint code. No executable validation was performed.

## Next round

The following checkpoint is documented in `PERIPHERAL_IC_PHYSICS_HANDOFF.md`: five additional educational peripheral functions with actual finite electrical paths and accepted protocol/conversion/controller state, independent audits and physical-state graphics. The earlier twelve functions retain their existing exact coefficient inventories. Original commercial evidence and owner-run validation are still pending.


## Subsequent external power-stage source checkpoint

See [SWITCHED_POWER_STAGE_SOURCE_HANDOFF.md](SWITCHED_POWER_STAGE_SOURCE_HANDOFF.md) for the additive round based on `591dacd`: independently wired switched reservoirs/transfer laws, editable feedback experiment, physical terminal/node overlay and source/field/thermal reports. All executable tests remain NotRun; no commercial candidate evidence was promoted and this does not complete the phase.


## Subsequent external functional circuit checkpoint

See [FUNCTIONAL_CIRCUITS_SOURCE_HANDOFF.md](FUNCTIONAL_CIRCUITS_SOURCE_HANDOFF.md) for the additive round based on `98014e0`: ten actual externally wired educational timer/comparator/logic/mux/conversion/audio/reference constructions, independent lead/source/graph editing and retained-run signal/thermal/bus receipts. Executable tests remain NotRun; no commercial PN evidence was promoted and the phase remains incomplete.
