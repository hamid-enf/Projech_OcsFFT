/* =====================================================================
 * ffta_distortion.c - THD+N, two-tone IMD.
 * The C twin of DistortionMetrics.cs; see ffta_distortion.h.
 * ===================================================================== */

#include <math.h>
#include <stddef.h>

#include "ffta_distortion.h"

static float bin_power(const FFTA_Complex32* s, uint32_t k)
{
    return s[k].re * s[k].re + s[k].im * s[k].im;
}

/* The max power over k +/- 2, clamped to [1, bins-1]. A non-coherent
 * tone's true peak sits up to a bin away from the integer index. */
static float local_max_power(const FFTA_Complex32* s, uint32_t bins, uint32_t k)
{
    const uint32_t lo = (k > 3u) ? (k - 2u) : 1u;
    uint32_t hi = k + 2u;
    if (hi > bins - 1u) hi = bins - 1u;
    float best = 0.0f;
    for (uint32_t w = lo; w <= hi; ++w) {
        const float p = bin_power(s, w);
        if (p > best) best = p;
    }
    return best;
}

FFTA_Status FFTA_ThdPlusNF32(const FFTA_Complex32* spectrum, uint32_t bins,
                             uint32_t fftSize, float sampleRate,
                             uint32_t guardBins, FFTA_ThdPlusNResult* out)
{
    if (spectrum == NULL || out == NULL) return FFTA_ERR_NULL;
    if (bins < 4u || fftSize == 0u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;

    /* DC AND ITS SKIRT ARE EXCLUDED, not just bin 0.
     *
     * Skipping only bin 0 is not enough and the failure is quiet: the
     * window smears a DC offset across the first guardBins bins too,
     * so a 5 V rail under a 1 V tone puts ~2.5 V of leakage in bin 1
     * and the "fundamental" search picks 11.7 Hz. Everything
     * downstream is then measured against the offset - the harness
     * read 24.5 % THD+N for a clean tone. A DC offset is neither
     * signal nor distortion, so the whole main lobe around DC leaves
     * the measurement. */
    const uint32_t firstBin = guardBins + 1u;
    if (firstBin >= bins) return FFTA_ERR_SIZE;

    uint32_t peak = firstBin;
    for (uint32_t k = firstBin + 1u; k < bins; ++k) {
        if (bin_power(spectrum, k) > bin_power(spectrum, peak)) peak = k;
    }

    const uint32_t lo = (peak > guardBins + firstBin)
                      ? (peak - guardBins) : firstBin;
    uint32_t hi = peak + guardBins;
    if (hi > bins - 1u) hi = bins - 1u;

    float pSig = 0.0f;
    for (uint32_t k = lo; k <= hi; ++k) pSig += bin_power(spectrum, k);
    if (!(pSig > 0.0f)) return FFTA_ERR_NUMERIC;   /* nothing to measure */

    float pNd = 0.0f;
    for (uint32_t k = firstBin; k < bins; ++k) {
        const uint32_t d = (k > peak) ? (k - peak) : (peak - k);
        if (d > guardBins) pNd += bin_power(spectrum, k);
    }

    const float ratio = pNd / pSig;
    out->fundamentalHz = (float)peak * sampleRate / (float)fftSize;
    out->fundamentalAmplitude = sqrtf(bin_power(spectrum, peak));
    out->thdPlusNPercent = 100.0f * sqrtf(ratio);
    if (ratio > 0.0f) {
        out->thdPlusNDb = 10.0f * log10f(ratio);
        out->sinadDb = -out->thdPlusNDb;
    } else {
        /* A perfectly clean spectrum: say so with the house floor
         * rather than -inf. */
        out->thdPlusNDb = -240.0f;
        out->sinadDb = 240.0f;
    }
    out->enobBits = (out->sinadDb - 1.76f) / 6.02f;
    return FFTA_OK;
}

FFTA_Status FFTA_ImdTwoToneF32(const FFTA_Complex32* spectrum, uint32_t bins,
                               uint32_t fftSize, float sampleRate,
                               uint32_t guardBins, uint32_t minSeparationBins,
                               FFTA_ImdResult* out)
{
    if (spectrum == NULL || out == NULL) return FFTA_ERR_NULL;
    if (bins < 8u || fftSize == 0u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (minSeparationBins == 0u) minSeparationBins = 8u;

    /* Skip DC's whole main lobe, exactly as THD+N does. Searching
     * from bin 1 made the DC skirt eligible as a "tone": a single
     * clean 1 kHz tone, mean-removed and flat-top windowed, was
     * accepted as a two-tone pair of 11.7 Hz (the bin-1 residual,
     * 45.7 dB down) and 996.1 Hz, and produced an IMD figure out of
     * nothing. The residual is 45.7 dB down, so the relative gate
     * below - which only rejects below 60 dB - could not catch it.
     * The exclusion has to happen in the SEARCH, not in the gate. */
    const uint32_t firstBin = guardBins + 1u;
    if (firstBin + minSeparationBins >= bins) return FFTA_ERR_SIZE;

    uint32_t t1 = firstBin;
    for (uint32_t k = firstBin + 1u; k < bins; ++k) {
        if (bin_power(spectrum, k) > bin_power(spectrum, t1)) t1 = k;
    }
    uint32_t t2 = 0u;
    for (uint32_t k = firstBin; k < bins; ++k) {
        const uint32_t d = (k > t1) ? (k - t1) : (t1 - k);
        if (d < minSeparationBins) continue;
        if (t2 == 0u || bin_power(spectrum, k) > bin_power(spectrum, t2)) t2 = k;
    }
    if (t2 == 0u) return FFTA_ERR_BAD_CONFIG;

    /* The second tone must be a TONE, not the loudest patch of grass.
     * The median bin power is a robust floor; requiring 10 dB over it
     * is what stops this function from returning a confident IMD
     * figure for a single-tone capture. Selection by repeated
     * scanning keeps the spectrum const and allocates nothing. */
    {
        const uint32_t count = bins - 1u;
        const uint32_t target = count / 2u;
        float median = 0.0f;
        /* O(bins) per candidate would be O(n^2); instead bisect on the
         * VALUE until the rank matches - bounded iterations, no heap,
         * no mutation of the caller's spectrum. */
        float loP = 0.0f, hiP = 0.0f;
        for (uint32_t k = 1u; k < bins; ++k) {
            const float p = bin_power(spectrum, k);
            if (p > hiP) hiP = p;
        }
        for (int it = 0; it < 60; ++it) {
            const float mid = 0.5f * (loP + hiP);
            uint32_t below = 0u;
            for (uint32_t k = 1u; k < bins; ++k) {
                if (bin_power(spectrum, k) <= mid) ++below;
            }
            if (below > target) hiP = mid; else loP = mid;
            if (hiP - loP <= 0.0f) break;
        }
        median = 0.5f * (loP + hiP);

        const float p1 = bin_power(spectrum, t1);
        const float p2 = bin_power(spectrum, t2);
        /* 10 dB in power is a factor of 10 */
        if (!(p2 > median * 10.0f)) return FFTA_ERR_BAD_CONFIG;
        /* ...AND it must be comparable to the first tone. The median
         * gate alone is useless on a clean synthetic capture: the
         * noise floor is ~1e-14, so a pure tone's own window leakage
         * eight bins out clears "10 dB over median" easily and gets
         * promoted to a second tone. A two-tone measurement is
         * defined for tones of comparable level, so anything more
         * than 60 dB below the first is not a tone pair - refuse
         * instead of reporting an IMD figure computed from a skirt. */
        if (!(p2 > p1 * 1.0e-6f)) return FFTA_ERR_BAD_CONFIG;
    }

    if (t1 > t2) { const uint32_t s = t1; t1 = t2; t2 = s; }

    const uint32_t cand[4] = {
        t2 - t1,          /* 2nd order: f2 - f1 */
        t2 + t1,          /* 2nd order: f2 + f1 */
        (2u * t1 > t2) ? (2u * t1 - t2) : 0u,   /* 3rd: 2f1 - f2 */
        2u * t2 - t1                            /* 3rd: 2f2 - f1 */
    };
    const bool thirdOrder[4] = { false, false, true, true };

    float pIm = 0.0f, pIm3 = 0.0f, worst = 0.0f;
    uint32_t worstBin = 0u, found = 0u;
    uint32_t seen[4];
    uint32_t seenCount = 0u;

    for (uint32_t i = 0u; i < 4u; ++i) {
        const uint32_t k = cand[i];
        if (k < 1u || k > bins - 1u) continue;
        {
            const uint32_t d1 = (k > t1) ? (k - t1) : (t1 - k);
            const uint32_t d2 = (k > t2) ? (k - t2) : (t2 - k);
            /* a "product" inside a tone's own main lobe is that tone */
            if (d1 <= guardBins || d2 <= guardBins) continue;
        }
        {
            bool dup = false;
            for (uint32_t j = 0u; j < seenCount; ++j) {
                if (seen[j] == k) { dup = true; break; }
            }
            if (dup) continue;
            seen[seenCount++] = k;
        }
        {
            const float p = local_max_power(spectrum, bins, k);
            pIm += p;
            if (thirdOrder[i]) pIm3 += p;
            if (p > worst) { worst = p; worstBin = k; }
            ++found;
        }
    }

    const float pTones = bin_power(spectrum, t1) + bin_power(spectrum, t2);
    if (!(pTones > 0.0f) || found == 0u) return FFTA_ERR_NUMERIC;

    out->f1Hz = (float)t1 * sampleRate / (float)fftSize;
    out->f2Hz = (float)t2 * sampleRate / (float)fftSize;
    out->f1Amplitude = sqrtf(bin_power(spectrum, t1));
    out->f2Amplitude = sqrtf(bin_power(spectrum, t2));
    out->productCount = found;

    {
        const float ratio = pIm / pTones;
        out->imdPercent = 100.0f * sqrtf(ratio);
        out->imdDb = (ratio > 0.0f) ? (10.0f * log10f(ratio)) : -240.0f;
    }
    out->imd3Db = (pIm3 > 0.0f) ? (10.0f * log10f(pIm3 / pTones)) : -240.0f;
    out->worstProductHz = (float)worstBin * sampleRate / (float)fftSize;
    out->worstProductDbc = (worst > 0.0f)
        ? (10.0f * log10f(worst / pTones))
        : -240.0f;
    return FFTA_OK;
}
