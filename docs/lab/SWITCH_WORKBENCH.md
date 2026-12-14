# Finite-contact switch workbench

This is an isolated, educational executable model and WPF workbench, not executable registration of the expanded catalog and not project placement. Open it from the existing Circuit Lab right dock: **Switch mechanics / connected RC-RL workbench**. The transport dock and wire selection behavior are unchanged.

## Implemented model

- Explicit independent poles, common/throw terminal identities and positions where each route closes. No ideal short/open topology conversion: every contact has finite positive open and closed resistance.
- Momentary, maintained, push latch, emergency latch, independent bank and imposed magnetic-field hysteresis actions. Reset is explicit. The emergency action is not a safety-certified stop system.
- Separate operate/release delay, BBM/MBB transfer offset, deterministic user-specified normalized bounce toggles and settling horizon. There is no random bounce presented as measured behavior. BBM ordering of primary transitions does not guarantee no simultaneous conduction after bounce; the exact pole dwell audit exposes that distinction.
- Commands are strictly ordered and cannot interrupt prior motion/contact settling. Arbitrary short pulses, interrupted motion and coupled pole mechanics are intentionally refused rather than silently approximated.
- Contact resistance has an attributed reference value and linear imposed-ambient coefficient over a declared positive-resistance interval. Ambient is imposed, not an integrated temperature state. Operating force is retained evidence/input only: it does not create a spring/mass/friction or mechanical-energy law.
- Nine independent educational body styles: push button, toggle, rocker, slide, rotary, micro lever, DIP bank, glass reed, limit lever. External body, actuator dimensions and complete terminal endpoints are separate from the electrical parameters. No manufacturer package dimensions, pin orientation or material constants are claimed.

## Connected circuit, not a fabricated waveform

Every route is compiled into an actual resistor branch in the existing transient solver. The characterization circuit shares a supplied source at pole commons; every throw drives a series load resistor and C or L to ground with a parallel bleeder. This is an explicit common-supply fixture, not a general arbitrary independent-pole user project. Initial storage is the solver's DC equilibrium. Exact scheduled resistor replacements retain C/L states. Event-boundary samples are left-sided; receipt publications identify the first later accepted sample under the new law.

Accepted endpoint contact branches are checked for owner, terminals, time, kind, current determination, V=RI and P=I²R, plus all retained event receipts and applied-law values. Historical contact I/P is explicitly reconstructed from accepted V and retained R; it is not an independently published historical current measurement. Reports preserve this distinction. The full-circuit energy ledger comes from the solver; no per-contact wear or arc energy is invented.

The solver runs on a worker, with cancellation. Inputs/evidence are invalidated on editing. An optional explicit half-step solve uses exactly the same retained physical plan and circuit settings. It reports endpoint and sampled-extrema differences, not an automatic convergence certificate or continuous-time peak bound. Run counts, dense-solver workload, schedule count, sample capacity and element-history budgets are bounded before solving.

## Graphics and inspection

The WPF 3D viewport uses separate fixed body/pin meshes and moving actuator transforms, with orbit/elevation/zoom controls. Contact blades and fixed/moving points are visible in cutaway. Internal contact geometry is illustrative, not manufacturer CAD. Motion is smooth kinematic interpolation and does not drive solver time. The preview-time inspector explicitly distinguishes left/right contact limits from actual accepted voltage/current evidence. A solved storage-voltage trace uses accepted times and labels sampled route values.

## Portable inputs and exports

The strict version-1 switch JSON document retains contact inputs and provenance, routes, package geometry, terminals, bounce, commands and circuit settings. Unknown/duplicate fields, unknown enum spellings and unbounded inventories are rejected. Import never changes the project. JSON, report, solved trace, accepted endpoint, exact contact/pole dwell and sampled-metric exports are available; file writes use the existing atomic storage helper.

Pin endpoint gap inspection is only a geometric endpoint-sphere estimate, not conductor clearance, creepage or insulation qualification. Body bounding-box volume is not material volume or mass.

## Explicit limitations / outstanding scope

No manufacturer part number is introduced by this workbench. It does not implement arc ignition/extinction, welding, contact wear, impact mechanics, heating/cooling feedback, real magnetic geometry, dielectric breakdown or certified operating ratings. It does not complete the requested BJT/MOSFET/IGBT/amplifier/transformer/other families. The separate expanded catalog remains inspection-only. Full-library placement and manufacturer-qualified operating physics are outstanding.

## Validation status

Per owner instruction, no build, executable self-test, CI or `tools/static_checks.py` was run. `SwitchWorkbenchTests` was authored and registered for the owner's combined run; it is unexecuted. Source-only syntax/member inspection and XML/diff checks are not compiler, runtime, waveform or WPF evidence.
