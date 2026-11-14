/*
 * app_live_waterfall.c — پیاده‌سازی زنجیره ADC->FFT->metrics + waterfall
 *
 * دو مسیر مستقل:
 *   A) STFT: ردیف waterfall (8-bit dB) — با نرخ هر hop
 *   B) FFTA : تحلیل کامل فریم (پیک/هارمونیک/متریک) — هر N فریم
 *
 * «مرز آماده ارسال» در هر مسیر با flag جدا مشخص شده:
 *   LW_FLAG_WATERFALL_READY   → ردیف u8 آماده
 *   LW_FLAG_ANALYSIS_READY    → snapshot متریک آماده
 */

#include "app_live_waterfall.h"
#include "ffta_stft_platform.h"
#include "ffta_stm32_memory.h"

#include <string.h>
#include <math.h>

#if defined(__arm__) || defined(__ICCARM__)
#include "ffta_stm32_memory.h"   /* FFTA_CacheInvalidateDmaBuffer (HAL) */
#else
/* host: no-op defined by the test */
#endif

/* ------------------------------------------------------------------ */
/* بافرها — کاری در DTCM، spectrogram/row در AXI (برای DMA/شبکه)      */
/* ------------------------------------------------------------------ */

#define DTCM_SECTION  __attribute__((section(".dtcmram"), aligned(32)))
#define AXISRAM_SECTION __attribute__((section(".axisram"), aligned(32)))

static float lwRing[LW_N]                DTCM_SECTION;
static float lwFrame[LW_N]               DTCM_SECTION;
static float lwWindow[LW_N]              DTCM_SECTION;
static float lwPacked[2u * LW_N]         DTCM_SECTION;  /* R692 N-1 */
static FFTA_Complex32 lwSpectrum[LW_N / 2u + 1u] DTCM_SECTION;
static float lwMag[LW_N / 2u + 1u]       DTCM_SECTION;
static float lwPhase[LW_N / 2u + 1u]     DTCM_SECTION;
static FFTA_CmsisRfftF32State lwState    DTCM_SECTION;

static float lwSpecgram[LW_HISTORY * (LW_N / 2u + 1u)] AXISRAM_SECTION;
static uint8_t lwRowU8[LW_N / 2u + 1u]   AXISRAM_SECTION;
static float lwTmpFloat[1024]            AXISRAM_SECTION;  /* تبدیل ADC */

/* بافرهای تحلیل کامل (مسیر B) */
static float lwAnaTime[LW_N]             DTCM_SECTION;
static float lwAnaWindow[LW_N]           DTCM_SECTION;
static float lwAnaPacked[LW_N]           DTCM_SECTION;
static FFTA_Complex32 lwAnaSpectrum[LW_N / 2u + 1u] DTCM_SECTION;
static float lwAnaMag[LW_N / 2u + 1u]    DTCM_SECTION;
static float lwAnaPhase[LW_N / 2u + 1u]  DTCM_SECTION;
static FFTA_CmsisRfftF32State lwAnaState DTCM_SECTION;

/* ------------------------------------------------------------------ */
/* حالت                                                                 */
/* ------------------------------------------------------------------ */

static STFT_Engine  lwStft;
static STFT_Config  lwStftCfg;
static STFT_Buffers lwStftBufs;

static FFTA_Context    lwCtx;
static FFTA_Config     lwCfg;
static FFTA_WorkBuffersF32 lwWork;

static LW_AnalysisSnapshot lwSnap;
static uint32_t lwFrameCounter;
static bool lwStftReady;        /* R689 M-7: did STFT_Init succeed? */
static bool lwWaterfallReady;
static bool lwAnalysisReady;

/* ------------------------------------------------------------------ */
/* Init                                                                */
/* ------------------------------------------------------------------ */

