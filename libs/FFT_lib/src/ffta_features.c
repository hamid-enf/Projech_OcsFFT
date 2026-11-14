/* =====================================================================
 * ffta_features.c - spectral descriptors and MFCC.
 * See ffta_features.h. These are features, not verdicts.
 * ===================================================================== */

#include "ffta_features.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

/* ---- 1. spectral shape -------------------------------------------- */

FFTA_Status FFTA_SpectralFeaturesF32(const float* amplitude, uint32_t bins,
                                     uint32_t fftSize, float sampleRate,
                                     float rolloffPercent,
                                     FFTA_SpectralFeatures* out)
{
    if (!amplitude || !out) return FFTA_ERR_NULL;
    if (bins < 4u || fftSize == 0u) return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (!(rolloffPercent > 0.0f) || !(rolloffPercent <= 100.0f))
        return FFTA_ERR_BAD_CONFIG;

    memset(out, 0, sizeof(*out));

    const double binHz = (double)sampleRate / (double)fftSize;

    /* Bin 0 is skipped everywhere below. A DC offset is not a
     * frequency; including it pulls the centroid toward zero by an
     * amount that says more about the input coupling than the
     * signal. */
    double sumA = 0.0, sumFA = 0.0;
    double peak = 0.0; uint32_t peakBin = 1u;
    double sumSq = 0.0;

    for (uint32_t k = 1; k < bins; ++k) {
        const double a = (double)amplitude[k];
        if (a < 0.0) return FFTA_ERR_NUMERIC;
        sumA += a;
        sumFA += a * ((double)k * binHz);
        sumSq += a * a;
        if (a > peak) { peak = a; peakBin = k; }
    }

    out->totalPower = (float)sumSq;
    out->peakHz = (float)((double)peakBin * binHz);

    if (!(sumA > 0.0)) {
        /* A silent spectrum. Every descriptor below is 0/0; return
         * the zeros already in place rather than a vector of NaN
         * that would poison a classifier without warning. */
        return FFTA_OK;
    }

    const double centroid = sumFA / sumA;
    out->centroidHz = (float)centroid;

    /* Central moments 2..4, one pass each for clarity; these arrays
     * are small and this is not a hot loop. */
    double m2 = 0.0, m3 = 0.0, m4 = 0.0;
    for (uint32_t k = 1; k < bins; ++k) {
        const double a = (double)amplitude[k];
        const double d = ((double)k * binHz) - centroid;
        const double d2 = d * d;
        m2 += d2 * a;
        m3 += d2 * d * a;
        m4 += d2 * d2 * a;
    }
    m2 /= sumA; m3 /= sumA; m4 /= sumA;

    const double spread = sqrt(m2);
    out->spreadHz = (float)spread;
    if (spread > 0.0) {
        out->skewness = (float)(m3 / (spread * spread * spread));
        out->kurtosis = (float)(m4 / (m2 * m2));
    }

    /* Flatness: geometric mean over arithmetic mean. Accumulated as
     * a sum of logs - the direct product underflows to zero within a
     * few hundred bins and would report every spectrum as perfectly
     * tonal. */
    double logSum = 0.0;
    uint32_t n = 0u;
    const double floorVal = 1e-20;
    for (uint32_t k = 1; k < bins; ++k) {
        double a = (double)amplitude[k];
        if (a < floorVal) a = floorVal;
        logSum += log(a);
        ++n;
    }
    if (n > 0u) {
        const double geo = exp(logSum / (double)n);
        const double ari = sumA / (double)n;
        if (ari > 0.0) {
            double fl = geo / ari;
            if (fl > 1.0) fl = 1.0;
            out->flatness = (float)fl;
            out->flatnessDb = (float)(10.0 * log10((fl > 1e-30) ? fl
                                                                : 1e-30));
        }
    }

    /* Rolloff: the frequency under which `rolloffPercent` of the
     * total magnitude lies. Defined on the same magnitude
     * distribution as the moments, for consistency. */
    {
        const double target = sumA * (double)rolloffPercent / 100.0;
        double run = 0.0;
        uint32_t k = 1u;
        for (; k < bins; ++k) {
            run += (double)amplitude[k];
            if (run >= target) break;
        }
        if (k >= bins) k = bins - 1u;
        out->rolloffHz = (float)((double)k * binHz);
    }

    /* Normalised Shannon entropy of the magnitude distribution: 0
     * for a single line, 1 for a perfectly flat spectrum. */
    {
        double h = 0.0;
        for (uint32_t k = 1; k < bins; ++k) {
            const double p = (double)amplitude[k] / sumA;
            if (p > 0.0) h -= p * log(p);
        }
        const double hmax = log((double)(bins - 1u));
        out->entropy = (hmax > 0.0) ? (float)(h / hmax) : 0.0f;
    }

    /* Spectral slope: least-squares fit of level in dB against
     * frequency in kHz. Reported per kHz because per Hz is a number
     * with four leading zeros. */
    {
        double sx = 0.0, sy = 0.0, sxx = 0.0, sxy = 0.0;
        uint32_t m = 0u;
        for (uint32_t k = 1; k < bins; ++k) {
            const double a = (double)amplitude[k];
            if (!(a > 0.0)) continue;
            const double x = ((double)k * binHz) / 1000.0;
            const double y = 20.0 * log10(a);
            sx += x; sy += y; sxx += x * x; sxy += x * y;
            ++m;
        }
        if (m >= 2u) {
            const double den = (double)m * sxx - sx * sx;
            if (fabs(den) > 1e-30)
                out->slopeDbPerKhz = (float)(((double)m * sxy - sx * sy) /
                                             den);
        }
    }

    /* Crest across BINS - peak line over the RMS of all lines. Not
     * the time-domain crest factor; a different quantity with the
     * same name, so the header says which. */
    {
        const double rms = sqrt(sumSq / (double)(bins - 1u));
        if (rms > 0.0) out->crest = (float)(peak / rms);
    }
    return FFTA_OK;
}

