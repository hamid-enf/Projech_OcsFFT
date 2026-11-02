/* Scratch driver for the experimental reference; not firmware or a wire peer. */
#include "spi_reference.h"
#include <inttypes.h>
#include <stdio.h>
#include <stdlib.h>

int main(int argc, char **argv)
{
    FILE *file;
    long size;
    unsigned char *bytes;
    uint16_t *samples;
    size_t i, offset = 0u, chunk, capacity, seam;
    spi_ref_config cfg;
    spi_ref_stream state;
    spi_ref_word *records;
    if (argc != 13) return 2;
    cfg.clock = 0u;
    cfg.mosi = atoi(argv[8]) ? 1u : SPI_PIN_UNUSED;
    cfg.miso = atoi(argv[9]) ? 2u : SPI_PIN_UNUSED;
    cfg.cs = atoi(argv[7]) ? 3u : SPI_PIN_UNUSED;
    cfg.cpol = (uint8_t)atoi(argv[2]); cfg.cpha = (uint8_t)atoi(argv[3]);
    cfg.lsb_first = (uint8_t)atoi(argv[4]); cfg.word_bits = (uint8_t)atoi(argv[5]);
    cfg.cs_active = (uint8_t)atoi(argv[6]);
    seam = (size_t)strtoull(argv[10], NULL, 10);
    chunk = (size_t)strtoull(argv[11], NULL, 10);
    capacity = (size_t)strtoull(argv[12], NULL, 10);
    if (chunk == 0u || capacity < 2u || spi_ref_init(&state, &cfg) != SPI_REF_OK) return 3;
    file = fopen(argv[1], "rb");
    if (file == NULL || fseek(file, 0, SEEK_END) != 0 || (size = ftell(file)) <= 0
        || fseek(file, 0, SEEK_SET) != 0) return 4;
    bytes = (unsigned char *)malloc((size_t)size);
    samples = (uint16_t *)malloc((size_t)size * sizeof(*samples));
    records = (spi_ref_word *)malloc(capacity * sizeof(*records));
    if (bytes == NULL || samples == NULL || records == NULL
        || fread(bytes, 1, (size_t)size, file) != (size_t)size) return 5;
    fclose(file);
    for (i = 0; i < (size_t)size; ++i) samples[i] = bytes[i];
    while (offset < (size_t)size) {
        size_t count = (size_t)size - offset, consumed, written;
        int gap = seam != 0u && offset == seam;
        spi_ref_status status;
        if (count > chunk) count = chunk;
        if (seam > offset && count > seam - offset) count = seam - offset;
        status = spi_ref_feed(&state, samples + offset, count, (uint64_t)offset, gap,
                              records, capacity, &consumed, &written);
        for (i = 0; i < written; ++i) {
            const spi_ref_word *r = &records[i];
            printf("%u %" PRIu64 " %" PRIu64 " ", (unsigned)r->lane, r->first_sample, r->last_sample);
            if (r->cs_assert_sample == SPI_FRAME_UNKNOWN) printf("-1");
            else printf("%" PRIu64, r->cs_assert_sample);
            printf(" %" PRIu32 " %u\n", r->value, (unsigned)r->flags);
        }
        if (status != SPI_REF_OK && status != SPI_REF_BACKPRESSURE) return 6;
        if (consumed == 0u) return 7;
        offset += consumed;
    }
    free(records); free(samples); free(bytes);
    return 0;
}
