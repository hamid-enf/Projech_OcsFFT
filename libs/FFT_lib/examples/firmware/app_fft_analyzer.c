/*
 * STM32 firmware template: ADC DMA ping-pong -> FFT Analyzer -> UART JSON.
 *
 * Integration steps:
 * 1. Add this file to a CubeIDE/CMake STM32 project.
 * 2. Define FFTA_STM32_HAL_HEADER, e.g. "stm32h7xx_hal.h".
 * 3. Provide hadc1 and huart3 or rename handles below.
 * 4. Link ffta_core and CMSIS-DSP.
 * 5. For M7/cacheable DMA memory, place adcDmaBuffer in non-cacheable RAM or
 *    keep the cache invalidate calls.
 */

#include "app_fft_analyzer.h"

#ifdef APP_FFTA_USER_CONFIG_HEADER
#include APP_FFTA_USER_CONFIG_HEADER
#endif

#ifdef FFTA_STM32_HAL_HEADER
#include FFTA_STM32_HAL_HEADER
#endif

#include "fft_analyzer.h"
#include "ffta_backend_cmsis.h"
#include "ffta_export.h"
#include "ffta_memory.h"
#include "ffta_profiler.h"
#include "ffta_stm32_memory.h"
#include "ffta_stm32_uart_export.h"
#include <stdio.h>

#ifndef __disable_irq
#define __disable_irq() do { } while (0)
#endif
#ifndef __enable_irq
#define __enable_irq() do { } while (0)
#endif


#ifndef APP_FFTA_FFT_SIZE
#define APP_FFTA_FFT_SIZE 1024u
#endif

#ifndef APP_FFTA_FS_HZ
#define APP_FFTA_FS_HZ 48000.0f
#endif

#ifndef APP_FFTA_ADC_FULL_SCALE_VOLTS
#define APP_FFTA_ADC_FULL_SCALE_VOLTS 3.3f
#endif

#ifndef APP_FFTA_ADC_BITS
#define APP_FFTA_ADC_BITS 12u
#endif

#ifndef APP_FFTA_UART_TIMEOUT_MS
#define APP_FFTA_UART_TIMEOUT_MS 50u
#endif

#ifndef APP_FFTA_ADC_HANDLE
#define APP_FFTA_ADC_HANDLE hadc1
#endif

#ifndef APP_FFTA_UART_HANDLE
#define APP_FFTA_UART_HANDLE huart3
#endif

/* Replace these handles with your CubeMX-generated names if different. */
#if defined(HAL_ADC_MODULE_ENABLED)
extern ADC_HandleTypeDef APP_FFTA_ADC_HANDLE;
#endif
#if defined(HAL_UART_MODULE_ENABLED)
extern UART_HandleTypeDef APP_FFTA_UART_HANDLE;
#endif

/* DMA buffer is twice the FFT frame size for half/full ping-pong callbacks. */
static uint16_t adcDmaBuffer[2u * APP_FFTA_FFT_SIZE] FFTA_ALIGN_32 FFTA_SECTION_DMA;

static float inputFrame[APP_FFTA_FFT_SIZE] FFTA_ALIGN_32 FFTA_SECTION_DTCM;
static float workTime[APP_FFTA_FFT_SIZE] FFTA_ALIGN_32 FFTA_SECTION_DTCM;
static float workWindow[APP_FFTA_FFT_SIZE] FFTA_ALIGN_32 FFTA_SECTION_DTCM;
static FFTA_Complex32 workSpectrum[APP_FFTA_FFT_SIZE / 2u + 1u] FFTA_ALIGN_32 FFTA_SECTION_DTCM;
static float workMagnitude[APP_FFTA_FFT_SIZE / 2u + 1u] FFTA_ALIGN_32 FFTA_SECTION_DTCM;
static float workPhase[APP_FFTA_FFT_SIZE / 2u + 1u] FFTA_ALIGN_32 FFTA_SECTION_DTCM;

#ifdef FFTA_USE_CMSIS_DSP
static float cmsisPacked[APP_FFTA_FFT_SIZE] FFTA_ALIGN_32 FFTA_SECTION_DTCM;
static FFTA_CmsisRfftF32State cmsisState FFTA_ALIGN_32 FFTA_SECTION_DTCM;
#endif

static volatile uint8_t frameReady = 0u;
static volatile uint8_t frameIndex = 0u; /* 0 = first half, 1 = second half */
static FFTA_Context analyzer;
static FFTA_Result result;
static uint32_t lastCycles = 0u;

static float adc_code_to_float(uint16_t code)
{
    const float maxCode = (float)((1u << APP_FFTA_ADC_BITS) - 1u);
    const float volts = ((float)code * APP_FFTA_ADC_FULL_SCALE_VOLTS) / maxCode;
    const float centered = volts - (APP_FFTA_ADC_FULL_SCALE_VOLTS * 0.5f);
    return centered / (APP_FFTA_ADC_FULL_SCALE_VOLTS * 0.5f); /* roughly [-1, 1] */
}

