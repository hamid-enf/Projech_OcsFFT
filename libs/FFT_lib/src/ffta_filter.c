#include "ffta_filter.h"
#include "ffta_spectrum.h"

FFTA_Status FFTA_FilterLowPassF32(FFTA_Complex32* spectrum, float* scratchMask,
                                  uint32_t fftSize, float fs, float cutoffHz,
                                  float transitionHz, FFTA_MaskShape shape)
{
    FFTA_Status st = FFTA_CreateLowPassMaskF32(scratchMask, fftSize, fs, cutoffHz, transitionHz, shape);
    if (st != FFTA_OK) return st;
    return FFTA_ApplyRealMaskF32(spectrum, scratchMask, FFTA_OneSidedLength(fftSize));
}

FFTA_Status FFTA_FilterHighPassF32(FFTA_Complex32* spectrum, float* scratchMask,
                                   uint32_t fftSize, float fs, float cutoffHz,
                                   float transitionHz, FFTA_MaskShape shape)
{
    FFTA_Status st = FFTA_CreateHighPassMaskF32(scratchMask, fftSize, fs, cutoffHz, transitionHz, shape);
    if (st != FFTA_OK) return st;
    return FFTA_ApplyRealMaskF32(spectrum, scratchMask, FFTA_OneSidedLength(fftSize));
}

FFTA_Status FFTA_FilterBandPassF32(FFTA_Complex32* spectrum, float* scratchMask,
                                   uint32_t fftSize, float fs, float lowHz, float highHz,
                                   float transitionHz, FFTA_MaskShape shape)
{
    FFTA_Status st = FFTA_CreateBandPassMaskF32(scratchMask, fftSize, fs, lowHz, highHz, transitionHz, shape);
    if (st != FFTA_OK) return st;
    return FFTA_ApplyRealMaskF32(spectrum, scratchMask, FFTA_OneSidedLength(fftSize));
}

FFTA_Status FFTA_FilterBandStopF32(FFTA_Complex32* spectrum, float* scratchMask,
                                   uint32_t fftSize, float fs, float lowHz, float highHz,
                                   float transitionHz, FFTA_MaskShape shape)
{
    FFTA_Status st = FFTA_CreateBandStopMaskF32(scratchMask, fftSize, fs, lowHz, highHz, transitionHz, shape);
    if (st != FFTA_OK) return st;
    return FFTA_ApplyRealMaskF32(spectrum, scratchMask, FFTA_OneSidedLength(fftSize));
}

FFTA_Status FFTA_FilterNotchF32(FFTA_Complex32* spectrum, float* scratchMask,
                                uint32_t fftSize, float fs, float centerHz,
                                float bandwidthHz, float transitionHz, FFTA_MaskShape shape)
{
    FFTA_Status st = FFTA_CreateNotchMaskF32(scratchMask, fftSize, fs, centerHz, bandwidthHz, transitionHz, shape);
    if (st != FFTA_OK) return st;
    return FFTA_ApplyRealMaskF32(spectrum, scratchMask, FFTA_OneSidedLength(fftSize));
}
