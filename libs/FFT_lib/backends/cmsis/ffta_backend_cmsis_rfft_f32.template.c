/*
 * Template only. Do not compile directly until CMSIS-DSP is available.
 * Adapter goal:
 *   CMSIS arm_rfft_fast_f32 packed output -> FFTA_Complex32 one-sided spectrum
 */

#include "ffta_fft.h"

#ifdef FFTA_USE_CMSIS_DSP
#include "arm_math.h"

typedef struct {
    arm_rfft_fast_instance_f32 instance;
    float* cmsisPacked; /* length N, supplied by work memory */
} FFTA_CmsisRfftF32State;

/* Production implementation steps:
 * 1. arm_rfft_fast_init_f32(&state->instance, cfg->fftSize)
 * 2. arm_rfft_fast_f32(&state->instance, input, state->cmsisPacked, 0)
 * 3. Convert CMSIS packed layout to FFTA_Complex32 one-sided:
 *      out[0]     = DC + j0
 *      out[N/2]   = Nyquist + j0
 *      out[k]     = packed pair for 1 <= k < N/2
 * 4. Validate with golden vectors against portable reference.
 */

#endif /* FFTA_USE_CMSIS_DSP */
