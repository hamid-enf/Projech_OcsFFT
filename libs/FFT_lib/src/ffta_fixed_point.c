#include "ffta_fixed_point.h"
#include "ffta_opt.h"
#include <math.h>

static float clamp_unit(float x)
{
    if (x <= -1.0f) return -1.0f;
    if (x >= 0.9999999995343387f) return 0.9999999995343387f;
    return x;
}

int16_t FFTA_F32ToQ15(float x)
{
    const float y = clamp_unit(x) * 32768.0f;
    int32_t q = (int32_t)lrintf(y);
    if (q > 32767) q = 32767;
    if (q < -32768) q = -32768;
    return (int16_t)q;
}

float FFTA_Q15ToF32(int16_t x)
{
    return (float)x / 32768.0f;
}

int32_t FFTA_F32ToQ31(float x)
{
    const double y = (double)clamp_unit(x) * 2147483648.0;
    double r = nearbyint(y);
    if (r > 2147483647.0) r = 2147483647.0;
    if (r < -2147483648.0) r = -2147483648.0;
    return (int32_t)r;
}

float FFTA_Q31ToF32(int32_t x)
{
    return (float)((double)x / 2147483648.0);
}

int16_t FFTA_Q15Mul(int16_t a, int16_t b)
{
    int32_t y = (int32_t)a * (int32_t)b;
    y = (y + (1 << 14)) >> 15;
    if (y > 32767) y = 32767;
    if (y < -32768) y = -32768;
    return (int16_t)y;
}

int32_t FFTA_Q31Mul(int32_t a, int32_t b)
{
    int64_t y = (int64_t)a * (int64_t)b;
    y = (y + ((int64_t)1 << 30)) >> 31;
    if (y > 2147483647LL) y = 2147483647LL;
    if (y < (-2147483647LL - 1LL)) y = -2147483648LL;
    return (int32_t)y;
}

int16_t FFTA_Q15Shift(int16_t x, int8_t shift)
{
    int32_t y = x;
    if (shift >= 0) y <<= shift;
    else y >>= (-shift);
    if (y > 32767) y = 32767;
    if (y < -32768) y = -32768;
    return (int16_t)y;
}

int32_t FFTA_Q31Shift(int32_t x, int8_t shift)
{
    int64_t y = x;
    if (shift >= 0) y <<= shift;
    else y >>= (-shift);
    if (y > 2147483647LL) y = 2147483647LL;
    if (y < (-2147483647LL - 1LL)) y = -2147483648LL;
    return (int32_t)y;
}


FFTA_Status FFTA_Q15DotProductQ30(const int16_t* a,
                                  const int16_t* b,
                                  uint32_t length,
                                  int64_t* resultQ30)
{
    if (!a || !b || !resultQ30) return FFTA_ERR_NULL;
    int64_t acc = 0;
    uint32_t i = 0u;
#if FFTA_HAS_ARM_DSP_INTRINSICS
    for (; i + 1u < length; i += 2u) {
        const uint32_t pa = ((uint32_t)(uint16_t)a[i]) | ((uint32_t)(uint16_t)a[i + 1u] << 16);
        const uint32_t pb = ((uint32_t)(uint16_t)b[i]) | ((uint32_t)(uint16_t)b[i + 1u] << 16);
        acc += (int32_t)__SMLAD(pa, pb, 0);
    }
#endif
    for (; i < length; ++i) {
        acc += (int32_t)a[i] * (int32_t)b[i];
    }
    *resultQ30 = acc;
    return FFTA_OK;
}

FFTA_Status FFTA_Q31DotProductQ62(const int32_t* a,
                                  const int32_t* b,
                                  uint32_t length,
                                  int64_t* resultQ62)
{
    if (!a || !b || !resultQ62) return FFTA_ERR_NULL;
    int64_t acc = 0;
    for (uint32_t i = 0u; i < length; ++i) {
        acc += (int64_t)a[i] * (int64_t)b[i];
    }
    *resultQ62 = acc;
    return FFTA_OK;
}

FFTA_Status FFTA_F32ArrayToQ15(const float* input, int16_t* output, uint32_t length)
{
    if (!input || !output) return FFTA_ERR_NULL;
    for (uint32_t i = 0; i < length; ++i) output[i] = FFTA_F32ToQ15(input[i]);
    return FFTA_OK;
}

FFTA_Status FFTA_Q15ArrayToF32(const int16_t* input, float* output, uint32_t length)
{
    if (!input || !output) return FFTA_ERR_NULL;
    for (uint32_t i = 0; i < length; ++i) output[i] = FFTA_Q15ToF32(input[i]);
    return FFTA_OK;
}

FFTA_Status FFTA_F32ArrayToQ31(const float* input, int32_t* output, uint32_t length)
{
    if (!input || !output) return FFTA_ERR_NULL;
    for (uint32_t i = 0; i < length; ++i) output[i] = FFTA_F32ToQ31(input[i]);
    return FFTA_OK;
}

FFTA_Status FFTA_Q31ArrayToF32(const int32_t* input, float* output, uint32_t length)
{
    if (!input || !output) return FFTA_ERR_NULL;
    for (uint32_t i = 0; i < length; ++i) output[i] = FFTA_Q31ToF32(input[i]);
    return FFTA_OK;
}
