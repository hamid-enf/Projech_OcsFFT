#include "ffta_math.h"
#include "ffta_memory.h"
#include "ffta_spectrum.h"
#include "ffta_types.h"

/* R689 (FFT audit M-8): the largest transform this plan will describe.
 *
 * The bound is not arbitrary. Every field of the plan is a uint32_t
 * byte count, and the plan's whole purpose is to tell a caller how big
 * to make its buffers. At fftSize = 2^30 the time-domain buffer alone
 * is 2^30 * 4 = 2^32 bytes, which is exactly 0 in a uint32_t: the old
 * code handed back a plan saying "allocate 0 bytes" for a four-gigabyte
 * array, and a caller that believed it would write a gigabyte past the
 * end of its allocation.
 *
 * 2^26 samples is 64 Mi points -- a 256 MiB time buffer and roughly
 * 768 MiB of total plan. That is already far past anything this
 * library is for, and it leaves every intermediate product below 2^32
 * with room to spare, so the sum cannot wrap either. */
#define FFTA_MEMORY_PLAN_MAX_FFT 67108864u   /* 2^26 */

FFTA_Status FFTA_GetMemoryPlanF32(uint32_t fftSize, uint8_t includeMask, FFTA_MemoryPlanF32* plan)
{
    if (!plan) return FFTA_ERR_NULL;
    if (fftSize == 0u) return FFTA_ERR_BAD_CONFIG;
    /* The transform contract is power-of-two lengths (U-6). A plan for
     * a length the transform will refuse is a plan for an allocation
     * that can never be used. */
    if (!FFTA_IsPowerOfTwo(fftSize)) return FFTA_ERR_SIZE;
    if (fftSize > FFTA_MEMORY_PLAN_MAX_FFT) return FFTA_ERR_SIZE;

    {
        const uint32_t bins = FFTA_OneSidedLength(fftSize);
        /* Accumulate in 64 bits and refuse rather than report a wrapped
         * total. Below the cap above this cannot actually trigger --
         * which is the point: the check is the proof, not a hope. */
        const uint64_t timeBytes = (uint64_t)fftSize * sizeof(float);
        const uint64_t windowBytes = (uint64_t)fftSize * sizeof(float);
        const uint64_t spectrumBytes = (uint64_t)bins * sizeof(FFTA_Complex32);
        const uint64_t magnitudeBytes = (uint64_t)bins * sizeof(float);
        const uint64_t phaseBytes = (uint64_t)bins * sizeof(float);
        const uint64_t maskBytes = includeMask ? ((uint64_t)bins * sizeof(float)) : 0u;
        const uint64_t total = timeBytes + windowBytes + spectrumBytes +
                               magnitudeBytes + phaseBytes + maskBytes;

        if (total > 0xFFFFFFFFu) return FFTA_ERR_SIZE;

        plan->fftSize = fftSize;
        plan->oneSidedBins = bins;
        plan->timeBytes = (uint32_t)timeBytes;
        plan->windowBytes = (uint32_t)windowBytes;
        plan->spectrumBytes = (uint32_t)spectrumBytes;
        plan->magnitudeBytes = (uint32_t)magnitudeBytes;
        plan->phaseBytes = (uint32_t)phaseBytes;
        plan->maskBytes = (uint32_t)maskBytes;
        plan->totalBytes = (uint32_t)total;
    }
    return FFTA_OK;
}
