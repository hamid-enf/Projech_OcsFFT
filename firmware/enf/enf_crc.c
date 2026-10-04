/*
 * enf_crc.c — CRC-16/MODBUS (poly 0x8005 reflected 0xA001, init 0xFFFF,
 * no final xor). Bitwise (no table): the code-path is small and the twin
 * pins the values. Verified against the doc §1.5 frames.
 */

#include "enf_internal.h"

/* R281 (his bench: the system felt heavy at high stream rates): the
 * portable law is now TABLE-DRIVEN — the old bitwise loop cost ~8
 * shifts per byte on EVERY datagram's CRC span; the table walks one
 * lookup per byte (bit-exact, proven equal by the host battery's own
 * law: table == reference on the doc vectors, the MODBUS check value,
 * and a mixed buffer). The lazy table build is idempotent — a race can
 * only ever recompute the same 256 entries. The REFERENCE (bitwise)
 * stays as the law's proof AND the silicon self-check's yardstick. */
static uint16_t _crc_tab[256];
static int _crc_tab_ready;

static void _crc_tab_init(void)
{
    unsigned i;
    int bit;
    for (i = 0; i < 256u; i++) {
        uint16_t crc = (uint16_t)i;
        for (bit = 0; bit < 8; bit++) {
            crc = (crc & 1u) ? (uint16_t)((crc >> 1) ^ 0xA001u)
                             : (uint16_t)(crc >> 1);
        }
        _crc_tab[i] = crc;
    }
    _crc_tab_ready = 1;
}

/* ENF_WEAK: the port's ENF_CRC_HW build overrides this with the H7 CRC
 * peripheral (bit-exact, boot-self-checked, software fallback). */
ENF_WEAK uint16_t ENF_Crc16(const uint8_t *p, size_t n)
{
    uint16_t crc = 0xFFFFu;
    size_t i;
    if (!_crc_tab_ready) {
        _crc_tab_init();
    }
    for (i = 0; i < n; i++) {
        crc = (uint16_t)((crc >> 8) ^ _crc_tab[(crc ^ p[i]) & 0xFFu]);
    }
    return crc;
}

/* The bitwise reference — the law itself. Never changed; the table and
 * any silicon override must answer bit-exactly with it (test_host). */
uint16_t ENF_Crc16Reference(const uint8_t *p, size_t n)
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
