/* Synthetic cross-wrap regression against the actual portable firmware.
 * Fake engine/TX, never a board, Cube link, throughput or IRQ test. */
#define main normal_wire_probe_main
#include "firmware_wire.c"
#undef main

static uint64_t write64, oldest64, expected_read[3];
static uint32_t write32;
static unsigned wide_reads;
static int bad_index;
static uint64_t fake_now = 1000000ull;

static uint16_t no_uart(void *ctx, uint8_t *buf, uint16_t cap)
{ (void)ctx; (void)buf; (void)cap; return 0; }
static uint64_t wrap_now(void *ctx) { (void)ctx; return fake_now; }
static uint64_t wide_status(void *ctx, uint64_t read_pos, uint64_t *lost)
{
    (void)ctx;
    *lost = oldest64 > read_pos ? oldest64 - read_pos : 0u;
    return write64;
}
static uint32_t legacy_status(void *ctx, uint32_t read_pos, uint32_t *lost)
{ (void)ctx; (void)read_pos; *lost = 0u; return write32; }
static int16_t wide_sample(uint8_t ch, uint64_t n, uint8_t bits)
{
    if (n != expected_read[ch]) bad_index = 1;
    expected_read[ch] = n + 1u;
    reads++; wide_reads++;
    return sample_value(ch, (uint32_t)n, bits);
}
static const ENF_Port wide_port = {
    .uart_rx = no_uart, .stream_send = send_packet, .now_us = wrap_now,
    .engine_status = legacy_status, .engine_sample = engine_sample,
    .engine_start = start_engine, .engine_stop = stop_engine,
    .engine_status64 = wide_status, .engine_sample64 = wide_sample
};
static const ENF_Port legacy_port = {
    .uart_rx = no_uart, .stream_send = send_packet, .now_us = wrap_now,
    .engine_status = legacy_status, .engine_sample = engine_sample,
    .engine_start = start_engine, .engine_stop = stop_engine
};
static const ENF_Port p0_port = {
    .uart_rx = no_uart, .stream_send = send_packet, .now_us = wrap_now
};

static void prepare(uint8_t bits, uint8_t mask, uint8_t packed, uint64_t from)
{
    unsigned c;
    setup(bits, mask);
    device.port = &wide_port;
    device.packed_raw = packed;
    device.streaming = 1u;
    device.cfg.rate = 1234567u;
    device.t0_us = 2000000ull;
    device.last_stats_us = fake_now;
    device.produced = device.pack_pos = from;
    device.sent = from;                   /* prior interval was delivered */
    device.dropped = device.dma_overruns = 0u;
    write64 = oldest64 = from;
    write32 = (uint32_t)from;
    bad_index = 0; wide_reads = 0u;
    for (c = 0; c < 3u; c++) expected_read[c] = from;
}

/* Independent bit reader and 128-bit timestamp oracle. Control, stats,
 * EOS and overflow packets are ignored, but every data channel/bit is
 * checked against the original index, not against the product decoder. */
