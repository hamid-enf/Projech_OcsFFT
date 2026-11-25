/* ffta_psd.c - Welch PSD + band maths. See ffta_psd.h. */

#include "ffta_psd.h"
#include "ffta_window.h"
#include "ffta_fft.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

FFTA_Status FFTA_WelchPsdF32(const float* input, uint32_t inputLength,
                             const FFTA_PsdConfig* cfg,
                             float* psd,
                             FFTA_PsdResult* result,
                             float* scratchTime,
                             float* scratchWindow,
                             FFTA_Complex32* scratchSpectrum)
{
    if (!input || !cfg || !psd || !scratchTime || !scratchWindow || !scratchSpectrum)
        return FFTA_ERR_NULL;

    const uint32_t L = cfg->segmentLength;
    if (L == 0u || !FFTA_IsPowerOfTwo(L)) return FFTA_ERR_SIZE;
    if (inputLength < L) return FFTA_ERR_SIZE;
    if (cfg->sampleRate <= 0.0f) return FFTA_ERR_BAD_CONFIG;
    if (cfg->overlapPercent > 90u) return FFTA_ERR_BAD_CONFIG;

    const uint32_t bins = L / 2u + 1u;

    /* window + its two sums */
    FFTA_WindowConfig wc = cfg->windowCfg;
    wc.type = cfg->window;
    float coherentGain = 0.0f, enbwBins = 0.0f;
    FFTA_Status st = FFTA_CreateWindowF32(&wc, scratchWindow, L,
                                          &coherentGain, &enbwBins);
    if (st != FFTA_OK) return st;

    double sumW = 0.0, sumW2 = 0.0;
    for (uint32_t i = 0; i < L; ++i) {
        sumW  += (double)scratchWindow[i];
        sumW2 += (double)scratchWindow[i] * (double)scratchWindow[i];
    }
    if (sumW2 <= 0.0) return FFTA_ERR_NUMERIC;

    const uint32_t hop = L - (L * cfg->overlapPercent) / 100u;
    if (hop == 0u) return FFTA_ERR_BAD_CONFIG;

    for (uint32_t k = 0; k < bins; ++k) psd[k] = 0.0f;

    /* Normalisation.
     *  DENSITY : |X|^2 / (fs * sum(w^2))       -> V^2/Hz
     *  SPECTRUM: |X|^2 / (sum(w))^2            -> V^2 (peak-correct)
     * Both get the x2 for folding the negative frequencies, except at
     * DC and Nyquist which have no partner. */
    double scale;
    if (cfg->scaling == FFTA_PSD_DENSITY) {
        scale = 1.0 / ((double)cfg->sampleRate * sumW2);
    } else {
        scale = 1.0 / (sumW * sumW);
    }

    uint32_t segments = 0u;
    for (uint32_t start = 0; start + L <= inputLength; start += hop) {
        /* copy + optional mean removal + window */
        double mean = 0.0;
        if (cfg->removeMeanPerSegment) {
            for (uint32_t i = 0; i < L; ++i) mean += (double)input[start + i];
            mean /= (double)L;
        }
        for (uint32_t i = 0; i < L; ++i) {
            scratchTime[i] = (float)(((double)input[start + i] - mean)
                                     * (double)scratchWindow[i]);
        }

        st = FFTA_ForwardRealF32(scratchTime, scratchSpectrum, L, NULL);
        if (st != FFTA_OK) return st;

        for (uint32_t k = 0; k < bins; ++k) {
            const double re = (double)scratchSpectrum[k].re;
            const double im = (double)scratchSpectrum[k].im;
            double p = (re * re + im * im) * scale;
            const bool hasPartner = (k > 0u) && (k < L / 2u);
            if (hasPartner) p *= 2.0;
            psd[k] += (float)p;
        }
        segments++;
    }

    if (segments == 0u) return FFTA_ERR_SIZE;
    const float inv = 1.0f / (float)segments;
    for (uint32_t k = 0; k < bins; ++k) psd[k] *= inv;

    if (cfg->scaling == FFTA_PSD_AMPLITUDE_RMS) {
        /* V^2 (peak) -> V rms */
        for (uint32_t k = 0; k < bins; ++k) {
            psd[k] = sqrtf(psd[k] * 0.5f);
        }
        /* DC and Nyquist are not halved */
        psd[0] = sqrtf(psd[0] * 2.0f) * 0.70710678f;
    }

    if (result) {
        result->bins = bins;
        result->segmentsUsed = segments;
        result->binWidthHz = cfg->sampleRate / (float)L;
        result->enbwBins = enbwBins;
        result->noiseBandwidthHz = enbwBins * result->binWidthHz;
        /* Welch with ~50% overlap: DOF ~ 2*K*(1 - overlap^2) correction;
         * the simple 2K is reported and is the conventional figure. */
        result->equivalentDof = 2.0f * (float)segments;
    }
    return FFTA_OK;
}

