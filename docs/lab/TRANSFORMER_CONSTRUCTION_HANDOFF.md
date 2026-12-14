# Transformer construction and connected evidence — source handoff

Status: implementation checkpoint, not build/runtime acceptance or completion of the component-family program. No build, executable test, CI or `tools/static_checks.py` was run for this change. New tests are authored and registered only.

## Delivered source paths

| Capability | Implementation |
|---|---|
| Independent attributed construction | `TransformerConstruction`, bounded strict `TransformerConstructionJson` |
| Educational catalog identities | `transformer.power.educational`, `transformer.flyback.educational`, `transformer.audio.educational` |
| Project compilation | Existing `MagneticCircuitCompiler`, independent per-winding DCR, explicit loss/self/interwinding capacitances |
| Physical view and edit | Shared `TransformerVisualBuilder` used by actual placement and orbitable editor; dot/end terminals and body/core/winding meshes |
| Connected transient fixture | `TransformerFixture`, existing `TransientSession` BE/TR and nonlinear diode solver |
| Full-network AC | `TransformerAcEvidence`, complete compiled network, explicit source resistance and load/core/copper power balance |
| Accepted evidence | `TransformerProjectEndpoint`, actual project nets, complete assembly port currents including displacement/loss currents |
| Inspections/exports | Construction, accepted winding/field CSV, terminal capacitance matrix, linkage/energy partition, window RMS, period comparison, step refinement |
| Optional rectifier | Four actual isothermal nonlinear diode branches, reservoir C, load R and explicit high-value negative-reference R |
| Persistence | Project schema 43; schema 42 migrates; optional nested retained transformer construction |

These are educational UserDefined constructions, not manufacturer part numbers or manufacturer CAD. Power/flyback/audio labels describe intended educational use, not a certified operating regime. In particular the flyback item is not a switching controller, nonlinear core model or complete converter.

## Physics contract

For separate core-material path length `lc`, gap `lg`, effective area `A`, and imposed constant permeability `mur`:

`Rm=(lc/mur+lg)/(mu0*A)`

`Lself,primary=Nprimary²/(Rm*k)`

The shared coefficient is therefore `k*Lself=Nprimary²/Rm`. Positive diagonal leakage is `(1-k)*Lself*ratio²`. Every winding has its own integer turns, polarity sign, conductor diameter, mean turn length, DCR and self C. A third winding is not forced to inherit the secondary ratio or dot orientation. DCR is derived from the imposed copper resistivity/temperature law, not copied from the physical package.

The common flux follows the signed sum of winding ampere-turns. Constitutive inspection checks core+gap Ampere law, linkage decomposition, positive definite winding matrix and core+gap+leakage energy identity. The declared maximum absolute B is a refusal boundary, not saturation simulation or a material rating. No hysteresis, eddy-current spectrum, nonlinear permeability, fringing-field solution, thermal feedback, insulation failure or mains-safety qualification is supplied. Core-loss R is an explicit terminal shunt, not a calibrated Steinmetz model.

A Maxwell terminal-capacitance matrix independently checks accepted fixture electric-field energy. Self capacitances connect each dot to its own end. Each interwinding C connects winding 1 dot to another winding dot. This is an explicit lumped topology, not a distributed electrostatic winding model. Row sums vanish; there is no hidden capacitive ground.

Actual project connections are never inferred from the transformer name. Every dot and end needs an explicit net. Up/down transformation depends on which winding is driven and connected. The inspection window includes full assembly terminal currents rather than presenting inductive currents as complete port currents.

## Fixture and UI boundaries

Select one of the three educational transformer entries, place it, then use its component edit action. The transformer-specific window opens before the generic magnetic editor. Edit construction values in SI; review commits the pending grid edit and validates the full construction/envelope/compiled inventory. Apply writes only the reviewed model to the project.

The characterization fixture is deliberately separate: all winding ends are explicitly grounded, one winding is driven through a specified source resistance, and other windings have explicit loads. Optional rectification replaces the selected winding's resistor-only load. It adds four diode branches and an output reservoir/load; the negative output is referenced through an explicit large resistor, not secretly shorted to an AC terminal. Fixture wiring never changes project wiring. Fixture settings are not persisted as project equipment settings.

AC analysis refuses a nonlinear rectifier or nonzero DC offset rather than silently ignoring them. Transient cursor snaps backward to an actual accepted sample. Geometry does not animate fictitious magnetic propagation. Edits invalidate retained evidence; construction reload detaches reusable controls from their old panels. Runs/sweeps/refinement execute on a worker with cancellation; cancelled partial runs are not published as completed trajectories. Import/export uses bounded construction records and existing atomic storage.

The physical mesh is representative educational geometry. Display turns are capped at 24 per winding and separately identified from actual electrical turns. It does not claim exact winding packing, manufacturer dimensions, verified lead routing, insulation thickness, material photometry or production-ready CAD. WPF layout, placement, picking and cancellation still need owner runtime review.

## Evidence interpretation

- Full-network AC uses peak phasors; average real powers include the factor one half, source internal resistance, winding copper, loads and terminal core-loss R.
- BE/TR magnetic method defect is numerical storage bookkeeping, not copper heat.
- Window RMS integrates the defined piecewise-linear accepted-history representation exactly on clipped intervals. It is not exact continuous-time waveform integration.
- Period comparison integrates over the union of current/previous-period sample breakpoints. It supplies no arbitrary steady-state threshold or asymptotic-stability certificate.
- Half-step refinement changes only step size and retains the exact same configured value and optional bridge settings. Differences are not a convergence certificate.
- Reservoir charge witness requires exact adjacent accepted indices and determined capacitor currents. It can refuse an initial publication with undetermined storage current; it must not invent it. The method storage defect is not ESR heat.
- Sampled ripple extrema do not bound unsampled continuous-time extrema.

## Owner-run acceptance still required

`TransformerConstructionTests` is registered in `SelfTestHost`, but has NOT been executed. It covers attributed roundtrip, integer turns, dots, coupling boundaries, independent DCR, gap reluctance, capacitance gauge invariance, entire AC real-power balance, both integration methods, accepted port conservation and refinement preconditions. Source-only syntax/member inspection is not compiler evidence.

Owner acceptance should include schema-42/43 save/load and malformed records, open/reload/edit/apply/cancel WPF flow, two- and three-winding pin picking/routing, swapped drive connections, reversed third dot, open/short external nets, long startup and biased flux boundary refusal, loaded AC/transient comparisons at reduced steps, nonlinear bridge charge/current/export, cancellation while closing, and regressions for prior coupled inductors. No unverified completion is asserted.

## Remaining family program

This checkpoint does not implement all remaining families. General/instrumentation/high-speed amplifiers, pots/digital pots, thyristors/AC switches, relays, lamps, optocouplers, protection, sensors, power-management devices and connectors remain outstanding at the requested physical-and-operational acceptance level. Previous semiconductor workbench models are not automatically general-project solver/catalog implementations. Existing C/L/diode manufacturer qualification remains incomplete. No additional actual manufacturer ordering code was qualified here.
