/*
 * Host-side link/smoke check for the full CMSIS-DSP + FFTA closure.
 *
 * Builds the library with FFTA_USE_CMSIS_DSP=1 (generic/C-host CMSIS path)
 * plus vector ops, runs one 4096-point analysis and prints timing.
 *
 * Purpose: prove that the vendored CMSIS-DSP source set (third_party/cmsis)
 * is complete and linkable together with the analyzer, and to demonstrate
 * NATIVE_FAST vs PORTABLE_REFERENCE timing on the host.
 *
 * Usage (from repo root):
 *   gcc -std=c99 -O2 -Wall \
 *     -DFFTA_USE_CMSIS_DSP=1 \
 *     -I stm32/include \
 *     -I third_party/cmsis/CMSIS-DSP/Include \
 *     -I third_party/cmsis/CMSIS-DSP/PrivateInclude \
 *     stm32/src/*.c \
 *     third_party/cmsis/CMSIS-DSP/Source/CommonTables/*.c \
 *     third_party/cmsis/CMSIS-DSP/Source/TransformFunctions/*.c \
 *     third_party/cmsis/CMSIS-DSP/Source/BasicMathFunctions/arm_mult_f32.c \
 *     third_party/cmsis/CMSIS-DSP/Source/BasicMathFunctions/arm_offset_f32.c \
 *     third_party/cmsis/CMSIS-DSP/Source/BasicMathFunctions/arm_scale_f32.c \
 *     third_party/cmsis/CMSIS-DSP/Source/SupportFunctions/arm_copy_f32.c \
 *     third_party/cmsis/CMSIS-DSP/Source/ComplexMathFunctions/arm_cmplx_mag_f32.c \
 *     stm32/examples/host_cmsis_link_check.c -lm -o /tmp/host_cmsis_link_check
 */
#define _POSIX_C_SOURCE 199309L
#include "fft_analyzer.h"
#include "ffta_backend_cmsis.h"
#include <math.h>
#include <stdio.h>
#include <time.h>

#define N 4096u
#define FS 48000.0f

static float input[N];
static float workTime[N];
static float workWindow[N];
static FFTA_Complex32 workSpectrum[N / 2u + 1u];
static float workMagnitude[N / 2u + 1u];
static float workPhase[N / 2u + 1u];
static float workPacked[N];
static FFTA_CmsisRfftF32State workState;

static double now_ms(void)
{
    struct timespec ts;
    clock_gettime(CLOCK_MONOTONIC, &ts);
    return (double)ts.tv_sec * 1e3 + (double)ts.tv_nsec / 1e6;
}

static int run_one(const char* name, FFTA_BackendKind backend)
{
    FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
    cfg.window.type = FFTA_WINDOW_HANN;
    cfg.enableDcRemoval = true;
    cfg.enableWindow = true;
    cfg.backend = backend;

    FFTA_WorkBuffersF32 work = {
        .time = workTime, .window = workWindow,
        .spectrum = workSpectrum, .magnitude = workMagnitude, .phase = workPhase,
        .timeLength = N, .windowLength = N,
        .spectrumLength = N / 2u + 1u, .magnitudeLength = N / 2u + 1u,
        .phaseLength = N / 2u + 1u,
        .backendScratch = workPacked, .backendScratchLength = N,
        .backendState = &workState, .backendStateBytes = sizeof(workState),
    };

    for (uint32_t n = 0; n < N; ++n)
        input[n] = 0.8f * sinf(2.0f * 3.14159265358979323846f * 1000.0f * (float)n / FS);

    FFTA_Context ctx;
    FFTA_Result result;
    double t0 = now_ms();
    FFTA_Status st = FFTA_InitF32(&ctx, &cfg, &work);
    double t1 = now_ms();
    if (st != FFTA_OK) { printf("[%s] INIT FAILED status=%d\n", name, (int)st); return 1; }
    st = FFTA_ProcessF32(&ctx, input, N, &result);
    double t2 = now_ms();
    if (st != FFTA_OK) { printf("[%s] PROCESS FAILED status=%d\n", name, (int)st); return 1; }
    printf("[%s] init=%.2fms process=%.2fms  Fundamental: %.3f Hz, amp %.6f, phase %.6f rad\n",
           name, t1 - t0, t2 - t1,
           result.FundamentalFrequency, result.FundamentalAmplitude, result.FundamentalPhase);
#if FFTA_ENABLE_STAGE_PROFILING
    /* Host ticks are nanoseconds: ticksPerUs = 1000 */
    printf("[%s] stage profile (host ticks = ns):\n", name);
    FFTA_PrintStageProfile(&ctx.stageProfile, 1000u);
#endif
    return 0;
}

int main(void)
{
    int rc = 0;
#if defined(FFTA_USE_CMSIS_DSP) && (FFTA_USE_CMSIS_DSP == 1)
    printf("Build: FFTA_USE_CMSIS_DSP=1 (CMSIS-DSP compiled in)\n");
    rc |= run_one("NATIVE_FAST(cmsis)", FFTA_BACKEND_NATIVE_FAST);
#endif
    rc |= run_one("PORTABLE_REFERENCE", FFTA_BACKEND_PORTABLE_REFERENCE);
    return rc;
}
