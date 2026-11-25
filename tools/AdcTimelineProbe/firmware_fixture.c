/* Portable ENF firmware -> saved UDP datagrams, with a deterministic fake
 * sample source. No MCU, Cube HAL, physical ADC or network is involved. */
#include "enf_internal.h"
#include <stdio.h>
#include <stdint.h>
#include <stdlib.h>

const ENF_PwmBoardEntry ENF_PWM_BOARD[ENF_PWM_OUTPUT_COUNT] = {{0,0,0,0}};
static ENF_Device dev;
static uint8_t packet[16][ENF_MTU_PAYLOAD];
static uint16_t size[16];
static unsigned used;

static int send_data(void *ctx, const uint8_t *data, uint16_t len)
{
    unsigned i;
    (void)ctx;
    if (used >= 16 || len > ENF_MTU_PAYLOAD) return -1;
    for (i = 0; i < len; i++) packet[used][i] = data[i];
    size[used++] = len;
    return 0;
}
static uint32_t status(void *ctx, uint32_t pos, uint32_t *lost)
{ (void)ctx; (void)pos; *lost = 0; return 0; }
static int16_t sample(uint8_t ch, uint32_t n, uint8_t bits)
{ (void)bits; return (int16_t)((int32_t)((n * 3u + ch * 7u) % 100u) - 50); }
static uint64_t now_us(void *ctx) { (void)ctx; return 1000000u; }
static const ENF_Port port = {
    .stream_send = send_data, .now_us = now_us, .engine_status = status, .engine_sample = sample
};
static void byte(FILE *f, unsigned v) { if (fputc((int)(v & 255u), f) == EOF) exit(2); }
static void word(FILE *f, unsigned v) { byte(f, v); byte(f, v >> 8); }
static void scenario(FILE *f, uint8_t mode, uint8_t bits, uint8_t mask, uint16_t k)
{
    unsigned i;
    ENF_Init(&dev, &port, "timeline-fixture");
    used = 0;
    dev.cfg.transfer = mode; dev.cfg.resolution = bits; dev.cfg.channels = mask;
    dev.cfg.k = k; dev.cfg.rate = 1000000u; dev.sid = 1; dev.t0_us = 1000000u;
    dev.sample_fn = sample;
    /* Three windows, a contiguous packet, then one absent packet's worth.
     * The C sender decides format, timestamps, channel layout and codes. */
    ENF_StreamDataBatch(&dev, 0u, 3u * k, 1);
    ENF_StreamDataBatch(&dev, 3u * k, 3u * k, 1);
    ENF_StreamDataBatch(&dev, 9u * k, 3u * k, 1);
    if (used != 3) { fprintf(stderr, "unexpected firmware packet count %u\n", used); exit(3); }
    byte(f, mode); byte(f, bits); byte(f, mask); word(f, k); byte(f, used);
    for (i = 0; i < used; i++) {
        word(f, size[i]);
        if (fwrite(packet[i], 1, size[i], f) != size[i]) exit(2);
    }
}
int main(int argc, char **argv)
{
    FILE *f;
    if (argc != 2 || (f = fopen(argv[1], "wb")) == NULL) return 2;
    if (fwrite("ETA1", 1, 4, f) != 4) return 2;
    byte(f, 12);
    scenario(f, ENF_TM_RAW, 8, 1, 1);
    scenario(f, ENF_TM_RAW, 16, 3, 1);
    scenario(f, ENF_TM_SKIP, 8, 1, 2);
    scenario(f, ENF_TM_SKIP, 8, 3, 4);
    scenario(f, ENF_TM_SKIP, 16, 1, 2);
    scenario(f, ENF_TM_SKIP, 16, 3, 4);
    scenario(f, ENF_TM_SKIP, 16, 5, 16);
    scenario(f, ENF_TM_MINMAX, 16, 3, 4);
    scenario(f, ENF_TM_AVG, 16, 3, 4);
    scenario(f, ENF_TM_RMS, 16, 1, 4);
    scenario(f, ENF_TM_SUM, 16, 1, 4);
    scenario(f, ENF_TM_SUM, 16, 3, 16);
    return fclose(f) == 0 ? 0 : 2;
}
