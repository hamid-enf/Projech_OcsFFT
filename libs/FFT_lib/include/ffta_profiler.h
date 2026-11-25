#ifndef FFTA_PROFILER_H
#define FFTA_PROFILER_H

#include <stdint.h>
#include <stdbool.h>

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
 *
 * THE CLOCK IS NOT 64 BITS ON ARM (R691 m-3). FFTA_ProfilerTicks64
 * returns a *zero-extended 32-bit* DWT counter there. It is 64 bits wide
 * and 32 bits deep. Two consequences, both easy to get wrong:
 *
 *   1. Never subtract two of them directly. Across a DWT wrap
 *      `end - start` underflows the 64-bit type: a measured 1400-cycle
 *      stage spanning the wrap reports 18446744069414585720 ticks,
 *      which is 3479 years at 168 MHz. Use FFTA_ProfilerDelta64, which
 *      recovers exactly one wrap -- the same guarantee
 *      FFTA_ProfilerElapsed already gave in 32 bits. Widening the API
 *      to 64 bits without widening the counter LOST that guarantee.
 *
 *   2. No interval longer than one DWT period is representable at all:
 *      2^32 cycles is 25.6 s at 168 MHz, 50.4 s at 85 MHz. For anything
 *      longer, keep an FFTA_TickEpoch and poll it more often than once
 *      per period. That state is caller-owned on purpose -- this library
 *      holds no mutable globals and .bss is zero by law.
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

/* Enables the DWT cycle counter on Cortex-M; a no-op on hosts.
 * DEMCR and DWT->CTRL are CORE-WIDE registers, not per-context state:
 * this is a system-startup call, not something each analyzer context or
 * each thread should do. Calling it twice is harmless; calling it from
 * two threads while a third is timing is not. On hosts it does nothing,
 * so host code need not guard it. */
void FFTA_ProfilerInit(void);

uint32_t FFTA_ProfilerGetCycles(void);

/* Difference of two 32-bit cycle counts, correct across one wrap. */
uint32_t FFTA_ProfilerElapsed(uint32_t startCycles, uint32_t endCycles);

/* Tick source: DWT->CYCCNT zero-extended on Cortex-M (32 bits deep, see
 * the note above), monotonic nanoseconds on host. */
uint64_t FFTA_ProfilerTicks64(void);

/* The ONLY correct way to difference two FFTA_ProfilerTicks64 values.
 * Recovers one counter wrap on ARM; a plain subtraction on hosts. */
uint64_t FFTA_ProfilerDelta64(uint64_t startTicks, uint64_t endTicks);

/* Software wrap epoch for intervals longer than one DWT period.
 * Caller-owned so the library keeps zero mutable globals. Not reentrant:
 * one epoch belongs to one timing context, and that context must poll it
 * more often than once per 2^32 ticks -- a period that passes unseen is
 * lost, not recovered. */
typedef struct {
    uint64_t epoch;   /* accumulated whole periods */
    uint32_t last;    /* last raw counter value seen */
    bool started;     /* false until the first sample */
} FFTA_TickEpoch;

void FFTA_TickEpochInit(FFTA_TickEpoch* epoch);

/* Extend a raw 32-bit counter reading to 64 bits. Pure: no hardware
 * access, so it is testable on any host. */
uint64_t FFTA_TickEpochExtend(FFTA_TickEpoch* epoch, uint32_t rawCounter);

/* Read the tick source and extend it. On ARM this is the wrap-free
 * clock; on hosts it simply forwards FFTA_ProfilerTicks64. */
uint64_t FFTA_ProfilerTicks64Epoch(FFTA_TickEpoch* epoch);

/* Print a stage profile table. ticksPerUs: ARM pass SystemCoreClock/1e6,
 * host pass 1000. Pass 0 to print raw ticks only. */
void FFTA_PrintStageProfile(const FFTA_StageProfile* profile, uint32_t ticksPerUs);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_PROFILER_H */
