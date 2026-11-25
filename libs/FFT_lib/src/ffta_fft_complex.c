/* =====================================================================
 * ffta_fft_complex.c - the COMPLEX transform the library was missing.
 *
 * Before v3 the only portable transform here was the O(N^2) reference
 * DFT in ffta_fft_ref_f32.c, and there was no complex IFFT at all -
 * FFTA_IFFTRealF32 could only invert a one-sided REAL spectrum through
 * a backend that implements inverseReal. That blocked:
 *   - analytic-signal / envelope work (needs a full complex IFFT),
 *   - round-tripping an EDITED complex spectrum,
 *   - I/Q input of any kind,
 *   - cepstrum (needs forward, log, then inverse).
 *
 * This is an in-place iterative radix-2 Cooley-Tukey, decimation in
 * time. Twiddles are evaluated once per (stage, j) in DOUBLE and
 * reused across the groups of that stage, so the whole N=4096
 * transform costs about N trig evaluations, not N log N, and the
 * accumulated phase error stays near the float32 floor.
 *
 * No heap, no static state, no tables: safe to call from an ISR on a
 * caller-owned buffer, and re-entrant.
 * ===================================================================== */

#include "ffta_fft.h"
#include "ffta_ifft.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

#ifdef FFTA_USE_CMSIS_DSP
#include "arm_math.h"

/* THE CAST BELOW IS ONLY LEGAL IF THIS HOLDS.
 * CMSIS takes interleaved [re0,im0,re1,im1,...] float32; FFTA_Complex32
 * is {float re; float im;}. Those are the same bytes on every sane ABI
 * - but "every sane ABI" is an assumption, and a silent padding byte
 * would turn the whole transform into garbage rather than a compile
 * error. So it is checked, not assumed. */
typedef char ffta_complex32_is_two_packed_floats[
    (sizeof(FFTA_Complex32) == 2u * sizeof(float)) ? 1 : -1];
#endif

#ifndef FFTA_PI_D
#define FFTA_PI_D 3.14159265358979323846
#endif

/* in-place bit-reversal permutation */
static void bit_reverse(FFTA_Complex32* a, uint32_t n)
{
    uint32_t j = 0u;
    for (uint32_t i = 1u; i < n; ++i) {
        uint32_t bit = n >> 1;
        for (; (j & bit) != 0u; bit >>= 1) j &= ~bit;
        j |= bit;
        if (i < j) {
            const FFTA_Complex32 t = a[i];
            a[i] = a[j];
            a[j] = t;
        }
    }
}

static FFTA_Status fft_core(FFTA_Complex32* a, uint32_t n, int sign)
{
    if (!a) return FFTA_ERR_NULL;
    if (n == 0u || !FFTA_IsPowerOfTwo(n)) return FFTA_ERR_SIZE;
    if (n == 1u) return FFTA_OK;

    bit_reverse(a, n);

    for (uint32_t len = 2u; len <= n; len <<= 1) {
        const uint32_t half = len >> 1;
        const double base = (double)sign * 2.0 * FFTA_PI_D / (double)len;
        for (uint32_t j = 0; j < half; ++j) {
            const double ang = base * (double)j;
            const float wr = (float)cos(ang);
            const float wi = (float)sin(ang);
            for (uint32_t i = j; i < n; i += len) {
                FFTA_Complex32* u = &a[i];
                FFTA_Complex32* v = &a[i + half];
                const float vr = v->re * wr - v->im * wi;
                const float vi = v->re * wi + v->im * wr;
                v->re = u->re - vr;
                v->im = u->im - vi;
                u->re += vr;
                u->im += vi;
            }
        }
    }
    return FFTA_OK;
}

/* ---------------------------------------------------------------------
 * THE FAST PATH.
 *
 * The portable core above is a correct radix-2 and it is what a build
 * without CMSIS gets. It is NOT what the board should run: arm_cfft_f32
 * is radix-4/radix-8 with precomputed twiddle tables and, on a
 * Cortex-M4F/M7, roughly a quarter of the work per point. That matters
 * most for the wavelet transform, which runs one complex FFT per scale
 * - 33 transforms of length 4096 for a 32-scale scalogram - and for
 * the cepstrum and envelope paths, which transform twice per call.
 *
 * Two CMSIS facts this code depends on, both verified against the
 * vendored sources rather than remembered:
 *
 *   1. arm_cfft_f32 with ifftFlag=1 ALREADY multiplies by 1/N
 *      (onebyfftLen in arm_cfft_f32.c). Applying the library's own
 *      1/N on top would scale every inverse by 1/N^2 - a bug that
 *      would look like "the IFFT is just very quiet" and pass any
 *      test that only checks shape.
 *
 *   2. CMSIS-DSP ships CFFT twiddle tables up to 4096 points only.
 *      arm_cfft_init_f32 reports ARM_MATH_ARGUMENT_ERROR above that,
 *      so the portable core stays in the build as the fallback - the
 *      CWT legitimately asks for 8192 on long records.
 * ------------------------------------------------------------------ */

