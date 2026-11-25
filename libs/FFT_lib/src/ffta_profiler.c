/* Must precede every system header so clock_gettime is visible on POSIX
 * hosts. Windows uses QueryPerformanceCounter instead (see Ticks64). */
#ifndef _WIN32
#define _POSIX_C_SOURCE 199309L
#endif

#include "ffta_profiler.h"

/*
 * DWT access is only safe when the *compiler* targets real ARM hardware:
 * __arm__ is emitted by arm-none-eabi-gcc and armclang, __CC_ARM by AC5,
 * __ICCARM__ by IAR. Project-level macros (ARM_MATH_CM7, __ARM_ARCH_7EM__)
 * must NOT be used here — they can be emulated in host builds and reading
 * 0xE0001004 on x86 is a segfault.
 */
#if defined(__arm__) || defined(__CC_ARM) || defined(__ICCARM__)
#define FFTA_PROF_HAS_DWT 1
#define FFTA_DEMCR      (*(volatile uint32_t*)0xE000EDFCu)
#define FFTA_DWT_CTRL   (*(volatile uint32_t*)0xE0001000u)
#define FFTA_DWT_CYCCNT (*(volatile uint32_t*)0xE0001004u)
#define FFTA_TRCENA     (1u << 24)
#define FFTA_CYCCNTENA  (1u << 0)
#else
#define FFTA_PROF_HAS_DWT 0
#endif

#ifdef _WIN32
#include <windows.h>   /* QueryPerformanceCounter/Frequency (monotonic) */
#else
#include <time.h>      /* clock_gettime(CLOCK_MONOTONIC) */
#endif
#include <stdio.h>

void FFTA_ProfilerInit(void)
{
#if FFTA_PROF_HAS_DWT
    FFTA_DEMCR |= FFTA_TRCENA;
    FFTA_DWT_CYCCNT = 0u;
    FFTA_DWT_CTRL |= FFTA_CYCCNTENA;
#endif
}

uint32_t FFTA_ProfilerGetCycles(void)
{
#if FFTA_PROF_HAS_DWT
    return FFTA_DWT_CYCCNT;
#else
    return 0u;
#endif
}

uint32_t FFTA_ProfilerElapsed(uint32_t startCycles, uint32_t endCycles)
{
    return endCycles - startCycles;
}

uint64_t FFTA_ProfilerTicks64(void)
{
#if FFTA_PROF_HAS_DWT
    /* DWT->CYCCNT must be enabled first (FFTA_ProfilerInit / DWT_Init).
     * R691 m-3: this is 64 bits wide and 32 bits DEEP. The old comment
     * here said "32-bit wrap is fine: callers only take deltas", which
     * was exactly backwards -- a delta of two zero-extended values is
     * the one operation the wrap breaks, because the subtraction no
     * longer wraps with the counter. Difference these with
     * FFTA_ProfilerDelta64, not with `-`. */
    return (uint64_t)FFTA_DWT_CYCCNT;
#elif defined(_WIN32)
    /* Windows host: QueryPerformanceCounter is THE monotonic clock
     * (clock_gettime/CLOCK_MONOTONIC do not exist under MSVC). */
    LARGE_INTEGER freq, counter;
    QueryPerformanceFrequency(&freq);
    QueryPerformanceCounter(&counter);
    return (uint64_t)((double)counter.QuadPart * 1e9 / (double)freq.QuadPart);
#else
    struct timespec ts;
    clock_gettime(CLOCK_MONOTONIC, &ts);
    return (uint64_t)ts.tv_sec * 1000000000ull + (uint64_t)ts.tv_nsec;
#endif
}

uint64_t FFTA_ProfilerDelta64(uint64_t startTicks, uint64_t endTicks)
{
#if FFTA_PROF_HAS_DWT
    /* The tick source is 32 bits deep here, so truncate back to its real
     * width and let unsigned 32-bit arithmetic wrap the way the counter
     * does. This is FFTA_ProfilerElapsed -- deliberately reused rather
     * than reimplemented, so the ARM path carries no arithmetic that the
     * host battery cannot exercise. Good for one wrap; an interval
     * longer than 2^32 ticks is not representable by this clock, with or
     * without this function. */
    return (uint64_t)FFTA_ProfilerElapsed((uint32_t)startTicks,
                                          (uint32_t)endTicks);
#else
    /* Host: a true 64-bit nanosecond clock. 585 years of headroom. */
    return endTicks - startTicks;
#endif
}

void FFTA_TickEpochInit(FFTA_TickEpoch* epoch)
{
    if (!epoch) return;
    epoch->epoch = 0u;
    epoch->last = 0u;
    epoch->started = false;
}

uint64_t FFTA_TickEpochExtend(FFTA_TickEpoch* epoch, uint32_t rawCounter)
{
    if (!epoch) return (uint64_t)rawCounter;
    if (!epoch->started) {
        epoch->started = true;
    } else if (rawCounter < epoch->last) {
        /* The counter only ever counts up, so a reading below the last
         * one means it rolled over -- once. If a whole period went by
         * unobserved this cannot tell, which is why the header makes the
         * polling rate the caller's contract. */
        epoch->epoch += 0x100000000ull;
    }
    epoch->last = rawCounter;
    return epoch->epoch + (uint64_t)rawCounter;
}

uint64_t FFTA_ProfilerTicks64Epoch(FFTA_TickEpoch* epoch)
{
#if FFTA_PROF_HAS_DWT
    return FFTA_TickEpochExtend(epoch, FFTA_DWT_CYCCNT);
#else
    /* The host clock is already 64 bits deep; nothing to extend. */
    (void)epoch;
    return FFTA_ProfilerTicks64();
#endif
}

void FFTA_PrintStageProfile(const FFTA_StageProfile* p, uint32_t ticksPerUs)
{
    if (!p) return;

    const char* names[] = {
        "copy", "dc_removal", "detrend", "window", "fft",
        "magnitude", "phase", "normalize", "noise_floor",
        "peak_detect", "peak_interp", "harmonic", "metrics", "TOTAL"
    };
    const uint64_t vals[] = {
        p->copyTicks, p->dcRemovalTicks, p->detrendTicks, p->windowTicks,
        p->fftTicks, p->magnitudeTicks, p->phaseTicks, p->normalizeTicks,
        p->noiseFloorTicks, p->peakDetectTicks, p->peakInterpTicks,
        p->harmonicTicks, p->metricsTicks, p->totalTicks
    };
    const unsigned count = sizeof(names) / sizeof(names[0]);

    if (p->totalTicks == 0u) {
        printf("stage_profile: EMPTY — FFTA_ENABLE_STAGE_PROFILING is not "
               "defined (or old library copy). Add it to the build defines.\n");
        return;
    }

    /* NOTE: use %lu with (unsigned long) cast — newlib-nano printf does not
     * support %llu unless -u _printf_lld is passed to the linker. */
    printf("stage_profile {\n");
    for (unsigned i = 0; i < count; ++i) {
        uint64_t v = vals[i];
        if (ticksPerUs > 0u) {
            printf("  %-13s %10lu ticks  %9.1f us\n", names[i],
                   (unsigned long)v, (double)v / (double)ticksPerUs);
        } else {
            printf("  %-13s %10lu ticks\n", names[i], (unsigned long)v);
        }
    }
    printf("}\n");
}
