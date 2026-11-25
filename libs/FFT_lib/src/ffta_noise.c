#include "ffta_noise.h"
#include "ffta_opt.h"
#include <math.h>

FFTA_Status FFTA_EstimateNoiseFloorMeanF32(const float* magnitude,
                                           uint32_t length,
                                           const bool* excludeMask,
                                           float* noiseFloor)
{
    if (!magnitude || !noiseFloor) return FFTA_ERR_NULL;
    if (length == 0u) return FFTA_ERR_SIZE;

#if FFTA_USE_FAST_F32_ACCUM
    /* Fast path: F32 accumulation (opt-in via FFTA_USE_FAST_F32_ACCUM).
     * Slightly less accurate for large arrays, ~2x faster on Cortex-M. */
    float sum = 0.0f;
    uint32_t count = 0u;
    for (uint32_t k = 0; k < length; ++k) {
        if (excludeMask && excludeMask[k]) continue;
        if (!isfinite(magnitude[k])) continue;
        sum += magnitude[k];
        ++count;
    }
    *noiseFloor = (count > 0u) ? (sum / (float)count) : 0.0f;
#else
    double sum = 0.0;
    uint32_t count = 0u;
    for (uint32_t k = 0; k < length; ++k) {
        if (excludeMask && excludeMask[k]) continue;
        if (!isfinite(magnitude[k])) continue;
        sum += (double)magnitude[k];
        ++count;
    }
    *noiseFloor = (count > 0u) ? (float)(sum / (double)count) : 0.0f;
#endif
    return FFTA_OK;
}
