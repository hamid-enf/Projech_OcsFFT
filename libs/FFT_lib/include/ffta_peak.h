#ifndef FFTA_PEAK_H
#define FFTA_PEAK_H

#include <stdint.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

FFTA_Status FFTA_PeakDetectF32(const float* magnitude,
                               const float* phase,
                               uint32_t spectrumLength,
                               uint32_t fftSize,
                               float samplingFrequency,
                               const FFTA_PeakConfig* cfg,
                               float noiseFloor,
                               FFTA_Peak* peaks,
                               uint32_t* peakCountInOut);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_PEAK_H */
