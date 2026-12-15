# Finite-carrier photovoltaic / photodiode source handoff

Date: 2026-12-06. Branch: `arena/53376ff1-projech-ocsfft`.

## Delivery boundary

This round implements an independent monochromatic illuminated-junction family with electrical loading, excess-pair dynamics, depletion field storage and die heat. It does **not** complete or qualify every remaining laboratory family. Source implementation is present; compilation, actual transient convergence, rendering and experimental accuracy remain unverified.

No build, test execution, CI, `tools/static_checks.py`, transient solver, render preview or runtime substitute was run. The authored reviews are application functionality; they were inspected as source, not executed as validation.

## Round count and preservation

A working-source snapshot was captured before any photovoltaic changes. It already included all prior shunt-reference, moving-coil and other existing changes. The current checkout's historical commit mismatch therefore does not cause those sources to be counted again. No reset, branch switch, broad staging, commit or push was performed.

`PHOTOVOLTAIC_ROUND_MANIFEST.json` records baseline/final SHA-256 and useful-addition counts for each changed/new source. The conservative count is **3000 useful production C# additions in 55 changed/new C# files**, using per-file normalized-whitespace occurrence-multiset subtraction, excluding blank, comment, preprocessor and brace-only lines. Documentation and this manifest do not contribute. Structural reuse of strict interchange, geometry and editor patterns was adapted to the separate family contract; source volume is not proof of correctness or completeness.

## State, polarity and optical boundary

- Electrical P is cathode and N is anode. Positive P-to-N voltage is reverse bias. Photovoltaic operation can produce negative electrical input power under negative P-to-N voltage and positive collected current. Neither terminal is implicitly grounded.
- Three internal unknowns: junction voltage, nonnegative excess-pair reservoir charge, and die Kelvin. Initial values are explicit inventory, not a hidden DC solve or invented charging/illumination prehistory.
- `AssemblyComponent.Drive` on this family is prescribed monochromatic **incident irradiance in W/m2**, not electrical EMF. Explicit primitive VoltageDriver components remain the only bias/load EMF sources. `Environment` is prescribed chamber Kelvin.
- Independent active area, window transmission and absorptivity partition incident optical work into reflection, transmission and absorbed input. Optical area is not derived from rendered die dimensions.
- Excess charge obeys `deltaQcarrier = dt*(Igeneration - Icollection - Irecombination)`, where generation is absorbed watts times quantum yield divided by photon energy in eV, collection is Q/tauCollection, and recombination has linear plus nonnegative quadratic terms. This is an explicit phenomenological extraction law, not voltage-dependent drift-diffusion or detailed balance.
- Stored carrier energy is gapEv times excess coulombs. Photon energy is constrained above the gap; supported forward junction voltage magnitude stays below gapEv to keep collection thermalization nonnegative.

## Electrical and thermal laws

The independently supported dark branch contains rounded avalanche onset, forward exponential and junction leakage. A finite temperature-dependent lead resistance connects actual terminal voltage to actual internal junction voltage. Internal current includes dark plus collected current plus nonlinear depletion charge change. External pin capacitance and insulation leakage remain separate.

Reverse depletion capacitance has consistent analytic charge and energy integrals; forward field uses constant zero-bias capacitance. Field energy is not approximated as 0.5*C(V)*V^2. The field BE defect remains numerical, not heat.

Six physical die heat channels are retained: lead loss, dark junction dissipation, insulation leakage, absorbed-photon generation thermalization, collected-pair thermalization `(gapEv + Vjunction)*Icollection`, and nonradiative recombination. Radiative recombination exports gap energy optically. A single sensible thermal lump exports through a finite chamber conductance. No hot-spot or package-gradient model is implied.

Combined work closure is:

`electrical input + absorbed optical - radiative export - field increment - field BE defect - carrier increment - sensible increment - chamber export`.

