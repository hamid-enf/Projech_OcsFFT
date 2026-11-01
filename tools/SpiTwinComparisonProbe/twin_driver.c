/* Test driver only: feed the report's unmodified C twin sampled transitions.
 * This is not compiled into firmware and does not claim a hardware test. */
#include "enf_dec.h"
#include <stdio.h>
#include <stdlib.h>

static void sink(void *user, const enf_rec_t *record)
{
    (void)user;
    printf("REC %u %llu %llu %u", (unsigned)record->flags,
        (unsigned long long)record->t_start, (unsigned long long)record->t_end,
        (unsigned)record->n);
    for (unsigned i = 0; i < record->n; ++i) printf(" %u", record->mosi[i]);
    for (unsigned i = 0; i < record->n; ++i) printf(" %u", record->miso[i]);
    putchar('\n');
}

int main(int argc, char **argv)
{
    if (argc != 5) return 2;
    FILE *samples = fopen(argv[1], "rb");
    if (samples == NULL) return 3;
    int first = fgetc(samples);
    if (first == EOF) { fclose(samples); return 4; }
    enf_spi_t state;
    enf_spi_cfg_t cfg = { 0, 1, 2, (uint8_t)atoi(argv[4]),
        (uint8_t)atoi(argv[2]), (uint8_t)atoi(argv[3]), 8, 0 };
    enf_spi_init(&state, &cfg, sink, NULL);
    uint8_t previous = (uint8_t)first;
    uint32_t index = 1;
    int next;
    while ((next = fgetc(samples)) != EOF)
    {
        uint8_t value = (uint8_t)next;
        uint8_t changed = (uint8_t)(value ^ previous);
        if (changed != 0)
        {
            enf_edge_t edge = { index, value, changed, 0 };
            enf_spi_edge(&state, &edge, 0);
        }
        previous = value;
        ++index;
    }
    fclose(samples);
    enf_spi_flush(&state, index);
    return 0;
}
