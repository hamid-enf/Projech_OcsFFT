# Agent report v11 — complete finding-by-finding disposition

**2026-11-16 · branch `arena/5dc8dd3f-projech-ocsfft`**

This closes the **inventory/triage of all 39 DSP + 7 RF numbered findings**, **not** their engineering acceptance. “Mitigated” means a concrete source change removes or discloses a particular misleading behavior; it does not mean the entire original acceptance test passed. “Open” means the requested implementation/validation is still missing. Original findings and acceptance criteria remain in [`Agent_reports_v11.txt`](../Agent_reports_v11.txt); the earlier changes and hardware work are recorded in [`AGENT_REPORT_V11_PROGRESS.md`](AGENT_REPORT_V11_PROGRESS.md). Do not certify a DUT or call the entire product IEEE compliant on this evidence.

**Evidence level:** source inspection and `git diff --check`; `tools/check_cs_guards.py` passed 11/11 (a static model, **not** a compiler). Python firmware/protocol mirror checks passed as described in the progress ledger. After the earlier build and test corrections, the user reported a Windows Core self-test run of **7,493 passed / 0 failed** at commit `448cefd`. That does **not** test WPF event handlers or physical outputs. The subsequent DAC command triage and new v12 static-audit work are recorded in [`DAC_COMMAND_TRIAGE_V12.md`](DAC_COMMAND_TRIAGE_V12.md). This sandbox has no .NET SDK or board; no Windows/WPF end-to-end run, independent numerical golden reference, hardware bench, ERC or SPICE acceptance is available. In particular no DAC pin waveform, ADC first-run behavior, calibration, fixture or RF standard has been measured.

## DSP — all 39 findings

| # | Disposition | Implemented safeguard / remaining acceptance |
|---:|---|---|
| 1 | Mitigated; unverified | RC/RLC polynomial transfer resolves the DC limit. Independent SPICE and tank resonance reference open. |
| 2 | Partial | Shared breadboard node/DC-source syntax and explicit unsupported-line errors. Physical rail connectivity, nonlinear round-trip of 5 V divider open. |
| 3 | Partial | Complete floating Norton cross terms. Emitter KCL, pivot/residual checks, saturation and floating-source goldens open. |
| 4 | Partial | Lock-in zero-reference transfer and SNR now undefined (`NaN`); HIL sweep drops undefined points. Noninteger-cycle sine/DC LS amplitude and UI HIL verification open. |
| 5 | Open | HIL epoch/window identity, monotonic capture-clock PID, gap/restart tests; multi-crossover margins. |
| 6 | Partial | IIR denominator no longer called FIR stable; truncated 512-sample L1 labelled **lower bound**, custom IIR stability unevaluated. Tail upper bound, pole and realization proofs open. |
| 7 | Open | Four-edge low-pass prototype transform and true minimum-order verification; elliptical heuristic remains heuristic. |
| 8 | Partial | Absent/short DUT refused; zero-reference EVM N/A, not Pass. Complete golden FPGA mode coverage open. |
| 9 | Partial | Arbitrary gain fit removed, unknown FFT scale refused, valid-bin RMSE denominator corrected. Absolute vs shape metrics and device-specific scale provenance open. |
| 10 | Partial | Reject wrong/negative/out-of-range radix-stage shifts and pairs exceeding 2-bit `SCALE_SCH`; no silent `&3`. Architecture-specific XFFT encoding and IP round-trip still open. |
| 11 | Partial | Stable implicit trapezoid AA/reconstruction model; two-tone output no longer called measured SINAD/ENOB. Independent analog transfer/function goldens open. |
| 12 | Partial | Zero-width exponential sweep continuous limit. Ideal-clock filtered reference and tone-only ENOB guard open. |
| 13 | Partial | File/capture Fs preserved, short imports refused instead of demo substitution. End-to-end units/provenance and separate playback gain open. |
| 14 | Mitigated; unverified | FFT engine rejects <64 samples; length boundaries not executed in .NET. |
| 15 | Partial | Raw volts maintained without peak normalization in analysis; consistent crest convention and calibrated playback/export round-trip open. |
| 16 | Partial | Farina inverse envelope now decays with inverse-filter elapsed time; undefined C80 displays N/A. Identity/nonlinear passband goldens open. |
| 17 | Partial | <2 beats means BPM N/A, unknown-clean SNR N/A; explicitly educational detector. Capture path, detector quality flags and true Pan–Tompkins open. |
| 18 | Partial | Unobserved bins distinguished from proven missing codes. Transition CDF/CI and independent defect/no-defect tests open. |
| 19 | Partial | Absent ERBW crossing is N/A, not a numeric Nyquist measurement. Settling bracket/area semantics and crossing model goldens open. |
| 20 | Partial | Exponent-limited binary16/bfloat16 quantizer includes subnormal quantum, ties-even, overflow and signed zero; source self-test for half-tie/overflow added. Independent bitwise exhaustive/conformance tests and per-operation rounding still open. |
| 21 | Disclosure only | Approximate orthogonal tapers explicitly called **not DPSS**; Slepian eigenproblem/eigenresidual still open. |
| 22 | Partial/disclosure | Welch CI labelled heuristic stationary-noise approximation; MUSIC scan capped; no second peak now `NaN` rather than repeat first. Monte Carlo coverage, correct DC/Nyquist DOF, full search/resolution/cancel still open. |
| 23 | Partial | Out-of-record echo N/A, low-delay scan and cepstrum **peak** label. Significance/presence test with no-echo noise open. |
| 24 | Partial | No known clean reference ⇒ wavelet SNR gain N/A; periodic extension and crop process entire non-power-of-two input. Known-clean SNR golden open. |
| 25 | Mitigated; unverified | Goertzel `n` promoted before squaring and DC/Nyquist amplitude ×1. Independent tone-bank precision goldens open. |
| 26 | Partial | Timed crossing TIE fit uses ideal transition times rather than falsely uniform change-bit index; no longer use FFT edge-rate alias on PRBS. Two-pattern injection/BER-model goldens and jitter uncertainty open. |
| 27 | Partial | 10A–10E UI rejects malformed/nonfinite/out-of-domain inputs without making new result; Farrow error now derived from complex transfer **phase**, not amplitude/ω. Per-field UX, engine-level guards and ripple reference open. |
| 28 | Partial | Routh check replaces positive-coefficients/short-step BIBO proxy. Pole-zero cancellation, repeated poles, real partial fractions/ROC open. |
| 29 | Disclosure only | Synthetic fixed-ratio LUT/ENOB path and formula SNR explicitly labelled illustrative, not measured IEEE calibration. Measured CDF, training/holdout LUT, sine-fit residual open. |
| 30 | Disclosure only | Pre-chosen GCC delay, analytic SCD/multitaper/INL, mean-removal ‘EMD’, formula PSNR identified as synthetic illustrations, not measurement. Actual algorithms and blind perturbation tests open. |
| 31 | Open | Samplewise PF, THD vs TDD and PCC-specific IEEE 519 verdict/uncertainty; 1459 units and harmonic-phase treatment. |
| 32 | Partial | Cancel no-op, invalid CSV refused, KNN LOOCV instead of training-set score. Independent holdout/confusion and correct Fs/fit for general signal open. |
| 33 | Partial | Grader now ‘meets exercise target’, not DUT compliance. Full provenance, calibration/uncertainty and standards clause evidence open. |
| 34 | Partial | Bridge validates finite Fs/IQ lengths and clones per subscriber/getter. Payload remains mutable within each isolated recipient; immutable contract preferred. |
| 35 | Partial | Mixer refuses mismatched WAV/Scope sample clock instead of pitch-shifting by relabel; unavailable external channel no longer replaced by test tone; silence correlation N/A. Anti-alias resampling/clock/source provenance open. |
| 36 | Partial | 9A and 9G use same timestamp/amplitude CSV reader, monotonic/uniform timestamp validation, N>=64 and Fs contract; invalid parse leaves previous buffer. Independent WPF zero-amplitude CSV test and full units contract open. |
| 37 | Partial | Bicoherence squared normalized estimator and low-energy N/A. Independent phase-decoupled/coherent goldens and statistical CI open. |
| 38 | Disclosure only | Generator IMF/instantaneous frequency and fixed RR/HRV explicitly labelled ground truth examples, **not extracted or clinical**. Real beat detection with dropout quality and source-blind decomposition open. |
| 39 | Partial | Empty VCD no synthetic toggles, ps/ns/us time conversion and X/Z gaps; multibit unsupported rather than collapsed. Four-state bus, plotting/export absolute-time alignment open. |

