/*
 * lwip/pbuf.h — HOST-TEST STUB (lwIP 2.1 shapes).
 */
#ifndef STUB_LWIP_PBUF_H
#define STUB_LWIP_PBUF_H

#include "lwip/arch.h"

typedef enum { PBUF_RAM, PBUF_ROM, PBUF_REF, PBUF_POOL } pbuf_type;
typedef enum { PBUF_TRANSPORT, PBUF_IP, PBUF_LINK, PBUF_RAW_TX } pbuf_layer;

struct pbuf {
    struct pbuf *next;
    void        *payload;
    u16_t        len;
    u16_t        tot_len;
    u16_t        ref;
    u8_t         type;
};

struct pbuf *pbuf_alloc(pbuf_layer layer, u16_t length, pbuf_type type);
void         pbuf_ref(struct pbuf *p);
u8_t         pbuf_free(struct pbuf *p);

#endif /* STUB_LWIP_PBUF_H */
