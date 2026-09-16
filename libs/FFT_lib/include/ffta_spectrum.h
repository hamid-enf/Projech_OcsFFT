#ifndef FFTA_SPECTRUM_H
#define FFTA_SPECTRUM_H

#include <stdint.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

FFTA_Status FFTA_ComputeMagnitudeF32(const FFTA_Complex32* spectrum,
                                     float* magnitude,
                                     uint32_t length);

FFTA_Status FFTA_ComputePhaseF32(const FFTA_Complex32* spectrum,
                                 float* phase,
                                 uint32_t length);

FFTA_Status FFTA_NormalizeOneSidedAmplitudeF32(float* magnitude,
                                               uint32_t fftSize,
                                               float coherentGain,
                                               FFTA_AmplitudeUnit unit);

uint32_t FFTA_OneSidedLength(uint32_t fftSize);
float FFTA_BinToFrequency(uint32_t binIndex, uint32_t fftSize, float samplingFrequency);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_SPECTRUM_H */
