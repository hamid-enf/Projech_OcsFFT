/*
 * lwip/udp.h — HOST-TEST STUB (lwIP 2.1 shapes).
 */
#ifndef STUB_LWIP_UDP_H
#define STUB_LWIP_UDP_H

#include "lwip/arch.h"
#include "lwip/err.h"
#include "lwip/ip_addr.h"

struct udp_pcb { u32_t local_port; };
struct pbuf;                       /* forward decl, like the real header */

struct udp_pcb *udp_new(void);
err_t           udp_bind(struct udp_pcb *pcb, const ip_addr_t *ipaddr,
                         u16_t port);
err_t           udp_sendto(struct udp_pcb *pcb, struct pbuf *p,
                           const ip_addr_t *dst_ip, u16_t dst_port);

#endif /* STUB_LWIP_UDP_H */
