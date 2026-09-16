#include "ffta_spectrum.h"
#include "ffta_math.h"
#include "ffta_opt.h"
#include <math.h>

#if FFTA_USE_CMSIS_FAST_ATAN2
#include "arm_math.h"
#endif

uint32_t FFTA_OneSidedLength(uint32_t fftSize)
{
    return (fftSize / 2u) + 1u;
}

float FFTA_BinToFrequency(uint32_t binIndex, uint32_t fftSize, float samplingFrequency)
{
    return ((float)binIndex * samplingFrequency) / (float)fftSize;
}

FFTA_Status FFTA_ComputeMagnitudeF32(const FFTA_Complex32* spectrum,
                                     float* magnitude,
                                     uint32_t length)
{
    if (!spectrum || !magnitude) return FFTA_ERR_NULL;
#if FFTA_USE_CMSIS_VECTOR_OPS
    arm_cmplx_mag_f32((const float32_t*)spectrum, magnitude, length);
#else
    for (uint32_t k = 0; k < length; ++k) {
        magnitude[k] = FFTA_ComplexMagF32(spectrum[k]);
    }
#endif
    return FFTA_OK;
}

FFTA_Status FFTA_ComputePhaseF32(const FFTA_Complex32* spectrum,
                                 float* phase,
                                 uint32_t length)
{
    if (!spectrum || !phase) return FFTA_ERR_NULL;
#if FFTA_USE_CMSIS_FAST_ATAN2
    /* CMSIS polynomial atan2: much faster than libm atan2f on Cortex-M
     * (libm atan2f is a software implementation even with FPU present).
     * Accuracy ~1e-4 rad — opt-in via FFTA_USE_CMSIS_FAST_ATAN2. */
    for (uint32_t k = 0; k < length; ++k) {
        float a;
        arm_atan2_f32(spectrum[k].im, spectrum[k].re, &a);
        phase[k] = a;
    }
#else
    for (uint32_t k = 0; k < length; ++k) {
        phase[k] = FFTA_ComplexPhaseF32(spectrum[k]);
    }
#endif
    return FFTA_OK;
}

FFTA_Status FFTA_NormalizeOneSidedAmplitudeF32(float* magnitude,
                                               uint32_t fftSize,
                                               float coherentGain,
                                               FFTA_AmplitudeUnit unit)
{
    if (!magnitude) return FFTA_ERR_NULL;
    if (fftSize == 0u || coherentGain == 0.0f) return FFTA_ERR_BAD_CONFIG;
    if (unit == FFTA_AMPLITUDE_RAW) return FFTA_OK;

    const uint32_t bins = FFTA_OneSidedLength(fftSize);
    const float inv = 1.0f / ((float)fftSize * coherentGain);
#if FFTA_USE_CMSIS_VECTOR_OPS
    if (unit == FFTA_AMPLITUDE_PEAK) {
        arm_scale_f32(magnitude, 2.0f * inv, magnitude, bins);
        magnitude[0] *= 0.5f;
        if ((fftSize % 2u) == 0u) magnitude[fftSize / 2u] *= 0.5f;
        return FFTA_OK;
    }
#endif
    for (uint32_t k = 0; k < bins; ++k) {
        float scale = inv;
        const bool isDc = (k == 0u);
        const bool isNyquist = ((fftSize % 2u) == 0u) && (k == (fftSize / 2u));
        if (!isDc && !isNyquist) scale *= 2.0f;
        magnitude[k] *= scale;
        if (unit == FFTA_AMPLITUDE_RMS && !isDc) {
            magnitude[k] *= 0.7071067811865475f;
        }
    }
    return FFTA_OK;
}
