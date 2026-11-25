#ifndef FFTA_STM32_UART_EXPORT_H
#define FFTA_STM32_UART_EXPORT_H

#include "ffta_export.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct {
    void* huart;          /* UART_HandleTypeDef* kept opaque for portability */
    uint32_t timeoutMs;
} FFTA_UartWriter;

FFTA_Status FFTA_UartWriteCallback(const char* data, uint32_t length, void* user);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_STM32_UART_EXPORT_H */
