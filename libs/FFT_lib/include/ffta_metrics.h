#ifndef FFTA_METRICS_H
#define FFTA_METRICS_H

#include <stdint.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

float FFTA_CrestFactorF32(const float* samples, uint32_t length);
FFTA_Status FFTA_ComputeMetricsF32(const float* timeSamples,
                                   uint32_t timeLength,
                                   const float* magnitude,
                                   uint32_t spectrumLength,
                                   const FFTA_MetricsConfig* cfg,
                                   FFTA_Result* result);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_METRICS_H */