## RF — all 7 findings

| # | Disposition | Implemented safeguard / remaining acceptance |
|---:|---|---|
| 1 | Partial | AG2 missing standards → calibrated trace `NaN`, UI does not plot it, summary says educational/not SOLT. Actual independent complex OPEN/SHORT/LOAD/THRU, full 12-term model and asymmetric goldens open. |
| 2 | Partial | AH2 missing TRL standards → calibrated trace `NaN`, UI does not plot it; model explicitly educational. Complex Thru/Reflect/Line/validity and known network recovery open. |
| 3 | Partial | Failed/out-of-coverage ABCD bins contain `NaN` complex DUT, validity mask retained; .s4p clearly refused, assumed fixtures identified as demo, chart does not join across failed bins. True measured fixtures and bin-specific plot markers/core goldens open. |
| 4 | Partial | Signed delay ambiguity ±1/(2 max Δf), grid increasing/finite, nonuniform 3-point derivative. ±490/±750 ns and polynomial-phase independent goldens open. |
| 5 | Partial | Negative PSD rejected consistently across band/OBW. OBW cancellation-robust root, scale-invariance and analytical integration goldens open. |
| 6 | Partial | Synthetic eigenchannels labelled hypothetical; KKT/bisection water level enforces total power 1. Actual H/SVD, rank-one and identity tests open. |
| 7 | Disclosure only | Global detection threshold labelled **not CA-CFAR**; Pfa called heuristic, not measured. Guard/training-cell local power estimator and measured false-alarm CI open. |

## Release/physical blockers — not paper-closed

1. **R701 five schematics are review-only and unsafe for fabrication.** The 3.3 V ADS1115 negative input, OP07 reference/gain loop, 50 V continuous back-feed and range arithmetic need an electrical redesign. Updated viewer/graphics/pin guides do not substitute for ERC/SPICE, pin-by-pin electrical proof, or board-rail protection. Do not order/build from these sheets. The earlier user request for truly legible, exact wiring is **not fully satisfied**.
2. **ADC START/retry and DAC silence are not bench-diagnosed.** The 18 MHz conservative first-run clock cap prevents one known invalid first request in host logic, but no board reproduction exists. A DAC ACK is not proof of PA4/PA5 voltage after ADC Run. Collect host ARB verdict, firmware AWG START/STOP N/PSC/ARR/NDTR/DOR/BUF and pin waveforms to establish cause. No external DAC voltage supply/raising has been added; buffer default remains ON.
3. **XY Art Studio** in Waveform Editor builds synchronized two-track shapes and sequential uploads A+B then firmware sync. It is not atomic and has not been measured on dual pins.
4. **No unconditional technical closure.** Windows/.NET build, source self-tests, numerical references, standards methods, board/HIL and schematics acceptance are separate gates that remain open. The user elected not to execute acceptance tests; that decision is not evidence of a pass.
