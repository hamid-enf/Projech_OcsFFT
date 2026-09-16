#ifndef FFTA_STM32_LWIP_UDP_EXPORT_H
#define FFTA_STM32_LWIP_UDP_EXPORT_H

#include "ffta_export.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct {
    void* pcb;          /* struct udp_pcb* */
    void* remoteIp;     /* ip_addr_t* */
    uint16_t remotePort;
} FFTA_UdpWriter;

FFTA_Status FFTA_UdpWriteCallback(const char* data, uint32_t length, void* user);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_STM32_LWIP_UDP_EXPORT_H */
