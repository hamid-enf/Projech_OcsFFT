# Dynamic junction / shared magnetic field / family operation handoff

## Honest status

This round begins after `8a7583a`. The working checkout initially had the complete previous file tree but HEAD/index at the original branch base. Fetched the existing current branch and used a mixed reset to its existing remote tip, preserving file contents and staying on the same branch. New work is measured against that restored preceding checkpoint, not against the old repository base.

No build, CI, executable tests or `tools/static_checks.py` was run. Tree-sitter C# parsing, XML parsing, member-name heuristics and whitespace inspection are source-only checks, not compilation or runtime proof. New tests are definitions registered for a later integrated owner run.

**The complete requested manufacturer/family scope is not certified complete.** Existing broad-family operational models are now inspectable through one actual accepted-state path, but that is not a claim that every required constitutive extension, PN, CAD model, manufacturer condition or operating domain is implemented or qualified.

## Actual shared-network behavior added

### Dynamic junctions

- `InfrastructureJunctionDynamics` retains complete independently attributed original reverse-depletion, quasistatic diffusion or independent PIN carrier parameters. No dynamic mode is inferred from package style or a nominal capacitance.
- Original scalar conduction and optional charge models are reconstructed together in `InfrastructureJunctionLaw`. Exactly-zero internal Rs restrictions are preserved. A real separate resistor is required where the original charge law requires it; loss is not moved silently.
- Reverse depletion terminal current uses the accepted difference of original Q(V), with original differential C(V), integral field energy and reverse-only voltage bounds.
- Quasistatic diffusion uses the original temperature-bound `DiffusionChargeLaw`; the accepted forward ceiling remains below its exponential numerical-continuation knee. TT is not relabelled trr.
- PIN uses an independent nonnegative mobile-charge unknown, explicitly initialized empty. Actual voltage, transport, extraction and recombination determine its next accepted population. Contact, bulk, recombination and leakage dissipation plus population energy are observed separately. No DC equilibrium is guessed from terminal voltage.
- Stationary optical geometry and every spectral line retain their evidence. Area, direction, irradiance, transmission and QE own Iphoto; an unowned imposed photocurrent is still refused. Original net photovoltaic energy availability is checked by the original law. Dark dissipation, prescribed optical electrical export and electrical storage are separately accounted.
- RGB compiles three independent original color junctions sharing only the explicit common terminal. All four actual pin owners remain mapped. No optical efficiency, wavelength, current equalization or thermal coupling is invented.
- Nested infrastructure formats 3 and 4 distinguish dynamic junction/optical authority and mutual-field authority. Downgrading a record cannot silently keep a newer law under an older schema.

### Shared magnetic fields

- Legacy two/three winding coupled inductors/common-mode constructions now compile their exact original inductance/coupling/turns/dot and copper laws into common main-node equations.
- Original ratio and winding-resistance evidence retain page/revision/uncertainty separately from the derived matrix. Self-inductance must match the matrix diagonal; a winding cannot belong to competing fields.
- Each actual winding retains a current unknown and its own explicit copper branch. Mutual coupling does not create a galvanic connection or hidden reference. Full transformer constructions keep their existing independent adapter and are not reduced to the legacy summary.
- Complete common-field energy and BE defect use the positive leakage plus rank-one magnetizing representation. Individual half-I-lambda partitions may be signed; individual winding receipts expose reciprocal inter-winding work exchange, not fictitious heat or an external source. That exchange cancels over the full field.
- Actual interval field receipts reconstruct winding current, flux, common energy, field-port work and closure independently from accepted states.
- Separate local characterization exposes the complete winding Z matrix and explicit optional source/load terminations on any driven winding. This does **not** edit main wiring or replace the main-circuit AC solve. No receiving winding is silently grounded or shorted. The frequency ceiling is numerical, not qualified physical bandwidth.

## Editing and physical UI

- The main workbench opens an attributed junction editor with exact coefficient paths, staged atomic edits, undo/redo and explicit adoption. Changed numbers receive UserDefined evidence; manufacturer labels are not retained on replacements.
- Spectral-derived photocurrent is not independently editable while its original optical geometry owns it. Geometry/package/pin inventory are not replaced when electrical coefficients change.
- Junction inspection supports exact RGB branch selection, explicit fixed-population PIN sections, actual accepted interval selection, charge/carrier/field histories and separate energy/optical receipts/CSV. Changing component/branch clears the old dynamic history plot.
- Junction graphics use original declared package dimensions and explicit terminal coordinates. Current/population bars are exterior illustrative state indicators, not die geometry, charge density, heat or luminous calibration. Unsolved initial terminal currents are not drawn as accepted current bars. Stationary optical rays reflect retained direction, not a ray-traced illumination field.
- Shared magnetic graphics use a declared body envelope and representative core/winding cutaway. Display turn count is illustrative and never supplies electrical turns, permeability or core area.
- The new family operating inspector searches existing actual components by solver/main identity/family and displays their accepted moving geometry, actual pin voltages/currents/world endpoints, independent state variables and exact observation keys. It does not add a fixture, force an output or run another solve.
- Discrete accepted memory inspection preserves latching/fuse/relay/control values and independent digital-pot register/frame state. Missing initial sampled logic remains unavailable, not a fabricated powered state.
- All new settings stay in their own windows/right settings panels; this round does not enlarge the main top transport or add wire-selection right-dock behavior.

## Source review and unexecuted tests

`PhysicalJunctionDynamicTests` is registered in `SelfTestHost`. Contracts written cover retained schema versions, charge/current/energy receipts, explicit PIN population, optical authority, reciprocal mutual matrices, complete-field transient work, signed per-winding exchange, local matrix loading and refusal of unsupported inputs. They have **not** passed an executable run because they have not been executed.

Member heuristics still report framework/existing local-function/tuple and name-shadowing findings. They are not a substitute for compiler overload/type checking. In particular, WPF geometry orientation, cutaway visibility/picking, numerical convergence/scaling, optical boundary cases, older project reopening and all integrated test contracts need owner-run verification.

## Remaining scope / no substitutions

- No new original-manufacturer datasheet verification or CAD qualification took place. Manufacturer min/typ/max, conditions, page/table, revision and missing values remain subject to the original acceptance requirements.
- No spatial PIN transport, avalanche multiplication, hysteretic magnetic material, saturation/core-loss extension for the legacy shared field, junction self-heating, calibrated photon emission, dynamic optical modulation, arc/welding/damage model or unretained amplifier rail-recovery law was fabricated.
- Complete family availability in the prior searchable catalog is not reclassified as completed operational/manufacturer scope by this inspector.
- Old standalone legacy run paths remain distinct from the shared physical workbench. Adding this adapter does not silently reroute every legacy-only circuit or replace ideal sources with hidden finite drivers.
- Finish the remaining actual family/PN/model/CAD acceptance and perform the integrated owner validation before claiming full delivery.

## Final source-only checkpoint measurements

- 36 changed/new C# files parsed without syntax-error nodes; 59 existing app XAML files parsed as XML without errors. Neither establishes buildability or WPF execution.
- New production additions relative to 8a7583a: 2741 nonblank/noncomment C# lines; conservative 2048 after also excluding brace-only/import/namespace lines and additions identical to removed lines. Tests, documents, generated files and previous rounds do not count.
- Whitespace/error-marker inspection via `git diff --check` reported no issues.
