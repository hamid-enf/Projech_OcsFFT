# External functional circuits and independent physical lead editing

Date: 2026-12-06. New-round baseline: `98014e0`. This is an additive educational implementation, **not completion of all power/general commercial ICs**.

## Actual construction added

`FunctionalCircuitDesign` retains 41 independent attributed coefficients and ten explicit circuit kinds:

| Circuit | Actual independently editable construction |
|---|---|
| Timer astable | Actual timer CTRL divider/discharge branch; external R/R/C timing network, output R/C load and reset source |
| Timer triggered | Active-low finite trigger source; actual timing R/C and finite discharge link; separate control bypass/reset |
| Comparator Schmitt | Finite reference, external positive-feedback resistor and output pullup; real inverting signal source |
| Comparator window | Two independent comparator bodies share an actual open-drain output node and external pullup; finite triangle staircase provides inside-window dwell |
| Comparator relaxation | Actual output charges a separate timing capacitor while resistive positive feedback moves the other input threshold |
| Logic ring | Three independently powered finite-delay Schmitt inverters; actual interstage R/C networks and finite output observation/load link |
| Multiplexer hold | Four finite input sources, actual A0/A1/enable programs, separate hold capacitor, leakage and output load |
| ADC/DAC link | Eight loaded ADC Q pins directly wire to DAC D pins; actual START, delayed active-low LOADN, reset, reference and output R/C |
| Audio AC coupled | Existing single-pole finite-current amplifier; actual input coupling C, resistive midrail bias/bypass, feedback/gain resistors, output R/C and sine staircase source |
| Adjustable reference | Existing adjustable positive pass macro; actual input startup source, OUT/ADJ resistor divider, finite ESR/reservoir and independent load |

These are composed from existing explicit constitutive laws. No new commercial PN, hidden internal oscillator, ideal bus integer copy, forced output source or manufacturer device qualification is introduced. Different comparator bodies are not represented as a single LM339/LM393 package with invented shared die/thermal behavior. HC/HCT/LS/CD4000 electrical compatibility is not inferred from the generic Schmitt inverter.

## Physical/editor behavior

- Independently sized explanatory two-row body/lead construction uses named terminals, not purported manufacturer pin numbers. Body length/width/height, lateral lead reach/radius and unit pitch are separate from electrical coefficients.
- Graph editor changes actual exposed lead anchor/end/radius without changing electrical law or terminal-node identity. Anchors remain within the retained body envelope. Body pose, terminal rewire/split, node initial voltage, external R/C/L values, finite source EMF/R/timeline, ambient and general/pass/amplifier coefficients are separately editable.
- Every accepted graph change is an immutable document snapshot with bounded 32-step undo/redo. Failed domain construction is not partially adopted. Full graph JSON preserves edits; complete design JSON contains only the attributed recipe assumptions and does not pretend to contain later arbitrary graph edits.
- Rebuilding from the coefficient grid intentionally replaces the draft topology. Installing uses the **current edited graph**, not regenerated defaults. Source time edits refuse truncating declared timeline, pulse/ramp or environment boundaries.
- New designer/inspector use right-side scrollable controls; existing top transport does not grow. Physical assembly recipes list and physical/project workbench inspection hooks are wired. There is no new wire-selection side-dock action.

## Actual retained-run analysis

The inspector never starts a solve. It consumes the owner's retained trajectory:

- Independent R/C current-law reconstruction, actual source Thevenin work/absorption, all-node KCL, all-pin terminal work, and per-general-IC field/thermal/ambient/BE closure. Unsupported component families are refused rather than silently assigned zero fields.
- Actual differential mean, total/AC RMS, min/max, endpoint slew and harmonic integrals. Accepted right-held plateaus are integrated against the complex exponential using a stable midpoint/sinc kernel. A finite-window output/input phasor ratio is not a small-signal linear solve, steady-state gain, manufacturer THD or noise measurement.
- Actual pulse state dwell and crossing brackets under explicit user thresholds/initial state. Gray exposure, censored spans and rising-endpoint period estimates remain distinct from exact events or timing certification.
- Independent ADC-to-DAC bus review reads actual bit-node voltages using prior sampled DAC bit memory. It distinguishes ADC interval-driven versus newly committed words, actual DAC input/capture and gray bits; it does not require ideal integer equality across finite output delay/load.
- Independent junction/ambient thermal receipts for actual general/pass units. The existing amplifier has no thermal model; no temperature is inferred from its body or dissipation. Actual installed supply/common-mode/pin-current/junction/step/headroom support is reported separately.
- Named terminal incidence, world endpoints/fanout, independent package inventory and local endpoint-neighbour geometry. Endpoint-sphere gaps are not routed segment clearance, creepage or manufacturing/safety certification.
- Two-signal plot uses a common voltage/time axis, explicit right-held convention, min/max pixel envelopes and hover readout. Existing 3D body/lead and actual node/power overlays are reused with retained endpoint state, not fabricated pre-solve current evidence.

## Source-review corrections and limits

Manual API/source review corrected actual converter pins to ADC Q0..Q7/BUSY and DAC LOADN; no nonexistent DONE pin remains. The thermal pass shutdown key matches `component.linear-pass-shutdown`. The audio macro requires supply margin above its 5 V minimum, so its explicit default source is 8 V rather than nominal 5 V that droops out of support. Its initial bias/input/output are explicitly half-rail prebiased: the existing signal state is initialized from output and cannot recover from below its declared rail headroom. This is **not** an audio cold-start model or solved DC equilibrium. Initial output capacitor energy can be released later and is not hidden source efficiency.

The window stimulus deliberately contains middle levels; a two-level signal wholly outside both thresholds would not demonstrate inside-window dwell. Existing models were not replaced to force a desired result. Default support/conservation/oscillation/response expectations remain unexecuted.

## Validation state

No build, executable test, CI, application solve, numerical factory invocation, manufacturer model execution or `tools/static_checks.py` was run. Authored `FunctionalCircuitTests` is registered but **NotRun**. It contains design/graph persistence, source program, no-forced-output, actual physical-lead edit/undo and owner-run KCL/field/source/support/thermal/decision/bus expectations. Numerical tolerances and default runtime success have not been established.

Source checks: changed/new C# grammar parse and project/XAML XML parse; member-name/arity heuristic (not compiler/framework/API proof); `git diff --check`. Final checks: 20 changed/new C# files parsed without grammar errors; 69 project/XAML documents well formed; member heuristic read 1,423 files and produced one changed-file finding (the tuple-return `private (int first,int last) Window()` method, manually inspected as a heuristic parser limitation); diff whitespace check clean. Conservative new production tally: **2,105 lines**. Conservative added production count excludes SelfTest, documentation, comments, blanks, directives and brace-only lines, and uses only additions since `98014e0`, not previous rounds.

## Still incomplete

All 124 commercial candidates remain unqualified/Unknown. No original manufacturer revision/page/table/min-typ-max conditions, lifecycle, physical numbered pinout/CAD or executable vendor-model adapter was retrieved or promoted. Existing nine evidence/library exports are retained. Educational audio/reference circuits do not complete commercial audio/reference families; negative/adjustable linear pass and switching constructions from earlier rounds remain separately educational. No isolated/offline AC/DC safety, commercial transient/noise/ESD/backpower/damage, hidden-event localization or all-family physics completion is claimed.

Next authorized runtime work remains the owner's combined build/regression. Until that is permitted/executed, preserve NotRun and do not promote these source checks to a working numerical/visual verdict.