static int verify_data(uint64_t from, uint32_t total, uint8_t bits,
                       uint8_t mask, uint8_t packed)
{
    uint64_t cursor = from;
    unsigned pi, data_packets = 0;
    for (pi = 0; pi < packets_count; pi++) {
        const uint8_t *p = packets[pi];
        uint32_t off, count = 0;
        uint8_t seen = 0;
        unsigned fmt;
        if (lengths[pi] < 12u || p[5] != 9u) continue;
        fmt = (read16(p + 6) >> 1) & 7u;
        if (!(read16(p + 6) & 1u)) continue; /* stats/EOS */
        if (fmt != (packed ? ENF_FMT_PACKED_RAW : ENF_FMT_I16)) return 0;
        if (lengths[pi] < 20u || read64(p + 12) != device.t0_us +
            (uint64_t)(((__uint128_t)cursor * 1000000u) / device.cfg.rate)) return 0;
        data_packets++;
        off = 20u;
        while (off < lengths[pi]) {
            uint32_t ch, len, n, b, i;
            if (off + 3u > lengths[pi]) return 0;
            ch = p[off]; len = read16(p + off + 1u);
            if (ch > 2u || !(mask & (1u << ch)) || (seen & (1u << ch))
                || off + 3u + len > lengths[pi]) return 0;
            if (packed) {
                if (len < 4u || p[off + 3u] != 1u) return 0;
                b = p[off + 4u]; n = read16(p + off + 5u);
                if (b != bits || len != 4u + (n * b + 7u) / 8u) return 0;
            } else {
                b = 16u;
                if (len % 2u != 0u) return 0;
                n = len / 2u;
            }
            if (n == 0u || (count && n != count) || cursor + n > from + total) return 0;
            count = n;
            for (i = 0; i < n; i++) {
                int16_t v;
                if (packed) {
                    uint32_t bit, code = 0;
                    for (bit = 0; bit < b; bit++) {
                        uint32_t at = i * b + bit;
                        if (p[off + 7u + at / 8u] & (1u << (at % 8u))) code |= 1u << bit;
                    }
                    v = (int16_t)((int32_t)(code << (16u - b)) - 32768);
                } else {
                    v = (int16_t)read16(p + off + 3u + 2u * i);
                }
                if (v != sample_value((uint8_t)ch, (uint32_t)(cursor + i), bits)) return 0;
            }
            seen = (uint8_t)(seen | (1u << ch));
            off += 3u + len;
        }
        if (off != lengths[pi] || seen != mask || count == 0u) return 0;
        cursor += count;
    }
    return cursor == from + total && (total == 0u || data_packets > 0u);
}

static void wrap_matrix(void)
{
    const uint8_t widths[] = {10u, 12u, 14u};
    const uint8_t masks[] = {1u, 3u, 7u};
    const uint64_t starts[] = {UINT32_MAX - 1200ull, UINT32_MAX - 299ull,
                               (1ull << 32) + 99u, (1ull << 45) + 77u};
    unsigned b, m, p, k, poll;
    for (b = 0; b < 3u; b++) for (m = 0; m < 3u; m++)
    for (p = 0; p < 2u; p++) for (k = 0; k < 4u; k++) for (poll = 0; poll < 2u; poll++) {
        uint64_t from = starts[k];
        prepare(widths[b], masks[m], (uint8_t)p, from);
        write64 = from + 600u;
        if (poll) {
            ENF_Poll(&device);
            ENF_Poll(&device);
            ENF_StreamDataBatch(&device, device.pack_pos, device.produced - device.pack_pos, 1u);
        } else {
            ENF_StreamDataBatch(&device, from, 600u, 1u);
        }
        check("wide RAW/packed exact sample, epoch, channel and timestamp", !bad_index
              && device.sent == from + 600u && device.dropped == 0u
              && device.pack_pos == from + 600u && reads == 600u * popcount(masks[m])
              && wide_reads == reads && verify_data(from, 600u, widths[b], masks[m], (uint8_t)p));
    }
}

