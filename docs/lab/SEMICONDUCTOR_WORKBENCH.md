# Three-terminal semiconductor workbench

## Status and entry point

Open **BJT / MOSFET / IGBT connected workbench** in the existing Circuit Lab right dock. This adds a bounded, isolated connected nonlinear circuit workbench. It does not register these models in the main project placement/primary transient engine or make the expanded component extraction catalog executable. No manufacturer ordering code or manufacturer-qualified model is added.

The existing `DenseLu` implementation is reused. Multi-terminal current/charge stamping and the bounded Newton/transient driver live in `Lab/Semiconductors`; they do not change the existing diode or two-terminal primitive solver. This explicit separation is a current integration limitation, not full-project multi-terminal support.

## Constitutive laws

All terminal currents are positive entering the device. All terminal charges sum to zero, and the analytic derivatives of both inventories are checked for terminal conservation. Local forward-mode differentials provide the Jacobian; production Newton does not use finite differences. Finite-difference derivative fixtures are authored separately and unexecuted.

### Bipolar

NPN and PNP use polarity-normalized Ebers-Moll transport. The stored saturation scale is transport Is, with Ies=Is/alphaF and Ics=Is/alphaR, preserving reciprocal transport alphaF*Ies=alphaR*Ics. Ic=alphaF*IF-IR and Ie=-IF+alphaR*IR in normalized polarity. Ib closes terminal KCL. Explicit base-emitter/base-collector leakage, constant depletion capacitances and positive-injection diffusion charge are included.

No hFE table value is automatically promoted to intrinsic Is, alpha, transit time or nonlinear parameter extraction. The previously extracted onsemi 2N3904BU record remains separate and inspection-only. No Early effect, avalanche, high-injection law, distributed base resistance or self-heating is claimed.

### MOSFET

N/P enhancement-mode devices use source/drain-reversible square-law channel conduction with explicit beta, threshold and channel-length modulation. The body diode remains tied to the declared source/body terminal; source/drain channel reversal does not move that physical diode. Constant Cgs/Cgd/Cds and explicit gate/body leakage provide a charge-conserving dynamic approximation.

This does not model subthreshold transport, nonlinear charge partition, voltage-dependent Coss, avalanche, velocity saturation, body-effect threshold shift or thermal feedback. Gate charge and Miller behavior here are consequences of the declared constant capacitances and the connected circuit, not manufacturer gate-charge curve fitting.

### IGBT

The N-channel IGBT macro is a distinct constitutive law, not a MOSFET alias. Gate overdrive requests carrier injection. A normalized stored-carrier state relaxes toward its injection target with an explicit lifetime. A separate forward knee and bounded output factor convert that state to collector conduction. With injection removed, the accepted state decays rather than instantly disappearing, providing a macro tail current when forward collector voltage is available.

The state equation is solved in the same Newton system and retains only accepted history. Its current-scale/lifetime charge proxy is not an electrostatic capacitor or a thermodynamic stored-energy law. It is not a calibrated semiconductor carrier-distribution model. Reverse leakage is explicit; an antiparallel diode exists only when explicitly enabled as a co-pack option. No intrinsic IGBT body diode, P-channel IGBT, latch-up or breakdown model is fabricated.

## Numerical acceptance

- DC equilibrium initializes terminal charge and the IGBT state. No zero-energy startup is silently substituted.
- Backward Euler stamps terminal flow as conduction plus `(Qnew-Qold)/h`; passive branches have explicit R in parallel with optional C.
- A single coupled Jacobian includes unknown terminal voltages and normalized carrier state. Known waveform nodes provide explicit ideal external drives; their outgoing currents and delivered terminal powers are reconstructed at acceptance.
- Newton requires a factorizable Jacobian, a bounded current/carrier residual, and a small final voltage/state correction. Small absolute KCL alone cannot accept a wrong high-impedance voltage or bypass a singular operating point.
- Trial steps are voltage-limited and residual-decreasing with bounded backtracking. Failed transient trials may halve the step; this is a convergence retry, **not local-truncation-error control**. Exact finite-ramp waveform corners are honored. No hidden gmin or repaired LU pivots are inserted.
- Exponential numerical continuation is allowed in Newton trials but refused in accepted device evidence. Accepted terminal spans, conduction currents and total charge-inclusive terminal currents must remain inside the declared model validity. These bounds are not manufacturer ratings.
- Node/device/history, retry and dense-workload budgets are bounded. Cancellation does not publish partial histories as completed results.

## Evidence and comparisons

The workbench provides full-resolution terminal/node CSV, residual/power CSV, accepted-time readout and accepted trace rendering. Display paths may decimate vertices; CSV retains every accepted sample. Cursor selection chooses an actual sample at or before the requested time, not an interpolated invented nonlinear state.

Source delivered power closes to passive plus device terminal power within the KCL residual budget. Integrated endpoint-rule terminal-work sums are explicitly discrete bookkeeping, not continuous-time energy convergence, heat, switching-loss qualification or a per-device thermodynamic energy decomposition. Passive terminal work includes reactive exchange.

A 41-point connected loaded DC transfer sweep uses independent equilibria at fixed explicit load/control/return resistors. Previous equilibria are Newton guesses only. Intrinsic derivative columns hold other voltages and auxiliary state fixed, so IGBT values are not relaxed carrier transconductance or loaded voltage gain. Optional half-step comparison uses the exact same retained circuit and model objects; endpoint and separately sampled extrema differences are reported without automatic convergence certification.

The local differential inspector reports analytic dI/dV and dQ/dV matrices, gauge-invariance residuals and charge nonreciprocity. It does not convert a charge Jacobian into a datasheet capacitance table or claim an energy function.

## Independent physical graphics and portability

Three explicitly educational external body styles are available: rounded through-hole, power-tab and surface-mount. Dimensions, three pin anchors/endpoints and terminal permutation are independent of electrical coefficients. Power-tab binding is explicit, either isolated or assigned to a terminal. Rendering material categories do not provide thermal/dielectric properties, and tab geometry does not imply a heatsink. Colored pin tips identify terminal mapping, not electron velocity or temperature.

There is no manufacturer package-outline, standardized package-name or pinout claim. No moving mechanism exists in these semiconductor bodies, and no decorative die animation is passed off as physical evidence. Imported explicit geometry is not rescaled when electrical coefficients change.

Version-1 experiment JSON preserves the model coefficients/provenance/value-validity bounds, package/pins and complete fixture/numerical settings. Missing required fields, unknown fields, duplicate fields, unknown enum spellings and unbounded arrays are refused. Imports are local workbench data, never project mutations. Existing atomic file writing is reused for exports.

## Outstanding scope and validation

This is not completion of all requested families. Amplifiers, transformers, thyristors/AC switches, relays, potentiometers, lamps, optocouplers, protection, sensors, modules and connectors still require their requested executable physics/graphics/placement and manufacturer evidence where absent. Existing switch workbench limitations remain documented separately.

Per owner instruction, no build, executable test, CI or `tools/static_checks.py` was run. `DeviceWorkbenchTests` is authored/registered for the owner's combined run but unexecuted. Source syntax/member inspection, XML parsing and diff checks are not compiler, WPF, waveform or numerical-runtime evidence.
