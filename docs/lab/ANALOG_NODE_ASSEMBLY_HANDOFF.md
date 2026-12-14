# Retained analog constructions in the explicit physical assembly

This is a source implementation checkpoint, not an execution, manufacturer qualification or all-project readiness report. No build, CI, executable tests or `tools/static_checks.py` was run in this round.

## Entry and editable graph

Use the existing **Physical wired assembly** window. Search the added wired analog recipes, switch/transformer variants or the four-frame digital-IC example. Add-part search includes stable physical variant identities. Each terminal is mapped to an actual declared node; no former standalone fixture is compiled into this graph. Changing placement, connectivity or a construction invalidates the previous run.

**Edit selected analog construction** opens the retained strict model/package JSON, evidence and manual-shaft/coefficient edits. Full JSON is the atomic editing route for amplifier, lamp, digital IC and switch plans. Replacing a construction requires the same external pin inventory; arbitrary incompatible family conversions are refused. Transformer winding reversal is also available through `AssemblyAnalogEdits.ReverseWinding` and ordinary terminal rewiring. Physical edits preserve the analog payload.

The action strip scrolls horizontally instead of acquiring additional wrapped rows. No wire-selection dock behavior was changed.

## Newly shared constitutive adapters

| Construction | Actual nodal/state behavior | Independent physical rendering |
|---|---|---|
| NPN/PNP | Existing bipolar terminal current and charge laws, BE charge displacement | Retained three-terminal body, actual pin-index mapping and declared tab |
| N/P MOSFET | Existing channel/junction/gate leakage and charge laws | Rounded, tabbed or surface body, independent dimensions/materials |
| IGBT | Separate normalized retained carrier state and tail residual, explicit co-pack diode option | Separate retained package; never routed through MOSFET equations |
| Contact switches | Every retained contact route stamps finite open/closed resistance; exact prescribed bounce edge splits | Every existing switch body style, fixed housing and separate moving actuator; cutaway contacts |
| Transformer | Simultaneous reciprocal two/three winding current states, positive leakage matrix, copper DCR, explicit core shunt and winding/interwinding capacitances | Existing retained core/bobbin/representative winding construction, dot/end leads |
| Manual pot | Eliminated internal tap, distinct A/W/B currents, taper/end/contact laws and power limits | Rotary, slider and screw bodies with independent moving actuator |
| Lamp | Shared electrical R(T) and implicit constant-capacity thermal state, signed radiation/support exchange | Retained glass/base/display filament, accepted-temperature glow and attached base contacts |
| General opamp | Finite gain/pole/slew/current compliance, finite input resistance and actual rail currents | Independent five-terminal representative body; not an instrumentation/high-speed alias |
| Digital pot IC | Independent actual supply/CS/SCLK/SDI nodes, retained toy-SPI frame/register state, shutdown/wake, loaded ladder and contact | Independent eight-terminal IC body; no manual shaft |

### Semiconductor accounting

Each pin current contains conduction plus `(Qnew-Qold)/dt`; terminal charge conservation is inherited from the retained device law. The IGBT carrier residual is solved in the same Newton vector as all node potentials. Accepted validity rejects junction continuation, excessive voltage/current and invalid carrier state. Package geometry does not determine electrical coefficients.

The exported semiconductor receipt reconstructs conduction plus charge terminal work only. It deliberately does **not** claim a complete physical junction/carrier stored-energy or heat identity.

### Transformer accounting and isolation

`Lii=Lprimary*ratio(i)^2`; off-diagonal terms retain explicit coupling and both dot signs. The energy receipt independently reconstructs `iᵀLi/2`, winding/terminal capacitance increments, copper/core shunt work and the nonnegative BE method defect. Flux outside the retained linear boundary is refused, not silently saturated.

The structural topology report groups separate windings independently unless the explicit interwinding capacitance provides a dynamic reference path. Magnetic coupling itself is not treated as an electrical reference connection. A recipe's large reference resistor is a visible editable actual component, not hidden grounding. No gmin is added.

### Digital timing boundary