static void backpressure_and_loss(void)
{
    unsigned p, c;
    const uint64_t from = UINT32_MAX - 199ull;
    for (p = 0; p < 2u; p++) {
        prepare(12u, 7u, (uint8_t)p, from);
        write64 = from + 600u; fail_next = 1u;
        ENF_Poll(&device);
        check("wrap backpressure retains shared cursor and dseq", failed_length > 0u
              && device.pack_pos == from && device.sent == from && device.dropped == 0u
              && device.ses_dseq == 0u);
        for (c = 0; c < 3u; c++) expected_read[c] = from;
        bad_index = 0;
        ENF_Poll(&device);
        check("wrap retry replays the same stable datagram", packets_count > 0u
              && lengths[0] == failed_length && memcmp(packets[0], failed_packet, failed_length) == 0);
        ENF_StreamDataBatch(&device, device.pack_pos, device.produced - device.pack_pos, 1u);
        check("wrap retry preserves all channels", !bad_index && device.pack_pos == write64
              && device.sent == write64 && device.dropped == 0u
              && verify_data(from, 600u, 12u, 7u, (uint8_t)p));

        prepare(10u, 3u, (uint8_t)p, from);
        write64 = from + 1000u; oldest64 = from + 150u;
        for (c = 0; c < 3u; c++) expected_read[c] = from + 150u;
        ENF_Poll(&device);
        ENF_Poll(&device);
        ENF_StreamDataBatch(&device, device.pack_pos, device.produced - device.pack_pos, 1u);
        check("wrap ring loss counted once on the common grid", !bad_index
              && device.dropped == 150u && device.dma_overruns == 150u
              && device.sent == from + 850u && device.pack_pos == write64
              && verify_data(from + 150u, 850u, 10u, 3u, (uint8_t)p));
    }
    prepare(10u, 1u, 0u, from);
    write64 = from + 5u; oldest64 = from + 10u;
    ENF_Poll(&device);
    check("fast ring lap clamped to slow common grid across wrap",
          device.produced == from + 5u && device.pack_pos == from + 5u
          && device.dropped == 5u && device.dma_overruns == 5u);
    write64 = from + 20u; expected_read[0] = from + 10u;
    ENF_Poll(&device);
    ENF_StreamDataBatch(&device, device.pack_pos, device.produced - device.pack_pos, 1u);
    check("deferred multichannel loss is counted only when produced", !bad_index
          && device.dropped == 10u && device.dma_overruns == 10u
          && verify_data(from + 10u, 10u, 10u, 1u, 0u));
}

/* Independently check K-window alignment and values, including the suffix
 * discarded after a lost partial window and the terminal partial tail. */
static void wrap_aggregate(void)
{
    const uint64_t from = UINT32_MAX - 30ull;
    const uint32_t k = 7u, loss = 37u, count = 1200u;
    uint64_t first = from + loss;
    uint64_t aligned = first + (k - first % k) % k;
    uint64_t cursor = aligned, produced = from + count;
    uint64_t full = ((produced - aligned) / k) * k;
    unsigned c, pi, packets_seen = 0u;
    int correct = 1;
    prepare(10u, 3u, 0u, from);
    device.cfg.transfer = ENF_TM_MINMAX; device.cfg.k = (uint16_t)k;
    write64 = produced; oldest64 = first;
    for (c = 0; c < 3u; c++) expected_read[c] = aligned;
    ENF_Poll(&device);
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 73u, NULL, 0u);
    for (pi = 0; pi < packets_count; pi++) {
        const uint8_t *p = packets[pi];
        uint32_t off = 20u, windows = 0u;
        uint8_t seen = 0u;
        if (p[5] != 9u || !(read16(p + 6u) & 1u)) continue;
        packets_seen++;
        if (((read16(p + 6u) >> 1) & 7u) != ENF_FMT_MINMAX32 ||
            read64(p + 12u) != device.t0_us +
                (uint64_t)(((__uint128_t)cursor * 1000000u) / device.cfg.rate)) correct = 0;
        while (off + 3u <= lengths[pi]) {
            uint32_t ch = p[off], len = read16(p + off + 1u), w;
            if (ch > 1u || (seen & (1u << ch)) || len % 4u || off + 3u + len > lengths[pi]) {
                correct = 0; break;
            }
            if (windows && windows != len / 4u) correct = 0;
            windows = len / 4u;
            seen = (uint8_t)(seen | (1u << ch));
            for (w = 0; w < windows; w++) {
                uint32_t j;
                int16_t mn = 32767, mx = -32768;
                for (j = 0; j < k; j++) {
                    int16_t v = sample_value((uint8_t)ch, (uint32_t)(cursor + w * k + j), 10u);
                    if (v < mn) mn = v;
                    if (v > mx) mx = v;
                }
                if ((int16_t)read16(p + off + 3u + w * 4u) != mn ||
                    (int16_t)read16(p + off + 5u + w * 4u) != mx) correct = 0;
            }
            off += 3u + len;
        }
        if (off != lengths[pi] || seen != 3u || windows == 0u) correct = 0;
        cursor += (uint64_t)windows * k;
    }
    check("K=7 loss/alignment/tail keep absolute grid and exact min/max across wrap",
          correct && !bad_index && packets_seen > 0u && cursor == aligned + full
          && device.produced == produced && device.pack_pos == produced
          && device.sent == from + full && device.dropped == count - full
          && device.dma_overruns == loss && device.produced == device.sent + device.dropped);
}

