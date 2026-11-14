#include "ffta_fixed_point.h"
#include "ffta_opt.h"
#include <math.h>
#include <stdbool.h>
#include <stdint.h>

/* NaN policy, stated once because it used to differ per function.
 *
 * `clamp_unit` returns NaN for NaN -- every comparison against NaN is
 * false -- and the caller then cast it to an integer, which is
 * undefined. It showed: F32ToQ31(NaN) came back INT32_MIN (full-scale
 * NEGATIVE, the loudest possible sample) while F32ToQ15(NaN) came
 * back 0, from the same input, in the same module.
 *
 * Zero is the policy for both. A NaN carries no amplitude, so the one
 * thing it must not become is a full-scale sample injected into a
 * filter or an FFT. Infinities still clamp to the rails, because an
 * infinity does at least carry a sign and a direction.
 *
 * The array converters refuse non-finite input outright -- see them
 * below -- so this scalar rule is the lenient path, not the only one. */
static float clamp_unit(float x)
{
    if (x != x) return 0.0f;                /* NaN */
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

/* Shifts: three separate pieces of undefined behaviour lived here.
 *
 *   1. `y <<= shift` on a SIGNED type overflows for large counts.
 *      Q15Shift(32767, 31) did not saturate to 32767 -- it returned
 *      -32768, the opposite rail, which is as wrong as a fixed-point
 *      result can be.
 *   2. Shifting a NEGATIVE value left is undefined in C99 regardless
 *      of magnitude (Q31Shift(INT32_MIN, 1) was already relying on it).
 *   3. `-shift` on INT8_MIN is itself undefined, and then shifts by
 *      128 -- past the width of the type.
 *
 * All three are fixed the same way: negate in a WIDER type so
 * INT8_MIN has somewhere to go, clamp the count to the width of the
 * intermediate, and do the left shift in UNSIGNED arithmetic where
 * wrapping is defined. Saturation then happens on the value, which is
 * what a Q-format shift is supposed to promise.
 *
 * A left shift wide enough to lose every significant bit saturates to
 * the rail of the ORIGINAL sign; a right shift wide enough does what
 * an arithmetic shift does, which is 0 for non-negative input and -1
 * for negative input. Both are the limits of the small-count
 * behaviour, so there is no discontinuity at the clamp. */
int16_t FFTA_Q15Shift(int16_t x, int8_t shift)
{
    const int32_t n = (int32_t)shift;           /* widen before negating */
    int32_t y;

    if (n >= 0) {
        if (x == 0) return 0;
        if (n >= 16) return (x > 0) ? (int16_t)32767 : (int16_t)-32768;
        y = (int32_t)((uint32_t)(int32_t)x << (uint32_t)n);
    } else {
        const int32_t r = -n;
        if (r >= 16) return (x < 0) ? (int16_t)-1 : (int16_t)0;
        y = (int32_t)x >> r;
    }
    if (y > 32767) y = 32767;
    if (y < -32768) y = -32768;
    return (int16_t)y;
}

int32_t FFTA_Q31Shift(int32_t x, int8_t shift)
{
    const int32_t n = (int32_t)shift;
    int64_t y;

    if (n >= 0) {
        if (x == 0) return 0;
        if (n >= 32) return (x > 0) ? FFTA_Q31_MAX : FFTA_Q31_MIN;
        y = (int64_t)((uint64_t)(int64_t)x << (uint32_t)n);
    } else {
        const int32_t r = -n;
        if (r >= 32) return (x < 0) ? -1 : 0;
        y = (int64_t)x >> r;
    }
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
    /* No overflow check here, and that is a measured claim rather than
     * an oversight: the largest product is 2^30 (-32768 * -32768), so
     * the int64 accumulator cannot be reached in fewer than
     * 2^63 / 2^30 = 2^33 terms -- more than 8 billion samples, past
     * what `length` can even express as a uint32. The Q31 version
     * below needs three. */
    return FFTA_OK;
}

/* Q31 x Q31 is a Q62 product, so just THREE of them can leave the
 * range of the int64 accumulator: 3 * 2^62 = 13835058055282163712 and
 * INT64_MAX is 9223372036854775807. The old loop added them anyway.
 * Fed three INT32_MIN samples it returned status 0 and an accumulator
 * of -4611686018427387904 -- a wrapped, silently wrong answer with a
 * success code on it, which is the worst of the available outcomes.
 *
 * The addition is now checked BEFORE it happens, in a form that needs
 * no compiler builtin: if the two operands share a sign and the
 * remaining headroom is smaller than the addend, the sum cannot fit.
 * On overflow the accumulator saturates to the rail it was heading
 * for, the result is still written so the caller can see the
 * magnitude, and the status says FFTA_ERR_NUMERIC. */
FFTA_Status FFTA_Q31DotProductQ62(const int32_t* a,
                                  const int32_t* b,
                                  uint32_t length,
                                  int64_t* resultQ62)
{
    int64_t acc = 0;
    bool overflow = false;
    uint32_t i;

    if (!a || !b || !resultQ62) return FFTA_ERR_NULL;

    for (i = 0u; i < length; ++i) {
        const int64_t p = (int64_t)a[i] * (int64_t)b[i];
        if (p > 0 && acc > INT64_MAX - p) {
            acc = INT64_MAX;
            overflow = true;
            break;
        }
        if (p < 0 && acc < INT64_MIN - p) {
            acc = INT64_MIN;
            overflow = true;
            break;
        }
        acc += p;
    }
    *resultQ62 = acc;
    return overflow ? FFTA_ERR_NUMERIC : FFTA_OK;
}

/* The array converters scan before they write.
 *
 * The scalar helpers above have a lenient, documented rule for
 * non-finite input (NaN -> 0, Inf -> the rails) because they have no
 * way to report anything. The array forms DO return a status, so they
 * use it: a buffer containing a NaN is a measurement that went wrong
 * upstream, and quietly turning it into zeros hides that.
 *
 * Validating the whole buffer first -- rather than failing partway --
 * is the same rule the EMC detectors follow: the caller's output
 * array is either fully converted or untouched, never half-written
 * with an error code on top. */
static bool all_finite(const float* v, uint32_t n)
{
    uint32_t i;
    for (i = 0u; i < n; ++i) {
        const float x = v[i];
        if (x != x) return false;                       /* NaN */
        if (x > 3.4028235e38f || x < -3.4028235e38f) return false;
    }
    return true;
}

FFTA_Status FFTA_F32ArrayToQ15(const float* input, int16_t* output, uint32_t length)
{
    uint32_t i;
    if (!input || !output) return FFTA_ERR_NULL;
    if (!all_finite(input, length)) return FFTA_ERR_NUMERIC;
    for (i = 0u; i < length; ++i) output[i] = FFTA_F32ToQ15(input[i]);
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
    uint32_t i;
    if (!input || !output) return FFTA_ERR_NULL;
    if (!all_finite(input, length)) return FFTA_ERR_NUMERIC;
    for (i = 0u; i < length; ++i) output[i] = FFTA_F32ToQ31(input[i]);
    return FFTA_OK;
}

FFTA_Status FFTA_Q31ArrayToF32(const int32_t* input, float* output, uint32_t length)
{
    if (!input || !output) return FFTA_ERR_NULL;
    for (uint32_t i = 0; i < length; ++i) output[i] = FFTA_Q31ToF32(input[i]);
    return FFTA_OK;
}
