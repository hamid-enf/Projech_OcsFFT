/*
 * lwip/netif.h — HOST-TEST STUB (lwIP 2.1 shapes).
 */
#ifndef STUB_LWIP_NETIF_H
#define STUB_LWIP_NETIF_H

#include "lwip/arch.h"
#include "lwip/ip_addr.h"

struct netif {
    struct netif *next;
    ip_addr_t     ip_addr;
    ip_addr_t     netmask;
    ip_addr_t     gw;
};

/* lwIP's OWN registry — the R243a fix: find the netif here, never through
 * a Cube-generated global (gnetif) that no header declares. */
extern struct netif *netif_list;
extern struct netif *netif_default;

void netif_set_addr(struct netif *netif, const ip4_addr_t *ipaddr,
                    const ip4_addr_t *netmask, const ip4_addr_t *gw);

#endif /* STUB_LWIP_NETIF_H */
