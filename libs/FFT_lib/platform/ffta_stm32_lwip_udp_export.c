#include "ffta_stm32_lwip_udp_export.h"

#ifdef FFTA_USE_LWIP
#include "lwip/udp.h"
#include "lwip/pbuf.h"
#include "lwip/ip_addr.h"
#include <string.h>
#endif

FFTA_Status FFTA_UdpWriteCallback(const char* data, uint32_t length, void* user)
{
    if (!data || !user) return FFTA_ERR_NULL;
#ifdef FFTA_USE_LWIP
    FFTA_UdpWriter* w = (FFTA_UdpWriter*)user;
    if (!w->pcb || !w->remoteIp) return FFTA_ERR_NULL;
    struct pbuf* p = pbuf_alloc(PBUF_TRANSPORT, (u16_t)length, PBUF_RAM);
    if (!p) return FFTA_ERR_NO_MEMORY;
    memcpy(p->payload, data, length);
    err_t err = udp_sendto((struct udp_pcb*)w->pcb, p, (const ip_addr_t*)w->remoteIp, w->remotePort);
    pbuf_free(p);
    return (err == ERR_OK) ? FFTA_OK : FFTA_ERR_NUMERIC;
#else
    (void)length;
    (void)user;
    return FFTA_ERR_UNSUPPORTED;
#endif
}
