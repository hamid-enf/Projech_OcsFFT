/*
 * lwip/ip_addr.h — HOST-TEST STUB (lwIP 2.1 shapes).
 *
 * Deliberately the STRICTER dual-stack layout (ip_addr_t is a typed union):
 * code that compiles against this also compiles against an IPv4-only lwIP
 * (where ip_addr_t is ip4_addr_t) — the reverse is not true.
 */
#ifndef STUB_LWIP_IP_ADDR_H
#define STUB_LWIP_IP_ADDR_H

#include "lwip/arch.h"

typedef struct ip4_addr { u32_t addr; } ip4_addr_t;
typedef struct ip6_addr { u32_t addr[4]; } ip6_addr_t;
typedef union ip_addr_u {
    ip6_addr_t ip6;
    ip4_addr_t ip4;
} ip_addr_u_t;
typedef struct ip_addr {
    ip_addr_u_t u_addr;
    u8_t type;
} ip_addr_t;

#define IPADDR_TYPE_V4 0u

#define IP4_ADDR(ipaddr, a, b, c, d) \
    ((ipaddr)->addr = PP_HTONL(LWIP_MAKEU32(a, b, c, d)))
#define IP_ADDR4(ipaddr, a, b, c, d) do { \
        (ipaddr)->type = IPADDR_TYPE_V4; \
        IP4_ADDR(&(ipaddr)->u_addr.ip4, a, b, c, d); \
    } while (0)

#define ip4_addr_set_zero(dest) ((dest)->addr = 0)

/* the real signature (lwIP 2.x; the v1 name ipaddr_aton is gone) */
int ip4addr_aton(const char *cp, ip4_addr_t *addr);

/* IP_ADDR_ANY: a const ip_addr_t global, exactly like the real header */
extern const ip_addr_t ip_addr_any;
#define IP_ADDR_ANY ((const ip_addr_t *)&ip_addr_any)

#endif /* STUB_LWIP_IP_ADDR_H */
