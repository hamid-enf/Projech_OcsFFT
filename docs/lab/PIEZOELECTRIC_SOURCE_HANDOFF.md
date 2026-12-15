# Reciprocal piezoelectric actuator/sensor — source-only handoff

## Scope and accounting

This round implements a separate reciprocal piezoelectric construction, not a renamed moving-coil component. It does not complete every remaining device family.

The independent baseline was captured after the electrochemical-cell round at `.cache/piezo-baseline/sources.json`. This round adds **3027 counted production lines across 58 C# source files**. Counting uses positive per-file occurrence-multiset differences after removing whitespace, blank lines, comment/preprocessor-only lines and standalone braces. It is a conservative source-addition convention, not proof of semantic uniqueness. Documentation and this manifest do not contribute. File hashes and individual counts are retained in `PIEZOELECTRIC_ROUND_MANIFEST.json`.

## Implemented constitutive contract

P and N are actual graph terminals, neither silently grounded. Positive P-to-N voltage produces positive generalized force. Terminal charge is `Cc*v + theta*x`; terminal current contains actual motion charge `theta*deltaX/dt`, clamped electrical storage, dielectric absorption RC current and direct leakage. The same theta appears in the mechanical force law.

Four independently registered states are displacement, velocity, dielectric absorption voltage and ceramic Kelvin. Shared backward-Euler equations enforce kinematics, moving-mass momentum with positive linear/nonnegative cubic restoring spring, absorption capacitor balance, and lumped thermal energy. Internal viscous damping, dielectric resistor and leakage heat the ceramic. External viscous damping exports mechanical work. A signed prescribed opposing force is carried by the component Drive program in newtons; the Environment program carries chamber Kelvin. Finite electrical sources remain separate actual graph primitives.

Field, kinetic, convex spring and sensible inventories remain distinct. Clamped/absorption field, kinetic and spring method defects are numerical, not extra heating. Force work uses endpoint velocity, while motion current uses the actual displacement increment; the residual-work identity preserves this difference rather than hiding the kinematic residual. Independent review additionally removes actual terminal-reconstruction and pin-KCL work errors from the residual identity.

## Integration and UI

- Separate `PiezoelectricModel`, constitutive evaluator, state registration and stamp.
- Actual common solver, hybrid cap, geometry/evidence, editing and operating/audit paths.
- Nested analog format seventeen, strict complete model and recipe JSON, and full actual graph interchange. Recipe assumptions do not claim to encode arbitrary rewiring.
- Ten experiments: voltage startup/pulse/reversal, force sensor/pulse, free ringdown, dielectric recovery, hot start, ambient pulse and heavy external damping.
- Physical-assembly choices plus dedicated designer, editor and retained-run inspector. Constant opposing force can be edited independently; complete graph JSON retains explicit force programs.
- Fixed clamp, laminated bender and independent fixed electrical leads. Blade shape uses actual solved tip displacement in metres with no amplitude normalization; temperature and dielectric tint use declared support scales. Generic adapter retains lead identity and placement.
- Independent terminal-charge, dielectric RC, spring-law, mechanical work, thermal entropy, store telescoping, network energy, source/clock/topology/geometry/evidence/port/support, analytic derivative, fixed-state sensitivity, local timescale, static balance, drift and window metrics reviews with CSV exports.
- Actual independent-transducer assembly inventory; local frequency, reciprocal transfer and passive conductance identities; retained-only matched-endpoint coarse/fine comparison launches no solver.
- Generic energy ledger now separates piezo mechanical increments and signed mechanical exports from electrical fields, source work and thermal flows.

## Source inspections actually performed

- Changed-source C# tree-sitter grammar inspection: no parser errors.
- Added-line trailing-whitespace inspection: no findings.
- Parsed 69 project/XAML XML documents.
- Repository source member heuristic inspected 2702 C# files: 58 repository heuristic findings, none naming piezoelectric sources/types. This heuristic is not a compiler or a complete type/overload/scope checker.
- Reviewed generic dispatch, construction exclusivity, pins, recipe constructor patterns, observation dictionary contracts, actual force/chamber midpoint receipts, energy aggregation and nested interchange routing in source.

**Build, test execution, runtime simulation/rendering, CI, and `tools/static_checks.py`: NotRun**, as requested. No numerical accuracy, convergence, desktop rendering or compilation success is asserted. No commit/push was performed for this round.

## Deliberate limitations

This is a declared lumped reciprocal educational model, not ferroelectric domain physics. It does not infer poling, hysteresis, depoling/Curie behavior, dielectric breakdown, pyroelectric/thermoelastic response, fatigue, contact stops, spatial strain/stress, acoustic radiation or manufacturer calibration from package dimensions. The blade shape is explanatory, not a finite-element solution. Prescribed force and chamber boundaries do not have invented finite source inventories or dynamics. Separate transducers share only actual graph electrical coupling, not an inferred common mechanical beam or acoustic/thermal contact.

Frozen local frequencies exclude actual network terminations and thermal feedback; static force balance assumes an ideal imposed terminal voltage and is not a full electrical/thermal equilibrium solve. Endpoint and interval reviews cannot certify unsampled extrema, real actuator safety, calibrated sensor sensitivity or continuous-time accuracy. All other unfinished families remain unfinished unless separately documented.
