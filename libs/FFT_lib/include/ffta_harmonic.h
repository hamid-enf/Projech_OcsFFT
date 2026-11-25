#ifndef FFTA_HARMONIC_H
#define FFTA_HARMONIC_H

#include <stdint.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

float FFTA_AliasFrequencyF32(float frequency, float samplingFrequency);

FFTA_Status FFTA_HarmonicExtractF32(const float* magnitude,
                                    const float* phase,
                                    uint32_t spectrumLength,
                                    uint32_t fftSize,
                                    float samplingFrequency,
                                    float fundamentalFrequency,
                                    const FFTA_HarmonicConfig* cfg,
                                    FFTA_Harmonic* harmonics,
                                    uint32_t* harmonicCountInOut);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_HARMONIC_H */
