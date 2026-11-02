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

/* Candidate RAW ADC codec, intentionally NOT connected to the stream path.
 * A future opt-in wire version must negotiate format and exact chunk count
 * first. Input is normalized signed I16, with no non-ADC low bits; output
 * is unsigned N-bit offset-binary, LSB-first, with zero padding per chunk.
 * I8 and I16 existing formats remain signed and unchanged. */
static int packed_adc_bits_ok(unsigned bits)
{
    return bits == 8u || bits == 10u || bits == 12u || bits == 14u || bits == 16u;
}

int ENF_RawAdcPackSize(unsigned bits, size_t count, size_t *bytes)
{
    if (bytes == NULL || !packed_adc_bits_ok(bits) || count > (SIZE_MAX - 7u) / bits)
        return -1;
    *bytes = (count * bits + 7u) / 8u;
    return 0;
}

int ENF_RawAdcPack(unsigned bits, const int16_t *samples, size_t count,
                   uint8_t *out, size_t capacity, size_t *written)
{
    size_t bytes, i, pos = 0;
    uint32_t accumulator = 0;
    unsigned have = 0, shift, mask;
    if (written == NULL || ENF_RawAdcPackSize(bits, count, &bytes) != 0 ||
        bytes > capacity || (count != 0u && samples == NULL) ||
        (bytes != 0u && out == NULL)) return -1;
    shift = 16u - bits;
    mask = (1u << shift) - 1u;
    /* Validate before writing: never silently quantize an aggregate or
     * publish a partial chunk when the input/capacity is invalid. */
    for (i = 0; i < count; i++)
        if (((uint16_t)samples[i] & mask) != 0u) return -1;
    for (i = 0; i < count; i++) {
        uint32_t code = ((uint16_t)samples[i] ^ 0x8000u) >> shift;
        accumulator |= code << have;
        have += bits;
        while (have >= 8u) {
            out[pos++] = (uint8_t)(accumulator & 0xFFu);
            accumulator >>= 8;
            have -= 8u;
        }
    }
    if (have != 0u) out[pos++] = (uint8_t)accumulator;
    *written = pos;
    return 0;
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
