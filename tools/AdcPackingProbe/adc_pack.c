#include "adc_pack.h"
#include <stdint.h>

static int supported(unsigned bits)
{
    return bits == 8u || bits == 10u || bits == 12u || bits == 14u || bits == 16u;
}

int adc_pack_size(unsigned bits, size_t count, size_t *bytes)
{
    if (bytes == NULL || !supported(bits) || count > (SIZE_MAX - 7u) / bits)
        return -1;
    *bytes = (count * bits + 7u) / 8u;
    return 0;
}

int adc_pack_encode(unsigned bits, const int16_t *samples, size_t count,
                    uint8_t *out, size_t capacity, size_t *written)
{
    size_t bytes, i, pos = 0;
    uint32_t accumulator = 0;
    unsigned have = 0, shift, mask;
    if (written == NULL || adc_pack_size(bits, count, &bytes) != 0 ||
        bytes > capacity || (count != 0u && samples == NULL) ||
        (bytes != 0u && out == NULL)) return -1;
    shift = 16u - bits;
    mask = (1u << shift) - 1u;
    /* Validate the whole input before touching output: this codec is lossless
     * only on an ADC's quantized RAW grid, not an arbitrary aggregate. */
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
