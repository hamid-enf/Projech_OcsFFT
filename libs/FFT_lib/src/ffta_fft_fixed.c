/*
 * Fixed-point FFT kernels (stage 5.6) — see include/ffta_fft_fixed.h for
 * the numerical contract (block scaling 1/N, saturating adds, truncating
 * shifts, twiddles from the same double sin/cos source as the reference).
 */

#include "ffta_fft_fixed.h"
#include "ffta_fixed_point.h"
#include <math.h>

#ifndef M_PI
#define M_PI 3.14159265358979323846
#endif

uint32_t FFTA_FixedFftQ15WorkspaceU16(uint32_t length)
{
    return 3u * length;
}

uint32_t FFTA_FixedFftQ31WorkspaceU32(uint32_t length)
{
    return 3u * length;
}

static int fft_fixed_is_pow2(uint32_t n)
{
    return n >= 2u && (n & (n - 1u)) == 0u;
}

/* ------------------------------------------------------------------ */
/* Q15                                                                  */
/* ------------------------------------------------------------------ */

static int16_t fft_fixed_sat16(int32_t v)
{
    if (v > 32767) return (int16_t)32767;
    if (v < -32768) return (int16_t)-32768;
    return (int16_t)v;
}

FFTA_Status FFTA_FixedFftQ15(const int16_t* timeInput, uint32_t length,
                             int16_t* outRe, int16_t* outIm,
                             int16_t* workspace, uint32_t workspaceU16)
{
    if (!timeInput || !outRe || !outIm || !workspace) return FFTA_ERR_NULL;
    if (!fft_fixed_is_pow2(length)) return FFTA_ERR_SIZE;
    if (workspaceU16 < 3u * length) return FFTA_ERR_SIZE;

    const uint32_t n = length;
    const uint32_t half = n / 2u;
    int16_t* re = workspace;
    int16_t* im = workspace + n;
    int16_t* twRe = workspace + 2u * n;
    int16_t* twIm = twRe + half;

    /* Twiddles W[k] = exp(-2*pi*i*k/N), quantized to Q15. */
    for (uint32_t k = 0; k < half; ++k) {
        const double a = -2.0 * M_PI * (double)k / (double)n;
        twRe[k] = FFTA_F32ToQ15((float)cos(a));
        twIm[k] = FFTA_F32ToQ15((float)sin(a));
    }

    /* Bit-reversed load of the real input; imaginary part starts at 0. */
    for (uint32_t i = 0; i < n; ++i) {
        uint32_t r = 0u;
        uint32_t x = i;
        for (uint32_t b = n >> 1; b > 0u; b >>= 1) {
            r = (r << 1) | (x & 1u);
            x >>= 1;
        }
        re[r] = timeInput[i];
        im[r] = 0;
    }

    /* In-place DIT stages. Every stage halves its outputs (block scaling,
     * total 1/N); products are Q30 combined in 64-bit — no overflow. */
    for (uint32_t m = 2u; m <= n; m <<= 1) {
        const uint32_t mh = m / 2u;
        const uint32_t step = n / m;
        for (uint32_t k = 0u; k < n; k += m) {
            for (uint32_t j = 0u; j < mh; ++j) {
                const int32_t wr = twRe[j * step];
                const int32_t wi = twIm[j * step];
                const int32_t xr = re[k + j + mh];
                const int32_t xi = im[k + j + mh];
                const int64_t tr = (int64_t)wr * xr - (int64_t)wi * xi;
                const int64_t ti = (int64_t)wr * xi + (int64_t)wi * xr;
                const int32_t ar = re[k + j];
                const int32_t ai = im[k + j];
                re[k + j]      = fft_fixed_sat16((int32_t)((ar + (tr >> 15)) >> 1));
                im[k + j]      = fft_fixed_sat16((int32_t)((ai + (ti >> 15)) >> 1));
                re[k + j + mh] = fft_fixed_sat16((int32_t)((ar - (tr >> 15)) >> 1));
                im[k + j + mh] = fft_fixed_sat16((int32_t)((ai - (ti >> 15)) >> 1));
            }
        }
    }

    /* One-sided output: bins 0..N/2 inclusive. */
    for (uint32_t k = 0u; k <= half; ++k) {
        outRe[k] = re[k];
        outIm[k] = im[k];
    }
    return FFTA_OK;
}

