#include "ffta_window.h"
#include "ffta_math.h"
#include "ffta_opt.h"
#include <math.h>

static float ffta_window_value_f32(const FFTA_WindowConfig* cfg, uint32_t n, uint32_t N)
{
    const float theta = 2.0f * FFTA_PI_F * (float)n / (float)N; /* periodic FFT window */

    switch (cfg->type) {
    case FFTA_WINDOW_RECTANGULAR:
        return 1.0f;
    case FFTA_WINDOW_HANN:
        return 0.5f - 0.5f * cosf(theta);
    case FFTA_WINDOW_HAMMING:
        return 0.54f - 0.46f * cosf(theta);
    case FFTA_WINDOW_BLACKMAN:
        return 0.42f - 0.5f * cosf(theta) + 0.08f * cosf(2.0f * theta);
    case FFTA_WINDOW_FLATTOP:
        return 1.0f - 1.93f * cosf(theta) + 1.29f * cosf(2.0f * theta)
                    - 0.388f * cosf(3.0f * theta) + 0.0322f * cosf(4.0f * theta);
    case FFTA_WINDOW_KAISER: {
        const float r = (N > 1u) ? ((2.0f * (float)n) / ((float)N - 1.0f) - 1.0f) : 0.0f;
        const float arg = cfg->kaiserBeta * sqrtf(fmaxf(0.0f, 1.0f - r * r));
        return FFTA_BesselI0F32(arg) / FFTA_BesselI0F32(cfg->kaiserBeta);
    }
    case FFTA_WINDOW_GAUSSIAN: {
        const float sigma = cfg->gaussianSigma;
        const float center = ((float)N - 1.0f) * 0.5f;
        const float denom = sigma * center;
        if (denom <= 0.0f) return 1.0f;
        const float z = ((float)n - center) / denom;
        return expf(-0.5f * z * z);
    }
    default:
        return 1.0f;
    }
}

FFTA_Status FFTA_CreateWindowF32(const FFTA_WindowConfig* cfg,
                                 float* window,
                                 uint32_t length,
                                 float* coherentGain,
                                 float* enbwBins)
{
    if (!cfg || !window) return FFTA_ERR_NULL;
    if (length == 0u) return FFTA_ERR_SIZE;

    double sum = 0.0;
    double sumSq = 0.0;
    for (uint32_t n = 0; n < length; ++n) {
        const float value = ffta_window_value_f32(cfg, n, length);
        window[n] = value;
        sum += (double)value;
        sumSq += (double)value * (double)value;
    }

    if (coherentGain) *coherentGain = (float)(sum / (double)length);
    if (enbwBins) {
        if (sum == 0.0) return FFTA_ERR_NUMERIC;
        *enbwBins = (float)(((double)length * sumSq) / (sum * sum));
    }
    return FFTA_OK;
}

FFTA_Status FFTA_ApplyWindowF32(float* samples,
                                const float* window,
                                uint32_t length)
{
    if (!samples || !window) return FFTA_ERR_NULL;
#if FFTA_USE_CMSIS_VECTOR_OPS
    arm_mult_f32(samples, window, samples, length);
#else
    for (uint32_t n = 0; n < length; ++n) samples[n] *= window[n];
#endif
    return FFTA_OK;
}
