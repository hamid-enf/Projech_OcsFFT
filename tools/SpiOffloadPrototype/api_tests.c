/* Synthetic API boundary tests. No product firmware or device is used. */
#include "spi_reference.h"
#include <stdint.h>
#include <stdio.h>
#include <string.h>
static int pass, fail;
#define CHECK(cond, label) do { int ok = !!(cond); printf("[%s] %s\n", ok ? "PASS" : "FAIL", label); if (ok) ++pass; else ++fail; } while (0)

int main(void)
{
    spi_ref_config cfg = {0u, 1u, 2u, 3u, 0u, 0u, 0u, 0u, 1u};
    spi_ref_stream s, before;
    spi_ref_word out[2];
    uint16_t input[] = {8u, 0u, 6u, 7u, 6u, 14u};
    uint16_t saved[6];
    size_t used, written;
    spi_ref_status status;
    memcpy(saved, input, sizeof(input));
    memset(&s, 0xA5, sizeof(s)); before = s;
    cfg.word_bits = 0u;
    CHECK(spi_ref_init(&s, &cfg) == SPI_REF_INVALID && memcmp(&s, &before, sizeof(s)) == 0,
          "invalid width is refused without changing state");
    cfg.word_bits = 1u; cfg.mosi = cfg.clock;
    CHECK(spi_ref_init(&s, &cfg) == SPI_REF_INVALID && memcmp(&s, &before, sizeof(s)) == 0,
          "duplicate pins are refused without changing state");
    cfg.mosi = 1u;
    CHECK(spi_ref_init(&s, &cfg) == SPI_REF_OK, "valid full-duplex config initializes");
    status = spi_ref_feed(&s, input, 6u, 0u, 0, out, 1u, &used, &written);
    CHECK(status == SPI_REF_BACKPRESSURE && used == 3u && written == 0u && s.next_index == 3u,
          "one slot cannot split a simultaneous duplex sample");
    before = s;
    status = spi_ref_feed(&s, input + used, 3u, 3u, 0, out, 1u, &used, &written);
    CHECK(status == SPI_REF_BACKPRESSURE && used == 0u && written == 0u && memcmp(&s, &before, sizeof(s)) == 0,
          "retry without enough output capacity is lossless and makes no progress");
    status = spi_ref_feed(&s, input + 3u, 3u, 3u, 0, out, 2u, &used, &written);
    CHECK(status == SPI_REF_OK && used == 3u && written == 2u, "retry with two slots consumes exact tail");
    CHECK(out[0].lane == 1u && out[1].lane == 2u && out[0].value == 1u && out[1].value == 1u
          && out[0].first_sample == 3u && out[0].last_sample == 3u && out[0].cs_assert_sample == 1u,
          "duplex records retain values, observed sample edge and actual CS assertion");
    CHECK(out[0].flags == SPI_WORD_NONBYTE && out[1].flags == SPI_WORD_NONBYTE,
          "one-bit words are not promoted to byte matches");
    CHECK(memcmp(input, saved, sizeof(input)) == 0, "input samples are not modified");
    before = s;
    status = spi_ref_feed(&s, input, 1u, 9u, 0, out, 2u, &used, &written);
    CHECK(status == SPI_REF_GAP_REQUIRED && used == 0u && written == 0u && memcmp(&s, &before, sizeof(s)) == 0,
          "undeclared noncontiguous index is refused without changing state");
    status = spi_ref_feed(&s, input, 1u, 5u, 1, out, 2u, &used, &written);
    CHECK(status == SPI_REF_GAP_REQUIRED && used == 0u && memcmp(&s, &before, sizeof(s)) == 0,
          "a declared gap cannot travel backward");
    status = spi_ref_feed(&s, input, 1u, UINT64_MAX, 1, out, 2u, &used, &written);
    CHECK(status == SPI_REF_INDEX_OVERFLOW && used == 0u && memcmp(&s, &before, sizeof(s)) == 0,
          "unrepresentable next index is refused before mutation");
    status = spi_ref_feed(&s, input, 1u, 9u, 1, NULL, 2u, &used, &written);
    CHECK(status == SPI_REF_INVALID && used == 0u && memcmp(&s, &before, sizeof(s)) == 0,
          "missing output storage is refused");
    CHECK(spi_ref_init(&s, &cfg) == SPI_REF_OK, "fresh capture can be reset explicitly");
    {
        union { uint16_t samples[64]; spi_ref_word records[2]; } shared;
        uint16_t sampleCopy[64];
        memset(&shared, 0x5A, sizeof(shared)); memcpy(sampleCopy, shared.samples, sizeof(sampleCopy));
        before = s;
        status = spi_ref_feed(&s, shared.samples, 64u, 0u, 0, shared.records, 2u, &used, &written);
        CHECK(status == SPI_REF_INVALID && memcmp(&s, &before, sizeof(s)) == 0
              && memcmp(shared.samples, sampleCopy, sizeof(sampleCopy)) == 0,
              "overlapping raw and output storage is refused without modifying input");
        status = spi_ref_feed(&s, input, 6u, 0u, 0, out, 2u, &used, &used);
        CHECK(status == SPI_REF_INVALID && memcmp(&s, &before, sizeof(s)) == 0,
              "aliased consumed and written counters are refused");
    }
    status = spi_ref_feed(&s, input, 6u, 0u, 0, NULL, 0u, &used, &written);
    CHECK(status == SPI_REF_BACKPRESSURE && used == 3u && written == 0u,
          "zero output capacity preserves the exact sample to retry");
    before = s;
    status = spi_ref_feed(&s, input + 3u, 0u, 3u, 1, out, 2u, &used, &written);
    CHECK(status == SPI_REF_INVALID && memcmp(&s, &before, sizeof(s)) == 0, "empty declared gap is rejected");
    printf("SPI REFERENCE API: %d passed / %d failed; experimental synthetic implementation\n", pass, fail);
    return fail ? 1 : 0;
}
