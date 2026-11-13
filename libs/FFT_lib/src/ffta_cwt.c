/* =====================================================================
 * ffta_cwt.c - the Morlet continuous wavelet transform.
 * See ffta_cwt.h for the contract; this file is the arithmetic.
 *
 * It is a deliberate mirror of the C# CwtAnalysis so the two stacks
 * answer the same. Where the C# runs double, this runs float32 (the
 * library's law) - the ridge positions, which are argmax results, are
 * unaffected by that, and the magnitudes agree to float precision.
 * ===================================================================== */

#include <math.h>
#include <string.h>

#include "ffta_cwt.h"
#include "ffta_fft.h"
#include "ffta_ifft.h"
#include "ffta_math.h"

/* The Gaussian truncation point: exp(-0.5*t^2) = 1e-4 at
 * t = sqrt(2*ln(1e4)) ~= 4.29193. Past that the kernel contributes
 * less than one part in 1e4 and the taps cost real time. */
#define FFTA_CWT_TRUNC 4.2919318f

uint32_t FFTA_CwtScaleCount(uint32_t octaves, uint32_t voices)
{
    if (octaves < 1u || octaves > FFTA_CWT_MAX_OCTAVES) return 0u;
    if (voices  < 1u || voices  > FFTA_CWT_MAX_VOICES)  return 0u;
    return octaves * voices;
}

uint32_t FFTA_CwtKernelHalf(float scaleSamples)
{
    if (!(scaleSamples > 0.0f)) return 0u;
    return (uint32_t)ceilf(scaleSamples * FFTA_CWT_TRUNC);
}

/* a = 4 * 2^(m/voices) */
static float cwt_scale_of(uint32_t m, uint32_t voices)
{
    return 4.0f * powf(2.0f, (float)m / (float)voices);
}

static float cwt_largest_scale(uint32_t octaves, uint32_t voices)
{
    const uint32_t count = FFTA_CwtScaleCount(octaves, voices);
    if (count == 0u) return 0.0f;
    return cwt_scale_of(count - 1u, voices);
}

uint32_t FFTA_CwtMinimumSamples(uint32_t octaves, uint32_t voices)
{
    const float largest = cwt_largest_scale(octaves, voices);
    if (largest <= 0.0f) return 0u;
    return 2u * FFTA_CwtKernelHalf(largest) + 1u;
}

uint32_t FFTA_CwtTransformLength(uint32_t samples, uint32_t octaves,
                                 uint32_t voices)
{
    const float largest = cwt_largest_scale(octaves, voices);
    if (largest <= 0.0f) return 0u;
    if (samples < FFTA_CWT_MIN_SAMPLES) return 0u;
    {
        const uint32_t need = 2u * FFTA_CwtKernelHalf(largest) + 1u;
        if (need > samples) return 0u;   /* the wavelet does not fit */
    }
    {
        /* L = next power of two >= n + half(largest): the pad law. */
        const uint32_t want = samples + FFTA_CwtKernelHalf(largest);
        uint32_t len = 1u;
        while (len < want) {
            if (len > (0xFFFFFFFFu >> 1)) return 0u;
            len <<= 1;
        }
        return len;
    }
}

uint32_t FFTA_CwtWorkComplex(uint32_t samples, uint32_t octaves,
                             uint32_t voices)
{
    const uint32_t len = FFTA_CwtTransformLength(samples, octaves, voices);
    if (len == 0u) return 0u;
    return 3u * len;
}

float FFTA_CwtScaleFrequencyHz(float scaleSamples, float sampleRateHz)
{
    if (!(scaleSamples > 0.0f)) return 0.0f;
    return FFTA_CWT_OMEGA0 * sampleRateHz
         / (2.0f * FFTA_PI_F * scaleSamples);
}

