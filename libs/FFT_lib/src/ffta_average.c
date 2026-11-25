#include "ffta_average.h"
#include <math.h>

FFTA_Status FFTA_AveragerInitF32(FFTA_AveragerF32* avg,
                                 const FFTA_AveragingConfig* cfg,
                                 float* stateBuffer,
                                 uint32_t length)
{
    if (!avg || !cfg || !stateBuffer) return FFTA_ERR_NULL;
    if (length == 0u) return FFTA_ERR_SIZE;
    avg->config = *cfg;
    avg->state = stateBuffer;
    avg->length = length;
    avg->count = 0u;
    avg->initialized = true;
    return FFTA_AveragerResetF32(avg);
}

FFTA_Status FFTA_AveragerResetF32(FFTA_AveragerF32* avg)
{
    if (!avg) return FFTA_ERR_NULL;
    if (!avg->initialized) return FFTA_ERR_NOT_INITIALIZED;
    for (uint32_t i = 0; i < avg->length; ++i) avg->state[i] = 0.0f;
    avg->count = 0u;
    return FFTA_OK;
}

FFTA_Status FFTA_AveragerProcessF32(FFTA_AveragerF32* avg,
                                    const float* input,
                                    float* output,
                                    uint32_t length)
{
    if (!avg || !input || !output) return FFTA_ERR_NULL;
    if (!avg->initialized) return FFTA_ERR_NOT_INITIALIZED;
    if (length != avg->length) return FFTA_ERR_SIZE;

    if (avg->config.method == FFTA_AVERAGING_NONE) {
        for (uint32_t i = 0; i < length; ++i) output[i] = input[i];
        return FFTA_OK;
    }

    if (avg->count == 0u) {
        for (uint32_t i = 0; i < length; ++i) avg->state[i] = input[i];
        avg->count = 1u;
    } else if (avg->config.method == FFTA_AVERAGING_LINEAR) {
        avg->count++;
        uint32_t m = avg->count;
        if (avg->config.count > 0u && m > avg->config.count) m = avg->config.count;
        for (uint32_t i = 0; i < length; ++i) avg->state[i] += (input[i] - avg->state[i]) / (float)m;
    } else if (avg->config.method == FFTA_AVERAGING_RMS) {
        avg->count++;
        uint32_t m = avg->count;
        if (avg->config.count > 0u && m > avg->config.count) m = avg->config.count;
        for (uint32_t i = 0; i < length; ++i) {
            avg->state[i] = sqrtf((((float)m - 1.0f) * avg->state[i] * avg->state[i] + input[i] * input[i]) / (float)m);
        }
    } else if (avg->config.method == FFTA_AVERAGING_EXPONENTIAL) {
        const float a = avg->config.alpha;
        for (uint32_t i = 0; i < length; ++i) avg->state[i] = a * input[i] + (1.0f - a) * avg->state[i];
    } else if (avg->config.method == FFTA_AVERAGING_PEAK_HOLD) {
        for (uint32_t i = 0; i < length; ++i) if (input[i] > avg->state[i]) avg->state[i] = input[i];
    }

    for (uint32_t i = 0; i < length; ++i) output[i] = avg->state[i];
    return FFTA_OK;
}
