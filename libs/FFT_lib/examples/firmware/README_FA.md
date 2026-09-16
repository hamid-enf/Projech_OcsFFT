# مثال Firmware واقعی STM32 — ADC DMA → FFT Analyzer → UART

این پوشه template اتصال کتابخانه به firmware واقعی STM32 را دارد.

## فایل‌ها

```text
app_fft_analyzer.h
app_fft_analyzer.c
```

## Pipeline

```text
ADC DMA Ping-Pong
↓
Cache Invalidate / ADC Code Scaling
↓
FFTA_ProcessF32
↓
FFT_Result
↓
JSON Export روی UART
```

## مراحل اتصال در CubeMX/CubeIDE

1. ADC را با DMA circular فعال کنید.
2. Timer trigger برای نرخ نمونه‌برداری ثابت تنظیم کنید.
3. UART یا Ethernet را برای export فعال کنید.
4. CMSIS-DSP را به پروژه اضافه کنید.
5. فایل‌های `stm32/include` و `stm32/src` را به پروژه اضافه کنید.
6. فایل `stm32/backends/cmsis/ffta_backend_cmsis_rfft_f32.c` را اضافه کنید.
7. defineهای زیر را تنظیم کنید:

```text
FFTA_USE_CMSIS_DSP
FFTA_STM32_HAL_HEADER="stm32h7xx_hal.h"    یا خانواده MCU شما
APP_FFTA_FFT_SIZE=1024
APP_FFTA_FS_HZ=48000.0f
```

8. در callbackهای HAL ADC این توابع را صدا بزنید:

```c
AppFftAnalyzer_OnAdcHalfComplete();
AppFftAnalyzer_OnAdcComplete();
```

9. در حلقه اصلی:

```c
while (1) {
    AppFftAnalyzer_Poll();
}
```

## نکته Cache در Cortex-M7

برای DMA buffer یکی از این روش‌ها را انتخاب کنید:

- قرار دادن buffer در حافظه non-cacheable
- یا invalidate کردن cache قبل از خواندن DMA buffer

در template از `FFTA_CacheInvalidateDmaBuffer` استفاده شده است.

## Memory Section

Header زیر macroهای alignment/section دارد:

```text
stm32/platform/ffta_stm32_memory.h
```

مثال:

```c
static uint16_t adcDmaBuffer[2*N] FFTA_ALIGN_32 FFTA_SECTION_DMA;
static float workTime[N] FFTA_ALIGN_32 FFTA_SECTION_DTCM;
```

لینکر اسکریپت باید sectionهای `.dma_buffer` و `.dtcmram` را تعریف کند.
