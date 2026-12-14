# Retained passive constitutive integration — source-only handoff

## Scope and status

This round starts after 91ecb87. It adds independent retained nonlinear charge/flux, resistor thermal feedback and scalar junction conduction into the existing shared editable physical assembly. It does **not** complete the requested manufacturer-qualified component/family expansion. No build, CI, executable self-test or tools/static_checks.py was run, by owner instruction. Source parsing/member heuristics are not compilation or behavioral validation.

## Operational paths implemented in source

- Exact attributed scalar records retain original units, min/selected/max, source, page, revision and uncertainty. Frequency-qualified scalars and nominal substitutions are refused on the unrestricted transient path. Estimated/extracted evidence without its original positive uncertainty is refused.
- Nonlinear capacitor/inductor laws retain original knee, residual and accepted-state bounds. Shared Newton stamps evaluate charge/flux differences, accepted field energy and backward-Euler work defects. Inductor current and primary-resistor temperature occupy independent unknowns.
- Primary-resistor temperature solves heat capacity, Joule input, ambient exchange and original TCR resistance together with electrical nodes. Accepted receipts retain interval work and original domain headroom. No damage/aging behavior is inferred.
- Legacy independent two-terminal junction adapters map explicit named anode/cathode identities. They retain original Is, n, Rs and complete conduction extensions; unsupported depletion, diffusion, optical, PIN and RGB state is refused rather than removed. Original scalar model continuation is disclosed.
- Nested infrastructure format 2 retains typed laws; format 1 cannot assert the new laws. Initial-state inspection checks interface/main potentials, unreferenced private islands, storage bounds and unsupported ignored boundary schedules.
- Workbench passive editing stages attributed coefficient edits, requires explicit adoption and invalidates matching run state. The passive inspector presents actual accepted branch/thermal histories, material curves and input evidence. Junction inspection exposes original coefficients, accepted power split and terminal I/V/conductance.
- Accepted scene and board preview use retained package/material visuals. Cutaways are illustrative, not manufacturer CAD. Axial/disc orientation and film/oxide/layered/wound/double-layer/core representations use independent retained dimensions; package appearance never supplies electrical coefficients.
- A separate complex nodal solver computes the selected isolated two-terminal frozen accepted-bias tangent. It includes differential C/L, junction conductance and optional local thermal feedback, reconstructs KCL and port/branch mean power, and refuses unsupported/singular topology. It does not replace the full-main solver, establish equilibrium/stability or imply manufacturer impedance qualification.
- The bounded logarithmic tangent sweep runs on a cancellable worker, keeps one immutable accepted bias and discards stale results. Text/CSV disclose numerical junction continuation and nonpositive local thermal damping. A partial failed/cancelled sweep is not exported as complete.

## Tests written, not executed

PhysicalConstitutiveTests is registered in SelfTestHost. Its proposed contracts cover exact evidence/frequency refusal, nonlinear retained serialization and energy receipts, initial-domain refusal, electrothermal feedback/work balance and independent junction serialization/curves. These are unexecuted test definitions, not passing results.

## Review debt / explicit limitations

- Full build and integrated owner-run tests are still required, including WPF transforms, JSON roundtrips and nonlinear convergence across supported domains. Source-only member heuristics cannot verify overload resolution or framework APIs.
- Initialization is deliberately strict: duplicate interface initial values must equal authoritative main nodes, no private unreferenced electrical island, global ignored electrical drive refused, retained thermal/junction environments constant. Existing bench fixtures and imported projects need compatibility testing.
- Local tangent frequency is bounded numerically to 1 GHz, not physically qualified to 1 GHz. The result is a derivative of the retained equations, not measured bandwidth or calibrated manufacturer behavior.
- No manufacturer datasheet was newly verified. No CAD qualification was performed. Generic material coefficients remain generic/user-defined and must not be represented as manufacturer calibration.
- Original C/L/diode PN qualification and remaining switch/BJT/MOSFET/IGBT/transformer/amplifier/potentiometer/lamp/thyristor/relay/protection/opto/sensor/power-management/connector integration remain open wherever not already operational in prior rounds. Catalog availability is not completion.