The educational IC has its own already-defined sixteen-bit toy protocol, not a manufacturer command set. `AssemblyDigitalFrameProgram` creates attributed, explicit source edge timelines. These sources are ordinary finite-resistance voltage drivers attached to actual CS/SCLK/SDI nodes. The four-frame graph writes 32, writes 224, shuts down and wakes.

Logic thresholds are 0.3/0.7 of actual supply; indeterminate logic, logic outside rails, back-power, unknown brownout and malformed frames are refused. The logic state machine samples accepted node voltages at interval starts and is held through the following nonlinear solve. Thus a resolved source edge has an accepted-step sampling delay; thresholds are **not asynchronously localized**. The program deliberately leaves timing margin and uses 4.9 V logic below the 5 V supply. The final-source interval is followed by explicit settling time so the last frame can be sampled.

Actual frame state is deep-cloned in hybrid memory and accepted snapshots. Newton evaluations never advance SPI state. Failed Newton/halved intervals do not consume frames. Supply state changes inside an interval are conservatively refused; this does not model a general power-ramp/brownout sequencer. Idealized logic inputs draw zero current; switching/input-capacitance energy is absent.

### Physical attachment boundaries

Manual-pot lead anchors match the existing physical footprint's inline pitch; lamp leads attach explicitly to centre contact and metal shell. Duplicate geometry representations are validated against retained source package pin positions/radii. Device body materials and switch body materials must agree with their rendered retained package. Span includes exposed terminals, power-tab extension and switch actuator clearance. This is an envelope check, not collision/clearance/manufacturing certification.

## Persistence and evidence

The outer assembly writer now emits version 2, law `explicit-physical-node-state-assembly-v2`. It accepts prior version 1 documents with their original law, but rejects version-one records attempting to include analog payloads or source timelines. Newly embedded analog JSON is version 1, law `retained-analog-construction-nodal-charge-v1`. Duplicate fields, unknown names/numeric enums, incomplete coefficient inventories and oversized records are refused.

Existing attributed semiconductor, transformer, switch and manual-pot codecs are retained inside the analog payload. Lamp/opamp/digital-IC coefficients and their physical packages have explicit strict records. Evidence export includes independent dimensions, anchors/endpoints, model coefficients, source references/page/revision/uncertainty and prescribed switch events. The combined construction ledger delegates analog rows to the same evidence inventory instead of mislabeling them as primitives.

Accepted interval CSV reconstructs passive energy identities and explicitly labels active port-work decompositions. Operating-point review reconstructs semiconductor region, winding flux/loading, loaded manual-pot fraction, filament temperature, amplifier compliance and held digital register status. Extrema are accepted endpoint extrema, not continuous-time peak guarantees.

## Verification status

- Authored and registered `AssemblyAnalogTests`: deterministic strict roundtrips, stable variant inventory, immutable edits, winding connection reversal, source timelines, passive work reconstruction, digital frame writes/shutdown/wake and invalid-operation refusal. **Not executed.**
- Source-only C# syntax parsing and repository member scans were used. These do not establish compilation, WPF behavior, numerical convergence, runtime timing or cross-platform correctness.
- The member scanner reports its existing baseline findings plus the known `params` parser false positive on `AssemblyAnalogJson.Values`; no claim of compiler proof is made.

## Still not completed

There is no honest all-scope completion claim. Remaining work includes compilation and combined owner-run numerical/UI verification; manufacturer datasheet/CAD qualification (including the original C/L/diode ordering-code acceptance); complete legacy main-project/catalog/value/compiler/serializer/instrument migration; actual routing/equipment acceptance and complete requested subtype coverage. The models above remain explicitly educational assumptions, not manufacturer min/typ/max guarantees or safety ratings. Switch motion is prescribed, transformers are linear, filament material is simplified, active macros are not complete thermodynamic die models, and digital timing is sampled rather than localized.

### This-round source accounting

Sixteen new production C# files contain over 2,250 nonblank, non-comment source lines, independently of the preceding assembly round. Tests, documentation and edits to pre-existing production files are excluded from that raw inventory; no generated source files are included. Package/solver/editor/receipts are connected production paths, not unused catalog placeholders. Final source parsing covered 31 changed/new C# files without syntax-error nodes; `git diff --check` was clean. These are source observations only, not compilation or runtime results.
