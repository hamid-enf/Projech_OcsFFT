/*
 * stm32h7xx_hal.h — HOST-TEST STUB, not the real HAL.
 *
 * Part of the R243a lesson: enf_stm32_port.c used a Cube-generated global
 * (gnetif) that no header declares — and nothing caught it until ENF's
 * ARM build. The adapter is now type-checked on the host too, against
 * these stubs (tests/run.sh -> test_port_stub). Signatures mirror the
 * real STM32H7 HAL / CMSIS shapes so the check is meaningful; the
 * behaviours are faked in stub_impl.c.
 *
 * The REAL HAL is used only on the board — this file never leaves
 * tests/stubs/ and is exempt from static check #95 (which still bans
 * HAL/lwIP includes everywhere else in firmware/enf).
 */
#ifndef STUB_STM32H7XX_HAL_H
#define STUB_STM32H7XX_HAL_H

#include <stdint.h>

typedef enum {
    HAL_OK      = 0x00u,
    HAL_ERROR   = 0x01u,
    HAL_BUSY    = 0x02u,
    HAL_TIMEOUT = 0x03u
} HAL_StatusTypeDef;

/* the real macro reads the stream's counter register (H7 DMA: NDTR) */
typedef struct { volatile uint32_t NDTR; } DMA_Stream_TypeDef;
typedef struct { DMA_Stream_TypeDef *Instance; } DMA_HandleTypeDef;
typedef struct { DMA_HandleTypeDef *hdmarx; } UART_HandleTypeDef;

HAL_StatusTypeDef HAL_UART_Receive_DMA(UART_HandleTypeDef *huart,
                                       uint8_t *pData, uint16_t Size);

#define __HAL_DMA_GET_COUNTER(__HANDLE__) ((uint32_t)((__HANDLE__)->Instance->NDTR))

/* GPIO (the shapes the PHY-reset path uses) */
typedef struct { volatile uint32_t MODER, OTYPER, OSPEEDR, PUPDR, IDR, ODR; } GPIO_TypeDef;
extern GPIO_TypeDef stub_gpioa, stub_gpiob, stub_gpioc;
#define GPIOA (&stub_gpioa)
#define GPIOB (&stub_gpiob)
#define GPIOC (&stub_gpioc)

#define GPIO_PIN_0  ((uint16_t)0x0001u)
#define GPIO_PIN_1  ((uint16_t)0x0002u)
#define GPIO_PIN_2  ((uint16_t)0x0004u)
#define GPIO_PIN_3  ((uint16_t)0x0008u)
#define GPIO_PIN_4  ((uint16_t)0x0010u)
#define GPIO_PIN_5  ((uint16_t)0x0020u)
#define GPIO_PIN_6  ((uint16_t)0x0040u)
#define GPIO_PIN_7  ((uint16_t)0x0080u)
#define GPIO_PIN_8  ((uint16_t)0x0100u)
#define GPIO_PIN_9  ((uint16_t)0x0200u)
#define GPIO_PIN_10 ((uint16_t)0x0400u)
#define GPIO_PIN_11 ((uint16_t)0x0800u)
#define GPIO_PIN_12 ((uint16_t)0x1000u)
#define GPIO_PIN_13 ((uint16_t)0x2000u)
#define GPIO_PIN_14 ((uint16_t)0x4000u)
#define GPIO_PIN_15 ((uint16_t)0x8000u)

typedef enum {
    GPIO_PIN_RESET = 0u,
    GPIO_PIN_SET   = 1u
} GPIO_PinState;

void     HAL_GPIO_WritePin(GPIO_TypeDef *port, uint16_t pin, GPIO_PinState state);
void     HAL_Delay(uint32_t Delay);
uint32_t HAL_GetTick(void);

/* CMSIS cache maintenance (the R243h coherence law: invalidate before the
 * CPU reads anything a DMA wrote) */
void SCB_InvalidateDCache_by_Addr(uint32_t *addr, int32_t dsize);

/* CMSIS debug shapes (DWT cycle counter + CoreDebug enable) */
typedef struct { volatile uint32_t DEMCR; } CoreDebug_Type;
typedef struct {
    volatile uint32_t CTRL;
    volatile uint32_t CYCCNT;
    volatile uint32_t LAR;
} DWT_Type;

extern CoreDebug_Type stub_coredebug;
extern DWT_Type       stub_dwt;
#define CoreDebug                  (&stub_coredebug)
#define DWT                        (&stub_dwt)
#define CoreDebug_DEMCR_TRCENA_Msk (1UL << 24)
#define DWT_CTRL_CYCCNTENA_Msk     (1UL << 0)

extern uint32_t SystemCoreClock;   /* the test sets this (e.g. 480 MHz) */

/* RCC — the real device header (stm32h743xx.h) declares the full RCC
 * block; the port only touches D1CFGR's D1CPRE field (the CPU prescaler).
 * Positions mirror the real CMSIS defines. */
typedef struct { volatile uint32_t D1CFGR; } RCC_TypeDef;
extern RCC_TypeDef stub_rcc;
#define RCC                        (&stub_rcc)
#define RCC_D1CFGR_D1CPRE          0x0000000Fu
#define RCC_D1CFGR_D1CPRE_Pos      0u

/* The two clock truths, kept APART the way the real H7 HAL keeps them:
 *   - HAL_RCC_GetSysClockFreq(): decodes SYSCLK from the RCC registers —
 *     the c_k basis (c_k = SYSCLK >> D1CPRE) that DWT CYCCNT counts.
 *   - HAL_RCC_GetHCLKFreq(): on the H7 this RETURNS THE BUS CLOCK
 *     (SystemD2Clock = c_k >> HPRE — 240 MHz in the standard 480 MHz
 *     config) even though the real implementation side-effects
 *     SystemCoreClock = c_k. NEVER use it as the CYCCNT divisor — that
 *     exact mistake ran the µs clock at 2.00x wall (2026-09-29 bench). */
extern uint32_t stub_sysclk_freq;   /* the decoded SYSCLK (e.g. 480 MHz) */
extern uint32_t stub_hclk_freq;     /* the bus HCLK the HAL returns */
uint32_t HAL_RCC_GetSysClockFreq(void);
uint32_t HAL_RCC_GetHCLKFreq(void);

#endif /* STUB_STM32H7XX_HAL_H */
