/*
 * optimized_analysis.c — همان گزینه‌های بهینه‌سازی در C (STM32/Host)
 *
 * نشان می‌دهد:
 *   - cfg.phaseOnlyOnPeaks          (فاز فقط روی پیک‌ها)
 *   - cfg.peak.thresholdRelativeToMax (آستانه نسبی)
 *   - FFTA_PrintBuildInfo()         (تأیید نسخه/defineهای بیلد)
 *
 * Build (host):
 *   gcc -std=c99 -O2 -Wall -I stm32/include \
 *       'stm32/src/'*.c stm32/examples/optimized_analysis.c -lm -o /tmp/ffta_opt_demo
 */
#include "fft_analyzer.h"
#include "ffta_backend_cmsis.h"
#include <math.h>
#include <stdio.h>

#define N 4096u
#define FS 48000.0f

static float input[N];
static float workTime[N], workWindow[N], workPacked[N];
static FFTA_Complex32 workSpectrum[N / 2u + 1u];
static float workMagnitude[N / 2u + 1u], workPhase[N / 2u + 1u];
static FFTA_CmsisRfftF32State workState;

static void fill_signal(void)
{
    for (uint32_t n = 0; n < N; ++n) {
        const float t = (float)n / FS;
        input[n] = 0.95f * sinf(2.0f * 3.14159265f * 1000.0f * t)
                 + 0.40f * cosf(2.0f * 3.14159265f * 2000.0f * t)
                 + 0.167f * sinf(2.0f * 3.14159265f * 3000.0f * t);
    }
}

static void run_case(const char* name, bool phasePeaks, float relThreshold)
{
    FFTA_Config cfg = FFTA_DefaultConfig(N, FS);
    cfg.backend = FFTA_BACKEND_NATIVE_FAST;
    cfg.enablePhase = true;
    cfg.phaseOnlyOnPeaks = phasePeaks;
    cfg.peak.thresholdRelativeToMax = relThreshold;

    FFTA_WorkBuffersF32 work = {
        .time = workTime, .window = workWindow,
        .spectrum = workSpectrum, .magnitude = workMagnitude, .phase = workPhase,
        .timeLength = N, .windowLength = N,
        .spectrumLength = N / 2u + 1u, .magnitudeLength = N / 2u + 1u,
        .phaseLength = N / 2u + 1u,
        .backendScratch = workPacked, .backendScratchLength = N,
        .backendState = &workState, .backendStateBytes = sizeof(workState),
    };
    FFTA_Context ctx;
    FFTA_Result res;
    if (FFTA_InitF32(&ctx, &cfg, &work) != FFTA_OK) { printf("%s: init fail\n", name); return; }
    if (FFTA_ProcessF32(&ctx, input, N, &res) != FFTA_OK) { printf("%s: proc fail\n", name); return; }

    printf("%-30s | fund=%8.3f Hz  phase=%+.4f rad | peaks=%2u | THD=%5.2f%%  SFDR=%6.1f dB\n",
           name, res.FundamentalFrequency, res.FundamentalPhase,
           res.PeakCount, res.THDPercent, res.SFDR);
}

int main(void)
{
    FFTA_PrintBuildInfo();
    fill_signal();
    run_case("full", false, 0.0f);
    run_case("phaseOnlyOnPeaks", true, 0.0f);
    run_case("+ thresholdRel=0.001", true, 0.001f);
    return 0;
}
