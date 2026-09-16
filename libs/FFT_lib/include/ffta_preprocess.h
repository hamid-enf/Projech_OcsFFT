#ifndef FFTA_PREPROCESS_H
#define FFTA_PREPROCESS_H

#include <stdint.h>
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

FFTA_Status FFTA_CopyF32(const float* input, float* output, uint32_t length);
FFTA_Status FFTA_RemoveDcF32(float* samples, uint32_t length, float* removedMean);
FFTA_Status FFTA_DetrendLinearF32(float* samples, uint32_t length, float* slope, float* intercept);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_PREPROCESS_H */
