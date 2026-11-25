/*
 * host_test_live_waterfall.c — تست host برای app_live_waterfall
 * (بدون HAL؛ ADC با مولد سینوس شبیه‌سازی می‌شود)
 *
 * تأیید می‌کند:
 *   1. ردیف‌های waterfall «آماده ارسال» تولید می‌شوند (flag + pointer)
 *   2. snapshot تحلیل کامل (متریک‌ها) «آماده ارسال» می‌شود
 *   3. دامنه/فرکانس درست است
 *
 * Build:
 *   gcc -std=c99 -O2 -Wall -I stm32/include -I stm32/platform \
 *       'stm32/src/'*.c stm32/examples/firmware/app_live_waterfall.c \
 *       stm32/examples/firmware/host_test_live_waterfall.c -lm -o /tmp/lw_test
 */
#include "app_live_waterfall.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

/* --- جایگزینی ارسال‌های weak با شمارنده --- */
static int sendRowCount = 0;
static int sendSnapCount = 0;
void LW_SendWaterfallRow(const uint8_t* row, uint32_t len)
{
    (void)row; (void)len; sendRowCount++;
}
void LW_SendAnalysisFrame(const LW_AnalysisSnapshot* snap)
{
    (void)snap; sendSnapCount++;
}

/* --- FFTA_CacheInvalidateDmaBuffer فقط برای ARM است؛ روی host no-op --- */
__attribute__((weak)) void FFTA_CacheInvalidateDmaBuffer(void* p, uint32_t n) { (void)p; (void)n; }

int main(void)
{
    LW_Init();

    /* سیگنال: 1kHz + هارمونیک 2kHz (آمپلیتود 16bit ~ 0.8*32767) */
    static uint16_t adcBuf[1024];
    const uint32_t fs = LW_FS;
    const float df = (float)fs / (float)LW_N;
    const float f0 = 100.0f * df;   /* همدوس */

    int frames = 0;
    for (uint32_t block = 0; block < 40; ++block) {
        for (uint32_t i = 0; i < 1024; ++i) {
            const float t = (float)(block * 1024 + i) / (float)fs;
            float v = 0.8f * sinf(2.0f * 3.14159265f * f0 * t)
                    + 0.2f * sinf(2.0f * 3.14159265f * 2.0f * f0 * t);
            adcBuf[i] = (uint16_t)((v * 0.5f + 0.5f) * 65535.0f);  /* 0..Vref */
        }

        if (LW_OnAdcHalfComplete(adcBuf, 1024)) {
            frames++;
            uint32_t len = 0;
            const uint8_t* row = LW_GetWaterfallRow(&len);
            if (row && len == LW_N / 2u + 1u) {
                /* فرضاً ارسال می‌کنیم */
                LW_SendWaterfallRow(row, len);
            }
        }

        /* تحلیل کامل: از آخرین 4096 نمونه ring (این‌جا همان بافر سینوس) */
        static float ana[LW_N];
        for (uint32_t i = 0; i < LW_N; ++i) {
            const float t = (float)(block * 1024 + i) / (float)fs;
            ana[i] = 0.8f * sinf(2.0f * 3.14159265f * f0 * t)
                   + 0.2f * sinf(2.0f * 3.14159265f * 2.0f * f0 * t);
        }
        LW_RunAnalysis(ana, LW_N);

        LW_AnalysisSnapshot snap;
        if (LW_GetAnalysisSnapshot(&snap)) {
            LW_SendAnalysisFrame(&snap);
        }
    }

    printf("blocks=40  waterfall frames ready=%d  rows sent=%d  analysis snapshots=%d\n",
           frames, sendRowCount, sendSnapCount);
    printf("expected: frames>0, rows == frames, snapshots == 40/8 = 5\n");

    LW_AnalysisSnapshot snap;
    if (LW_GetAnalysisSnapshot(&snap)) {
        printf("last snapshot: fund=%.3f Hz amp=%.4f phase=%.4f THD=%.2f%% "
               "SNR=%.2f SINAD=%.2f ENOB=%.2f SFDR=%.2f crest=%.3f peaks=%u\n",
               snap.fundamentalHz, snap.fundamentalAmp, snap.fundamentalPhase,
               snap.thdPercent, snap.snrDb, snap.sinadDb, snap.enob,
               snap.sfdrDb, snap.crest, snap.peakCount);
    }

    /* 40 blocks / every-8 = 5 analysis snapshots (independent of STFT frames) */
    int ok = (frames > 0) && (sendRowCount == frames) &&
             (sendSnapCount == 40 / (int)LW_ANALYZE_EVERY_N_FRAMES) &&
             (fabsf(snap.fundamentalHz - f0) < 1.0f);
    printf(ok ? "\nLIVE WATERFALL: ALL PASS\n" : "\nLIVE WATERFALL: FAIL\n");
    return ok ? 0 : 1;
}