Its residual identity is `dt*Vjunction*junctionResidual - gapEv*carrierResidual - thermalResidual`. Generic stage accounting gained distinct optical input, optical export and carrier-store terms; optical energy is not relabeled as source EMF work or electrostatic storage.

## Recipes and UI

Ten educational experiments: light startup, light pulse, dark recovery, unbiased photovoltaic load, reverse-biased detector, bias step, finite Thevenin load step, hot start, chamber pulse and initial stored-carrier release. Unbiased generation recipes omit the electrical bias source altogether. The load-step fixture is explicitly a finite Thevenin EMF branch, not an ideal disconnected resistor.

Generic construction, state registration, stamping, common step caps, evidence, coefficient/package/environment edits, recipes, operating review, work ledger and audit are integrated. Nested analog JSON format 15 retains the complete independent model/package. Existing older version/model mismatch checks are preserved.

`PhysicalAssemblyWindow` exposes designer, actual component editor and retained-run inspector. The component editor can replace illumination with an attributed constant or ordered two-edge pulse while retaining wiring and independent package. Recipe assumptions remain distinct from an arbitrarily edited actual graph.

The physical view has a fixed windowed planar body, P marking, authoritative fixed leads, explanatory substrate/junction layers, collector fingers and contacts. Die tint uses actual retained temperature and carrier fraction; window tint uses actual endpoint irradiance. Layers do not animate invented depletion width or microscopic particles. Display layers/fingers do not calibrate active area, charge, optical transmission, resistance or heat paths. A display endpoint can differ from the interval midpoint source at an event without inventing an optical history.

## Authored retained reviews and exports

- Shared-evaluator interval receipts and full history.
- Independent optical/electrical/carrier/thermal equation reconstruction.
- Independent positive quadratic BE carrier root and integrated population balance.
- Component and complete primitive-network energy accounting with optical partition.
- Six-channel die heat partition, cumulative optical/electrical work and endpoint store/charge/carrier telescoping.
- Actual traces and support margins, graph topology, all-pin/gauge power, evidence, source programs and hybrid clock edge alignment.
- Independent swept-lead clearance and C-V charge/energy integral probes.
- Frozen-temperature electrical admittance and incident-light transfer including separate carrier and junction poles.
- Analytic versus centered local derivatives with explicit interior support.
- Declared steady-carrier I-V/P-V probes and monochromatic secant/differential responsivity.
- Retained-only shared-time refinement comparison; no new run is launched.
- Dark carrier recovery versus one-interval continuous local solution, not a rerun reference trajectory.
- Incident-light midpoint versus exact declared piecewise-program quadrature.
- Finite-window optical accounting ratios and photon-number-equivalent dose, with undefined zero-denominator ratios left empty and initial-store caveats explicit.

## Source inspection outcome

- 55 changed/new C# sources: tree-sitter grammar clean.
- Member source inspection across 2614 C# sources: 58 existing heuristic findings; none reported in Photovoltaic sources. This is not a compiler and does not prove type correctness.
- 69 project/XAML XML files parsed.
- Round-specific added-line whitespace inspection: clean.
- Build/tests/CI/solver/render/runtime: **NotRun**.

## Remaining limitations and next work

The family is a bounded educational collection model. No broadband spectrum integration, calibrated spectral response, microscopic transport, carrier trapping, detailed-balance solar limit, diffusion capacitance, avalanche multiplication, shot noise, device damage, manufacturer commercial pinout or precision specification is established. Fixed-lifetime collection may be unsupported near open-circuit forward voltages; support refusal is intentional rather than hidden clipping. A sampled steady probe maximum is not a continuous maximum-power tracker or fill-factor certificate. Frozen-temperature poles omit thermal and surrounding-network feedback.

Other unimplemented or unqualified families/profiles remain. Before any runtime acceptance, user permission is required to lift the standing no-build/no-test/no-runtime restriction. Preserve all preexisting checkout changes and use a new working-source baseline for subsequent round counts.
