#ifndef TEST_LWIP_PBUF_H
#define TEST_LWIP_PBUF_H
#include "tcp.h"
struct pbuf {struct pbuf *next;void *payload;u16_t len,tot_len;};
u16_t pbuf_copy_partial(const struct pbuf*,void*,u16_t,u16_t);
uint8_t pbuf_free(struct pbuf*);
#endif
