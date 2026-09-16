#include "ffta_spectrum_edit.h"
#include <math.h>

FFTA_Status FFTA_DeleteBinsF32(FFTA_Complex32* spectrum, uint32_t spectrumLength,
                               const uint32_t* bins, uint32_t binCount, uint32_t widthBins)
{
    if (!spectrum || (!bins && binCount > 0u)) return FFTA_ERR_NULL;
    for (uint32_t i = 0; i < binCount; ++i) {
        const uint32_t b = bins[i];
        if (b >= spectrumLength) continue;
        const uint32_t lo = (b > widthBins) ? (b - widthBins) : 0u;
        const uint32_t hi = ((b + widthBins) < spectrumLength) ? (b + widthBins) : (spectrumLength - 1u);
        for (uint32_t k = lo; k <= hi; ++k) {
            spectrum[k].re = 0.0f;
            spectrum[k].im = 0.0f;
        }
    }
    return FFTA_OK;
}

FFTA_Status FFTA_ExtractBinsF32(const FFTA_Complex32* input, FFTA_Complex32* output,
                                uint32_t spectrumLength, const uint32_t* bins,
                                uint32_t binCount, uint32_t widthBins)
{
    if (!input || !output || (!bins && binCount > 0u)) return FFTA_ERR_NULL;
    for (uint32_t k = 0; k < spectrumLength; ++k) {
        output[k].re = 0.0f;
        output[k].im = 0.0f;
    }
    for (uint32_t i = 0; i < binCount; ++i) {
        const uint32_t b = bins[i];
        if (b >= spectrumLength) continue;
        const uint32_t lo = (b > widthBins) ? (b - widthBins) : 0u;
        const uint32_t hi = ((b + widthBins) < spectrumLength) ? (b + widthBins) : (spectrumLength - 1u);
        for (uint32_t k = lo; k <= hi; ++k) output[k] = input[k];
    }
    return FFTA_OK;
}

FFTA_Status FFTA_ChangeBinAmplitudeF32(FFTA_Complex32* spectrum, uint32_t spectrumLength,
                                       uint32_t binIndex, float gain)
{
    if (!spectrum) return FFTA_ERR_NULL;
    if (binIndex >= spectrumLength) return FFTA_ERR_SIZE;
    spectrum[binIndex].re *= gain;
    spectrum[binIndex].im *= gain;
    return FFTA_OK;
}

FFTA_Status FFTA_ChangeBinPhaseF32(FFTA_Complex32* spectrum, uint32_t spectrumLength,
                                   uint32_t binIndex, float phaseRad)
{
    if (!spectrum) return FFTA_ERR_NULL;
    if (binIndex >= spectrumLength) return FFTA_ERR_SIZE;
    const float c = cosf(phaseRad);
    const float s = sinf(phaseRad);
    const float re = spectrum[binIndex].re;
    const float im = spectrum[binIndex].im;
    spectrum[binIndex].re = re * c - im * s;
    spectrum[binIndex].im = re * s + im * c;
    return FFTA_OK;
}
