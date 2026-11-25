/* Independent bit-by-bit oracle + bounds/validation tests for the prototype. */
#include "adc_pack.h"
#include <stdint.h>
#include <stdio.h>
#include <string.h>

static uint32_t state = 0xC0FFEEu;
static uint32_t rnd(void)
{
    state ^= state << 13; state ^= state >> 17; state ^= state << 5;
    return state;
}

static int16_t normalized(uint32_t code, unsigned bits)
{
    int32_t v = (int32_t)(code << (16u - bits)) - 32768;
    return (int16_t)v;
}

int main(void)
{
    const unsigned widths[] = {8u, 10u, 12u, 14u, 16u};
    uint8_t storage[1030], expected[1024];
    int16_t samples[512];
    size_t tests = 0, b, n, i, written, bytes;
    for (b = 0; b < sizeof(widths) / sizeof(widths[0]); b++) {
        unsigned bits = widths[b];
        uint32_t mask = (1u << bits) - 1u;
        for (n = 0; n <= 512u; n++) {
            memset(storage, 0xA5, sizeof(storage));
            memset(expected, 0, sizeof(expected));
            for (i = 0; i < n; i++) {
                uint32_t code = rnd() & mask;
                unsigned k;
                samples[i] = normalized(code, bits);
                for (k = 0; k < bits; k++)
                    if ((code >> k) & 1u) {
                        size_t p = i * bits + k;
                        expected[p / 8u] |= (uint8_t)(1u << (p % 8u));
                    }
            }
            bytes = 9999u; written = 8888u;
            if (adc_pack_size(bits, n, &bytes) != 0 || bytes != (n * bits + 7u) / 8u ||
                adc_pack_encode(bits, samples, n, storage + 3, bytes, &written) != 0 ||
                written != bytes || memcmp(storage + 3, expected, bytes) != 0 ||
                storage[2] != 0xA5u || storage[3 + bytes] != 0xA5u) {
                fprintf(stderr, "FAIL: bits=%u count=%zu\n", bits, n); return 1;
            }
            tests++;
            if (n > 0) {
                memset(storage, 0xA5, sizeof(storage)); written = 8888u;
                if (adc_pack_encode(bits, samples, n, storage + 3, bytes - 1u, &written) == 0 ||
                    written != 8888u || storage[3] != 0xA5u) {
                    fprintf(stderr, "FAIL: short capacity\n"); return 1;
                }
                tests++;
                if (bits < 16u) {
                    samples[n - 1] = 1; written = 8888u;
                    if (adc_pack_encode(bits, samples, n, storage + 3, bytes, &written) == 0 ||
                        written != 8888u || storage[3] != 0xA5u) {
                        fprintf(stderr, "FAIL: unaligned sample was truncated\n"); return 1;
                    }
                    tests++;
                }
            }
        }
    }
    bytes = 123u;
    if (adc_pack_size(9u, 1u, &bytes) == 0 || bytes != 123u ||
        adc_pack_size(10u, SIZE_MAX, &bytes) == 0 || bytes != 123u ||
        adc_pack_size(10u, 1u, NULL) == 0 ||
        adc_pack_encode(8u, NULL, 1u, storage, 1u, &bytes) == 0 ||
        adc_pack_encode(8u, samples, 1u, NULL, 1u, &bytes) == 0 ||
        adc_pack_encode(8u, samples, 1u, storage, 1u, NULL) == 0 ||
        adc_pack_encode(8u, NULL, 0u, NULL, 0u, &bytes) != 0 || bytes != 0u) {
        fprintf(stderr, "FAIL: boundary/overflow/NULL validation\n"); return 1;
    }
    printf("C packing prototype: %zu vectors + boundary checks passed (not a board)\n", tests);
    return 0;
}
