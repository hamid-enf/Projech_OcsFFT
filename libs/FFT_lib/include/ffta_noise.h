#ifndef FFTA_NOISE_H
#define FFTA_NOISE_H

#include <stdint.h>
#include <stdbool.h>
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

FFTA_Status FFTA_EstimateNoiseFloorMeanF32(const float* magnitude,
                                           uint32_t length,
                                           const bool* excludeMask,
                                           float* noiseFloor);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_NOISE_H */
