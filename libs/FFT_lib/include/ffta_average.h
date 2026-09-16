#ifndef FFTA_AVERAGE_H
#define FFTA_AVERAGE_H

#include <stdint.h>
#include <stdbool.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct {
    FFTA_AveragingConfig config;
    float* state;
    uint32_t length;
    uint32_t count;
    bool initialized;
} FFTA_AveragerF32;

FFTA_Status FFTA_AveragerInitF32(FFTA_AveragerF32* avg,
                                 const FFTA_AveragingConfig* cfg,
                                 float* stateBuffer,
                                 uint32_t length);

FFTA_Status FFTA_AveragerResetF32(FFTA_AveragerF32* avg);

FFTA_Status FFTA_AveragerProcessF32(FFTA_AveragerF32* avg,
                                    const float* input,
                                    float* output,
                                    uint32_t length);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_AVERAGE_H */
