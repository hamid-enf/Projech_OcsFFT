# DAC loop quality — Signal Lab and Waveform Editor

## What changed

The two upload paths previously made different decisions. Waveform Editor first-cut the table (a 288-point, six-cycle return is a valid example) and Auto kept that short loop, even for a low-frequency target with ample DAC sample-rate headroom. Signal Lab's Auto optimizer also strongly favored an exact clock and could select a short table rather than spending available resolution. The TIMx clock is **not** the source sample rate of the editor: `fout = K * TIMxCLK / (N * (PSC+1) * (ARR+1))`. Repeating or resampling a closed K-cycle table must preserve **K**; otherwise the pitch changes.

- Waveform Editor **Compute and Send use the same planning function**. Auto selects a DAC-only periodically resampled LUT: near 4096 points at low frequencies, reducing N as the requested frequency spends the DAC sample-rate budget. It prefers an exact clock within a 5%-of-maximum point window; otherwise it accepts the largest candidate within 50 ppm, or reports the best available timer error. The authored table remains unchanged. Explicit LUT sizes stay explicit and are refused if physically incompatible, rather than quietly exceeding the ceiling. Matched XY pairs are not independently resampled.
- Signal Lab Auto likewise tries a high-resolution timer plan before the existing complex-recipe fallback. The selected DAC output-buffer state determines the **actual** rate ceiling for each channel: buffer ON <= 1 MS/s; buffer OFF <= 24 MS/s in the existing unbuffered firmware model (requires an appropriate high-Z/external buffer). Requested/actual timer rates are checked before upload, so an impossible buffered request is refused rather than silently going over the limit. The user's explicit selection of a table length can still be shortened for the rate ceiling as before; the result and rate are reported in the plan.
- Both upload paths check the **encoded 12-bit codes after calibration and clipping**: the circular last-to-first transition must be no larger than a normal intra-table step, allowing two LSB for quantization. This prevents an *extra* DMA-boundary cliff. An intentional square-wave edge within the waveform is not magically removed. A source whose first-return cut cannot be identified, or a loop which fails the seam check, is refused with a reason instead of sending a damaged loop. The editor's existing Snap/crossfade tools remain available; a non-periodic source is not silently reinterpreted as a periodic tone.

## Numerical checks (240 MHz timer model, no physical pin measurement)

| Path | Target | K | Effective LUT | DAC sample rate | Outcome |
|---|---:|---:|---:|---:|---|
| Editor Auto, buffered | 1 kHz | 6 | 4000 | 666,667 S/s | exact timer; up from 288-point first return |
| Editor Auto, buffered | 20 kHz | 6 | 300 | 1,000,000 S/s | exact timer; shrinks for ceiling |
| Editor Auto, buffered | 10 Hz | 1 | 4000 | 40,000 S/s | exact timer, high resolution |
| Editor Auto, buffered | 100 kHz | 1 | — | — | refused: <16 points per cycle |
| Lab Auto, buffered | 10 Hz | 1 | 4000 | 40,000 S/s | seam-checked |
| Lab Auto, buffered | 1 kHz | 1 | 1000 | 1,000,000 S/s | seam-checked |
| Lab Auto, unbuffered | 1 kHz | 1 | 4000 | 4,000,000 S/s | explicit high-speed path |
| Lab Auto, buffered | 20 kHz | 1 | 50 | 1,000,000 S/s | reduced resolution is **reported**, not fabricated |
| Lab Auto, unbuffered | 100 kHz | 1 | 240 | 24,000,000 S/s | existing 24 MS/s model; not bench-confirmed |

Core compilation with Roslyn against Framework 4.7.2 references succeeded. Targeted **Signal Lab Core self-test: 2224 passed, 0 failed**, including the new clock/loop/seam regression. An independent lab-synthesis probe covered 10 Hz, 1 kHz, 20 kHz and 100 kHz with both buffer modes; all accepted tables passed the encoded seam check. The WPF XAML parsed and a wiring guard passed. A broad Linux `--master`/Platform run was stopped after reaching slow/unrelated platform tests; before stopping it had already passed the new Signal Lab auto test but reported existing environment-dependent HTML-report path/CodeDom failures. **Windows WPF build and physical DAC/pin measurements were not available here**; verify those on the Windows bench. The 1 MS/s buffered and 24 MS/s unbuffered numbers are the repository's existing DAC-path model, not a promise of observed analog bandwidth/settling or spectral purity. A deliberately sharp waveform (square/step) still has sharp edges by design.
