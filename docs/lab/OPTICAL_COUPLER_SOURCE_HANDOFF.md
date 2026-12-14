# Independent optical-coupler / two-die energy source handoff

Date: 2026-12-06. Round baseline: `4925d41`. Branch: `arena/53376ff1-projech-ocsfft`.

## Delivery boundary

This round adds an independent **educational LED / optical reservoir / bilateral photoconductor** family, including fixed four-pin graphics and actual shared-circuit integration. It does **not** finish all device families or qualify commercial parts. It is deliberately not a phototransistor, a constant-CTR macro or a certified isolator.

No build, executable self-test, CI, solver example, GUI render or performance run was performed. Source-only checks do not establish compilation, numerical convergence, layout correctness or physical validation. Both new registered self-tests remain **NotRun**.

**3025 useful new production C# lines versus 4925d41**, counted by whitespace-normalized line-multiset comparison excluding tests, documentation, comment/preprocessor lines, blank lines and brace-only lines; matched old normalized lines are not counted. This source inventory does not measure model fidelity or runtime quality.

## Actual constitutive construction

`OpticalCouplerModel` retains its own law identity and exact attributed coefficient inventory. Four electrical pins are A/K (LED) and C/E (bilateral photoconductor). K and E are independent actual nodes, never automatically joined.

- The LED has an algebraic conduction unknown, actual internal series resistance, temperature-dependent exponential junction, junction shunt leakage and a separate terminal capacitance. Initial current is a guess, not a magnetic state or power receipt.
- A bounded fraction of positive forward semiconductor work emits into a **joule-valued optical state**. Reverse leakage emits no light. Exponential continuation aids numerical trials only; normalized accepted junction voltage above 40 is refused.
- Optical inventory drains with a declared residence coefficient. Drain splits into absorbed detector power and escaped optical export. Initial optical inventory is explicit and can discharge with the LED off; it is not invented source work.
- Absorbed power controls a bounded smooth added C/E photoconductance. Actual detector output energy comes from its external electrical circuit. Absorbed optical energy additionally becomes detector heat, and is not double-counted as output-generated energy.
- LED and detector have independent heat capacities, temperatures, ambient paths and a bidirectional interdie heat path. No shutdown or damage law is invented.
- Four explicit A/K-to-C/E barrier resistances and capacitances carry real leakage/displacement charge and work. Barrier resistor heat is split equally between the two dies. Consequently, this is **not ideal galvanic isolation**, even if the external returns are otherwise separated.

The enclosure identity is:

`all-four-pin work = electrical field increment + electrical BE defect + optical inventory increment + both die sensible-energy increments + signed ambient export + escaped optical energy`, up to actual residuals.

Emitted light, absorbed light and interdie heat are internal transfers and must not be subtracted twice.

## Circuits, cascades and graphics

Ten explicit experiments: ForwardStep, LedPulse, DarkDetector, PrechargedLight, ReverseLed, ReverseOutput, BarrierStep, HotLed, AmbientPulse, HeavyOutputLoad. Input source/limiting resistor, detector bias/pullup/shunt load, reservoirs, output load capacitance and finite common-mode source are actual independent graph components. Default external finite return source is a conductive path, not an ideal isolation assumption.

An actual two-stage cascade directly loads the first collector through a finite second-LED resistor. The second independent LED-source EMF is absent. The first detector supply therefore participates in real second-LED power delivery; no digital state is copied. Initial shared first-collector / second-input field assumptions must agree exactly. Both complete stage designs are retained in strict cascade JSON; the actual edited graph remains authoritative after arbitrary edits.

The physical recipe chooser exposes all ten experiments and the cascade. The designer supports independent model/external-circuit grids, full recipe versus actual-graph JSON, actual graph editing and undo/redo. The selected-device editor supports atomic full coefficient edits, independent fixed body/lead geometry, ambient edits, complete model or model+package interchange and construction preview. The cascade designer separately retains recipe and actual graph.

