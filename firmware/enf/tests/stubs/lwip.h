/*
 * lwip.h — HOST-TEST STUB for Cube's LWIP/App/lwip.h.
 * The real one includes the lwIP headers the same way.
 */
#ifndef STUB_LWIP_H
#define STUB_LWIP_H

#include "lwip/arch.h"
#include "lwip/err.h"
#include "lwip/ip_addr.h"
#include "lwip/netif.h"
#include "lwip/udp.h"
#include "lwip/pbuf.h"
#include "stm32h7xx_hal.h"

extern ETH_HandleTypeDef heth;
void MX_LWIP_Init(void);   /* Cube-generated (not used by the adapter) */

#endif /* STUB_LWIP_H */
