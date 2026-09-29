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

#endif /* STUB_STM32H7XX_HAL_H */
