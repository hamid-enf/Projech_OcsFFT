#ifndef APP_FFT_ANALYZER_USER_CONFIG_H743_H750_H
#define APP_FFT_ANALYZER_USER_CONFIG_H743_H750_H

/* STM32H743/H750 recommended validation profile.
 * Adjust handle names to match CubeMX if needed.
 */
#define FFTA_STM32_HAL_HEADER "stm32h7xx_hal.h"

#define APP_FFTA_FFT_SIZE              4096u
#define APP_FFTA_FS_HZ                 200000.0f
#define APP_FFTA_ADC_FULL_SCALE_VOLTS  3.3f
#define APP_FFTA_ADC_BITS              16u
#define APP_FFTA_UART_TIMEOUT_MS       20u

#define APP_FFTA_ADC_HANDLE            hadc1
#define APP_FFTA_UART_HANDLE           huart3

/* Cache policy. Set DCACHE to 0 if you want to disable D-cache globally for bring-up.
 * With D-cache enabled and cacheable DMA memory, keep CACHE_MAINTENANCE=1.
 */
#define FFTA_STM32_ENABLE_ICACHE             1
#define FFTA_STM32_ENABLE_DCACHE             0
#define FFTA_STM32_ENABLE_CACHE_MAINTENANCE  0

/* DSP/SIMD optimization policy.
 * Vector ops and ARM intrinsics use CMSIS-DSP/Core optimized kernels.
 * FAST_F32_ACCUM=0 keeps accuracy-first double accumulations in reductions.
 * Set FAST_F32_ACCUM=1 only if measured real-time margin requires it.
 *
 * FAST_ATAN2=1 replaces libm atan2f (software, ~1-3us per bin) with the
 * CMSIS polynomial arm_atan2_f32 (~40-80 cycles per bin) for the phase array.
 * Measured max error vs libm atan2f: ~4.8e-7 rad (295k-point host sweep) —
 * practically free. Requires Source/FastMathFunctions/arm_atan2_f32.c in build.
 */
#define FFTA_USE_CMSIS_VECTOR_OPS  1
#define FFTA_USE_ARM_INTRINSICS    1
#define FFTA_USE_FAST_F32_ACCUM    0
/* #define FFTA_USE_CMSIS_FAST_ATAN2  1 */

/* Per-stage pipeline profiler (DWT CYCCNT on ARM): fills ctx.stageProfile
 * with copy/dc/window/fft/magnitude/phase/... timings. Zero cost when off. */
/* #define FFTA_ENABLE_STAGE_PROFILING  1 */

#endif /* APP_FFT_ANALYZER_USER_CONFIG_H743_H750_H */
