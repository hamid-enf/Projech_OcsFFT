#include "ffta_mask.h"
#include "ffta_spectrum.h"
#include "ffta_math.h"
#include <math.h>
#include <stdbool.h>

static float clamp01(float x)
{
    if (x < 0.0f) return 0.0f;
    if (x > 1.0f) return 1.0f;
    return x;
}

static float smooth01(float t, FFTA_MaskShape shape)
{
    t = clamp01(t);
    switch (shape) {
    case FFTA_MASK_RECTANGULAR:
        return (t >= 1.0f) ? 1.0f : 0.0f;
    case FFTA_MASK_HANN:
        return 0.5f - 0.5f * cosf(FFTA_PI_F * t);
    case FFTA_MASK_HAMMING: {
        const float raw = 0.54f - 0.46f * cosf(FFTA_PI_F * t);
        return clamp01((raw - 0.08f) / 0.92f);
    }
    case FFTA_MASK_BLACKMAN:
        return clamp01(0.42f - 0.5f * cosf(FFTA_PI_F * t) + 0.08f * cosf(2.0f * FFTA_PI_F * t));
    case FFTA_MASK_FLATTOP:
        /* Monotonic smoother used for transition compatibility. */
        return t * t * t * (10.0f - 15.0f * t + 6.0f * t * t);
    case FFTA_MASK_KAISER:
        /* Lightweight embedded-friendly approximation. */
        return t * t * (3.0f - 2.0f * t);
    case FFTA_MASK_GAUSSIAN: {
        const float sigma = 0.35f;
        const float raw = expf(-0.5f * ((t - 1.0f) / sigma) * ((t - 1.0f) / sigma));
        const float raw0 = expf(-0.5f * (1.0f / sigma) * (1.0f / sigma));
        return clamp01((raw - raw0) / (1.0f - raw0));
    }
    default:
        return t;
    }
}

static void mark_bins(float* mask, uint32_t length, const uint32_t* bins,
                      uint32_t binCount, uint32_t widthBins, float value)
{
    for (uint32_t i = 0; i < binCount; ++i) {
        const uint32_t b = bins[i];
        if (b >= length) continue;
        const uint32_t lo = (b > widthBins) ? (b - widthBins) : 0u;
        const uint32_t hi = ((b + widthBins) < length) ? (b + widthBins) : (length - 1u);
        for (uint32_t k = lo; k <= hi; ++k) mask[k] = value;
    }
}

FFTA_Status FFTA_CreateUnityMaskF32(float* mask, uint32_t length)
{
    if (!mask) return FFTA_ERR_NULL;
    for (uint32_t k = 0; k < length; ++k) mask[k] = 1.0f;
    return FFTA_OK;
}

FFTA_Status FFTA_CreateDeleteBinsMaskF32(float* mask, uint32_t length,
                                         const uint32_t* bins, uint32_t binCount,
                                         uint32_t widthBins)
{
    if (!mask || (!bins && binCount > 0u)) return FFTA_ERR_NULL;
    FFTA_CreateUnityMaskF32(mask, length);
    mark_bins(mask, length, bins, binCount, widthBins, 0.0f);
    return FFTA_OK;
}

FFTA_Status FFTA_CreateExtractBinsMaskF32(float* mask, uint32_t length,
                                          const uint32_t* bins, uint32_t binCount,
                                          uint32_t widthBins)
{
    if (!mask || (!bins && binCount > 0u)) return FFTA_ERR_NULL;
    for (uint32_t k = 0; k < length; ++k) mask[k] = 0.0f;
    mark_bins(mask, length, bins, binCount, widthBins, 1.0f);
    return FFTA_OK;
}