/* ------------------------------------------------------------------ */
/* Q31                                                                  */
/* ------------------------------------------------------------------ */

/* Saturating 64-bit add/sub: the Q31 butterfly products reach +-2^62 and
 * their combination can touch the int64 boundary on pathological
 * full-scale inputs — saturate instead of wrapping (documented contract). */
static int64_t fft_fixed_sat_add64(int64_t a, int64_t b)
{
    if (b > 0 && a > INT64_MAX - b) return INT64_MAX;
    if (b < 0 && a < INT64_MIN - b) return INT64_MIN;
    return a + b;
}

static int64_t fft_fixed_sat_sub64(int64_t a, int64_t b)
{
    if (b < 0 && a > INT64_MAX + b) return INT64_MAX;
    if (b > 0 && a < INT64_MIN + b) return INT64_MIN;
    return a - b;
}

static int32_t fft_fixed_sat32(int64_t v)
{
    if (v > INT32_MAX) return INT32_MAX;
    if (v < INT32_MIN) return INT32_MIN;
    return (int32_t)v;
}

FFTA_Status FFTA_FixedFftQ31(const int32_t* timeInput, uint32_t length,
                             int32_t* outRe, int32_t* outIm,
                             int32_t* workspace, uint32_t workspaceU32)
{
    if (!timeInput || !outRe || !outIm || !workspace) return FFTA_ERR_NULL;
    if (!fft_fixed_is_pow2(length)) return FFTA_ERR_SIZE;
    if (workspaceU32 < 3u * length) return FFTA_ERR_SIZE;

    const uint32_t n = length;
    const uint32_t half = n / 2u;
    int32_t* re = workspace;
    int32_t* im = workspace + n;
    int32_t* twRe = workspace + 2u * n;
    int32_t* twIm = twRe + half;

    for (uint32_t k = 0; k < half; ++k) {
        const double a = -2.0 * M_PI * (double)k / (double)n;
        twRe[k] = FFTA_F32ToQ31((float)cos(a));
        twIm[k] = FFTA_F32ToQ31((float)sin(a));
    }

    for (uint32_t i = 0; i < n; ++i) {
        uint32_t r = 0u;
        uint32_t x = i;
        for (uint32_t b = n >> 1; b > 0u; b >>= 1) {
            r = (r << 1) | (x & 1u);
            x >>= 1;
        }
        re[r] = timeInput[i];
        im[r] = 0;
    }

    /* Products are Q62 combined in saturating 64-bit; block scaling 1/N. */
    for (uint32_t m = 2u; m <= n; m <<= 1) {
        const uint32_t mh = m / 2u;
        const uint32_t step = n / m;
        for (uint32_t k = 0u; k < n; k += m) {
            for (uint32_t j = 0u; j < mh; ++j) {
                const int64_t wr = twRe[j * step];
                const int64_t wi = twIm[j * step];
                const int64_t xr = re[k + j + mh];
                const int64_t xi = im[k + j + mh];
                const int64_t tr = fft_fixed_sat_sub64(wr * xr, wi * xi);
                const int64_t ti = fft_fixed_sat_add64(wr * xi, wi * xr);
                const int64_t ar = re[k + j];
                const int64_t ai = im[k + j];
                re[k + j]      = fft_fixed_sat32((ar + (tr >> 31)) >> 1);
                im[k + j]      = fft_fixed_sat32((ai + (ti >> 31)) >> 1);
                re[k + j + mh] = fft_fixed_sat32((ar - (tr >> 31)) >> 1);
                im[k + j + mh] = fft_fixed_sat32((ai - (ti >> 31)) >> 1);
            }
        }
    }

    for (uint32_t k = 0u; k <= half; ++k) {
        outRe[k] = re[k];
        outIm[k] = im[k];
    }
    return FFTA_OK;
}
