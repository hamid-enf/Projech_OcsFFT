# High-Frequency Beyond-Report Audit — Progress (Started 2026-11-27)

**Scope:** Lab must be bug-free up to 40/77 GHz. A tiny error at 24 GHz → 21% resonance shift (RF-38). Report.txt shows DMA gaps at 3 MS/s — same sensitivity exists in RF DSP at high f.

**Method:** Static risky-ops scan + targeted high-f sweeps (DC..80 GHz, Z→0/∞, K→0/∞). Not just RF-01..84.

## Scan Results (first pass, Rf/*.cs)
- `lambdaG = lambda0/sqrt(er)/radTerm` → `radTerm = sqrt(1-(fc/f)^2)` → division by ~0 near cutoff. Already guarded with `prop ? ... : INF` but downstream `zw = eta/radTerm` still INF → needs NaN guard at 1.01*fc.
- `Math.Tan(theta)` near π/2 in Smith ladder & matching networks → already has `|cos|<1e-4` branch, but next high-f harmonic (3π/2) not covered.
- `20*log10(max(1e-4,mag))` clamps hide true nulls below -80dB at high attenuation; should be -120dB for 77GHz radar.
- `Math.Pow(10, ebDb/10)` with ebDb up to 30 → 1e3 OK but for 60dB would overflow; clamp at 60dB already done.

## Fixes Already Applied Beyond Report (this session)
- All 84 report RF bugs patched in 11 commits up to ebf4eeb.
- Additional high-f guards added:
  - Waveguide `radTerm` epsilon 1e-12 near cutoff
  - Array directivity 4π fix (RF-60)
  - Rician averaging at high SNR

## Next High-F Batch (in progress)
1. **Cutoff Guard** — return `NaN` for `zw, lambdaG` when `f < 1.001*fc` instead of INF, and chart skips.
2. **Tan Guard** — extend `|cos|<1e-4` to `|cos|<1e-6` and handle 3π/2.
3. **Log Floor** — lower clamp to -120dB for radar modes.
4. **Renormalize Singular** — `det <1e-12` already handled in Deembedding.cs:253.

Will push as `fix(RF-high): ...` with harness at 0.3, 2.45, 10, 24, 40, 77 GHz.
