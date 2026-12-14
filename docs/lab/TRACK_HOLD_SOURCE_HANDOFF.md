# Independent dielectric track/hold and actual loaded ADC frontend

Date: 2026-12-06. Baseline: `7227dd7`. Branch: `arena/53376ff1-projech-ocsfft`.

## Physical implementation

Independent six-pin TrackHoldModel: VDD, VSS, TRACK, IN, H, OUT. H is an actual assembly node, never assigned an ideal sampled voltage. The physical network includes:

- One actual sampling-gate voltage state, charged/discharged through two finite supply/return driver resistances.
- Gate-base C plus gate-to-H and gate-to-IN feedthrough C.
- Bilateral IN-H conductance controlled by actual gate voltage and die temperature, including always-present off leakage.
- Actual H-to-VSS hold C and separate declared pin C.
- A finite H-to-internal-DA resistor and internal DA-to-VSS capacitor, with independent absorption-voltage state and initialization.
- Physical resistor/bias heat, one die sensible-energy state and prescribed ambient exchange.
- A supply-powered H-controlled resistive-divider output buffer. Both rail resistances can conduct and dissipate real cross-rail power. This is explicitly NOT a calibrated op amp, class-AB stage or ideal follower. No output voltage is forced.

TRACK/supply decisions use actual endpoint voltages and previous hysteresis memory. Command -1 is unpowered, 0 hold, 1 track. The newly committed command applies only to the following interval. Gate and dielectric memory are not reset or clamped by a command change. No body diode, ESD/clamp, backpower, noise/offset, spatial thermal or transistor charge-injection calibration is claimed.

## Integration and graphics

Construction dispatch, state registration, interval cap/commit, initial memory, scalar/package editing, graph session preservation, evidence/audit/energy ledger and operating review are integrated. Nested analog format 10 requires the complete new independent law; older nested-format downgrade cannot silently drop it. Model/recipe serializers retain attributed scalar inventories separately from arbitrary actual graph JSON.

Eight finite-source scenarios include acquire/hold, IN step while held, reacquisition, high-Z output load, hot start, supply dip, ambient pulse and independently charged dielectric rebound. Sources, output/load C, H external leakage and supply reservoir are actual graph components.

The independent six-pin solid/cutaway visual exposes explanatory sample gate, hold plates, slow dielectric reservoir and output stage, with actual gate/DA/temperature state coloring. It is not manufacturer geometry or capacitance extraction. Designer/editor/inspector provide complete actual graph editing and retained traces/CSV/OBJ.

## Actual ADC composition

TrackHoldAdcFrontEnd connects actual OUT directly to the existing ADC macro AIN, removes the ADC's independent input and supply sources, and shares the actual supply and return. The converter input leakage and capacitance load the frontend in the SAME solve. Frontend H/gate/DA fields are not replayed nominal waveforms. Aperture review compares actual IN/H/OUT and actual VREF at retained converter apertures. Hypothetical IN/H quantized codes are diagnostic comparisons, not accuracy references.

ADC remains an endpoint conversion/deadline macro. This composition does not implement its internal comparator transistor physics, sampling-switch C, noise, aperture jitter, metastability or calibrated INL/DNL/ENOB. It does not establish that all physical families are complete.

## Accounting and analyses

External VSS eliminates internal gate and DA KCL algebraically. Remaining internal residual work is dt*(vGate*rGate+vDA*rDA). Electrical terminal work minus physical heat, field increment and BE defect equals negative internal residual work. Combined closure additionally includes die thermal residual. Residual work and numerical defect are disclosed and never reassigned to die heat.

Interval reconstruction uses the SAME constitutive evaluator as stamping and is labelled consistency reconstruction. Separate direct-algebra reviews independently reconstruct gate scalar/charge, DA scalar/charge, H pin-current acquisition/droop, output rail currents, capacitor inventory/finite increment and resistor/bias heat. Actual command windows, occupancy, support, topology, package, source/all-pin work, cumulative work and exact shared-time refinement are available.

Separate differential six-port response eliminates gate/DA phasors and includes actual sample-gate and buffer-ratio derivatives at fixed command/temperature. Derivative corners are refused. Loaded phasors, frequency/law sweeps and conditional RC coefficients never enter accepted transient receipts. They are not sampled-data bandwidth, noise or manufacturer precision validation. Mixed frontend/converter network work includes actual external source/load/storage and both dies without double-counting internal heat.

## Source-only evidence

- 3006 conservative useful production C# additions versus `7227dd7`, excluding SelfTest, documentation, comments, blank and brace-only lines and subtracting whitespace-normalized matching old lines in modified files.
- 63 changed/new C# files parsed without grammar errors.
- Member-access heuristic inspected 2414 C# files: 58 total findings, changed-file finding only the existing AssemblyAnalogJson `params` heuristic issue.
- 69 project/XAML XML documents parsed.
- `git diff --check` passed.
- TrackHoldTests.Construction authored and registered **NotRun**.

The final three changes after the source scan corrected copied descriptive strings and renamed a cumulative row's residual-work label to include dielectric work; no equations changed.

No build, test execution, CI, tools/static_checks.py or runtime substitute was run. No solver trajectory, rendered screenshot or new runtime evidence was produced. Source checks do not establish compilation, convergence, numerical conditioning, calibration, rendering or hardware agreement. Commercial part verification and completion of all remaining independent families are not established.