static void copy_adc_half_to_float(uint8_t half)
{
    const uint32_t offset = half ? APP_FFTA_FFT_SIZE : 0u;
    FFTA_CacheInvalidateDmaBuffer(&adcDmaBuffer[offset], APP_FFTA_FFT_SIZE * sizeof(adcDmaBuffer[0]));
    for (uint32_t i = 0; i < APP_FFTA_FFT_SIZE; ++i) {
        inputFrame[i] = adc_code_to_float(adcDmaBuffer[offset + i]);
    }
}

#if defined(HAL_UART_MODULE_ENABLED)
static FFTA_Status uart_write(const char* data, uint32_t length, void* user)
{
    FFTA_UartWriter* writer = (FFTA_UartWriter*)user;
    return FFTA_UartWriteCallback(data, length, writer);
}
#endif

void AppFftAnalyzer_Init(void)
{
    FFTA_STM32_ConfigureCache();
    FFTA_ProfilerInit();

    FFTA_Config cfg = FFTA_DefaultConfig(APP_FFTA_FFT_SIZE, APP_FFTA_FS_HZ);
    cfg.backend = FFTA_BACKEND_NATIVE_FAST;
    cfg.window.type = FFTA_WINDOW_HANN;
    cfg.enableDcRemoval = true;
    cfg.enableDetrend = false;
    cfg.enableWindow = true;
    cfg.enableCoherentGainCorrection = true;
    cfg.peak.method = FFTA_PEAK_LOCAL_MAXIMUM;
    cfg.interpolation.method = FFTA_INTERP_PARABOLIC;

    FFTA_WorkBuffersF32 work = {
        .time = workTime,
        .window = workWindow,
        .spectrum = workSpectrum,
        .magnitude = workMagnitude,
        .phase = workPhase,
        .timeLength = APP_FFTA_FFT_SIZE,
        .windowLength = APP_FFTA_FFT_SIZE,
        .spectrumLength = APP_FFTA_FFT_SIZE / 2u + 1u,
        .magnitudeLength = APP_FFTA_FFT_SIZE / 2u + 1u,
        .phaseLength = APP_FFTA_FFT_SIZE / 2u + 1u,
#ifdef FFTA_USE_CMSIS_DSP
        .backendScratch = cmsisPacked,
        .backendScratchLength = APP_FFTA_FFT_SIZE,
        .backendState = &cmsisState,
        .backendStateBytes = sizeof(cmsisState)
#endif
    };

    (void)FFTA_InitF32(&analyzer, &cfg, &work);
}

void AppFftAnalyzer_StartAdcDma(void)
{
#if defined(HAL_ADC_MODULE_ENABLED)
    (void)HAL_ADC_Start_DMA(&APP_FFTA_ADC_HANDLE, (uint32_t*)adcDmaBuffer, 2u * APP_FFTA_FFT_SIZE);
#endif
}

void AppFftAnalyzer_OnAdcHalfComplete(void)
{
    frameIndex = 0u;
    frameReady = 1u;
}

void AppFftAnalyzer_OnAdcComplete(void)
{
    frameIndex = 1u;
    frameReady = 1u;
}

void AppFftAnalyzer_Poll(void)
{
    if (!frameReady) return;
    __disable_irq();
    const uint8_t half = frameIndex;
    frameReady = 0u;
    __enable_irq();

    copy_adc_half_to_float(half);

    const uint32_t t0 = FFTA_ProfilerGetCycles();
    FFTA_Status st = FFTA_ProcessF32(&analyzer, inputFrame, APP_FFTA_FFT_SIZE, &result);
    const uint32_t t1 = FFTA_ProfilerGetCycles();
    lastCycles = FFTA_ProfilerElapsed(t0, t1);

    if (st == FFTA_OK) {
#if defined(HAL_UART_MODULE_ENABLED)
        FFTA_UartWriter writer = { .huart = &APP_FFTA_UART_HANDLE, .timeoutMs = APP_FFTA_UART_TIMEOUT_MS };
        (void)FFTA_ExportResultJson(&result, uart_write, &writer);
        char line[64];
        int n = snprintf(line, sizeof(line), "{\"cycles\":%lu}\r\n", (unsigned long)lastCycles);
        if (n > 0) (void)uart_write(line, (uint32_t)n, &writer);
#endif
    }
}

/* In stm32xx_it.c or main.c callbacks:
 *
 * void HAL_ADC_ConvHalfCpltCallback(ADC_HandleTypeDef* hadc)
 * {
 *     if (hadc == &APP_FFTA_ADC_HANDLE) AppFftAnalyzer_OnAdcHalfComplete();
 * }
 *
 * void HAL_ADC_ConvCpltCallback(ADC_HandleTypeDef* hadc)
 * {
 *     if (hadc == &APP_FFTA_ADC_HANDLE) AppFftAnalyzer_OnAdcComplete();
 * }
 */