FFTA_Status FFTA_SpectralFluxF32(const float* amplitude, float* previous,
                                 uint32_t bins, bool rectify, float* out)
{
    if (!amplitude || !previous || !out) return FFTA_ERR_NULL;
    if (bins == 0u) return FFTA_ERR_SIZE;

    double acc = 0.0;
    for (uint32_t k = 0; k < bins; ++k) {
        double d = (double)amplitude[k] - (double)previous[k];
        /* Half-wave rectification: an onset is energy APPEARING.
         * Counting decreases too makes a note ending look exactly
         * like a note starting. */
        if (rectify && d < 0.0) d = 0.0;
        acc += d * d;
        previous[k] = amplitude[k];
    }
    *out = (float)sqrt(acc);
    return FFTA_OK;
}

/* ---- 2. mel scale and MFCC ---------------------------------------- */

float FFTA_HzToMel(float hz)
{
    if (hz < 0.0f) return 0.0f;
    return (float)(2595.0 * log10(1.0 + (double)hz / 700.0));
}

float FFTA_MelToHz(float mel)
{
    if (mel < 0.0f) return 0.0f;
    return (float)(700.0 * (pow(10.0, (double)mel / 2595.0) - 1.0));
}

FFTA_Status FFTA_MelFilterBankF32(const float* amplitude, uint32_t bins,
                                  uint32_t fftSize, float sampleRate,
                                  float lowHz, float highHz,
                                  uint32_t filterCount, float* energies)
{
    if (!amplitude || !energies) return FFTA_ERR_NULL;
    if (bins < 4u || fftSize == 0u) return FFTA_ERR_SIZE;
    if (filterCount == 0u || filterCount > FFTA_MEL_MAX_FILTERS)
        return FFTA_ERR_SIZE;
    if (!(sampleRate > 0.0f)) return FFTA_ERR_BAD_CONFIG;
    if (!(highHz > lowHz) || lowHz < 0.0f) return FFTA_ERR_BAD_CONFIG;
    if (highHz > 0.5f * sampleRate) return FFTA_ERR_BAD_CONFIG;

    const double binHz = (double)sampleRate / (double)fftSize;

    /* filterCount + 2 edges in mel, equally spaced; filter i spans
     * edge[i] .. edge[i+2] with its apex at edge[i+1]. */
    const double melLo = (double)FFTA_HzToMel(lowHz);
    const double melHi = (double)FFTA_HzToMel(highHz);
    const double melStep = (melHi - melLo) / (double)(filterCount + 1u);

    /* Reject a request the resolution cannot serve. At the bottom of
     * the mel scale the triangles are narrow; if one spans less than
     * a bin it collects nothing, and log(0) downstream turns the
     * whole MFCC vector into -inf. Better to say so here. */
    {
        const double e0 = (double)FFTA_MelToHz((float)(melLo));
        const double e2 = (double)FFTA_MelToHz((float)(melLo +
                                                       2.0 * melStep));
        if ((e2 - e0) < 2.0 * binHz) return FFTA_ERR_SIZE;
    }

    for (uint32_t i = 0; i < filterCount; ++i) {
        const double fLo = (double)FFTA_MelToHz((float)(melLo +
                                                (double)i * melStep));
        const double fMid = (double)FFTA_MelToHz((float)(melLo +
                                                ((double)i + 1.0) * melStep));
        const double fHi = (double)FFTA_MelToHz((float)(melLo +
                                                ((double)i + 2.0) * melStep));

        double acc = 0.0;
        uint32_t k0 = (uint32_t)ceil(fLo / binHz);
        if (k0 == 0u) k0 = 1u;
        for (uint32_t k = k0; k < bins; ++k) {
            const double f = (double)k * binHz;
            if (f >= fHi) break;
            if (f <= fLo) continue;

            /* The triangle: rising to the apex, falling after it. */
            double w;
            if (f <= fMid)
                w = (fMid > fLo) ? (f - fLo) / (fMid - fLo) : 0.0;
            else
                w = (fHi > fMid) ? (fHi - f) / (fHi - fMid) : 0.0;

            const double a = (double)amplitude[k];
            acc += w * 0.5 * a * a;     /* peak amplitude -> power */
        }
        energies[i] = (float)acc;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_Dct2F32(const float* input, uint32_t inputLength,
                         float* output, uint32_t outputLength)
{
    if (!input || !output) return FFTA_ERR_NULL;
    if (inputLength == 0u || outputLength == 0u) return FFTA_ERR_SIZE;
    if (outputLength > inputLength) return FFTA_ERR_SIZE;

    const double n = (double)inputLength;
    const double s0 = sqrt(1.0 / n);
    const double sk = sqrt(2.0 / n);

    for (uint32_t k = 0; k < outputLength; ++k) {
        double acc = 0.0;
        for (uint32_t i = 0; i < inputLength; ++i) {
            acc += (double)input[i] *
                   cos((double)FFTA_PI_F * ((double)i + 0.5) *
                       (double)k / n);
        }
        output[k] = (float)(acc * ((k == 0u) ? s0 : sk));
    }
    return FFTA_OK;
}

FFTA_Status FFTA_MfccF32(const float* amplitude, uint32_t bins,
                         uint32_t fftSize, float sampleRate,
                         float lowHz, float highHz,
                         uint32_t filterCount, float* coefficients,
                         uint32_t coeffCount, float lifter)
{
    if (!amplitude || !coefficients) return FFTA_ERR_NULL;
    if (coeffCount == 0u || coeffCount > filterCount)
        return FFTA_ERR_SIZE;
    if (filterCount > FFTA_MEL_MAX_FILTERS) return FFTA_ERR_SIZE;

    float energies[FFTA_MEL_MAX_FILTERS];
    FFTA_Status st = FFTA_MelFilterBankF32(amplitude, bins, fftSize,
                                           sampleRate, lowHz, highHz,
                                           filterCount, energies);
    if (st != FFTA_OK) return st;

    /* Log, with a floor. A silent band is physically possible and
     * log(0) would be -inf; the floor sits far below any real signal
     * and keeps the vector finite. */
    for (uint32_t i = 0; i < filterCount; ++i) {
        const double e = (double)energies[i];
        energies[i] = (float)log((e > 1e-20) ? e : 1e-20);
    }

    st = FFTA_Dct2F32(energies, filterCount, coefficients, coeffCount);
    if (st != FFTA_OK) return st;

    if (lifter > 0.0f) {
        /* Sinusoidal liftering. Without it the higher coefficients
         * are numerically tiny and a Euclidean distance is decided
         * almost entirely by the first two or three. */
        const double L = (double)lifter;
        for (uint32_t k = 0; k < coeffCount; ++k) {
            const double w = 1.0 + 0.5 * L *
                sin((double)FFTA_PI_F * (double)k / L);
            coefficients[k] = (float)((double)coefficients[k] * w);
        }
    }
    return FFTA_OK;
}