FFTA_Status FFTA_CreateLowPassMaskF32(float* mask, uint32_t fftSize, float fs,
                                      float cutoffHz, float transitionHz,
                                      FFTA_MaskShape shape)
{
    if (!mask) return FFTA_ERR_NULL;
    if (fftSize == 0u || fs <= 0.0f) return FFTA_ERR_BAD_CONFIG;
    const uint32_t bins = FFTA_OneSidedLength(fftSize);
    const float transition = (transitionHz > 0.0f) ? transitionHz : 0.0f;
    for (uint32_t k = 0; k < bins; ++k) {
        const float f = FFTA_BinToFrequency(k, fftSize, fs);
        if (transition == 0.0f) mask[k] = (f <= cutoffHz) ? 1.0f : 0.0f;
        else if (f <= cutoffHz) mask[k] = 1.0f;
        else if (f >= cutoffHz + transition) mask[k] = 0.0f;
        else mask[k] = 1.0f - smooth01((f - cutoffHz) / transition, shape);
    }
    return FFTA_OK;
}

FFTA_Status FFTA_CreateHighPassMaskF32(float* mask, uint32_t fftSize, float fs,
                                       float cutoffHz, float transitionHz,
                                       FFTA_MaskShape shape)
{
    if (!mask) return FFTA_ERR_NULL;
    if (fftSize == 0u || fs <= 0.0f) return FFTA_ERR_BAD_CONFIG;
    const uint32_t bins = FFTA_OneSidedLength(fftSize);
    const float transition = (transitionHz > 0.0f) ? transitionHz : 0.0f;
    for (uint32_t k = 0; k < bins; ++k) {
        const float f = FFTA_BinToFrequency(k, fftSize, fs);
        if (transition == 0.0f) mask[k] = (f >= cutoffHz) ? 1.0f : 0.0f;
        else if (f <= cutoffHz - transition) mask[k] = 0.0f;
        else if (f >= cutoffHz) mask[k] = 1.0f;
        else mask[k] = smooth01((f - (cutoffHz - transition)) / transition, shape);
    }
    if (cutoffHz > 0.0f) mask[0] = 0.0f;
    return FFTA_OK;
}

FFTA_Status FFTA_CreateBandPassMaskF32(float* mask, uint32_t fftSize, float fs,
                                       float lowHz, float highHz, float transitionHz,
                                       FFTA_MaskShape shape)
{
    if (!mask) return FFTA_ERR_NULL;
    if (highHz < lowHz) return FFTA_ERR_BAD_CONFIG;
    const uint32_t bins = FFTA_OneSidedLength(fftSize);
    const float transition = (transitionHz > 0.0f) ? transitionHz : 0.0f;
    for (uint32_t k = 0; k < bins; ++k) {
        const float f = FFTA_BinToFrequency(k, fftSize, fs);
        float m = 1.0f;
        if (transition == 0.0f) {
            m = (f >= lowHz && f <= highHz) ? 1.0f : 0.0f;
        } else {
            if (f < lowHz - transition || f > highHz + transition) m = 0.0f;
            else if (f >= lowHz && f <= highHz) m = 1.0f;
            else if (f < lowHz) m = smooth01((f - (lowHz - transition)) / transition, shape);
            else m = 1.0f - smooth01((f - highHz) / transition, shape);
        }
        mask[k] = clamp01(m);
    }
    return FFTA_OK;
}

FFTA_Status FFTA_CreateBandStopMaskF32(float* mask, uint32_t fftSize, float fs,
                                       float lowHz, float highHz, float transitionHz,
                                       FFTA_MaskShape shape)
{
    FFTA_Status st = FFTA_CreateBandPassMaskF32(mask, fftSize, fs, lowHz, highHz, transitionHz, shape);
    if (st != FFTA_OK) return st;
    const uint32_t bins = FFTA_OneSidedLength(fftSize);
    for (uint32_t k = 0; k < bins; ++k) mask[k] = 1.0f - mask[k];
    return FFTA_OK;
}

FFTA_Status FFTA_CreateNotchMaskF32(float* mask, uint32_t fftSize, float fs,
                                    float centerHz, float bandwidthHz, float transitionHz,
                                    FFTA_MaskShape shape)
{
    const float half = 0.5f * ((bandwidthHz > 0.0f) ? bandwidthHz : 0.0f);
    return FFTA_CreateBandStopMaskF32(mask, fftSize, fs, centerHz - half, centerHz + half,
                                      transitionHz, shape);
}

