/*
 * lwip/arch.h — HOST-TEST STUB (lwIP 2.1 shapes).
 */
#ifndef STUB_LWIP_ARCH_H
#define STUB_LWIP_ARCH_H

#include <stdint.h>

typedef uint8_t  u8_t;
typedef int8_t   s8_t;
typedef uint16_t u16_t;
typedef int16_t  s16_t;
typedef uint32_t u32_t;
typedef int32_t  s32_t;

#define LWIP_MAKEU32(a, b, c, d) \
    (((u32_t)((a) & 0xffu) << 24) | ((u32_t)((b) & 0xffu) << 16) | \
     ((u32_t)((c) & 0xffu) << 8)  |  (u32_t)((d) & 0xffu))

/* host -> network order. Real lwIP picks per endianness; so does the stub. */
#if defined(__BYTE_ORDER__) && defined(__ORDER_BIG_ENDIAN__) && \
    (__BYTE_ORDER__ == __ORDER_BIG_ENDIAN__)
#define PP_HTONL(x) ((u32_t)(x))
#else
#define PP_HTONL(x) ((((x) >> 24) & 0xffu) | (((x) >> 8) & 0xff00u) | \
                     (((x) & 0xff00u) << 8) | (((x) & 0xffu) << 24))
#endif

#endif /* STUB_LWIP_ARCH_H */
