/*
 * Platform glue for the STFT engine example — replace the weak stubs with
 * your UART DMA / USB CDC / LWIP UDP send implementation.
 */
#ifndef FFTA_STFT_PLATFORM_H
#define FFTA_STFT_PLATFORM_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/* Send one waterfall row (dbU8, 1 byte per frequency bin).
 * Default: no-op. Implement per platform:
 *   - UART DMA:  HAL_UART_Transmit_DMA(&huartX, row, len);
 *   - UDP:       udp_sendto(&pcb, row, len, &ip, port);
 *   - USB CDC:   CDC_Transmit_FS(row, len);
 */
void FFTA_PlatformSendWaterfallRow(const uint8_t* row, uint32_t len);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_STFT_PLATFORM_H */
