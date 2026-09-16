#ifndef FFTA_WINDOW_H
#define FFTA_WINDOW_H

#include <stdint.h>
#include "ffta_config.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

FFTA_Status FFTA_CreateWindowF32(const FFTA_WindowConfig* cfg,
                                 float* window,
                                 uint32_t length,
                                 float* coherentGain,
                                 float* enbwBins);

FFTA_Status FFTA_ApplyWindowF32(float* samples,
                                const float* window,
                                uint32_t length);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_WINDOW_H */