FFTA_Status FFTA_FftComplexF32(FFTA_Complex32* data, uint32_t n)
{
#ifdef FFTA_USE_CMSIS_DSP
    if (data != NULL && n >= 16u && n <= 4096u && FFTA_IsPowerOfTwo(n)) {
        arm_cfft_instance_f32 inst;
        if (arm_cfft_init_f32(&inst, (uint16_t)n) == ARM_MATH_SUCCESS) {
            arm_cfft_f32(&inst, (float32_t*)data, 0u, 1u);
            return FFTA_OK;
        }
    }
#endif
    return fft_core(data, n, -1);
}

FFTA_Status FFTA_InverseComplexF32(FFTA_Complex32* data, uint32_t n)
{
#ifdef FFTA_USE_CMSIS_DSP
    if (data != NULL && n >= 16u && n <= 4096u && FFTA_IsPowerOfTwo(n)) {
        arm_cfft_instance_f32 inst;
        if (arm_cfft_init_f32(&inst, (uint16_t)n) == ARM_MATH_SUCCESS) {
            /* CMSIS applies the 1/N itself - see note 1 above. */
            arm_cfft_f32(&inst, (float32_t*)data, 1u, 1u);
            return FFTA_OK;
        }
    }
#endif
    {
        const FFTA_Status st = fft_core(data, n, +1);
        if (st != FFTA_OK) return st;
        const float inv = 1.0f / (float)n;
        for (uint32_t i = 0; i < n; ++i) {
            data[i].re *= inv;
            data[i].im *= inv;
        }
    }
    return FFTA_OK;
}

FFTA_Status FFTA_ForwardRealF32(const float* timeInput,
                                FFTA_Complex32* spectrumOut,
                                uint32_t length,
                                float* scratch)
{
    (void)scratch;  /* kept for signature stability / future split-radix */
    if (!timeInput || !spectrumOut) return FFTA_ERR_NULL;
    if (length == 0u || !FFTA_IsPowerOfTwo(length)) return FFTA_ERR_SIZE;

    for (uint32_t n = 0; n < length; ++n) {
        spectrumOut[n].re = timeInput[n];
        spectrumOut[n].im = 0.0f;
    }
    return FFTA_FftComplexF32(spectrumOut, length);
}

FFTA_Status FFTA_InverseRealFromComplexF32(FFTA_Complex32* spectrum,
                                           float* timeOutput,
                                           uint32_t length)
{
    if (!spectrum || !timeOutput) return FFTA_ERR_NULL;
    const FFTA_Status st = FFTA_InverseComplexF32(spectrum, length);
    if (st != FFTA_OK) return st;
    for (uint32_t n = 0; n < length; ++n) timeOutput[n] = spectrum[n].re;
    return FFTA_OK;
}

/* ---------------------------------------------------------------------
 * Real cepstrum:  c[n] = IFFT( log |FFT(x)| ).
 *
 * The gearbox/motor diagnostic: a spectrum full of evenly spaced
 * sidebands (gear mesh modulated by shaft rate, or a switching carrier
 * modulated by the line) collapses to a SINGLE peak in the cepstrum at
 * the "quefrency" 1/spacing. It is also how echo and rub periodicity
 * are found. Needs the complex IFFT above, which is why it could not
 * exist before.
 *
 * `work` must hold `length` complex entries. The output `cepstrum` is
 * `length` floats; peaks are indexed in SAMPLES (quefrency), so the
 * period in seconds is index/sampleRate.
 * ------------------------------------------------------------------ */
FFTA_Status FFTA_RealCepstrumF32(const float* timeInput,
                                 float* cepstrum,
                                 uint32_t length,
                                 FFTA_Complex32* work)
{
    if (!timeInput || !cepstrum || !work) return FFTA_ERR_NULL;
    if (length == 0u || !FFTA_IsPowerOfTwo(length)) return FFTA_ERR_SIZE;

    FFTA_Status st = FFTA_ForwardRealF32(timeInput, work, length, NULL);
    if (st != FFTA_OK) return st;

    /* log magnitude, floored so silence cannot produce -inf */
    for (uint32_t k = 0; k < length; ++k) {
        const float m = sqrtf(work[k].re * work[k].re + work[k].im * work[k].im);
        work[k].re = logf((m > 1e-20f) ? m : 1e-20f);
        work[k].im = 0.0f;
    }

    st = FFTA_InverseComplexF32(work, length);
    if (st != FFTA_OK) return st;

    for (uint32_t n = 0; n < length; ++n) cepstrum[n] = work[n].re;
    return FFTA_OK;
}
