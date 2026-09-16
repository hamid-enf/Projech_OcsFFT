/*
 * app_live_waterfall.h — LIVE waterfall + ADC->FFT->metrics on STM32H743
 *
 * زنجیره کامل با نقاط سینک «داده آماده ارسال»:
 *
 *   ADC DMA (timer trig, AXI SRAM)
 *      │  HAL_ADC_ConvHalfCpltCallback  →  [READY: نیمه‌بافر ADC پر شد]
 *      ▼
 *   SCB_InvalidateDCache(adcBuf)          ← cache coherency
 *      ▼
 *   تبدیل 16bit → float (ADC_SCALE)
 *      ▼
 *   ┌───────────────────────────────────────────────────────────┐
 *   │ STFT_ProcessBlock (waterfall مسیر)                         │
 *   │   → frame ready  →  STFT_GetLatestRow                     │
 *   │   → STFT_MagToDbU8                                        │
 *   │   → [READY-SEND: ردیف waterfall 8bit آماده است]  → UDP/UART │
 *   └───────────────────────────────────────────────────────────┘
 *
 *   ┌───────────────────────────────────────────────────────────┐
 *   │ FFTA_ProcessF32 (تحلیل فریم کامل: FFT + پیک + متریک)      │
 *   │   → [READY-SEND: FFTA_Result آماده است]                   │
 *   │   → GDEP frame (magnitude + status) → UDP/UART            │
 *   └───────────────────────────────────────────────────────────┘
 *
 * فراخوانی: هر دو مسیر از callback یکسان — مستقل از هم و اختیاری.
 *
 * NOTE: فایل قالب است — نام هندل‌ها (hadc1/huart3/...) را با CubeMX خودت
 * تطبیق بده. LWIP/UART ارسال‌ها از طریق FFTA_PlatformSendXxx انجام می‌شود.
 */

#ifndef APP_LIVE_WATERFALL_H
#define APP_LIVE_WATERFALL_H

#include <stdint.h>
#include <stdbool.h>

#include "ffta_stft.h"
#include "fft_analyzer.h"

#ifdef __cplusplus
extern "C" {
#endif

/* ------------------------------------------------------------------ */
/* Config                                                              */
/* ------------------------------------------------------------------ */

#define LW_N          4096u          /* FFT size (waterfall + analysis) */
#define LW_HOP        1024u          /* STFT hop = 75% overlap          */
#define LW_FS         48000u         /* sample rate                     */
#define LW_HISTORY    64u            /* spectrogram rows                */
#define LW_DB_FLOOR   (-90.0f)       /* waterfall dynamic range         */
#define LW_DB_SPAN    (90.0f)
#define LW_ADC_SCALE  (3.3f / 65535.0f)   /* 16-bit -> volts             */

#define LW_ANALYZE_EVERY_N_FRAMES  8u   /* تحلیل کامل هر ۸ فریم waterfall */

/* ------------------------------------------------------------------ */
/* انواع                                                               */
/* ------------------------------------------------------------------ */

/* ساختار خروجی تحلیلی (متریک‌ها) — همان که «آماده ارسال» می‌شود */
typedef struct {
    float fundamentalHz;
    float fundamentalAmp;
    float fundamentalPhase;
    float thdPercent;
    float thdDb;
    float snrDb;
    float sinadDb;
    float enob;
    float sfdrDb;
    float crest;
    float noiseFloor;
    uint32_t peakCount;
    uint32_t frameIndex;
} LW_AnalysisSnapshot;

/* ------------------------------------------------------------------ */
/* Init / callbacks                                                    */
/* ------------------------------------------------------------------ */

void LW_Init(void);

/* از HAL_ADC_ConvHalfCpltCallback صدا بزن. خروجی:
 *   true  → حداقل یک ردیف waterfall «آماده ارسال» شد
 *   false → هنوز فریم کامل نشده */
bool LW_OnAdcHalfComplete(const volatile uint16_t* adcBuf, uint32_t nSamples);

/* تحلیل کامل (مسیر B) — هر LW_ANALYZE_EVERY_N_FRAMES بار. samples باید
 * LW_N نمونه باشد. true → snapshot «آماده ارسال» شد. */
bool LW_RunAnalysis(const float* samples, uint32_t n);

/* بعد از LW_OnAdcHalfComplete اگر true برگشت، این را صدا بزن تا ردیف
 * waterfall (u8) را به لایه ارسال بدهد. */
const uint8_t* LW_GetWaterfallRow(uint32_t* lengthOut);

/* اگر تحلیل کامل این فریم انجام شد (هر LW_ANALYZE_EVERY_N_FRAMES بار)
 * true برمی‌گردد و snapshot آماده است. */
bool LW_GetAnalysisSnapshot(LW_AnalysisSnapshot* out);

/* برای ارسال — پیاده‌سازی platform (UART/UDP/USB) */
void LW_SendWaterfallRow(const uint8_t* row, uint32_t len);   /* weak */
void LW_SendAnalysisFrame(const LW_AnalysisSnapshot* snap);   /* weak */

#ifdef __cplusplus
}
#endif

#endif /* APP_LIVE_WATERFALL_H */
