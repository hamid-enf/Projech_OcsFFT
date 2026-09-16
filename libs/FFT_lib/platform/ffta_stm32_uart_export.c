#include "ffta_stm32_uart_export.h"

#ifdef FFTA_STM32_HAL_HEADER
#include FFTA_STM32_HAL_HEADER
#endif

/* Compile with for example:
 *   -DFFTA_STM32_HAL_HEADER=\"stm32h7xx_hal.h\"
 * or include this file from a translation unit that already includes the HAL.
 */
FFTA_Status FFTA_UartWriteCallback(const char* data, uint32_t length, void* user)
{
    if (!data || !user) return FFTA_ERR_NULL;
#if defined(HAL_UART_MODULE_ENABLED)
    FFTA_UartWriter* w = (FFTA_UartWriter*)user;
    if (!w->huart) return FFTA_ERR_NULL;
    return (HAL_UART_Transmit((UART_HandleTypeDef*)w->huart,
                              (uint8_t*)data,
                              (uint16_t)length,
                              w->timeoutMs) == HAL_OK) ? FFTA_OK : FFTA_ERR_NUMERIC;
#else
    (void)length;
    (void)user;
    return FFTA_ERR_UNSUPPORTED;
#endif
}
