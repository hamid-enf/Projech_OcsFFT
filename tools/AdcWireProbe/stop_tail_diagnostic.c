/* Known-gap diagnostic, not a passing claim of complete STOP accounting.
 * It uses the real portable firmware with a fake engine and no board, IRQ,
 * hardware timer, UDP, cache or HAL. Exit 1 means the synthetic gap remains. */
#define main normal_wire_probe_main
#include "firmware_wire.c"
#undef main

static uint64_t simulated_w;
static unsigned status_calls;

static uint16_t empty_uart(void *ctx, uint8_t *buf, uint16_t cap)
{ (void)ctx; (void)buf; (void)cap; return 0u; }
static uint64_t measured_status(void *ctx, uint64_t pos, uint64_t *lost)
{ (void)ctx; (void)pos; *lost = 0u; status_calls++; return simulated_w; }
static const ENF_Port measured_port = {
    .uart_rx = empty_uart, .stream_send = send_packet, .now_us = now_us,
    .engine_start = start_engine, .engine_stop = stop_engine,
    .engine_status64 = measured_status, .engine_sample64 = engine_sample64
};

static void test_case(uint8_t packed, uint8_t mask, uint32_t additional)
{
    unsigned i, found = 0u, calls_before;
    uint32_t wire_produced = 0u, wire_sent = 0u, wire_dropped = 0u;
    setup(12u, mask);
    device.port = &measured_port;
    device.packed_raw = packed;
    device.streaming = 1u;
    device.last_stats_us = now_us(NULL);
    simulated_w = 100u; status_calls = 0u;
    ENF_Poll(&device);               /* the last live status observation */
    calls_before = status_calls;
    simulated_w += additional;       /* DMA progresses before the STOP command */
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 77u, NULL, 0u);
    ENF_Poll(&device);               /* Idle no longer polls engine status */
    for (i = 0u; i < packets_count; i++) {
        if (response(i, ENF_CMD_STOP, 77u, ENF_ST_OK, 12u)) {
            wire_produced = read32(packets[i] + 18u);
            wire_sent = read32(packets[i] + 22u);
            wire_dropped = read32(packets[i] + 26u);
            found++;
        }
    }
    check("last observed data and wire finals are internally consistent",
          found == 1u && calls_before == 1u && status_calls == calls_before
          && engine_stops == 1u && !device.streaming && device.produced == 100u
          && device.pack_pos == 100u && device.sent == 100u && device.dropped == 0u
          && wire_produced == 100u && wire_sent == 100u && wire_dropped == 0u);
    if (additional == 0u) {
        check("control: no simulated progress since last poll means no hidden tail",
              simulated_w == device.produced);
    } else {
        /* A real defect diagnostic must remain nonzero until fixed: the
         * simulated engine reached 123, yet neither the data nor the STOP
         * totals include the extra 23. It does not assert why hardware did so. */
        check("STOP must observe or report conversions since its last live poll",
              simulated_w == device.produced);
        printf("KNOWN STOP GAP: packed=%u mask=%u engine=%llu produced=%llu sent=%llu dropped=%llu unobserved=%llu\n",
               (unsigned)packed, (unsigned)mask, (unsigned long long)simulated_w,
               (unsigned long long)device.produced, (unsigned long long)device.sent,
               (unsigned long long)device.dropped,
               (unsigned long long)(simulated_w - device.produced));
    }
}

int main(void)
{
    unsigned packed, mask;
    for (packed = 0u; packed < 2u; packed++)
        for (mask = 1u; mask <= 7u; mask += 6u) {
            test_case((uint8_t)packed, (uint8_t)mask, 0u);
            test_case((uint8_t)packed, (uint8_t)mask, 23u);
        }
    printf("STOP-tail diagnostic: %u passed / %u failed; synthetic, not hardware\n",
           assertions - errors, errors);
    return errors ? 1 : 0;
}
