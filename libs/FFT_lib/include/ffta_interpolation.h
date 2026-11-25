#ifndef FFTA_INTERPOLATION_H
#define FFTA_INTERPOLATION_H

#include <stdint.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

FFTA_Status FFTA_InterpolatePeakF32(const FFTA_Complex32* spectrum,
                                    const float* magnitude,
                                    uint32_t spectrumLength,
                                    uint32_t fftSize,
                                    float samplingFrequency,
                                    const FFTA_InterpolationConfig* cfg,
                                    FFTA_Peak* peak);

FFTA_Status FFTA_InterpolatePeaksF32(const FFTA_Complex32* spectrum,
                                     const float* magnitude,
                                     uint32_t spectrumLength,
                                     uint32_t fftSize,
                                     float samplingFrequency,
                                     const FFTA_InterpolationConfig* cfg,
                                     FFTA_Peak* peaks,
                                     uint32_t peakCount);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_INTERPOLATION_H */
