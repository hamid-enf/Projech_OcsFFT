/*
 * enf_crc.c — CRC-16/MODBUS (poly 0x8005 reflected 0xA001, init 0xFFFF,
 * no final xor). Bitwise (no table): the code-path is small and the twin
 * pins the values. Verified against the doc §1.5 frames.
 */

#include "enf_internal.h"

uint16_t ENF_Crc16(const uint8_t *p, size_t n)
{
    uint16_t crc = 0xFFFFu;
    size_t i;
    for (i = 0; i < n; i++) {
        uint8_t b = p[i];
        int bit;
        crc ^= b;
        for (bit = 0; bit < 8; bit++) {
            if (crc & 1u) {
                crc = (uint16_t)((crc >> 1) ^ 0xA001u);
            } else {
                crc >>= 1;
            }
        }
    }
    return crc;
}
