# Compliant relay contact / solved thermal physics checkpoint

Baseline: `9b1afe6`. This round adds an explicit optional pressure-contact/thermal construction to the existing actual electromechanical relay. It does not complete all requested families or manufacturer qualification.

## Continuum construction and initial state

- Original turns, air gap, linear core path, armature mass, return spring, preload and original coil Rref/TCR remain independently retained original coefficients.
- NO and NC have separate touch coordinates, stiffness, compression-rate damping, film/constriction resistance and three independently initialized coil-frame/NO/NC thermal reservoirs. Touch coordinates require a finite break-before-make interval.
- Positive compression creates an elastic normal force. Added damping is clipped so total normal force is nonnegative; it never pulls a separating contact in tension. Actual conductance depends on compressive force and contact temperature, with original finite open leakage retained in parallel.
- Contact springs and damping react on the actual armature equation. There is no prescribed bounce pulse train, operate delay or logical flag switching the new contact currents. Resolved rebound is limited to the retained armature inertia/compliance; no independent contact-leaf mass or unresolved chatter is invented.
- Solved coil-frame temperature feeds the original copper TCR. Actual contact temperatures feed their own resistance laws. Reciprocal coil/NO/NC heat links and separate ambient conductances conserve internal heat exchange.
- Initial armature fraction, velocity, core flux density and all three temperatures are independently explicit. Constructor binding checks original current/flux support, geometry fit and initial contact force. Initial stored field, kinetic, spring/contact and thermal-reference reservoirs are reported without inventing initial terminal-current/work receipts or a solved DC equilibrium.
- Contact/leaf coordinates, circular pad radius/thickness, material and evidence are separate from electrical/mechanical/thermal coefficients. Geometry never generates a resistance, stiffness or thermal capacity.

## Passive discrete work partition

The extended relay deliberately uses an energy-aware first-order partition rather than pretending an impact is resolved exactly:

- Actual coil current is `Inew = lambdaNew / L(xnew)`; actual coil resistance uses the solved new coil-frame temperature.
- Applied mechanical magnetic force uses prior linkage: `Fapply = lambdaOld^2 / (2 A)`, where `A = mu0 N^2 coreArea` and `L(x)=A/g(x)`.
- For this declared split, `Inew dlambda - Fapply dx - dEmagnetic = .5 dlambda^2 / L(xnew)`, a nonnegative numerical defect. Actual current-linkage force and applied partitioned force are both exported, including their difference.
- Armature position is a unilateral projection of the implicit mechanical step; velocity is the accepted BE displacement rate `(xnew-xold)/dt`. It is **not** an impact-resolved instantaneous endpoint speed.
- Kinetic, return-spring and convex unilateral-contact BE defects are separate. Physical viscous/contact damping and projected stop-reaction work feed the declared thermal nodes. Numerical defects are not deposited as physical material heat.
- Combined core identity is terminal work = magnetic increment + mechanical increment + thermal increment + signed ambient export + explicit numerical defects, subject to the actual accepted equation residuals.
- Actual interval size is capped by the retained owner-declared `maximumStep`, not an invented convergence percentage. Session startup also checks that cap against the existing retained run budget. Smaller requested steps can leave actual intervals unchanged under an existing model/event cap; refinement reports that explicitly rather than claiming additional resolution.

These choices are inspectable numerical construction, not manufacturer bounce fidelity or a continuous-time convergence proof.

## Main editable network / serialization

- `CoupledFamilyExperiment.RelayContacts` retains the optional construction. Original relay behavior remains unchanged unless explicitly enabled. Other package families cannot accept a relay-only extension.
- Coupled nested format 3 retains pressure-contact physics and optionally the previous dielectric network. Original format 1 and dielectric-only format 2 remain supported, including unchanged omission of absent extension fields. Downgrades that would drop retained physics are refused.
- Main original-coefficient edits, dielectric edits and the older family editor preserve the new extension during reconstruction. Existing complete external pin identities and main topology remain unchanged.
- The old standalone fixture refuses additional states it cannot solve. Its preview now uses complete retained construction geometry/initial states when extensions are present, rather than displaying an unrelated logical-contact operating trajectory.
- A wired common-assembly starting document has actual finite coil/contact supplies and independent NO/NC loads. No source, ideal ground, load or gain is hidden inside the relay stamp. The starting document is code only; it was not executed this round.

## Physical operation and graphics