FFTA_Status FFTA_CwtAnalyzeF32(const float* samples, uint32_t n,
                               const FFTA_CwtConfig* cfg,
                               FFTA_CwtResult* out,
                               FFTA_Complex32* work, uint32_t workLength)
{
    if (samples == NULL || cfg == NULL || out == NULL || work == NULL) {
        return FFTA_ERR_NULL;
    }
    if (n < FFTA_CWT_MIN_SAMPLES) return FFTA_ERR_SIZE;
    if (!(cfg->sampleRateHz > 0.0f)) return FFTA_ERR_BAD_CONFIG;

    const uint32_t scaleCount = FFTA_CwtScaleCount(cfg->octaves, cfg->voices);
    if (scaleCount == 0u) return FFTA_ERR_BAD_CONFIG;
    if (out->scaleSamples == NULL || out->frequencyHz == NULL
        || out->coiSamples == NULL || out->magnitudeSq == NULL) {
        return FFTA_ERR_NULL;
    }

    const uint32_t len = FFTA_CwtTransformLength(n, cfg->octaves, cfg->voices);
    if (len == 0u) return FFTA_ERR_SIZE;      /* record too short for the
                                               * largest wavelet */
    if (workLength < 3u * len) return FFTA_ERR_SIZE;

    FFTA_Complex32* const X = work;            /* the signal spectrum  */
    FFTA_Complex32* const K = work + len;      /* the scale's kernel   */
    FFTA_Complex32* const P = work + 2u * len; /* the product          */

    out->scaleCount   = scaleCount;
    out->samples      = n;
    out->sampleRateHz = cfg->sampleRateHz;

    for (uint32_t m = 0u; m < scaleCount; ++m) {
        const float a = cwt_scale_of(m, cfg->voices);
        out->scaleSamples[m] = a;
        out->frequencyHz[m]  = FFTA_CwtScaleFrequencyHz(a, cfg->sampleRateHz);
        out->coiSamples[m]   = 1.4142135f * a;
    }

    /* The signal transforms ONCE; only the kernel changes per scale. */
    for (uint32_t i = 0u; i < len; ++i) {
        X[i].re = (i < n) ? samples[i] : 0.0f;
        X[i].im = 0.0f;
    }
    {
        const FFTA_Status st = FFTA_FftComplexF32(X, len);
        if (st != FFTA_OK) return st;
    }

    for (uint32_t m = 0u; m < scaleCount; ++m) {
        const float a = out->scaleSamples[m];
        const uint32_t half = FFTA_CwtKernelHalf(a);
        const float inv_a = 1.0f / a;

        memset(K, 0, (size_t)len * sizeof(FFTA_Complex32));

        /* The kernel is built WRAPPED: tap j < 0 lands at len+j, which
         * is what makes the cyclic product equal the linear
         * correlation once the pad law above holds. */
        for (int32_t j = -(int32_t)half; j <= (int32_t)half; ++j) {
            const float t = (float)j * inv_a;
            /* the 1/a L1 normalisation rides inside the envelope */
            const float env = expf(-0.5f * t * t) * inv_a;
            const uint32_t idx = (j >= 0)
                               ? (uint32_t)j
                               : (len - (uint32_t)(-j));
            K[idx].re = env * cosf(FFTA_CWT_OMEGA0 * t);
            K[idx].im = env * sinf(FFTA_CWT_OMEGA0 * t);
        }
        {
            const FFTA_Status st = FFTA_FftComplexF32(K, len);
            if (st != FFTA_OK) return st;
        }

        /* P = X * conj(K) */
        for (uint32_t k = 0u; k < len; ++k) {
            const float xr = X[k].re, xi = X[k].im;
            const float kr = K[k].re, ki = K[k].im;
            P[k].re = xr * kr + xi * ki;
            P[k].im = xi * kr - xr * ki;
        }
        {
            const FFTA_Status st = FFTA_InverseComplexF32(P, len);
            if (st != FFTA_OK) return st;
        }

        {
            float* const row = out->magnitudeSq + (size_t)m * (size_t)n;
            for (uint32_t b = 0u; b < n; ++b) {
                row[b] = P[b].re * P[b].re + P[b].im * P[b].im;
            }
        }
    }
    return FFTA_OK;
}

