# General IC physical equivalent-circuit workbench

Date: 2026-12-06. Baseline: `4dcdec7`. Active branch: `arena/53376ff1-projech-ocsfft`.

## Delivered source scope

This round exposes the actual declared physical network of all 19 registered GeneralIcFunction macros, rather than claiming 19 newly transistor-calibrated devices. GeneralIcInterval's resistor reconstruction is represented alongside explicit pin capacitances and bias current in IcCircuitGraph. The existing transient constitutive laws, hybrid decision algorithms and persistence formats are unchanged. Actual pin current and terminal-work residuals disclose reconstruction differences.

The new workbench opens from PhysicalGeneralIcWindow. It provides branch-resolved three-dimensional resistor/capacitor/bias topology, actual endpoint current or heat coloring, a two-dimensional electrical schematic, branch trajectories, command exposure, duration-weighted current statistics, current partitions, energy inventory, capacitor identities, thermal balance and explicit model/evidence boundaries. Color scales normalize per endpoint and are not a shared absolute calibration. Die routing is explanatory equivalent-circuit topology, not silicon transistor geometry.

Mechanical tools include finite-segment lead capsule clearances, rigid-pose world coordinates, broad-phase analog-package proximity, closed box/cylinder mesh topology checks, metre-unit OBJ and orthographic SVG exports. Mesh regions are separate overlapping shells, not boolean-unioned CAD. Broad-phase overlap is not actual collision. Bulk lead-material projections require explicit user numerical assumptions and do not alter the operating circuit or ledger.

Separate local analyses include frozen-equivalent R/C admittance, explicit finite Thevenin-loaded response, effective resistance, thresholded simple resistor paths, load sweeps and branch partial derivatives. These freeze equivalent resistance, including a rectifier's endpoint equivalent R, and must not be confused with its nonlinear differential slope or the existing GeneralIcFrozenResponse electrothermal derivative.

A new educational resistor Johnson-noise projection computes one-sided 4*k*T/R Norton spectra, output contributions, full cross-pin covariance, correlated differential/weighted spectra, variance budgets, band quadrature and two-grid quadrature comparison. External terminations are explicitly noiseless. This is not total physical IC noise: active shot/flicker/switching spectra are excluded, and nonlinear rectifier equivalent R is not claimed as an equilibrium microscopic resistor. No noise is injected into the accepted transient solver. Separate scalar thermal response and isolated charge-sharing limits likewise do not change retained states or add hypothetical heat to accepted ledgers.

Integrity-tagged ZIP export includes actual construction/document assumptions, reconstructed receipts, geometry, fields, statistics and manifest SHA256. Digests prove file integrity only, not manufacturer authenticity. The full retained state/memory trajectory is not serialized by this bundle; original construction JSON does not itself reproduce receipts without a new explicit solve.

## Coverage and incompleteness

IcPhysicalFamilyAtlas explicitly distinguishes implemented macro behavior and missing physics for each registered general IC function. Educational ADC aperture/deadline behavior is not a physical acquisition-switch capacitor model; SRAM protocol cells are not transistor field/retention physics; power macros lack complete gate-charge/body-diode/recovery physics. Existing independent motor, optical coupler, mux and other constructions are not replaced. This round is not evidence that all physical families or all commercial profiles are complete or manufacturer verified.

## Source-only checks

- 3002 conservative useful production C# additions versus `4dcdec7`, after subtracting whitespace-normalized existing lines in modified files; excludes SelfTest, docs, comments, blank and brace-only lines.
- 53 changed/new C# files parsed without grammar errors.
- Member-access source heuristic inspected 2369 C# files: 58 total existing findings; none in changed/new files.
- 69 project/XAML XML files parsed successfully.
- `git diff --check` passed before handoff creation.
- IcCircuitPhysicalTests.PackageAndCoverage authored and registered **NotRun**.

No build, test execution, CI, tools/static_checks.py or runtime substitute was run. Source inspection does not establish compilation, GUI rendering, numerical conditioning, convergence, calibration or runtime performance. Noise and local-response calculation code was authored but not executed.