- Main right-side controls expose a transactional contact/thermal construction editor and actual accepted-state inspector. Existing top transport and wire-selection behavior were not enlarged or changed.
- Geometry rendering and contact geometry CSV share one Core snapshot. Fixed faces remain stationary; moving contact tips stop at the actual fixed pads while the separately represented compliant leaf deflects. Pad dimensions follow the independently retained circular-pad geometry.
- Armature/coil motion, contact pressure and thermal colors use the same actual accepted states as the electrical stamp. Force bars require an accepted interval. Initial construction previews use explicit initialization and do not fabricate accepted current/work.
- Internal layout and shown winding turns remain labelled explanatory, not manufacturer CAD. Colors indicate retained temperature support, not calibrated thermography. No arc, wear, welding, damage or emission animation is fabricated.

## Actual evidence

- Independent interval reconstruction checks stamped work/force/resistance witnesses. Core work and complete component work are separated so optional dielectric currents are not double-counted.
- Whole-history work, represented contact/pressure transitions, actual geometry, dimensional support/tolerance witnesses, original independent evidence and per-node thermal work are inspectable/exportable.
- Per-node heat receipts independently reconstruct Joule/damping/stop input, thermal storage and signed reciprocal/ambient export. Reciprocal link work cancels only when actual nodes are summed.
- Complete core-plus-dielectric accounting combines retained magnetic/mechanical/thermal and added dielectric field/thermal increments and defects without treating generated internal heat as an extra external loss.
- Transition events are actual adjacent-endpoint brackets, not fabricated precise crossing times. A report-only normal-force threshold can classify represented pressure changes; it never modifies actual conduction. Hidden crossings, additional leaf modes and threshold sensitivity remain unknown.
- Same-document refinement pairs only shared actual accepted endpoints and reports dimensional normalization floors, unmatched endpoints and actual interval reduction. It starts no solve and assigns no arbitrary pass percentage or error order.

## Explicitly separate LOCAL analyses

- Frozen-mechanism electrothermal phasors retain actual coil `R(T)+j omega L`, Joule derivatives, reciprocal thermal links and contact voltage-clamped loading. The full motional relay transfer, event dynamics and manufacturer thermal impedance are not inferred.
- Static force sections use explicit local coil source EMF/resistance and frozen actual temperatures. They expose real `L(x)`, core support, contact reaction/conductance and represented zero-force brackets. They are not a pickup/delay/stability certificate or a MAIN rewire.
- Conditional local thermal equilibrium uses explicit finite coil/contact source resistances, separate NO/NC loads and local ambient. It holds the actual selected mechanism position/normal forces fixed. A bounded, domain-respecting local iteration reports its residual floor and may refuse rather than invent a thermostat clamp or equilibrium. A found candidate is not unique, mechanically balanced, stable, calibrated or a finite-time settling prediction.
- All local exports recompute current fields/endpoint rather than publishing a stale cached response. Normalized local phasors remain infinitesimal derivatives, not allowed finite-amplitude drives. No local control changes MAIN sources, thermal states or accepted history.

## Inspection and execution status

No build, executable test, CI or `tools/static_checks.py` was run. `RelayPressureContactTests` are registered but **unexecuted**. Source-only checks are not C# binding, serializer execution, WPF rendering, numerical convergence, hardware validity or performance proof.

Final source-only results: **38 changed/new C# files** parsed without grammar errors; **59 XAML files** parsed as XML without errors; `git diff --check` clean. A narrowed **56-file** member heuristic produced four namespace/tuple-signature findings identified by source inspection as heuristic false positives, not compiler results.

New production additions against `9b1afe6`: **2420 nonblank/noncomment lines; 2018 conservative identifier-bearing lines**. Tests/docs/blanks/comments are excluded, and brace-only lines are excluded from the conservative count. No generated or moved code counts toward the threshold.

## Still unresolved

- No original manufacturer datasheet/CAD verification, commercial relay qualification, safety or switching rating was established this round. New defaults are explicit educational assumptions.
- No arc/inductive interruption qualification, contact welding, surface wear, damage, leaf-mass modes, calibrated contact bounce, nonlinear core saturation/hysteresis/loss, distributed electromagnetic/thermal field, or manufacturer operate/release delay is fabricated.
- Backward-Euler contact crossing, projected stops and force partition need owner-run numerical/refinement and physical validation. Closure alone is not accuracy or fidelity.
- Other requested families and original capacitor/inductor/diode manufacturer acceptance retain their previous incomplete scope. This checkpoint is not an all-families completion declaration.
