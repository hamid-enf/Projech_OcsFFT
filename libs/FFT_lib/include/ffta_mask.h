#ifndef FFTA_MASK_H
#define FFTA_MASK_H

#include <stdint.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

FFTA_Status FFTA_CreateUnityMaskF32(float* mask, uint32_t length);
FFTA_Status FFTA_CreateDeleteBinsMaskF32(float* mask, uint32_t length,
                                         const uint32_t* bins, uint32_t binCount,
                                         uint32_t widthBins);
FFTA_Status FFTA_CreateExtractBinsMaskF32(float* mask, uint32_t length,
                                          const uint32_t* bins, uint32_t binCount,
                                          uint32_t widthBins);

FFTA_Status FFTA_CreateLowPassMaskF32(float* mask, uint32_t fftSize, float fs,
                                      float cutoffHz, float transitionHz,
                                      FFTA_MaskShape shape);
FFTA_Status FFTA_CreateHighPassMaskF32(float* mask, uint32_t fftSize, float fs,
                                       float cutoffHz, float transitionHz,
                                       FFTA_MaskShape shape);
FFTA_Status FFTA_CreateBandPassMaskF32(float* mask, uint32_t fftSize, float fs,
                                       float lowHz, float highHz, float transitionHz,
                                       FFTA_MaskShape shape);
FFTA_Status FFTA_CreateBandStopMaskF32(float* mask, uint32_t fftSize, float fs,
                                       float lowHz, float highHz, float transitionHz,
                                       FFTA_MaskShape shape);
FFTA_Status FFTA_CreateNotchMaskF32(float* mask, uint32_t fftSize, float fs,
                                    float centerHz, float bandwidthHz, float transitionHz,
                                    FFTA_MaskShape shape);
FFTA_Status FFTA_CreateGaussianNotchMaskF32(float* mask, uint32_t fftSize, float fs,
                                            float centerHz, float sigmaHz, float depth);
FFTA_Status FFTA_CreateMultiNotchMaskF32(float* mask, uint32_t fftSize, float fs,
                                         const float* centersHz, const float* bandwidthsHz,
                                         uint32_t notchCount, float transitionHz,
                                         FFTA_MaskShape shape);

FFTA_Status FFTA_ApplyRealMaskF32(FFTA_Complex32* spectrum,
                                  const float* mask,
                                  uint32_t length);

FFTA_Status FFTA_ApplyRealMaskCopyF32(const FFTA_Complex32* input,
                                      const float* mask,
                                      FFTA_Complex32* output,
                                      uint32_t length);

FFTA_Status FFTA_EnforceOneSidedRealIfftF32(FFTA_Complex32* spectrum,
                                            uint32_t spectrumLength,
                                            uint32_t fftSize);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_MASK_H */