FFTA_Status FFTA_CwtRidgeF32(const FFTA_CwtResult* r, bool excludeCoi,
                             float* ridgeHz, float* ridgeMagnitude)
{
    if (r == NULL || r->magnitudeSq == NULL || r->frequencyHz == NULL
        || r->coiSamples == NULL) {
        return FFTA_ERR_NULL;
    }
    if (r->scaleCount == 0u || r->samples == 0u) return FFTA_ERR_SIZE;
    if (ridgeHz == NULL && ridgeMagnitude == NULL) return FFTA_ERR_NULL;

    const uint32_t n = r->samples;

    /* THE WIDEST CONE GATES THE WHOLE COLUMN, and it has to.
     *
     * The tempting version of this - skip each scale that is inside
     * its OWN cone, then argmax over whatever is left - is subtly
     * wrong, and wrong in a way that looks plausible on a plot. Near
     * an edge the coarse (low-frequency) scales are the first to fall
     * inside their cones, so the surviving candidate set is the FINE
     * scales only. argmax over a truncated set still returns
     * something, and that something is biased high: a 300 Hz chirp
     * start was reported ~3 octaves up (measured: 23.8 voices of
     * error) because the scales that should have won had been
     * filtered out of the contest.
     *
     * A ridge is only meaningful when every scale could have competed
     * for it. So the column is reported when it is outside the WIDEST
     * cone - the coarsest scale's - and zeroed otherwise. That costs
     * sqrt(2)*a_max samples at each end and buys a ridge with no
     * edge bias. */
    float widestCoi = 0.0f;
    if (excludeCoi) {
        for (uint32_t m = 0u; m < r->scaleCount; ++m) {
            if (r->coiSamples[m] > widestCoi) widestCoi = r->coiSamples[m];
        }
    }

    for (uint32_t b = 0u; b < n; ++b) {
        float best = -1.0f;
        uint32_t bestScale = 0u;
        bool any = false;

        if (excludeCoi
            && ((float)b < widestCoi || (float)(n - 1u - b) < widestCoi)) {
            if (ridgeHz != NULL)        ridgeHz[b] = 0.0f;
            if (ridgeMagnitude != NULL) ridgeMagnitude[b] = 0.0f;
            continue;
        }

        for (uint32_t m = 0u; m < r->scaleCount; ++m) {
            const float v = r->magnitudeSq[(size_t)m * (size_t)n + b];
            if (!any || v > best) { best = v; bestScale = m; any = true; }
        }

        if (!any) {
            if (ridgeHz != NULL)        ridgeHz[b] = 0.0f;
            if (ridgeMagnitude != NULL) ridgeMagnitude[b] = 0.0f;
            continue;
        }
        if (ridgeHz != NULL)        ridgeHz[b] = r->frequencyHz[bestScale];
        if (ridgeMagnitude != NULL) ridgeMagnitude[b] = sqrtf(best);
    }
    return FFTA_OK;
}

FFTA_Status FFTA_CwtScaleEnergyF32(const FFTA_CwtResult* r, float* energy)
{
    if (r == NULL || r->magnitudeSq == NULL || r->coiSamples == NULL
        || energy == NULL) {
        return FFTA_ERR_NULL;
    }
    if (r->scaleCount == 0u || r->samples == 0u) return FFTA_ERR_SIZE;

    const uint32_t n = r->samples;
    for (uint32_t m = 0u; m < r->scaleCount; ++m) {
        const float coi = r->coiSamples[m];
        const float* const row = r->magnitudeSq + (size_t)m * (size_t)n;
        float sum = 0.0f;
        uint32_t counted = 0u;

        for (uint32_t b = 0u; b < n; ++b) {
            if ((float)b < coi || (float)(n - 1u - b) < coi) continue;
            sum += row[b];
            ++counted;
        }
        /* Report the MEAN over the trustworthy span, not the raw sum:
         * coarse scales have a wider cone and therefore fewer valid
         * columns, so a raw sum would punish them for the pad. */
        energy[m] = (counted > 0u) ? (sum / (float)counted) : 0.0f;
    }
    return FFTA_OK;
}
