#ifndef FFTA_PROFILER_H
#define FFTA_PROFILER_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/*
 * Per-stage pipeline profiler.
 *
 * When FFTA_ENABLE_STAGE_PROFILING=1, FFTA_ProcessF32 fills a
 * FFTA_StageProfile in the context. Units:
 *   - Cortex-M: DWT cycle counter (needs DWT enabled, see FFTA_ProfilerInit)
 *   - host:     nanoseconds (clock_gettime)
 * Convert to microseconds: ARM -> ticks / (SystemCoreClock/1e6),
 * host -> ticks / 1000.
 */

typedef struct {
    uint64_t copyTicks;         /* input -> work.time                */
    uint64_t dcRemovalTicks;    /* DC removal (if enabled)           */
    uint64_t detrendTicks;      /* linear detrend (if enabled)       */
    uint64_t windowTicks;       /* window multiply (if enabled)      */
    uint64_t fftTicks;          /* forward FFT backend               */
    uint64_t magnitudeTicks;    /* |X| per bin                       */
    uint64_t phaseTicks;        /* phase per bin (if enabled)        */
    uint64_t normalizeTicks;    /* amplitude normalization (if any)  */
    uint64_t noiseFloorTicks;   /* noise floor estimate (if enabled) */
    uint64_t peakDetectTicks;   /* peak detection (if enabled)       */
    uint64_t peakInterpTicks;   /* peak interpolation (if enabled)   */
    uint64_t harmonicTicks;     /* harmonic extraction (if enabled)  */
    uint64_t metricsTicks;      /* THD/SNR/SINAD/... (if enabled)    */
    uint64_t totalTicks;        /* whole FFTA_ProcessF32 call        */
} FFTA_StageProfile;

void FFTA_ProfilerInit(void);
uint32_t FFTA_ProfilerGetCycles(void);
uint32_t FFTA_ProfilerElapsed(uint32_t startCycles, uint32_t endCycles);

/* 64-bit tick source: DWT->CYCCNT on Cortex-M, monotonic ns on host. */
uint64_t FFTA_ProfilerTicks64(void);

/* Print a stage profile table. ticksPerUs: ARM pass SystemCoreClock/1e6,
 * host pass 1000. Pass 0 to print raw ticks only. */
void FFTA_PrintStageProfile(const FFTA_StageProfile* profile, uint32_t ticksPerUs);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_PROFILER_H */
