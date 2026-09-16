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
     * 32-bit wrap is fine: callers only take deltas. */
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
