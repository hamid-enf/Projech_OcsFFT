# MSO v13 review / verification status

Reviewed against `Agent_reports_v13.txt` on `arena/5dc8dd3f-projech-ocsfft`. This is a source-level remediation log, **not** a Windows build, physical-board measurement, or certification that the product is finished.

| ID | Finding and disposition |
| --- | --- |
| MM-01 | Confirmed. UI now requires `DelayIsMeasured`, names alignment evidence on refusal, reports floor and paired/selected/unpaired counts; Core makes unlicensed delay fields NaN. Existing comments claiming a census were removed; targeted UI mutation guard added. |
| MM-02 | Confirmed. Unknown analog period refuses pairing, and analog rises are used at most once. |
| MM-03 / MM-18 | Confirmed sampled digital transitions only specify an **interval**. A fractional physical timestamp cannot be inferred from analog samples. Use its midpoint as a labelled estimate with interval/floor; V@edge is the linearly interpolated *midpoint estimate*, not a measured exact transition voltage. Physical precision still needs board characterization. |
| MM-04 | Confirmed. The floor-index mapping error is <1 **source** sample, not `sourceLength/targetLength`; provenance text/unit corrected. This does not claim resampling/aliasing is harmless. |
| MM-05 | `AnalogVrms` is conventional total RMS including DC (no formula change); UI explicitly says `Vrms total incl DC`. |
| MM-06 | Confirmed. Gram solve uses scaled relative pivots, refuses singular/nonfinite matrices, and `Process` returns unavailable instead of coefficients; search-score trials that are singular score zero. Two-basis LS uses a relative determinant and refuses singular geometry. |
| MM-07 | Confirmed fixed 65,536-point Welch segment for long inputs; retained numerical behavior but added explicit FFT length, segment length, bin spacing and long-record caveat to successful large-record Peeler telemetry. It is not a claim that fitted frequency accuracy equals FFT bin spacing. |
| MM-08 | Report retracts this finding; no code change. |
| MM-09 | Confirmed misleading predicted DDS SFDR. The combined model has no justified single truncation prediction: deprecated-compatible field now NaN, UI and summary explicitly state prediction unavailable. Windowed simulated peak/spur bin ratio is labeled an estimate including leakage, not hardware-measured SFDR. No Kroupa-only bound is misrepresented as combined-model prediction. |
| MM-10 | **Report claim contradicted by code**: `Describe` returns `Native=true` on equal positive lengths, `SlotGridNote` returns null. Added targeted source guard and C# probe assertion; equality of lengths does *not* prove common physical origin. |
| MM-11 | Legacy SciChart control is not the currently instantiated chart but many historical static/mutation probes and documentation refer to it. Retained and documented as legacy pending a deliberate removal/migration. `MixedViewMath` is retained for existing self-tests. Deletion without migration would break those tools. |
| MM-12 | Confirmed non-native sampled-grid calculus can be misleading. MSO math worker now refuses derivative/integral on resampled source A instead of silently assigning the capture's `dt`. Other math still carries provenance notes. |
| MM-13 | Strict `>` floor is intentional; UI now also withholds an unresolvable mean. |
| MM-14 | Estimated memory risk, not profiled. FM/BPSK modes refuse >262,144 points, all other Peeler modes refuse >1,048,576 before allocating input copy, with an explicit crop instruction. No throughput or memory usage was measured on Windows. |
| MM-15 | `MixedCapture` now carries optional burst stride via `WithSegmentLength`; Core refuses all correlation statistics when positive. UI attaches stride when publishing multi-burst LA and retains its existing guard. Callers that fail to provide burst metadata remain responsible for that omission. |
| MM-16 | Official C# correlation probe updated to reject unknown alignment even when software pairs exist, and to exercise measured/unknown, single analog edge, sign, burst, memory cap, grid provenance, and singular solver. **Not executed locally** (no .NET). |
| MM-17 | Demo self-test now requires `DelayIsMeasured`, `SameAcquisition`, no unpaired edges and a <1/4 sample mean threshold; also checks unknown alignment and burst refusal. **Not executed locally**. |

## Verification and remaining acceptance work

- Available locally: `test_ui_guard.py` (2/2), `test_v13_contract.py` (4/4), `test_mso_native_wiring.py` (3/3), `mirror_r668_alignment.py` (46/46), `git diff --check`, C# tree-sitter parsing of edited non-SelfTest sources and edited SelfTest region. Source guards cannot substitute for execution.
- No `dotnet`, `csc`, `mcs`, Mono, Windows/WPF runner or board here. Run Windows Core self-test, DspLabTests and `tools/MsoCorrelationProbe/run_linux.py` against the freshly built Core DLL (that script requires supplied SDK paths) before declaring acceptance. Exercise real board Scope Tap + LA alignment, cross-domain floor, multi-burst refusal, and memory/performance with actual process bitness.
- Two unrelated legacy source probes failed against the unmodified baseline: `MsoPhysicalMathProbe/test_wiring.py` expects old `res.Samples` wiring, and `test_native_mso_measurement_wiring.py` expects a removed transport depth query. They should be refreshed separately if a whole-repository source-check sweep is an acceptance gate.
- Legacy chart removal/migration (MM-11) and physical timing accuracy/Peeler memory profiling remain open verification/maintenance tasks; do not describe them as passed.
