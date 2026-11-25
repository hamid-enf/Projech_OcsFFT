# Agent report v11 — implementation ledger (2026-11-16)

This is a **partial remediation**, not a claim that the report is closed. The audit
contains 39 DSP findings, seven RF findings and open end-to-end/Windows/board
criteria. An unbuilt C# patch is not a measured result. Do not label this version
"IEEE compliant" or use it to certify a DUT.

## Code changed in this round

| Report item | Change | Limit still open |
|---|---|---|
| DSP 1 | Polynomial RC/RLC transfer functions produce a defined DC limit. | Golden SPICE comparison / resonance sweep. |
| DSP 2–3 | Breadboard export shares its DC node map; solver parses `DC value`, rejects unsupported nodes/components with line number, and stamps both source cross-terms. | Nonlinear BJT emitter KCL, pivot/residual check, and a real netlist round-trip remain. |
| DSP 8–9 | Missing/short DUT arrays now refuse; silent reference cannot Pass (EVM NaN). Arbitrary gain correction removed; unsupported FFT scale fails; magnitude RMSE counts valid bins. | Absolute-vs-shape split and a device-specific SCALE_SCH contract remain. |
| DSP 11 | Stable implicit trapezoidal second-order analog AA and reconstruction filters; 1 MHz cutoff no longer makes explicit Euler explode. | Validate performance against an independent analog reference; The two-tone window no longer labels it measured SINAD/ENOB; independent analogue golden remains. |
| DSP 12 | Equal-edge exponential sweep uses its continuous `k→0` limit. | Ideal-clock RMSE and tone-only ENOB guard remain. |
| DSP 13–15 | Imported short audio is never replaced with demo; native Fs preserved. Fewer than 64 samples refuse FFT; captured volts not peak-normalized before analysis. | Calibrated Fs/units propagation to every analysis and playback-only gain separation. |
| DSP 17 | <2 QRS → BPM N/A; no known clean reference → SNR gain N/A; label is educational derivative/threshold, not clinical Pan–Tompkins. | Independent ECG detector, measured/capture input and quality flags. |
| DSP 18–19 | Empty histogram bins no longer reported as confirmed missing ADC codes (`MissingCodes=-1`, `UnobservedInteriorBins` separate); no −0.5-bit crossing → ERBW NaN and N/A UI. | CDF confidence intervals, independent test vectors and transition width estimates. |
| DSP 23 | Echo delay outside record is explicitly non-observable (`DetectedEchoMs=NaN`); scan starts below 1 ms, summary says cepstrum *peak*, not confirmed echo. | Noise/prominence-based detection still needed. |
| DSP 25 | Goertzel denominator converts `n` to double before squaring; DC/Nyquist amplitude uses ×1, interior ×2. | Quantization and non-bin-centred reference tests. |
| DSP 28 | Conservative Routh stability check replaces positive-coefficients + 0.64 s step heuristic. | Pole-zero cancellation, repeated poles, partial fractions/ROC remain. |
| DSP 32 | CSV cancel leaves result unchanged; bad or missing rows rejected instead of fabricated; KNN accuracy is leave-one-out. | Truly held-out labelled dataset, richer confusion matrix. |
| DSP 33 | Grader says *exercise target*, explicitly not standards/DUT certification. | Provenance/uncertainty across every export still needed. |
| DSP 34 | DspLabBridge validates finite Fs and equal-length finite IQ; latest getter and each subscriber receive defensive copies. | Handoff payload public fields remain mutable by each recipient (isolated clones, not immutable type). |
| DSP 37 | Diagonal bicoherence uses squared numerator divided by product of powers; low-energy bins N/A. | Statistical confidence / phase-independence golden tests. |
| DSP 39 | VCD empty input has no fabricated toggles; ps/ns/us/... timescale converted to ns; X/Z gap instead of logic zero; multi-bit buses explicitly unsupported, not reduced to one bit. | Full four-state bus renderer and timestamp/export alignment. |
| RF 4–5 | Signed group-delay unambiguous bound halved, strict increasing frequency grid, weighted 3-point derivative; negative PSD rejected consistently. | Actual RF DUT/fixture measurements, full source tests. |

## Hardware and XY work

* Host ADC unknown-revision ceiling defaults conservatively to 18 MHz (not an
  optimistic 36 MHz). At 16-bit, 1.5 cycles, the first 2 MS/s attempt clamps
  to just below 1.8 MS/s, preventing the first failed START/second-successful
  START sequence reported in the screenshot. A 2-channel 3 MS/s 16-bit RAW
  attempt still **must refuse**: 12.22 MB/s exceeds the 10 MB/s link budget.
  The bottom hint is now a single short rate-law sentence.
* Waveform Editor has an XY Art Studio for heart, flower, star, butterfly,
  Lissajous: both DAC tables share the same sample clock, with points,
  integer turns, independent X/Y size/center, rotation and phase controls.
  XY preview uses the existing chart; a pair-upload button sends A, then B,
  then invokes the firmware phase-sync verb (not atomic upload).
* Schematic viewer now has zoom/full-SVG links, Persian trace-by-trace guides,
  and conspicuous engineering safety hold. AD620 input polarity corrected;
  misleading clamp ratings and MCP4922 bit depth corrected. **Do not build
  these schematics.** See `ANALOG_DIGITAL_FRONTEND_R701.md` for the blockers.

## Follow-up disposition (2026-11-16)

The complete **46-item** accounting and remaining acceptance gates are in
[`AGENT_REPORT_V11_DISPOSITION.md`](AGENT_REPORT_V11_DISPOSITION.md). This
progress document describes the *earlier* patch; the follow-up adds invalid
lock-in/ABCD masking, genuine exponent-limited half/bfloat quantization,
Farina inverse weighting, CSV provenance guards, timed jitter fitting, RF
calibration refusal and labels for other synthetic educational results.
Technical compliance is **not** closed: independent golden tests, WPF/Windows,
firmware/board measurements and safe circuit review remain. `dotnet` is not
available in this sandbox. The DAC "ACK but no pin waveform after ADC Run"
cannot be diagnosed from two screenshots: obtain host `ARB dac ch=` verdict,
firmware `DBG awg: ... START/STOP` with N/PSC/ARR/NDTR/DOR/BUF, and PA4/PA5
measurements before/after Run. An ACK is not a pin measurement.
