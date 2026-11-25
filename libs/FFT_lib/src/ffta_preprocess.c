#include "ffta_preprocess.h"
#include "ffta_opt.h"
#include <stddef.h>

FFTA_Status FFTA_CopyF32(const float* input, float* output, uint32_t length)
{
    if (!input || !output) return FFTA_ERR_NULL;
#if FFTA_USE_CMSIS_VECTOR_OPS
    arm_copy_f32(input, output, length);
#else
    for (uint32_t i = 0; i < length; ++i) output[i] = input[i];
#endif
    return FFTA_OK;
}

FFTA_Status FFTA_RemoveDcF32(float* samples, uint32_t length, float* removedMean)
{
    if (!samples) return FFTA_ERR_NULL;
    if (length == 0u) return FFTA_ERR_SIZE;

    float mean;
#if FFTA_USE_CMSIS_VECTOR_OPS && FFTA_USE_FAST_F32_ACCUM
    arm_mean_f32(samples, length, &mean);
#else
    double sum = 0.0;
    for (uint32_t i = 0; i < length; ++i) sum += (double)samples[i];
    mean = (float)(sum / (double)length);
#endif

#if FFTA_USE_CMSIS_VECTOR_OPS
    arm_offset_f32(samples, -mean, samples, length);
#else
    for (uint32_t i = 0; i < length; ++i) samples[i] -= mean;
#endif
    if (removedMean) *removedMean = mean;
    return FFTA_OK;
}

FFTA_Status FFTA_DetrendLinearF32(float* samples, uint32_t length, float* slope, float* intercept)
{
    if (!samples) return FFTA_ERR_NULL;
    if (length < 2u) return FFTA_ERR_SIZE;

    /* Least-squares fit x[n] ~= a*n + b, computed with double accumulators. */
    const double N = (double)length;
    double sumN = 0.0, sumN2 = 0.0, sumX = 0.0, sumNX = 0.0;

    for (uint32_t n = 0; n < length; ++n) {
        const double nd = (double)n;
        const double xd = (double)samples[n];
        sumN += nd;
        sumN2 += nd * nd;
        sumX += xd;
        sumNX += nd * xd;
    }

    const double denom = (N * sumN2) - (sumN * sumN);
    if (denom == 0.0) return FFTA_ERR_NUMERIC;

    const double a = ((N * sumNX) - (sumN * sumX)) / denom;
    const double b = (sumX - (a * sumN)) / N;

    for (uint32_t n = 0; n < length; ++n) {
        samples[n] -= (float)((a * (double)n) + b);
    }

    if (slope) *slope = (float)a;
    if (intercept) *intercept = (float)b;
    return FFTA_OK;
}
