/*
 * enf_stm32_port.h — the STM32H743 + lwIP adapter for the ENF library.
 *
 * THE ONLY FILE in firmware/enf/ that touches HAL or lwIP (static check
 * #95 enforces it): the library itself stays pure portable C. ENF passes
 * his handles in here; the library never sees them.
 *
 * Bring-up (all called from main.c USER CODE blocks — see README.md):
 *   ENF_STM32_Init(&gnetif);          after MX_LWIP_Init()
 *   port = ENF_STM32_Port();          the ENF_Port for ENF_Init
 */

#ifndef ENF_STM32_PORT_H
#define ENF_STM32_PORT_H

#include "enf.h"

#ifdef __cplusplus
extern "C" {
#endif

/* Create the UDP socket, start the UART DMA reception, start the µs clock.
 * Call once after MX_LWIP_Init() + MX_USART1_UART_Init(). */
int ENF_STM32_Init(void);

/* The port the library is wired to (valid after ENF_STM32_Init). */
const ENF_Port *ENF_STM32_Port(void);

/* The one ENF_Device instance (ENF_Init fills it). */
extern ENF_Device ENF_DeviceInstance;

#ifdef __cplusplus
}
#endif

#endif /* ENF_STM32_PORT_H */
