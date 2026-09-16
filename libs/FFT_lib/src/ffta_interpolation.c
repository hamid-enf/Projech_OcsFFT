#include "ffta_interpolation.h"
#include "ffta_spectrum.h"
#include <math.h>
#include <stdbool.h>

static float clamp_delta(float d, bool enabled)
{
    if (!isfinite(d)) return 0.0f;
    if (!enabled) return d;
    if (d > 0.5f) return 0.5f;
    if (d < -0.5f) return -0.5f;
    return d;
}

static FFTA_Complex32 complex_sub(FFTA_Complex32 a, FFTA_Complex32 b)
{
    FFTA_Complex32 r = { a.re - b.re, a.im - b.im };
    return r;
}

static FFTA_Complex32 complex_div(FFTA_Complex32 a, FFTA_Complex32 b)
{
    const float den = b.re * b.re + b.im * b.im;
    FFTA_Complex32 r = {0.0f, 0.0f};
    if (den > 1e-30f) {
        r.re = (a.re * b.re + a.im * b.im) / den;
        r.im = (a.im * b.re - a.re * b.im) / den;
    }
    return r;
}

static float tau_quinn(float x)
{
    if (x < 0.0f) x = 0.0f;
    const float a = 0.8164965809277260f; /* sqrt(2/3) */
    const float term1 = 0.25f * logf(3.0f * x * x + 6.0f * x + 1.0f);
    const float num = x + 1.0f - a;
    const float den = x + 1.0f + a;
    if (num <= 0.0f || den <= 0.0f) return term1;
    const float term2 = 0.10206207261596575f * logf(num / den); /* sqrt(6)/24 */
    return term1 - term2;
}

FFTA_Status FFTA_InterpolatePeakF32(const FFTA_Complex32* spectrum,
                                    const float* magnitude,
                                    uint32_t spectrumLength,
                                    uint32_t fftSize,
                                    float samplingFrequency,
                                    const FFTA_InterpolationConfig* cfg,
                                    FFTA_Peak* peak)
{
    if (!spectrum || !magnitude || !cfg || !peak) return FFTA_ERR_NULL;
    if (spectrumLength < 3u) return FFTA_ERR_SIZE;

    const uint32_t k = peak->binIndex;
    if (cfg->method == FFTA_INTERP_NONE || k == 0u || k + 1u >= spectrumLength) {
        peak->interpolatedBin = (float)k;
        peak->frequency = FFTA_BinToFrequency(k, fftSize, samplingFrequency);
        return FFTA_OK;
    }

    float delta = 0.0f;
    float amp = magnitude[k];

    if (cfg->method == FFTA_INTERP_PARABOLIC) {
        const float alpha = magnitude[k - 1u];
        const float beta = magnitude[k];
        const float gamma = magnitude[k + 1u];
        const float denom = alpha - 2.0f * beta + gamma;
        if (fabsf(denom) > 1e-30f) delta = 0.5f * (alpha - gamma) / denom;
        delta = clamp_delta(delta, cfg->clampDelta);
        amp = beta - 0.25f * (alpha - gamma) * delta;
        if (amp < 0.0f) amp = beta;
    } else if (cfg->method == FFTA_INTERP_JACOBSEN) {
        FFTA_Complex32 xm = spectrum[k - 1u];
        FFTA_Complex32 x0 = spectrum[k];
        FFTA_Complex32 xp = spectrum[k + 1u];
        FFTA_Complex32 num = complex_sub(xm, xp);
        FFTA_Complex32 den = {2.0f * x0.re - xm.re - xp.re, 2.0f * x0.im - xm.im - xp.im};
        delta = complex_div(num, den).re;
        delta = clamp_delta(delta, cfg->clampDelta);
    } else if (cfg->method == FFTA_INTERP_QUINN_SECOND) {
        FFTA_Complex32 x0 = spectrum[k];
        const float x0abs2 = x0.re * x0.re + x0.im * x0.im;
        if (x0abs2 > 1e-30f) {
            const float ap = complex_div(spectrum[k + 1u], x0).re;
            const float am = complex_div(spectrum[k - 1u], x0).re;
            const float dp = (fabsf(1.0f - ap) > 1e-30f) ? (-ap / (1.0f - ap)) : 0.0f;
            const float dm = (fabsf(1.0f - am) > 1e-30f) ? ( am / (1.0f - am)) : 0.0f;
            delta = 0.5f * (dp + dm) + tau_quinn(dp * dp) - tau_quinn(dm * dm);
            delta = clamp_delta(delta, cfg->clampDelta);
        }
    }

    peak->interpolatedBin = (float)k + delta;
    peak->frequency = peak->interpolatedBin * samplingFrequency / (float)fftSize;
    peak->amplitudePeak = amp;
    peak->amplitudeRms = (k == 0u) ? amp : amp * 0.7071067811865475f;
    return FFTA_OK;
}

FFTA_Status FFTA_InterpolatePeaksF32(const FFTA_Complex32* spectrum,
                                     const float* magnitude,
                                     uint32_t spectrumLength,
                                     uint32_t fftSize,
                                     float samplingFrequency,
                                     const FFTA_InterpolationConfig* cfg,
                                     FFTA_Peak* peaks,
                                     uint32_t peakCount)
{
    if (!peaks) return FFTA_ERR_NULL;
    for (uint32_t i = 0; i < peakCount; ++i) {
        FFTA_Status st = FFTA_InterpolatePeakF32(spectrum, magnitude, spectrumLength,
                                                 fftSize, samplingFrequency, cfg, &peaks[i]);
        if (st != FFTA_OK) return st;
    }
    return FFTA_OK;
}
