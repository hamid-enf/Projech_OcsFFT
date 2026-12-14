# Independent sensors / connectors / power / precision amplification

## Source checkpoint, not whole-scope readiness

This round introduces nine stable searchable/selectable educational constructions in a connected standalone workbench. It does NOT introduce manufacturer-qualified part numbers or general-project placement/network stamping. A family now having an operating educational example is not equivalent to all subtypes, all packages, or all requested manufacturer parts being complete.

The new window is accessible both from the Circuit Lab's existing relevant right-dock area and the expanded component inspection browser. The top transport area is unchanged. Existing wire-selection behavior is unchanged.

## Implemented constructions

| Searchable ID | Physical construction | Connected operating model | Important exclusions |
|---|---|---|---|
| `physical.sensor.ntc` | Independent ellipsoidal epoxy/ceramic bead and two explicit leads | Beta-law R(T), actual divider, self heating and environment thermal exchange | No manufacturer R/T table, tolerance class, distributed thermal/radiative model |
| `physical.sensor.platinum-rtd` | Independent ceramic package, representative serpentine film and leads | Positive/negative Celsius Callendar–Van Dusen branches, actual divider, thermal storage and same-law inverse indication | No qualified platinum grade, lead compensation or independently calibrated indication |
| `physical.sensor.photodiode` | Explicit A/K leads, optical aperture through body and glass window, representative die/bonds | Shockley/shunt/photosource law, first-order carrier collection, actual junction capacitor and biased loaded anode | No spectral response curve, avalanche, voltage-dependent C, shot noise or thermal conversion model |
| `physical.sensor.hall-voltage` | Explicit VCC/GND/OUT leads and representative Hall plate | Signed-field ratiometric source, first-order state, finite output R and real output RC/load | No cross-axis response, magnetic hysteresis, calibrated offset/temperature/noise distributions |
| `physical.connector.mated-pair` | Separate fixed and moving housings/contacts; configurable ordered Pn.A/Pn.B pairs | Independent contact/lead R and thermal state per isolated path, prescribed insertion ramp and hysteretic engagement | No force/friction solve, arc, bounce, wear, mutual capacitance or high-speed/certified insulation model |
| `physical.power.linear-regulator` | Independent IN/GND/OUT package, die/bonding and representative thermal spreader | Real output C/load, finite pass R, dropout, constant current limit, thermal storage/shutdown/restart | No reverse pass conduction, ESR/loop stability, foldback/SOA or manufacturer protection guarantee |
| `physical.power.synchronous-buck` | Explicit VIN/GND/VOUT/EN module, representative switch stage, coil, capacitor and traces | Actual switched synchronous L/R/C, cycle-held PWM, sampled PI/conditional antiwindup, signed regeneration and combined construction heating | No averaged duty shortcut; also no deadtime, gate-drive losses, nonlinear core, ESR/ESL, input impedance/filter or cycle current protection |
| `physical.amplifier.instrumentation` | Independent two-input/RG/REF/rail/output pin contract and representative three-stage die blocks | External gain-resistor law, finite loaded inputs/REF, CMRR, bandwidth/slew/output current limits, actual output RC | No three-internal-amplifier saturation diamond, noise or manufacturer calibration |
| `physical.amplifier.high-speed` | Independent two-input/rail/output package and representative two-stage die | Implicit loaded negative-feedback two-pole law, finite gain, CMRR, slew/current limits and real output RC | No package transmission line, propagation delay, RF S-parameters, noise or stability certification |

Package dimensions, materials, physical pin coordinates and evidence are separate from electrical laws. No coefficient is inferred from sharing a package. Body/lead dimensions are SI; straight exposed leads must leave the body outward. NTC anchors must lie on the bead surface. Contact pairs have independently attributed coefficients, not a hidden shared electrical resistance. Connector mating motion is explicitly prescribed, not force-solved.

All default construction and fixture inputs carry UserDefined educational provenance. They are assumptions, NOT extracted manufacturer min/typ/max. No datasheet pages or CAD fidelity are invented. Missing real-part qualification remains missing.

## Files and architecture

Core domain:
- `InstrumentedContract.cs`: bounded exact attributed inventories, family identities and descriptions.
- `ResistiveTemperatureConstruction.cs`: independent NTC/RTD equations, derivatives, inverse law and power-slope uniqueness bounds.
- `OpticalMagneticSensorConstruction.cs`: independent photodiode and Hall laws and states. Photodiode trial-current evaluation is internal numerical bracketing only; accepted operating current is separately bounded.
- `MatedConnectorConstruction.cs`: independent path construction and mating/thermal contracts.
- `LinearRegulatorConstruction.cs`: pass/dropout/current/thermal mode laws.
- `SynchronousBuckConstruction.cs`: explicit L/R/C, PWM/controller and thermal construction.
- `PrecisionAmplifierConstruction.cs`: separate instrumentation versus high-speed coefficient inventories and laws.
- `InstrumentedPackage.cs`: independent physical bodies/materials/terminals, module and moving-half fit validation.

