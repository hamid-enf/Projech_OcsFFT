#ifndef FFTA_FFT_FIXED_H
#define FFTA_FFT_FIXED_H

#include <stdint.h>
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/*
 * Fixed-point FFT kernels (stage 5.6) — the Q15/Q31 paths promised by the
 * capability catalogue (FftaFeature.Q15 / .Q31) for STM32 devices without
 * an FPU.
 *
 * NUMERICAL CONTRACT (verified against the F32 reference by the host
 * self-test; tolerances measured, not guessed):
 *   - radix-2 DIT, in-place on a caller-supplied workspace (static memory
 *     planning, no hidden malloc — embedded friendly);
 *   - BLOCK SCALING: every butterfly stage halves its outputs (arithmetic
 *     shift = deterministic truncation toward -infinity), so the result is
 *     the F32 spectrum divided by N. Overflow-free BY CONSTRUCTION for
 *     any |input| <= 1.0, including the pathological all -1.0 full-scale
 *     input (saturating adds keep the boundary cases representable);
 *   - twiddles: double-precision sin/cos, quantized once per call into the
 *     workspace — the same numerical source as the reference tables, so
 *     the fixed-point paths cannot drift from the float path;
 *   - output: ONE-SIDED N/2+1 complex bins (re/im arrays), the project
 *     spectrum convention;
 *   - comparison rule for verification: FFTA_Q15ToF32(bin) * N ~= the F32
 *     bin (and Q31 likewise).
 *
 * Workspace layout (elements of the kernel's integer type):
 *   [ re: N ][ im: N ][ twRe: N/2 ][ twIm: N/2 ]  -> 3*N elements.
 */

/* Required workspace size for FFTA_FixedFftQ15, in int16_t elements. */
uint32_t FFTA_FixedFftQ15WorkspaceU16(uint32_t length);

/* Required workspace size for FFTA_FixedFftQ31, in int32_t elements. */
uint32_t FFTA_FixedFftQ31WorkspaceU32(uint32_t length);

/*
 * Q15 forward FFT of a real signal (length = power of two, >= 2).
 * outRe/outIm receive length/2+1 Q15 bins (block-scaled 1/N).
 */
FFTA_Status FFTA_FixedFftQ15(const int16_t* timeInput, uint32_t length,
                             int16_t* outRe, int16_t* outIm,
                             int16_t* workspace, uint32_t workspaceU16);

/*
 * Q31 forward FFT of a real signal (length = power of two, >= 2).
 * outRe/outIm receive length/2+1 Q31 bins (block-scaled 1/N).
 */
FFTA_Status FFTA_FixedFftQ31(const int32_t* timeInput, uint32_t length,
                             int32_t* outRe, int32_t* outIm,
                             int32_t* workspace, uint32_t workspaceU32);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_FFT_FIXED_H */
