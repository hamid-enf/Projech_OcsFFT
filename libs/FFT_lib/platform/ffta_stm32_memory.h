#ifndef FFTA_STM32_MEMORY_H
#define FFTA_STM32_MEMORY_H

#include <stdint.h>
#include <stddef.h>

#ifdef __cplusplus
extern "C" {
#endif

#if defined(__GNUC__)
#define FFTA_ALIGN_32 __attribute__((aligned(32)))
#define FFTA_SECTION(name) __attribute__((section(name)))
#else
#define FFTA_ALIGN_32
#define FFTA_SECTION(name)
#endif

/* Suggested sections. Actual linker script must define these regions. */
#define FFTA_SECTION_DTCM       FFTA_SECTION(".dtcmram")
#define FFTA_SECTION_AXISRAM    FFTA_SECTION(".axisram")
#define FFTA_SECTION_DMA        FFTA_SECTION(".dma_buffer")

/* Cache options.
 * Set these in Keil/CubeIDE/CMake preprocessor symbols.
 *
 * FFTA_STM32_ENABLE_ICACHE = 1/0
 * FFTA_STM32_ENABLE_DCACHE = 1/0
 * FFTA_STM32_ENABLE_CACHE_MAINTENANCE = 1/0
 *
 * If D-cache is disabled globally, cache maintenance is not needed.
 * If D-cache is enabled and DMA buffers are cacheable, maintenance must stay enabled.
 */
#ifndef FFTA_STM32_ENABLE_ICACHE
#define FFTA_STM32_ENABLE_ICACHE 1
#endif

#ifndef FFTA_STM32_ENABLE_DCACHE
#define FFTA_STM32_ENABLE_DCACHE 1
#endif

#ifndef FFTA_STM32_ENABLE_CACHE_MAINTENANCE
#define FFTA_STM32_ENABLE_CACHE_MAINTENANCE 1
#endif

static inline uintptr_t FFTA_AlignDown32(uintptr_t addr)
{
    return addr & ~(uintptr_t)31u;
}

static inline uintptr_t FFTA_AlignUp32(uintptr_t addr)
{
    return (addr + 31u) & ~(uintptr_t)31u;
}

static inline void FFTA_STM32_ConfigureCache(void)
{
#if defined(__ICACHE_PRESENT) && (__ICACHE_PRESENT == 1U)
#if FFTA_STM32_ENABLE_ICACHE
    SCB_EnableICache();
#else
    SCB_DisableICache();
#endif
#endif

#if defined(__DCACHE_PRESENT) && (__DCACHE_PRESENT == 1U)
#if FFTA_STM32_ENABLE_DCACHE
    SCB_EnableDCache();
#else
    SCB_DisableDCache();
#endif
#endif
}

/* These wrappers compile in STM32/CMSIS projects where SCB_* is available.
 * They are no-ops on host builds, cores without D-cache, or when maintenance is disabled.
 */
static inline void FFTA_CacheInvalidateDmaBuffer(void* addr, size_t bytes)
{
#if FFTA_STM32_ENABLE_CACHE_MAINTENANCE && defined(__DCACHE_PRESENT) && (__DCACHE_PRESENT == 1U) && FFTA_STM32_ENABLE_DCACHE
    uintptr_t start = FFTA_AlignDown32((uintptr_t)addr);
    uintptr_t end = FFTA_AlignUp32((uintptr_t)addr + bytes);
    SCB_InvalidateDCache_by_Addr((uint32_t*)start, (int32_t)(end - start));
#else
    (void)addr;
    (void)bytes;
#endif
}

static inline void FFTA_CacheCleanDmaBuffer(void* addr, size_t bytes)
{
#if FFTA_STM32_ENABLE_CACHE_MAINTENANCE && defined(__DCACHE_PRESENT) && (__DCACHE_PRESENT == 1U) && FFTA_STM32_ENABLE_DCACHE
    uintptr_t start = FFTA_AlignDown32((uintptr_t)addr);
    uintptr_t end = FFTA_AlignUp32((uintptr_t)addr + bytes);
    SCB_CleanDCache_by_Addr((uint32_t*)start, (int32_t)(end - start));
#else
    (void)addr;
    (void)bytes;
#endif
}

#ifdef __cplusplus
}
#endif

#endif /* FFTA_STM32_MEMORY_H */