void LW_Init(void)
{
    /* ---- مسیر A: STFT ---- */
    memset(&lwStftCfg, 0, sizeof(lwStftCfg));
    lwStftCfg.fft_size      = LW_N;
    lwStftCfg.hop_size      = LW_HOP;
    lwStftCfg.sample_rate   = LW_FS;
    lwStftCfg.window        = FFTA_WINDOW_HANN;
    lwStftCfg.historyFrames = LW_HISTORY;
    lwStftCfg.removeDc      = true;
    lwStftCfg.computePhase  = false;

    memset(&lwStftBufs, 0, sizeof(lwStftBufs));
    lwStftBufs.ring           = lwRing;
    lwStftBufs.ringLength     = LW_N;
    lwStftBufs.frame          = lwFrame;
    lwStftBufs.frameLength    = LW_N;
    lwStftBufs.window         = lwWindow;
    lwStftBufs.windowLength   = LW_N;
    lwStftBufs.spectrum       = lwSpectrum;
    lwStftBufs.spectrumLength = LW_N / 2u + 1u;
    lwStftBufs.magnitude      = lwMag;
    lwStftBufs.magnitudeLength = LW_N / 2u + 1u;
    lwStftBufs.phase          = lwPhase;
    lwStftBufs.phaseLength    = LW_N / 2u + 1u;
    lwStftBufs.packed         = lwPacked;
    lwStftBufs.packedLength   = 2u * LW_N;   /* R692 N-1 */
    lwStftBufs.backendState   = &lwState;
    lwStftBufs.spectrogram    = lwSpecgram;
    lwStftBufs.spectrogramRows = LW_HISTORY;
    lwStftBufs.spectrogramCols = LW_N / 2u + 1u;

    /* R689 (FFT audit M-7): the init status is CHECKED, not discarded.
     * This used to be `(void)STFT_Init(...)`. On a part where the
     * CMSIS backend refuses to start, or with a window this build does
     * not carry, Init fails having already zeroed the engine — and the
     * sample feed below would then have stored through a null ring.
     * An example is read as the recommended shape, so it has to show
     * the right one. */
    lwStftReady = (STFT_Init(&lwStft, &lwStftCfg, &lwStftBufs) == FFTA_OK);

    /* ---- مسیر B: تحلیل کامل ---- */
    lwCfg = FFTA_DefaultConfig(LW_N, (float)LW_FS);
    lwCfg.backend          = FFTA_BACKEND_NATIVE_FAST;
    lwCfg.enablePhase      = true;
    lwCfg.phaseOnlyOnPeaks = true;
    lwCfg.peak.thresholdRelativeToMax = 0.001f;

    memset(&lwWork, 0, sizeof(lwWork));
    lwWork.time            = lwAnaTime;
    lwWork.window          = lwAnaWindow;
    lwWork.spectrum        = lwAnaSpectrum;
    lwWork.magnitude       = lwAnaMag;
    lwWork.phase           = lwAnaPhase;
    lwWork.timeLength      = LW_N;
    lwWork.windowLength    = LW_N;
    lwWork.spectrumLength  = LW_N / 2u + 1u;
    lwWork.magnitudeLength = LW_N / 2u + 1u;
    lwWork.phaseLength     = LW_N / 2u + 1u;
    lwWork.backendScratch      = lwAnaPacked;
    lwWork.backendScratchLength = LW_N;
    lwWork.backendState        = &lwAnaState;
    lwWork.backendStateBytes   = sizeof(lwAnaState);

    (void)FFTA_InitF32(&lwCtx, &lwCfg, &lwWork);

    lwFrameCounter   = 0u;
    lwWaterfallReady = false;
    lwAnalysisReady  = false;
}

/* ------------------------------------------------------------------ */
/* ADC DMA callback                                                    */
/* ------------------------------------------------------------------ */

