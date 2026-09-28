/*
 * enf_pack.c — window wire sizes + the P0 pattern source.
 *
 * The six packers themselves live in enf_stream.c (pack_window_src: one
 * shared core feeding both the streaming path and the array-based
 * ENF_PackWindow used by the host tests — zero divergence by construction).
 *
 * R243 ruling (pinned by the twin): the wire sample domain is SIGNED i16/i8.
 */

#include "enf_internal.h"

uint16_t ENF_WindowWireBytes(uint8_t mode, uint16_t k, uint8_t resolution)
{
    (void)k;
    switch (mode) {
    case ENF_TM_RAW:
        return (uint16_t)(resolution == 8 ? 1 : 2);
    case ENF_TM_MINMAX:
        return 4;
    case ENF_TM_AVG:
    case ENF_TM_SKIP:
    case ENF_TM_RMS:
        return 2;
    case ENF_TM_SUM:
        return 4;
    default:
        return 0;
    }
}

/* ---- the P0 pattern source ---------------------------------------------
 * Deterministic signed ramp per channel. The u32 wrap-around is part of
 * the contract (identical to the twin's & mask on the product). The ADC
 * engine replaces this hook in P1 (ENF_Device.sample_fn). */
int16_t ENF_P0Sample(uint8_t ch, uint32_t n, uint8_t resolution)
{
    uint32_t half = 1u << (resolution - 1);
    uint32_t span = 2u * half;
    uint32_t step = span / 16u;
    uint32_t phase = span / (3u * (uint32_t)(ch + 1));
    uint32_t u;
    if (step < 1u) {
        step = 1u;
    }
    u = (n * step + (uint32_t)ch * phase) & (span - 1u);
    return (int16_t)(u - half);
}