Core analysis:
- `InstrumentedExperiment.cs`: complete validated model/fixture/package/path contract, educational presets, dispatch and retained-experiment refinement.
- `InstrumentedSensorRun.cs`: connected sensor solves.
- `InstrumentedPowerRun.cs`: independent connector paths and linear regulator solves.
- `InstrumentedBuckRun.cs`: actual per-phase synchronous-buck solve with known PWM-boundary splits.
- `InstrumentedAmplifierRun.cs`: simultaneous high-speed negative-feedback/internal-state/output solve and instrumentation loaded fixture.
- `InstrumentedRun.cs`: finite ordered dimensioned histories, CSV, represented statistics and same-experiment half-step comparison.
- `InstrumentedJson.cs`: strict required schema/law marker, duplicate/unmapped/numeric-enum rejection, independent physical and electrical persistence, no saved solve state.
- `InstrumentedInspection.cs`: independently re-evaluated constitutive, interval and energy receipts from retained histories.
- `InstrumentedCharacterization.cs`: declared local linearized sensor/amplifier frequency response, DC thermal uniqueness checks and regulator thermal-mode consistency. PWM buck intentionally has no static DC replacement.

App:
- `InstrumentedAssemblyVisual.cs`: actual dimensioned leads/body surfaces and representative family internals; state-selected moving connector half, thermal color cue and actual switch-state cue. Not manufacturer CAD or calibrated thermography.
- `InstrumentedWorkbenchWindow.cs`: searchable IDs, attributed editable model/fixture tables, complete package/pin/path JSON editor, strict review/apply, cancellable solves, accepted-state selection, reports, CSV and local frequency exports. Sorting the accepted-state grid is disabled so selected row index cannot show another state's geometry.

The table editor and complete JSON editor are explicit alternative editing paths. Applying either path replaces the unapplied alternative rather than silently merging conflicting records. Any edit invalidates old accepted states, assembly and numerical report. Editing a physical dimension never silently retunes an electrical law.

## Numerical and physical interpretation

- Sensor/connector electrothermal roots use conservative analytic power-slope bounds for uniqueness subdivisions; this is NOT local truncation-error control. Supported brackets are refused if an admissible unique root is not available.
- Known source and PWM edges split integration intervals. Contact and thermal threshold transitions are accepted endpoint observations, not continuous event localization.
- A regulator endpoint shutdown/restart applies to the NEXT interval. Interval-state and next-state receipts are retained separately; the history does not retroactively remove power from the interval that heated the junction.
- Buck cycle duty is computed from the previous accepted cycle-end output, then held for that cycle. High and low phases use their independent on resistances; output inductor and capacitor states are solved together. Both switches are bidirectional while on. The fixed ideal input MUST be capable of absorbing regenerated energy. EN is held logically high; gate-drive/EN current is outside this macro model. Inductor current and temperature limits REFUSE, not pretend to protect.
- Signed photodiode conductive electrical work is not automatically heat; illumination is an independent input. Initial reverse-biased capacitor energy is included. No optical thermodynamic efficiency certificate is claimed.
- Hall/amplifier output energy identities refer to their internal controlled sources, not a complete physical supply-current/heat model. Idle-current assumptions are separately displayed, not passed off as a full rail power solve.
- Backward-Euler field/capacitor defects are numerical, never labeled physical dissipation. Small equation/energy residuals do not establish continuous-time accuracy, physical calibration or convergence.
- Frequency sweeps are analytical local linearizations of the declared educational laws, not manufacturer AC data or finite-signal/noise/stability evidence. Capacitor/load/input-loading factors are retained. Clipped Hall operating points are refused. Amplifier local response explicitly does not prove that finite-signal clipping/current limits remain inactive.
- Statistics and comparison integrate/interpolate sampled piecewise-linear representations only. Such interpolation is not another accepted physical state or a convergence certificate.

## Evidence in this environment

At this checkpoint, 19 NEW production C# files measured 2301 nonblank/noncomment/nonbrace lines. Existing launcher edits, tests, documentation and generated artifacts are excluded. Line quantity is not readiness evidence.

Source-only tree-sitter scan: 22 changed/new C# files, zero syntax-error nodes. Changed XAML parses as XML. `git diff --check` clean. The source member-name scanner reported 18 findings: 17 prior baseline findings plus a reviewed parser false positive treating the tuple-params constructor token `params` as a member of `InstrumentedSample`. This was not compiler/runtime validation.

`InstrumentedFamilyTests` is authored and registered in the existing self-test host. It covers strict persistence, missing/nonexact inputs, material law/derivative/inverse checks, signed optical and magnetic behavior, independent contacts, dropout/current/thermal hysteresis, actual two-phase buck/field/capacitor identities, independent amplifier poles, accepted histories, refinement and local response export. It has NOT BEEN EXECUTED. Numerical tolerances and preset behavior remain unverified.

No build, CI, executable tests, `tools/static_checks.py`, or script importing that runner was executed. No WPF runtime/layout validation was performed.

## Remaining full-scope work

These representative constructions mean the previously absent broad families now have educational operating examples, not that the full requested expansion is complete. Still outstanding:

1. General-project catalog placement, wiring and solver stamping for these standalone constructions and earlier standalone families; keep the earlier fully integrated potentiometer distinction intact.
2. Original-manufacturer datasheet/CAD extraction and min/typ/max/conditions/revision/page attribution for actual requested part numbers. No educational value is a substitute for a manufacturer limit.
3. Remaining sensor/module subtypes, power-management topologies and control/protection behaviors, connector variants and qualified high-speed models, amplifier subtypes/rail effects/noise, and advanced magnetic behavior from the original broad scope.
4. Existing capacitor/inductor/diode manufacturer qualification and the broader RLC/material/equipment/graphics/routing acceptance remain open where earlier handoffs say so.
5. Owner-run combined build/runtime/self-test and physical/numerical review. This checkpoint does not assert readiness or request per-change test execution.