`OpticalCouplerVisual` shows a fixed opaque four-pin package, separate explanatory LED/detector dies, a barrier, fixed bonds, temperature colors and an optical-inventory display mapping. This is not manufacturer CAD, literal photon motion, calibrated field/radiance, insulation clearance or a commercial numbered pinout. Internal explanatory dimensions do not calibrate optical residence or barrier electrical coefficients.

Nested analog format **eight** is required iff the optical model is present; downgrading cannot silently drop it. Model/design/cascade JSON uses bounded strict complete attributed inventories and rejects duplicate/unknown/incomplete data. Other family versions are unchanged.

## Retained analysis and UI

- Independent interval reconstruction: junction law, four-pin conduction/displacement, all barrier paths, emitted/absorbed/escaped power, electrical/optical/two-die thermal work and observation residuals.
- Device history and full primitive/optical network source/field/thermal balance; actual finite source absorption remains signed.
- Initial field/optical/reference-relative thermal inventory, without time-zero current receipts.
- Optical recurrence audit plus a separately labelled held-actual-emission exponential witness. The witness is not a re-solved or refined coupled trajectory.
- LED series/shunt/semiconductor heat and detector dark/photo-conductance work partitions; no invented CTR or output optical-power gain.
- Barrier charge/work audit and separate-side versus common-gauge four-pin work. A/K and C/E each need not have zero current sum when barrier current crosses between sides.
- Two-die sensible-energy/entropy identities, ambient/interdie conduction production and separately labelled thermal BE remainder. No radiation entropy or spectral statistics are assigned.
- Actual declared support margins, fixed endpoint/radius package inventory, external terminal/return-path topology review and shared source-edge/time-grid review.
- Actual trace plotting/CSV, signed threshold-arrival brackets without interpolation, snapshots and retained-only exact-shared-time refinement comparison.
- **Separate** fixed-temperature local electrical/optical matrix: series-reduced LED slope, explicit optical residence pole, photo-controlled output derivative and all barrier R/C. The model can be nonreciprocal and incremental power can come from detector bias; it is not falsely treated as a passive reciprocal network.
- Separate explicit four-port peak-phasor editor, frequency sweep, fixed-temperature LED law samples and dimensioned analytic/finite-difference derivative witnesses. These calculations are not transient evidence, settled gain, FFT, stability, CTR or manufacturer bandwidth.

Generic evidence inventory, physical audit, operating review, energy ledger, family construction/recipe/variant enumeration, state registration, common time cap, geometry labels, graph ambient and pin-geometry editing have optical-specific integration.

## Checks actually performed

- Tree-sitter C# parsed all **55 changed/new C# files** without grammar errors.
- **135** tracked XAML/project/props/targets files parsed as well-formed XML.
- Member/arity heuristic inspected **2271** source files and reported **58 existing findings**. The only finding in a changed file was the preexisting tuple/`params` heuristic finding in `AssemblyAnalogJson` (now line 90). No findings were reported for new optical files. The full scan is not clean and is not compilation.
- `git diff --check` passed.
- `OpticalCouplerTests.Construction` and `.RetainedTrajectory` authored and registered, **NotRun**. No assertions are reported as passed.

## Remaining verification and absent physics

Compilation, actual Newton acceptance/conditioning, event-grid behavior, energy tolerances, GUI rendering/responsiveness and refined trajectories remain unverified. Source-only inspection cannot establish them. The new authored numerical assertions may require owner-authorized investigation/tolerance tuning rather than assuming they pass.

Absent physics include phototransistor saturation/charge storage, calibrated CTR, spectral response, photon statistics/noise, quantum efficiency, distributed optical propagation, LED reverse avalanche, ESD/clamps, physical current limiting, irreversible damage/aging, die hotspots, package thermal-impedance fitting and certified dielectric withstand/creepage/CMTI. Declared bounds are refusal limits, not protection or commercial ratings. A shortest external primitive return path is graph connectivity, not a safety certificate; unclassified nonprimitive paths are explicitly reported unknown.

The wider family/commercial-candidate programme remains incomplete. No manufacturer-verified executable profile was established by this round.
