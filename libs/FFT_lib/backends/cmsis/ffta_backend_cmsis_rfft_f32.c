/*
 * CMSIS-DSP RFFT F32 backend.
 *
 * Compile this file only when CMSIS-DSP is available and define:
 *     FFTA_USE_CMSIS_DSP
 *
 * The backend hides arm_rfft_fast_f32 packed layout and exposes the project
 * standard one-sided FFTA_Complex32 representation.
 */

#include "ffta_backend_cmsis.h"
#include "ffta_spectrum.h"

#ifdef FFTA_USE_CMSIS_DSP
#include "arm_math.h"

static FFTA_Status cmsis_init(FFTA_FftBackendF32* backend, const FFTA_Config* cfg)
{
    if (!backend || !backend->state || !cfg) return FFTA_ERR_NULL;
    FFTA_CmsisRfftF32State* s = (FFTA_CmsisRfftF32State*)backend->state;
    /* R692 N-1: the FORWARD path needs 2N floats (input copy + packed
     * output, which must not alias), and that is checked per call down
     * in cmsis_forward_real. Checking only N here meant a caller with an
     * N-float buffer got FFTA_OK from init and then FFTA_ERR_SIZE from
     * every single transform -- an engine that reports healthy and never
     * produces a frame. Demand the real figure at init. */
    if (!s->packed || s->packedLength < 2u * cfg->fftSize) return FFTA_ERR_SIZE;
    arm_status st = arm_rfft_fast_init_f32(&s->instance, cfg->fftSize);
    if (st != ARM_MATH_SUCCESS) return FFTA_ERR_UNSUPPORTED;
    s->fftSize = cfg->fftSize;
    return FFTA_OK;
}

static void cmsis_packed_to_standard(const float* packed, FFTA_Complex32* out, uint32_t N)
{
    const uint32_t half = N / 2u;
    out[0].re = packed[0];
    out[0].im = 0.0f;
    out[half].re = packed[1];
    out[half].im = 0.0f;
    for (uint32_t k = 1u; k < half; ++k) {
        out[k].re = packed[2u * k];
        out[k].im = packed[2u * k + 1u];
    }
}

static void standard_to_cmsis_packed(const FFTA_Complex32* in, float* packed, uint32_t N)
{
    const uint32_t half = N / 2u;
    packed[0] = in[0].re;
    packed[1] = in[half].re;
    for (uint32_t k = 1u; k < half; ++k) {
        packed[2u * k] = in[k].re;
        packed[2u * k + 1u] = in[k].im;
    }
}

static FFTA_Status cmsis_forward_real(FFTA_FftBackendF32* backend,
                                      const float* timeInput,
                                      uint32_t length,
                                      FFTA_Complex32* spectrumOut,
                                      uint32_t spectrumLength)
{
    if (!backend || !backend->state || !timeInput || !spectrumOut) return FFTA_ERR_NULL;
    FFTA_CmsisRfftF32State* s = (FFTA_CmsisRfftF32State*)backend->state;
    if (length != s->fftSize || spectrumLength < FFTA_OneSidedLength(length)) return FFTA_ERR_SIZE;
    if (s->packedLength < 2u * length) return FFTA_ERR_SIZE;
    /* Stage-5.6 sandbox catches, two CMSIS in-place rules:
     *   1) the internal CFFT runs IN PLACE on the input buffer, so the
     *      caller's memory must never be passed directly (the pipeline's
     *      work.time is re-read after the FFT);
     *   2) the forward's input and output pointers must NOT alias (the
     *      merge stage writes the packed output while still reading the
     *      complex spectrum -> 57% mirror-bin corruption when they do).
     * Scratch layout: [ A: N floats input copy ][ B: N floats packed out ]. */
    float* a = s->packed;
    float* b = s->packed + length;
    for (uint32_t i = 0u; i < length; ++i) {
        a[i] = timeInput[i];
    }
    arm_rfft_fast_f32(&s->instance, a, b, 0);
    cmsis_packed_to_standard(b, spectrumOut, length);
    return FFTA_OK;
}

static FFTA_Status cmsis_inverse_real(FFTA_FftBackendF32* backend,
                                      const FFTA_Complex32* spectrumInput,
                                      uint32_t spectrumLength,
                                      float* timeOutput,
                                      uint32_t length)
{
    if (!backend || !backend->state || !spectrumInput || !timeOutput) return FFTA_ERR_NULL;
    FFTA_CmsisRfftF32State* s = (FFTA_CmsisRfftF32State*)backend->state;
    if (length != s->fftSize || spectrumLength < FFTA_OneSidedLength(length)) return FFTA_ERR_SIZE;
    standard_to_cmsis_packed(spectrumInput, s->packed, length);
    arm_rfft_fast_f32(&s->instance, s->packed, timeOutput, 1);
    return FFTA_OK;   /* inverse includes the 1/N scale (ref contract) */
}

FFTA_Status FFTA_BackendCmsisRfftF32_InitWithState(FFTA_FftBackendF32* backend,
                                                   const FFTA_Config* cfg,
                                                   FFTA_CmsisRfftF32State* state,
                                                   float* packedBuffer,
                                                   uint32_t packedLength)
{
    if (!backend || !cfg || !state || !packedBuffer) return FFTA_ERR_NULL;
    state->packed = packedBuffer;
    state->packedLength = packedLength;
    state->fftSize = cfg->fftSize;
    backend->init = cmsis_init;
    backend->forwardReal = cmsis_forward_real;
    backend->inverseReal = cmsis_inverse_real;
    backend->state = state;
    return cmsis_init(backend, cfg);
}

#endif /* FFTA_USE_CMSIS_DSP */