static void legacy_and_epoch(void)
{
    const uint64_t from = UINT32_MAX - 299ull;
    unsigned i, stats = 0u, eos = 0u;
    prepare(10u, 1u, 0u, from);
    device.port = &legacy_port; write32 = (uint32_t)(from + 600u);
    ENF_Poll(&device);
    ENF_StreamDataBatch(&device, device.pack_pos, device.produced - device.pack_pos, 1u);
    check("legacy u32 callback makes a bounded best-effort forward unwrap",
          device.produced == from + 600u && device.pack_pos == device.produced
          && verify_data(from, 600u, 10u, 1u, 0u));

    prepare(12u, 1u, 1u, from);
    write64 = from + 23u;
    ENF_Poll(&device);                  /* too short to emit until STOP */
    ENF_EmitStats(&device);
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 71u, NULL, 0u);
    for (i = 0; i < packets_count; i++) {
        const uint8_t *p = packets[i];
        if (p[5] == 9u && p[12] == ENF_CH_STATS && read16(p+13u) == 16u) {
            stats++;
            check("legacy STATS encodes low words, not a changed layout",
                  read32(p+15u) == (uint32_t)write64 && read32(p+19u) == (uint32_t)from);
        }
        if (p[5] == 9u && p[12] == ENF_CH_END_OF_SESSION && read16(p+13u) == 8u) {
            eos++;
            check("legacy EOS carries low words after the tail flush",
                  read32(p+15u) == (uint32_t)write64 && read32(p+19u) == (uint32_t)write64);
        }
    }
    check("STOP flushes held packed tail and reconciles internal wide ledger", stats == 1u && eos == 1u
          && !device.streaming && !device.packed_raw && device.produced == write64
          && device.sent == write64 && device.dropped == 0u && verify_data(from, 23u, 12u, 1u, 1u));
    device.has_config = 1u;
    ENF_CtlDispatch(&device, ENF_CMD_START, 72u, NULL, 0u);
    check("new START resets all wide counters and does not retain packed opt-in",
          device.streaming && !device.packed_raw && device.produced == 0u && device.sent == 0u
          && device.dropped == 0u && device.pack_pos == 0u);
}

static void p0_long_time(void)
{
    uint64_t target;
    /* > UINT64_MAX/(2 MHz): the former elapsed*rate overflowed. */
    fake_now = 12000000000000ull;
    ENF_Init(&device, &p0_port, "p0-wrap");
    device.cfg.channels = 1u; device.cfg.resolution = 16u;
    device.cfg.transfer = ENF_TM_RAW; device.cfg.k = 1u; device.cfg.rate = 2000000u;
    device.streaming = 1u; device.sid = 9u; device.t0_us = 0u; device.last_stats_us = fake_now;
    target = (uint64_t)(((__uint128_t)fake_now * device.cfg.rate) / 1000000u);
    device.produced = device.pack_pos = device.sent = target - 600u;
    packets_count = reads = 0u;
    ENF_Poll(&device);
    check("P0 target split arithmetic survives long microsecond epochs",
          device.produced == target && device.pack_pos == target && device.dropped == 0u
          && device.sent == target);
    fake_now = 1000000ull;
}

int main(void)
{
    wrap_matrix(); backpressure_and_loss(); wrap_aggregate(); legacy_and_epoch(); p0_long_time();
    printf("cross-wrap firmware regression: %u/%u passed\n", assertions-errors, assertions);
    return errors ? 1 : 0;
}
