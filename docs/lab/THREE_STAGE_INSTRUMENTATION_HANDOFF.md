# Independent three-stage instrumentation checkpoint

Baseline: `b586f50`. This round adds a new educational analog construction, not a commercial PN and not a replacement of every remaining amplifier/family law.

## Actual operational integration

- `ThreeStageInstrumentationModel` retains independent finite front gains, front poles/slew/compliance, internal feedback resistors, downstream difference gain/pole/slew/compliance, input offset/common-mode error, passive input/reference loading, signed bias currents, idle current and explicit physical terminal capacitances.
- Two real external gain terminals `RG1` / `RG2`, signal inputs, reference, output and both rails are mapped to independent DIP8 geometry. No external gain resistor, ideal supply, virtual input short or output load is inserted by the model.
- Five internal unknowns (three command memories and two front output voltages) join the existing simultaneous editable node/state system. Smooth finite output stages and real feedback resistors determine front outputs. Actual feedback branch currents are used for rail-port accounting so external KCL remains exact during nonlinear trial evaluation; the separate internal KCL equations enforce the output-stage constitutive currents at accepted endpoints. Their remaining residuals are exported explicitly.
- Physical terminal capacitors use actual old/new node voltages and backward Euler current; field energy and method defect are separate. Command pole states are explicitly **not** represented as material energy capacitors.
- Full analog serialization has conditional nested version 2 for this new law, while existing constructions retain version 1. Complete independently attributed electrical scalar records reject duplicate fields, absent scalar fields, unsupported laws, uncertain coefficients and inconsistent supply/headroom construction.
- Existing searchable variant iteration exposes stable ID `analog.threestageinstrumentationamplifier`; the existing main physical part system retains/binds it without a special idealized fixture. The independent starting graph has actual finite rail/input sources, an external gain resistor and output resistor.
- Ordinary opamp, earlier instrumented instrumentation amplifier, high-speed amplifier, and the new three-stage law remain distinct. No existing saved fixed-gain model is silently upgraded or relabeled.

## Main editing / graphics

- Right-side workbench actions open a transactional electrical construction editor and accepted-stage inspector; no top transport expansion or wire-selection behavior changes.
- Atomic coefficient batches validate all replacements together. A coefficient whose value actually changes receives explicit new UserDefined attribution; unchanged scalars retain their original evidence and validity. The complete electrical record can be edited independently without changing actual pin inventory or package.
- Existing whole-construction interchange remains the package editing path. This dedicated electrical editor does not pretend to change manufacturer geometry.
- The common physical visual path renders the retained package/leads. Its optional cutaway shows three explanatory independent stages and feedback paths; internal routing is deliberately marked illustrative, **not** manufacturer die/CAD. Accepted voltage bars are separate from package body and are omitted without a real interval receipt.

## Actual accepted evidence

- Stage commands/targets/rates, actual internal outputs, each rail contribution, compliance, feedback currents and internal residuals are observed.
- Actual interval history reconstructs all external terminal currents/work, stage-path work, passive resistor heat, signed bias-source work, idle work, explicit terminal-C storage and BE defect. Cumulative port accounting is not called a calibrated thermal/material energy identity.
- Domain audit exports dimensioned endpoint margins/tolerances, boundary/outside counts and tightest represented witnesses. It does not assert manufacturer absolute maxima or safety.
- Actual wiring inventory lists real shared nodes and direct explicit primitive gain resistor branches, without inferring an effective total gain resistance from arbitrary surrounding paths or screen proximity.
- Actual interval plots are right-endpoint held; no invented initial currents or hidden threshold crossings. Pin/current/power and interval/domain CSVs preserve actual accepted endpoint identity.

## Explicitly separate local characterization

- Fixed-AC-rail six-signal-port admittance uses frozen accepted operating slopes of actual front saturation, command poles/slew, output compliance, resistive loading and physical terminal capacitances.
- Each local terminal has an explicit finite Thevenin termination or open. RG1–RG2 local resistor is independently explicit or absent. The local complex system refuses singular/ill-conditioned cases rather than adding leakage.
- Separate differential and common-mode local excitations compute actual loaded input ratios, signal-port/source/resistor work balance, represented frequency samples, unwrapped phase and sampled group delay. The represented -3 dB crossing is relative to the FIRST sampled frequency, not assumed DC or manufacturer bandwidth.
- Normalized local phasors carry explicit voltage-envelope warnings; these bounds are not nonlinear input acceptance, SOA, distortion or recovery guarantees. Local settings never rewire MAIN. Changes invalidate cached local responses/exports/plots.

## Inspection performed, and limits

No build, CI, executable test or `tools/static_checks.py` was run. New `InstrumentationStageTests` are registered but **unexecuted**.

Source grammar inspection: 32 changed/new C# files, no grammar errors. XML parsing: 59 XAML files, no XML parse errors. `git diff --check`: clean. A narrowed 41-file source member heuristic produced only namespace/tuple/params false positives; an earlier full-repository attempt timed out, so no full member-analysis result is claimed. None of these checks proves C# binding, WPF rendering, serializer execution, numerical convergence, accuracy or performance.

Production additions against `b586f50`: **2582 nonblank/noncomment lines; 2071 conservative identifier-bearing lines**, excluding tests/docs/blanks/comments and excluding brace-only lines from the conservative count. No generated production files or moved code are used for this threshold.

## Still unresolved

- No original manufacturer datasheet/CAD verification or commercial amplifier qualification occurred this round. All new numeric defaults are explicitly educational assumptions.
- No noise/PSRR/CMRR frequency spectrum, transistor-level internal topology, package thermal field, damage, protection/clamps, rail-collapse recovery, phase reversal or calibrated overload recovery is fabricated.
- Local frequency results assume rails AC-fixed and a frozen actual endpoint. They are not the full coupled main-network frequency response, transient stability proof or periodic steady state.
- Initial command states are explicit midpoint/zero-absolute-output macro initialization under the existing assembly policy, not an inferred converged DC operating point or retained custom power-on trajectory.
- Other requested families retain their previous implementation/qualification gaps. This checkpoint does not complete all physical graphics, operational models or original capacitor/inductor/diode manufacturer acceptance.
