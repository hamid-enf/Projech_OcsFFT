# Avalanche shunt reference — source-only round handoff

Date: 2026-12-06. Branch: `arena/53376ff1-projech-ocsfft`.

## Scope and baseline

This round adds an independent passive two-terminal avalanche shunt-reference family, not completion or qualification of every remaining laboratory family. Source implementation is present; compilation, actual circuit convergence, rendering and experimental agreement remain unverified.

The current checkout starts at `9f79e86` with 1918 preexisting dirty/untracked entries. The historically reported `9257560` object is absent here. Existing moving-coil and other laboratory sources were therefore captured **before this round's edits** as the working-source baseline, rather than counted again. No reset, branch switch, broad staging, commit or push was performed. Unrelated preexisting changes were preserved.

`SHUNT_REFERENCE_ROUND_MANIFEST.json` records per-file baseline/final SHA-256 and occurrence-multiset addition counts. Total: **3003 useful production C# additions across 57 changed/new sources**. Whitespace-normalized per-file line occurrences are subtracted from the working-source baseline, excluding blanks, comments, preprocessor and brace-only lines. Documentation, manifest and preexisting sources do not contribute. This is a source-volume count, not proof of correctness or commercial completeness.

## Physical laws

- P is cathode, N anode; neither terminal is implicitly grounded.
- Solved internal states are junction voltage and die Kelvin, with explicit initial conditions.
- Finite temperature-dependent internal lead resistor carries `(Vterminal - Vjunction)/Rlead(T)`.
- Reverse overdrive `y=max(Vjunction-Vk(T),0)` gives `Iav=G*y²/(y+s)`; forward voltage has a bounded exponential conductive branch; independent junction leakage remains.
- Reverse depletion `C=C0/sqrt(1+V/phi)`; forward field uses constant C0. Charge and energy are consistent analytic integrals of C and V*C, not frozen differential-capacitance approximations.
- Junction equation is lead current minus conductive current minus deltaQ/dt. External pin capacitor and insulation leakage are separate parallel terminal paths.
- One thermal lump receives lead, junction and insulation physical heat and exports through a finite prescribed-chamber contact. Field BE defects are not turned into physical heat.
- Terminal work, nonlinear field increment/BE defect, sensible increment and chamber export have an explicit residual-work identity. Independent reconstruction, endpoint-store telescoping, cumulative, all-pin/gauge, thermal/entropy and complete primitive-network reviews preserve distinct accounting terms.

## Integration and graphics

Generic construction, state registration, constitutive stamping, common step caps, source/evidence inventory, coefficient/package/environment editing, generic recipes, work ledger and audit are integrated. Nested analog JSON format 14 retains the separate model and independent package; old version/model mismatch rules remain.

Nine finite-ballast experiments cover startup, line step, finite Thevenin load step, starved bias, hot start, chamber pulse, forward/reverse transition, initial stored-charge return and weak thermal contact. The load-step branch is explicitly a finite Thevenin EMF load, not an ideal disconnected resistor.

The independent fixed axial body has a P-side cathode stripe, fixed authoritative graph leads, explanatory substrate/die/bonds and junction stripe. Die tint uses actual Kelvin; junction tint uses a bounded actual-voltage display scale. There is no invented emitted light, mechanical motion or claimed microscopic depletion-width animation. Geometry never calibrates electrical/thermal coefficients.

Designer, actual graph editor and retained-run inspector are exposed in `PhysicalAssemblyWindow`. Reports/CSV include actual traces, energy histories, independent equations, thermal entropy, stores, cumulative work, static/dynamic decomposition, support, topology, evidence, source programs, clock alignment, lead geometry, C-V integrals, frozen local admittance/poles/Jacobian, fixed-state coefficient sensitivity, explicit-threshold quiet windows and weighted metrics. Reports consume retained runs; no report starts a transient solver. Local expression probes are authored functionality and were not executed this round.

## Source inspections only

- 57 changed/new C# sources: tree-sitter grammar clean.
- Member inspection of 2575 C# sources: 58 existing heuristic findings, none reported in ShuntReference sources. This scanner is not a compiler and does not prove type correctness.
- 69 project/XAML XML files parsed.
- Round-specific added-line whitespace inspection: clean.
- Whole-tree `git diff --check` still reports four preexisting whitespace lines in `OcsFFT.Core/Rf/Deembedding.cs`; this unrelated file was not altered this round.
- **Build, test execution, CI, `tools/static_checks.py`, transient runtime and rendering: NotRun**, per standing instruction.

## Limitations

Educational phenomenological avalanche onset is not manufacturer Zener, bandgap or buried-reference calibration. No tunnelling, microscopic avalanche multiplication/delay, diffusion storage, noise, trim, aging, ppm drift, damage, thermal hot spots or commercial pinout qualification is inferred. Model support limits refuse unsupported states; they are not protection clamps or safe operating ratings. Frozen local poles/admittance do not prove the surrounding nonlinear loaded network is stable. Quiet windows and finite differences use explicit assumptions and cannot certify a datasheet settling/regulation specification.