bool LW_OnAdcHalfComplete(const volatile uint16_t* adcBuf, uint32_t nSamples)
{
    lwWaterfallReady = false;
    lwAnalysisReady  = false;

    if (!adcBuf || nSamples == 0u) return false;

    /* ۱) cache coherency — DMA نوشته، CPU می‌خواند */
    FFTA_CacheInvalidateDmaBuffer((void*)adcBuf, nSamples * sizeof(uint16_t));

    /* ۲) تبدیل 16bit → float */
    if (nSamples > 1024u) nSamples = 1024u;
    for (uint32_t i = 0u; i < nSamples; ++i)
        lwTmpFloat[i] = (float)adcBuf[i] * LW_ADC_SCALE;

    /* ۳) مسیر A: STFT — waterfall */
    if (!lwStftReady) return false;     /* R689 M-7 */
    FFTA_Status st = STFT_ProcessBlock(&lwStft, lwTmpFloat, nSamples);
    if (st == STFT_FRAME_READY) {
        /* ردیف جدید در دسترس — تبدیل به u8 (آماده ارسال) */
        STFT_GetLatestRow(&lwStft, lwMag);
        STFT_MagToDbU8(lwMag, lwRowU8, LW_N / 2u + 1u,
                       1.0f, LW_DB_FLOOR, LW_DB_SPAN);
        lwWaterfallReady = true;
        return true;
    }
    return false;
}

const uint8_t* LW_GetWaterfallRow(uint32_t* lengthOut)
{
    if (!lwWaterfallReady) return NULL;
    if (lengthOut) *lengthOut = LW_N / 2u + 1u;
    return lwRowU8;
}

bool LW_GetAnalysisSnapshot(LW_AnalysisSnapshot* out)
{
    if (!lwAnalysisReady || !out) return false;
    *out = lwSnap;
    return true;
}

/* ------------------------------------------------------------------ */
/* تحلیل کامل (مسیر B) — بعد از هر hop یا هر N فریم صدا بزن            */
/* ------------------------------------------------------------------ */

bool LW_RunAnalysis(const float* samples, uint32_t n)
{
    if (n != LW_N) return false;

    lwFrameCounter++;
    if ((lwFrameCounter % LW_ANALYZE_EVERY_N_FRAMES) != 0u)
        return false;   /* این فریم تحلیل کامل نمی‌خواهد */

    FFTA_Result res;
    if (FFTA_ProcessF32(&lwCtx, samples, LW_N, &res) != FFTA_OK)
        return false;

    memset(&lwSnap, 0, sizeof(lwSnap));
    lwSnap.fundamentalHz    = res.FundamentalFrequency;
    lwSnap.fundamentalAmp   = res.FundamentalAmplitude;
    lwSnap.fundamentalPhase = res.FundamentalPhase;
    lwSnap.thdPercent       = res.THDPercent;
    lwSnap.thdDb            = res.THDdB;
    lwSnap.snrDb            = res.SNR;
    lwSnap.sinadDb          = res.SINAD;
    lwSnap.enob             = res.ENOB;
    lwSnap.sfdrDb           = res.SFDR;
    lwSnap.crest            = res.CrestFactor;
    lwSnap.noiseFloor       = res.NoiseFloor;
    lwSnap.peakCount        = res.PeakCount;
    lwSnap.frameIndex       = lwFrameCounter;

    lwAnalysisReady = true;
    return true;
}

/* ------------------------------------------------------------------ */
/* ارسال‌ها — weak؛ در main.c با UART/UDP/USB واقعی جایگزین کن          */
/* ------------------------------------------------------------------ */

__attribute__((weak)) void LW_SendWaterfallRow(const uint8_t* row, uint32_t len)
{
    (void)row; (void)len;
    /* مثال: HAL_UART_Transmit_DMA(&huart3, (uint8_t*)row, len); */
}

__attribute__((weak)) void LW_SendAnalysisFrame(const LW_AnalysisSnapshot* snap)
{
    (void)snap;
    /* مثال: ارسال struct به‌صورت باینری یا از طریق GDEP_DSP_BuildFftMagnitudeF32 */
}
