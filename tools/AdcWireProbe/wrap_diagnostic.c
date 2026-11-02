/* Known-failure diagnostic for the existing 32-bit acquisition counters.
 * This intentionally exits 1 while crossing UINT32_MAX loses/omits samples.
 * It includes the existing fake board; it is NOT a board or throughput test. */
#define main normal_wire_probe_main
#include "firmware_wire.c"
#undef main

static uint32_t reported_write;
static uint16_t no_uart(void *ctx, uint8_t *buf, uint16_t cap)
{ (void)ctx; (void)buf; (void)cap; return 0; }
static uint32_t wrapping_status(void *ctx, uint32_t read_pos, uint32_t *lost)
{ (void)ctx; (void)read_pos; *lost = 0; return reported_write; }
static const ENF_Port wrap_port = {
    .uart_rx = no_uart,
    .stream_send = send_packet,
    .now_us = now_us,
    .engine_status = wrapping_status,
    .engine_sample = engine_sample,
    .engine_start = start_engine,
    .engine_stop = stop_engine
};
static void prepare(uint8_t packed, uint32_t start)
{
    setup(10u, 1u);
    device.port = &wrap_port;
    device.packed_raw = packed;
    device.streaming = 1;
    device.t0_us = 0;
    device.last_stats_us = 1000000ull;  /* no extra STATS frame in the probe */
    device.pack_pos = start;
    device.produced = start;
}
static int inspect(uint8_t packed, uint32_t start, int polls)
{
    const uint32_t count = 600u;        /* exceeds both live emit thresholds */
    prepare(packed, start);
    reported_write = start + count;     /* the fake engine's 32-bit W */
    if (polls) {
        ENF_Poll(&device);
        ENF_Poll(&device);               /* exercise the subsequent cursor guard */
    } else {
        ENF_StreamDataBatch(&device, start, count, 1u);
    }
    printf("%s %s start=%u count=%u sent=%u dropped=%u reads=%u packets=%u cursor=%u\n",
           packed ? "PACKED" : "LEGACY", polls ? "poll" : "batch", start, count,
           device.sent, device.dropped, reads, packets_count, device.pack_pos);
    return device.sent == count && device.dropped == 0u && reads == count
        && packets_count > 0u && device.pack_pos == start + count;
}
int main(void)
{
    unsigned packed;
    int ok = 1;
    for (packed = 0; packed <= 1; ++packed) {
        /* A nearby non-wrapping control distinguishes the failure from setup. */
        if (!inspect((uint8_t)packed, UINT32_MAX - 1200u, 0)) ok = 0;
        if (!inspect((uint8_t)packed, UINT32_MAX - 1200u, 1)) ok = 0;
        if (!inspect((uint8_t)packed, UINT32_MAX - 299u, 0)) ok = 0;
        if (!inspect((uint8_t)packed, UINT32_MAX - 299u, 1)) ok = 0;
    }
    if (!ok) fprintf(stderr, "KNOWN FAILURE: 32-bit session wrap is not continuity-safe\n");
    return ok ? 0 : 1;
}
