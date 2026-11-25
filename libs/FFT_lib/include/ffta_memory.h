#ifndef FFTA_MEMORY_H
#define FFTA_MEMORY_H

#include <stdint.h>
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct {
    uint32_t fftSize;
    uint32_t oneSidedBins;
    uint32_t timeBytes;
    uint32_t windowBytes;
    uint32_t spectrumBytes;
    uint32_t magnitudeBytes;
    uint32_t phaseBytes;
    uint32_t maskBytes;
    uint32_t totalBytes;
} FFTA_MemoryPlanF32;

FFTA_Status FFTA_GetMemoryPlanF32(uint32_t fftSize, uint8_t includeMask, FFTA_MemoryPlanF32* plan);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_MEMORY_H */
