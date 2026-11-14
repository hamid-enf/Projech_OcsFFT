/*
 * STFT + ADC DMA + export — integration example for STM32H743.
 *
 * Pipeline:
 *   ADC1 (timer-triggered, DMA circular)  ->  HAL_ADC_ConvCpltCallback
 *     -> STFT_ProcessBlock (ring + auto scheduler)
 *     -> frame ready -> STFT_GetLatestRow -> STFT_MagToDbU8 (2049 -> 2049 bytes)
 *     -> optional: UART DMA / Ethernet (LWIP) / USB CDC
 *
 * This file is a template: wire the exact handles/names from your CubeMX
 * project (hadc1, huart3, htim2, dma buffers in AXI SRAM).
 *
 * Memory plan (N=4096, history=64):
 *   ring 16KB + frame 16KB + window 16KB + packed 16KB + spectrum 32KB
 *   + magnitude 8KB + spectrogram 64*2049*4 = 512KB
 *   -> keep spectrogram in AXI SRAM (RAM_D1), working buffers in DTCM.
 */

#include "ffta_stft.h"
#include "ffta_stft_platform.h"   /* platform glue: uart/eth send */

/* ------------------------------------------------------------------ */
/* Config                                                              */
/* ------------------------------------------------------------------ */

#define STFT_N       4096u
#define STFT_HOP     1024u          /* 75% overlap */
#define STFT_FS      48000u
#define STFT_HISTORY 64u            /* frames kept in spectrogram ring */
#define STFT_DB_FLOOR (-90.0f)      /* waterfall dynamic range */
#define STFT_DB_SPAN  (90.0f)

/* ------------------------------------------------------------------ */
/* Buffers                                                             */
/* ------------------------------------------------------------------ */

/* Working buffers: DTCM (CPU-only). */
#define DTCM_SECTION __attribute__((section(".dtcmram"), aligned(32)))
static float stftRing[STFT_N]         DTCM_SECTION;
static float stftFrame[STFT_N]        DTCM_SECTION;
static float stftWindow[STFT_N]       DTCM_SECTION;
static float stftPacked[2u * STFT_N]  DTCM_SECTION;  /* R692 N-1 */
static FFTA_Complex32 stftSpectrum[STFT_N / 2u + 1u] DTCM_SECTION;
static float stftMag[STFT_N / 2u + 1u] DTCM_SECTION;
static float stftPhase[STFT_N / 2u + 1u] DTCM_SECTION;
static FFTA_CmsisRfftF32State stftState DTCM_SECTION;

/* Spectrogram: AXI SRAM (DMA-visible, large). */
#define AXISRAM_SECTION __attribute__((section(".axisram"), aligned(32)))
static float stftSpectrogram[STFT_HISTORY * (STFT_N / 2u + 1u)] AXISRAM_SECTION;

/* Waterfall row in dB, u8 — ready to stream. */
static uint8_t stftRowU8[STFT_N / 2u + 1u] AXISRAM_SECTION;

static STFT_Engine stftEngine;
static STFT_Config stftCfg;
static STFT_Buffers stftBufs;

/* ------------------------------------------------------------------ */
/* Init                                                                */
/* ------------------------------------------------------------------ */

void AppStft_Init(void)
{
    stftCfg.fft_size       = STFT_N;
    stftCfg.hop_size       = STFT_HOP;
    stftCfg.sample_rate    = STFT_FS;
    stftCfg.window         = FFTA_WINDOW_HANN;
    stftCfg.kaiserBeta     = 8.6f;
    stftCfg.gaussianSigma  = 0.4f;
    stftCfg.customWindow   = NULL;
    stftCfg.historyFrames  = STFT_HISTORY;
    stftCfg.removeDc       = true;
    stftCfg.computePhase   = false;

    stftBufs.ring           = stftRing;
    stftBufs.ringLength     = STFT_N;
    stftBufs.frame          = stftFrame;
    stftBufs.frameLength    = STFT_N;
    stftBufs.window         = stftWindow;
    stftBufs.windowLength   = STFT_N;
    stftBufs.spectrum       = stftSpectrum;
    stftBufs.spectrumLength = STFT_N / 2u + 1u;
    stftBufs.magnitude      = stftMag;
    stftBufs.magnitudeLength = STFT_N / 2u + 1u;
    stftBufs.phase          = stftPhase;
    stftBufs.phaseLength    = STFT_N / 2u + 1u;
    stftBufs.packed         = stftPacked;
    stftBufs.packedLength   = 2u * STFT_N;   /* R692 N-1 */
    stftBufs.backendState   = &stftState;
    stftBufs.spectrogram    = stftSpectrogram;
    stftBufs.spectrogramRows = STFT_HISTORY;
    stftBufs.spectrogramCols = STFT_N / 2u + 1u;

    FFTA_Status st = STFT_Init(&stftEngine, &stftCfg, &stftBufs);
    if (st != FFTA_OK) {
        /* handle init error (config/buffer size) */
    }
}

/* ------------------------------------------------------------------ */
/* ADC DMA callback -> STFT                                            */
/* ------------------------------------------------------------------ */

/* Called by HAL when one half of the DMA circular buffer is full. */
void AppStft_OnAdcHalfComplete(const volatile uint16_t* adcBuf, uint32_t nSamples)
{
    /* 1. make the DMA-written samples visible to the CPU (D-cache) */
    FFTA_CacheInvalidateDmaBuffer((void*)adcBuf, nSamples * sizeof(uint16_t));

    /* 2. convert raw ADC codes to float volts (16-bit) */
    static float tmp[1024];
    for (uint32_t i = 0; i < nSamples; ++i)
        tmp[i] = (float)adcBuf[i] * (3.3f / 65535.0f);

    /* 3. feed the STFT engine; it schedules frames automatically */
    FFTA_Status st = STFT_ProcessBlock(&stftEngine, tmp, nSamples);
    if (st == STFT_FRAME_READY) {
        /* one full frame was computed inside this call */

        /* 4. waterfall row in dB, 8-bit — ready for streaming */
        STFT_GetLatestRow(&stftEngine, stftMag);
        STFT_MagToDbU8(stftMag, stftRowU8, STFT_N / 2u + 1u,
                       1.0f, STFT_DB_FLOOR, STFT_DB_SPAN);

        /* 5. ship it: UART DMA, USB CDC or LWIP UDP — see platform glue */
        FFTA_PlatformSendWaterfallRow(stftRowU8, STFT_N / 2u + 1u);
    }
}

/* ------------------------------------------------------------------ */
/* Manual API (e.g. host command)                                      */
/* ------------------------------------------------------------------ */

/* Return the full spectrogram (oldest first). Returns row count. */
uint32_t AppStft_GetSpectrogram(float* out, uint32_t maxRows)
{
    return STFT_GetSpectrogram(&stftEngine, out, maxRows);
}
