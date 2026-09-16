#include "ffta_memory.h"
#include "ffta_spectrum.h"
#include "ffta_types.h"

FFTA_Status FFTA_GetMemoryPlanF32(uint32_t fftSize, uint8_t includeMask, FFTA_MemoryPlanF32* plan)
{
    if (!plan) return FFTA_ERR_NULL;
    if (fftSize == 0u) return FFTA_ERR_BAD_CONFIG;
    const uint32_t bins = FFTA_OneSidedLength(fftSize);
    plan->fftSize = fftSize;
    plan->oneSidedBins = bins;
    plan->timeBytes = fftSize * (uint32_t)sizeof(float);
    plan->windowBytes = fftSize * (uint32_t)sizeof(float);
    plan->spectrumBytes = bins * (uint32_t)sizeof(FFTA_Complex32);
    plan->magnitudeBytes = bins * (uint32_t)sizeof(float);
    plan->phaseBytes = bins * (uint32_t)sizeof(float);
    plan->maskBytes = includeMask ? bins * (uint32_t)sizeof(float) : 0u;
    plan->totalBytes = plan->timeBytes + plan->windowBytes + plan->spectrumBytes +
                       plan->magnitudeBytes + plan->phaseBytes + plan->maskBytes;
    return FFTA_OK;
}