FFTA_Status FFTA_CreateGaussianNotchMaskF32(float* mask, uint32_t fftSize, float fs,
                                            float centerHz, float sigmaHz, float depth)
{
    if (!mask) return FFTA_ERR_NULL;
    if (sigmaHz <= 0.0f) return FFTA_ERR_BAD_CONFIG;
    const uint32_t bins = FFTA_OneSidedLength(fftSize);
    if (depth < 0.0f) depth = 0.0f;
    if (depth > 1.0f) depth = 1.0f;
    for (uint32_t k = 0; k < bins; ++k) {
        const float f = FFTA_BinToFrequency(k, fftSize, fs);
        const float z = (f - centerHz) / sigmaHz;
        mask[k] = clamp01(1.0f - depth * expf(-0.5f * z * z));
    }
    return FFTA_OK;
}

FFTA_Status FFTA_CreateMultiNotchMaskF32(float* mask, uint32_t fftSize, float fs,
                                         const float* centersHz, const float* bandwidthsHz,
                                         uint32_t notchCount, float transitionHz,
                                         FFTA_MaskShape shape)
{
    if (!mask || (!centersHz && notchCount > 0u) || (!bandwidthsHz && notchCount > 0u)) return FFTA_ERR_NULL;
    const uint32_t bins = FFTA_OneSidedLength(fftSize);
    FFTA_CreateUnityMaskF32(mask, bins);
    float temp[1];
    (void)temp; /* Avoid dynamic allocation; caller should use repeated notch wrappers for strict embedded builds. */
    for (uint32_t k = 0; k < bins; ++k) {
        float m = 1.0f;
        const float f = FFTA_BinToFrequency(k, fftSize, fs);
        for (uint32_t i = 0; i < notchCount; ++i) {
            const float half = 0.5f * bandwidthsHz[i];
            const float low = centersHz[i] - half;
            const float high = centersHz[i] + half;
            float local;
            if (transitionHz <= 0.0f) local = (f >= low && f <= high) ? 0.0f : 1.0f;
            else if (f >= low && f <= high) local = 0.0f;
            else if (f > low - transitionHz && f < low) local = 1.0f - smooth01((f - (low - transitionHz)) / transitionHz, shape);
            else if (f > high && f < high + transitionHz) local = smooth01((f - high) / transitionHz, shape);
            else local = 1.0f;
            m *= clamp01(local);
        }
        mask[k] = m;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_ApplyRealMaskF32(FFTA_Complex32* spectrum,
                                  const float* mask,
                                  uint32_t length)
{
    if (!spectrum || !mask) return FFTA_ERR_NULL;
    for (uint32_t k = 0; k < length; ++k) {
        spectrum[k].re *= mask[k];
        spectrum[k].im *= mask[k];
    }
    return FFTA_OK;
}

FFTA_Status FFTA_ApplyRealMaskCopyF32(const FFTA_Complex32* input,
                                      const float* mask,
                                      FFTA_Complex32* output,
                                      uint32_t length)
{
    if (!input || !mask || !output) return FFTA_ERR_NULL;
    for (uint32_t k = 0; k < length; ++k) {
        output[k].re = input[k].re * mask[k];
        output[k].im = input[k].im * mask[k];
    }
    return FFTA_OK;
}

FFTA_Status FFTA_EnforceOneSidedRealIfftF32(FFTA_Complex32* spectrum,
                                            uint32_t spectrumLength,
                                            uint32_t fftSize)
{
    if (!spectrum) return FFTA_ERR_NULL;
    if (spectrumLength < FFTA_OneSidedLength(fftSize)) return FFTA_ERR_SIZE;
    spectrum[0].im = 0.0f;
    if ((fftSize % 2u) == 0u) spectrum[fftSize / 2u].im = 0.0f;
    return FFTA_OK;
}
