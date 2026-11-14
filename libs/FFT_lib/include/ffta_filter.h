#ifndef FFTA_FILTER_H
#define FFTA_FILTER_H

#include "ffta_status.h"
#include "ffta_mask.h"

#ifdef __cplusplus
extern "C" {
#endif

FFTA_Status FFTA_FilterLowPassF32(FFTA_Complex32* spectrum, float* scratchMask,
                                  uint32_t fftSize, float fs, float cutoffHz,
                                  float transitionHz, FFTA_MaskShape shape);
FFTA_Status FFTA_FilterHighPassF32(FFTA_Complex32* spectrum, float* scratchMask,
                                   uint32_t fftSize, float fs, float cutoffHz,
                                   float transitionHz, FFTA_MaskShape shape);
FFTA_Status FFTA_FilterBandPassF32(FFTA_Complex32* spectrum, float* scratchMask,
                                   uint32_t fftSize, float fs, float lowHz, float highHz,
                                   float transitionHz, FFTA_MaskShape shape);
FFTA_Status FFTA_FilterBandStopF32(FFTA_Complex32* spectrum, float* scratchMask,
                                   uint32_t fftSize, float fs, float lowHz, float highHz,
                                   float transitionHz, FFTA_MaskShape shape);
FFTA_Status FFTA_FilterNotchF32(FFTA_Complex32* spectrum, float* scratchMask,
                                uint32_t fftSize, float fs, float centerHz,
                                float bandwidthHz, float transitionHz, FFTA_MaskShape shape);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_FILTER_H */