/* ------------------------------------------------------------------ */
static double band_accumulate(const float* psd, uint32_t bins, float binWidthHz,
                              float lowHz, float highHz, FFTA_PsdScaling scaling)
{
    if (!psd || bins == 0u || binWidthHz <= 0.0f) return 0.0;
    if (highHz <= lowHz) return 0.0;

    const double lo = (double)lowHz / (double)binWidthHz;
    const double hi = (double)highHz / (double)binWidthHz;

    double acc = 0.0;
    for (uint32_t k = 0; k < bins; ++k) {
        /* bin k covers [k-0.5, k+0.5] */
        const double b0 = (double)k - 0.5, b1 = (double)k + 0.5;
        const double o0 = (b0 > lo) ? b0 : lo;
        const double o1 = (b1 < hi) ? b1 : hi;
        if (o1 <= o0) continue;
        const double frac = o1 - o0;          /* in bins */
        double v = (double)psd[k];
        if (scaling == FFTA_PSD_AMPLITUDE_RMS) v = v * v;  /* back to power */
        if (scaling == FFTA_PSD_DENSITY) {
            acc += v * frac * (double)binWidthHz;          /* V^2/Hz * Hz */
        } else {
            acc += v * frac;                                /* already V^2 */
        }
    }
    return acc;
}

float FFTA_BandPowerF32(const float* psd, uint32_t bins, float binWidthHz,
                        float lowHz, float highHz, FFTA_PsdScaling scaling)
{
    return (float)band_accumulate(psd, bins, binWidthHz, lowHz, highHz, scaling);
}

float FFTA_BandRmsF32(const float* psd, uint32_t bins, float binWidthHz,
                      float lowHz, float highHz, FFTA_PsdScaling scaling)
{
    const double p = band_accumulate(psd, bins, binWidthHz, lowHz, highHz, scaling);
    return (p > 0.0) ? (float)sqrt(p) : 0.0f;
}

FFTA_Status FFTA_OccupiedBandwidthF32(const float* psd, uint32_t bins,
                                      float binWidthHz, float fraction,
                                      float* lowHz, float* highHz)
{
    if (!psd || !lowHz || !highHz) return FFTA_ERR_NULL;
    if (bins == 0u || binWidthHz <= 0.0f) return FFTA_ERR_SIZE;
    if (fraction <= 0.0f || fraction >= 1.0f) return FFTA_ERR_BAD_CONFIG;

    double total = 0.0;
    for (uint32_t k = 0; k < bins; ++k) total += (double)psd[k];
    if (total <= 0.0) return FFTA_ERR_NUMERIC;

    /* trim (1-fraction)/2 of the power from each end */
    const double tail = total * (1.0 - (double)fraction) * 0.5;

    double acc = 0.0;
    uint32_t kLo = 0u;
    for (uint32_t k = 0; k < bins; ++k) {
        acc += (double)psd[k];
        if (acc >= tail) { kLo = k; break; }
    }
    acc = 0.0;
    uint32_t kHi = bins - 1u;
    for (uint32_t k = bins; k-- > 0u; ) {
        acc += (double)psd[k];
        if (acc >= tail) { kHi = k; break; }
    }
    if (kHi < kLo) return FFTA_ERR_NUMERIC;

    *lowHz = (float)kLo * binWidthHz;
    *highHz = (float)kHi * binWidthHz;
    return FFTA_OK;
}

float FFTA_AcprF32(const float* psd, uint32_t bins, float binWidthHz,
                   float centerHz, float channelWidthHz, float offsetHz)
{
    const float half = channelWidthHz * 0.5f;
    const double main = band_accumulate(psd, bins, binWidthHz,
                                        centerHz - half, centerHz + half,
                                        FFTA_PSD_DENSITY);
    const double adj = band_accumulate(psd, bins, binWidthHz,
                                       centerHz + offsetHz - half,
                                       centerHz + offsetHz + half,
                                       FFTA_PSD_DENSITY);
    if (main <= 0.0 || adj <= 0.0) return -INFINITY;
    return (float)(10.0 * log10(adj / main));
}

float FFTA_DensityToDbmPerHz(float v2PerHz, float impedanceOhms)
{
    if (v2PerHz <= 0.0f || impedanceOhms <= 0.0f) return -INFINITY;
    /* P = V^2/R watts per Hz; dBm = 10 log10(P / 1 mW) */
    const double wattsPerHz = (double)v2PerHz / (double)impedanceOhms;
    return (float)(10.0 * log10(wattsPerHz / 1e-3));
}
