# Coupled electromechanical / switching families — source checkpoint

## Delivery status

Six stable, searchable/selectable families in a standalone workbench: relay, SCR, TRIAC, DIAC, phototransistor optocoupler, protective fuse. Open from the expanded component library/right-dock launcher. This is NOT general-project catalog placement or network stamping. No manufacturer-qualified part numbers are introduced. All presets are attributed educational constructions, with independent package geometry and electrical parameter inventories.

This round adds 17 new production C# files, measured at 2057 nonblank/noncomment/nonbrace lines before handoff. Tests, documentation, launcher edits and generated output are excluded from that figure. Line quantity is not readiness evidence.

## Implemented source paths

- `RelayConstruction` + `ElectromechanicalRelayRun`: variable-reluctance field/linkage law, winding temperature, moving mass/spring/damping, unilateral travel stops, position-hysteretic contact transfer, independent normally-open/normally-closed resistive circuits. The moving armature is separate from fixed coil/core/contacts in the renderer. Zero applied coil voltage leaves a closed resistive discharge path: it does not model an opened winding or a flyback diode.
- `ThyristorModel` + `ThyristorSwitchingRun`: distinct SCR/TRIAC/DIAC terminal contracts and laws, actual resistive source/load and a series-RC snubber across the main device. The capacitor has its own voltage state, and real snubber-resistor dissipation is included. Gate source is separate; DIAC has neither a gate pin nor fictitious gate parameters. Hybrid gate/latch/holding/recovery rules are endpoint-observed. A conservative passive source/snubber current envelope refuses possible unsupported discharge currents independently of accepted sample peaks.
- `PhototransistorOptocouplerModel` + `OptocouplerChargeRun`: isolated LED and collector fixtures, nonlinear LED source balance, optical injection, stored photo-base charge, collector capacitor and low-VCE lifetime extension. LED-off CTR is explicitly unavailable. Radiant power partition is algebraic; base charge is not a thermodynamically calibrated reservoir. No galvanic connection is introduced between the two circuits.
- `ProtectiveFuseModel` + `ProtectiveFuseRun`: temperature-dependent resistance, ambient cooling, sensible/latent enthalpy, melt fraction, irreversible opening. Interval conduction and next-state leakage are distinct in results/exports. Interval-start current is also bounded, rather than checking only an implicit cooled/heated endpoint.
- `IsolatedFamilyPackage` + `IsolatedFamilyVisual`: independent SI body and lead geometry, explicit family pin contracts and provenance. Representative internal parts, not manufacturer CAD. Relay actuator moves from accepted physical state; fuse link gap reflects irreversible opening; optocoupler dies/barrier/bond wires are separate geometry.
- `CoupledFamilyExperiment`, `CoupledFamilyJson`, `CoupledFamilyWorkbenchWindow`: attributed editable model/fixture/package inventories; validation invalidates stale results; cancellation; strict versioned persistence rejecting duplicate/unmapped fields and missing inventories. No solver state is persisted as a trusted result.
- `CoupledRunStatistics`, `CoupledConstitutiveInspection`, `CoupledTransitionLedger`: exported numerical histories, mean/RMS/extrema of their piecewise-linear representation, actual equation receipts and observed endpoint transition receipts. Half-step comparison retains the same experiment and compares represented histories; it is not a convergence certificate.
- `CoupledTimeGrid`: minimum supported configured step/pulse separation 1e-10 s; 64-machine-epsilon equivalent-boundary policy; rounding-sized final interval merging. This is clock robustness, NOT local-truncation-error control or continuous event localization.

## Evidence and limitations

Source-only tree-sitter scan: no syntax errors in changed/new C# sources. Changed XAML parses as XML. `git diff --check` clean. Source member-name scan returned 17 pre-existing findings, none in new family files. These are not compilation or runtime evidence.

`CoupledFamilyOperatingTests` is authored and registered with the existing self-test host, NOT EXECUTED. It covers persistence rejection/roundtrip, independent pin contracts, relay force derivative/transfer/bounds, series-RC snubber KCL/energy, SCR direction, DIAC gate absence, optical storage/zero-coupling, fuse latent plateau/irreversibility, clock bounds and retained-experiment refinement. Numerical tolerances and preset behavior remain unverified until the owner runs the combined suite.

No build, CI, executable test, or `tools/static_checks.py` was run, per standing instruction. WPF display/layout/input behavior is also unverified.

Numerical balance identities do not prove continuous-time accuracy or physical heat calibration. Relay signed method defects are separated from physical dissipation; inelastic stops are explicit. No relay arc/welding/wear, semiconductor charge-recovery/dvdt/quadrant certification, optocoupler certified isolation or calibrated CTR distribution, fuse arc/inductive clearing/time-current certification, or manufacturer tolerance calibration is claimed.

## Remaining full-scope work

This checkpoint does NOT complete all requested families. Sensors, power management, connectors, instrumentation/high-speed amplifiers, broader manufacturer datasheet/CAD verification, and full general-project integration remain outstanding. Earlier digital-pot/lamp/general-opamp and semiconductor standalone-vs-general-network distinctions remain unchanged. Original capacitor/inductor/diode manufacturer qualification is not implied by this work.
