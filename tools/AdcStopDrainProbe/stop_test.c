/* Portable STOP/MAXPERF observed-prefix fixture with fake engine and TX.
 * No real STM32, ADC, DMA, cache, interrupts, network or physical board. */
#define main normal_wire_probe_main
#include "../AdcWireProbe/firmware_wire.c"
#undef main
#include <math.h>

static uint64_t frozen_w, frozen_loss, live_w, observed_read;
static unsigned freeze_calls, status_calls, samples_before_freeze, freeze_failure;
static unsigned logic_start_calls, logic_stream_start_calls;
static int fake_logic_start(void *ctx, uint32_t rate, uint32_t depth, uint16_t mask,
                            uint16_t value, uint16_t pre, uint16_t groups)
{ (void)ctx; (void)rate; (void)depth; (void)mask; (void)value; (void)pre; (void)groups; logic_start_calls++; return 0; }
static int fake_logic_stream_start(void *ctx, uint32_t rate, uint32_t depth, uint16_t groups)
{ (void)ctx; (void)rate; (void)depth; (void)groups; logic_stream_start_calls++; return 0; }
static uint16_t empty_uart(void *ctx, uint8_t *buf, uint16_t cap)
{ (void)ctx; (void)buf; (void)cap; return 0u; }
static uint64_t status_live(void *ctx, uint64_t read_pos, uint64_t *lost)
{ (void)ctx; (void)read_pos; *lost = 0u; status_calls++; return live_w; }
static int16_t sample_frozen(uint8_t ch, uint64_t n, uint8_t bits)
{
    if (freeze_calls == 0u) samples_before_freeze++;
    if (bits == 8u) { reads++; return (int8_t)((uint8_t)((uint32_t)n * 31u + ch * 17u)); }
    return engine_sample(ch, (uint32_t)n, bits);
}
static int freeze_engine(void *ctx, uint64_t pos, uint64_t *w, uint64_t *lost)
{
    (void)ctx; freeze_calls++; observed_read = pos;
    if (freeze_failure) return -1;
    *w = frozen_w; *lost = frozen_loss; return 0;
}
static const ENF_Port freeze_port = {
    .uart_rx = empty_uart, .stream_send = send_packet, .now_us = now_us,
    .engine_start = start_engine, .engine_stop = stop_engine,
    .engine_status64 = status_live, .engine_sample64 = sample_frozen,
    .logic_start = fake_logic_start, .logic_stream_start = fake_logic_stream_start,
#ifdef ENF_HAS_ENGINE_FREEZE64
    .engine_freeze64 = freeze_engine
#endif
};
static const ENF_Port legacy_port = {
    .uart_rx = empty_uart, .stream_send = send_packet, .now_us = now_us,
    .engine_start = start_engine, .engine_stop = stop_engine,
    .engine_status64 = status_live, .engine_sample64 = engine_sample64
};

static void init_case(uint8_t packed, uint8_t mask)
{
    setup(12u, mask);
    device.port = &freeze_port;
    device.packed_raw = packed; device.streaming = 1u; device.has_config = 1u;
    device.produced = device.pack_pos = device.sent = 100u;
    frozen_w = 123u; frozen_loss = 0u; live_w = 100u; observed_read = 0u;
    freeze_calls = status_calls = samples_before_freeze = freeze_failure = 0u;
    logic_start_calls = logic_stream_start_calls = 0u;
    (void)freeze_engine; /* enables the same fixture on the pre-hook baseline */
}

/* Independent parser for the emitted RAW tail, including bit-packed data.
 * Control/EOS/overflow packets are skipped, never treated as ADC samples. */
static int tail_is_exact(uint8_t packed, uint8_t mask, uint8_t width, uint64_t start, uint64_t end)
{
    uint64_t cursor = start;
    unsigned pi;
    for (pi = 0u; pi < packets_count; pi++) {
        const uint8_t *p = packets[pi];
        uint16_t flags = read16(p + 6u);
        uint32_t off = 20u, count = 0u;
        uint8_t seen = 0u;
        if (p[5] != 9u || !(flags & 1u)) continue;
        if (lengths[pi] < 20u || read64(p + 12u) != 2000000ull + cursor) return 0;
        if (((flags >> 1) & 7u) != (packed ? 7u : width == 8u ? ENF_FMT_I8 : ENF_FMT_I16)) return 0;
        while (off < lengths[pi]) {
            uint32_t ch, len, n, i, bits;
            if (off + 3u > lengths[pi]) return 0;
            ch = p[off]; len = read16(p + off + 1u);
            if (ch >= 3u || !(mask & (1u << ch)) || (seen & (1u << ch)) || off + 3u + len > lengths[pi]) return 0;
            seen = (uint8_t)(seen | (1u << ch));
            if (packed) {
                if (len < 4u || p[off+3u] != 1u || p[off+4u] != width) return 0;
                bits = width; n = read16(p+off+5u);
                if (len != 4u + (n * bits + 7u) / 8u) return 0;
            } else {
                bits = width == 8u ? 8u : 16u; n = len / (bits / 8u);
                if (bits == 16u && (len & 1u) != 0u) return 0;
            }
            if (count != 0u && n != count) return 0;
            count = n;
            for (i = 0u; i < n; i++) {
                int16_t got;
                if (packed) {
                    uint32_t b, value = 0u;
                    for (b = 0u; b < bits; b++) {
                        uint32_t at = i * bits + b;
                        if (p[off + 7u + at / 8u] & (1u << (at % 8u))) value |= 1u << b;
                    }
                    got = (int16_t)((int32_t)(value << (16u - bits)) - 32768);
                } else got = bits == 8u ? (int8_t)p[off + 3u + i]
                                         : (int16_t)read16(p + off + 3u + i * 2u);
                if (got != (width == 8u
                    ? (int8_t)((uint8_t)((uint32_t)(cursor + i) * 31u + ch * 17u))
                    : sample_value((uint8_t)ch, (uint32_t)(cursor + i), width))) return 0;
            }
            off += 3u + len;
        }
        if (seen != mask || count == 0u || cursor + count > end) return 0;
        cursor += count;
    }
    return cursor == end;
}
static int find_response(uint8_t cmd, uint8_t seq, uint8_t st, uint32_t produced,
                         uint32_t sent, uint32_t dropped)
{
    unsigned i, found = 0u;
    for (i = 0u; i < packets_count; i++) {
        int matches = st == ENF_ST_OK && cmd == ENF_CMD_LOGIC_MAXPERF
            ? lengths[i] >= 18u && packets[i][5] == 0u && packets[i][12] == ENF_CH_CTL_RESPONSE
                && packets[i][15] == (uint8_t)(cmd | 0x80u) && packets[i][16] == seq && packets[i][17] == st
            : response(i, cmd, seq, st, st == ENF_ST_OK && cmd == ENF_CMD_STOP ? 12u : 0u);
        if (matches) {
            found++;
            if (st == ENF_ST_OK && cmd == ENF_CMD_STOP &&
                (read32(packets[i]+18u) != produced || read32(packets[i]+22u) != sent ||
                 read32(packets[i]+26u) != dropped)) return 0;
        }
    }
    return found == 1u;
}
static void raw_case(uint8_t packed, uint8_t mask, uint8_t width, uint64_t base, uint8_t maxperf)
{
    uint8_t en = 1u;
    uint8_t cmd = maxperf ? ENF_CMD_LOGIC_MAXPERF : ENF_CMD_STOP;
    init_case(packed, mask);
    device.cfg.resolution = width;
    device.produced = device.pack_pos = device.sent = base;
    frozen_w = base + 23u;
    ENF_CtlDispatch(&device, cmd, 77u, maxperf ? &en : NULL, maxperf ? 1u : 0u);
    check("freeze precedes sample reads and runs once", freeze_calls == 1u && observed_read == base
          && engine_stops == 0u && samples_before_freeze == 0u);
    check("observed RAW tail retained exactly", tail_is_exact(packed, mask, width, base, base + 23u)
          && device.produced == base + 23u && device.pack_pos == base + 23u
          && device.sent == base + 23u && device.dropped == 0u);
    check("response reflects stopped observed prefix", find_response(cmd, 77u, ENF_ST_OK,
          (uint32_t)(base+23u), (uint32_t)(base+23u), 0u) && !device.streaming && !device.packed_raw);
    if (maxperf) check("MAXPERF entered only after freeze", device.logic.maxperf == 1u);
    {
        unsigned i, data = 0u, ack = 0u, eos = 0u;
        for (i = 0u; i < packets_count; i++) {
            if (packets[i][5] == 9u && (read16(packets[i]+6u) & 1u)) data = i + 1u;
            if (packets[i][5] == 0u && lengths[i] >= 18u && packets[i][12] == ENF_CH_CTL_RESPONSE
                && packets[i][15] == (uint8_t)(cmd | 0x80u) && packets[i][16] == 77u) ack = i + 1u;
            if (packets[i][5] == 9u && lengths[i] >= 15u && packets[i][12] == ENF_CH_END_OF_SESSION)
                eos = i + 1u;
        }
        check("device submits data, response, then EOS on the ended SID", data > 0u && data < ack && ack < eos
              && !device.eos_pending);
    }
}
static void held_tail(void)
{
    init_case(1u, 3u);
    device.pack_pos = device.sent = 90u;
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 90u, NULL, 0u);
    check("held live tail is read only after freeze from the pack cursor", freeze_calls == 1u
          && observed_read == 90u && samples_before_freeze == 0u
          && tail_is_exact(1u, 3u, 12u, 90u, 123u) && device.sent == 123u);
}
static void loss_and_k(void)
{
    unsigned i, found = 0u, overflow_ok = 0u;
    init_case(0u, 1u); device.cfg.transfer = ENF_TM_AVG; device.cfg.k = 10u;
    frozen_w = 130u; frozen_loss = 7u;
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 78u, NULL, 0u);
    for (i = 0u; i < packets_count; i++) {
        if (packets[i][5] == 0u && lengths[i] == 34u && packets[i][12] == ENF_CH_EVENT
            && packets[i][15] == ENF_EV_OVERFLOW && read32(packets[i]+18u) == 130u
            && read32(packets[i]+24u) == 100u && read32(packets[i]+30u) == 10u) overflow_ok++;
        if (packets[i][5] == 9u && (read16(packets[i] + 6u) & 1u)) {
            int j; int32_t sum1 = 0, sum2 = 0;
            for (j = 0; j < 10; j++) { sum1 += sample_value(0u, 110u+(uint32_t)j, 12u);
                                        sum2 += sample_value(0u, 120u+(uint32_t)j, 12u); }
            found++;
            if (read64(packets[i]+12u) != 2000110u || lengths[i] != 27u ||
                read16(packets[i]+21u) != 4u ||
                (int16_t)read16(packets[i]+23u) != (int16_t)((sum1 >= 0 ? sum1 + 5 : sum1 - 5) / 10) ||
                (int16_t)read16(packets[i]+25u) != (int16_t)((sum2 >= 0 ? sum2 + 5 : sum2 - 5) / 10)) found = 999u;
        }
    }
    check("loss and K alignment drop only the observed partial grid", freeze_calls == 1u
          && device.produced == 130u && device.pack_pos == 130u && device.sent == 120u
          && device.dropped == 10u && device.dma_overruns == 7u);
    check("K windows start at the original grid origin", found == 1u);
    check("overflow event names the frozen prefix and K-aligned drop", overflow_ok == 1u);
    check("loss finals are reported on STOP", find_response(ENF_CMD_STOP,78u,ENF_ST_OK,130u,120u,10u));
}
static void incomplete_window(void)
{
    init_case(0u, 1u); device.cfg.transfer = ENF_TM_AVG; device.cfg.k = 10u;
    frozen_w = 135u; frozen_loss = 7u;
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 88u, NULL, 0u);
    check("incomplete last K window is accounted without padding", freeze_calls == 1u
          && device.produced == 135u && device.pack_pos == 135u && device.sent == 120u
          && device.dropped == 15u && device.dma_overruns == 7u
          && find_response(ENF_CMD_STOP,88u,ENF_ST_OK,135u,120u,15u));
}
static void aggregate_modes(void)
{
    static const uint8_t modes[] = {ENF_TM_MINMAX, ENF_TM_AVG, ENF_TM_SKIP, ENF_TM_RMS, ENF_TM_SUM};
    unsigned m;
    for (m = 0u; m < sizeof(modes); m++) {
        unsigned i, window, found = 0u; int valid = 1;
        uint8_t mode = modes[m];
        init_case(0u, 1u); device.cfg.transfer = mode; device.cfg.k = 10u;
        ENF_CtlDispatch(&device, ENF_CMD_STOP, (uint8_t)(100u+m), NULL, 0u);
        for (i = 0u; i < packets_count; i++) {
            const uint8_t *p = packets[i];
            if (p[5] != 9u || !(read16(p+6u) & 1u)) continue;
            found++;
            {
                uint8_t format = mode == ENF_TM_MINMAX ? ENF_FMT_MINMAX32
                    : mode == ENF_TM_AVG ? ENF_FMT_AVG16 : mode == ENF_TM_SKIP ? ENF_FMT_I16
                    : mode == ENF_TM_RMS ? ENF_FMT_RMS16 : ENF_FMT_SUM32;
                if (((read16(p+6u) >> 1) & 7u) != format || p[20] != 0u ||
                    read16(p+21u) != (mode == ENF_TM_MINMAX || mode == ENF_TM_SUM ? 8u : 4u)) valid = 0;
            }
            for (window = 0u; window < 2u; window++) {
                int32_t sum = 0; int16_t lo = 32767, hi = -32768, first = 0;
                uint64_t squares = 0u; unsigned j;
                for (j = 0u; j < 10u; j++) {
                    int16_t v = sample_value(0u, 100u+window*10u+j, 12u);
                    if (j == 0u) first = v;
                    if (v < lo) lo = v;
                    if (v > hi) hi = v;
                    sum += v; squares += (int64_t)v * (int64_t)v;
                }
                if (read64(p+12u) != 2000100u) valid = 0;
                if (mode == ENF_TM_MINMAX) {
                    if (lengths[i] != 31u || (int16_t)read16(p+23u+window*4u) != lo
                        || (int16_t)read16(p+25u+window*4u) != hi) valid = 0;
                } else if (mode == ENF_TM_SUM) {
                    if (lengths[i] != 31u || (int32_t)read32(p+23u+window*4u) != sum) valid = 0;
                } else {
                    int16_t expected = mode == ENF_TM_SKIP ? first : mode == ENF_TM_AVG
                        ? (int16_t)((sum >= 0 ? sum + 5 : sum - 5) / 10)
                        : (int16_t)(sqrt((double)squares / 10.0) + 0.5);
                    if (lengths[i] != 27u || (int16_t)read16(p+23u+window*2u) != expected) valid = 0;
                }
            }
        }
        check("aggregate windows and final partial K are exact after freeze", freeze_calls == 1u
              && found == 1u && valid && device.produced == 123u && device.sent == 120u
              && device.dropped == 3u && device.pack_pos == 123u);
    }
}
static void clamped_and_stale(void)
{
    init_case(0u, 1u); frozen_w = 130u; frozen_loss = 999u;
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 79u, NULL, 0u);
    check("loss clamps to the observed common prefix", freeze_calls == 1u && device.produced == 130u
          && device.sent == 100u && device.dropped == 30u && device.dma_overruns == 30u && reads == 0u);
    init_case(0u, 1u); frozen_w = 80u; frozen_loss = 90u;
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 80u, NULL, 0u);
    check("stale frozen cursor refuses instead of trusting an old buffer", freeze_calls == 1u
          && device.produced == 100u && device.sent == 100u && device.dropped == 0u
          && device.dma_overruns == 0u && reads == 0u
          && find_response(ENF_CMD_STOP,80u,ENF_ST_BUSY,0u,0u,0u));
}
static void backpressure(void)
{
    init_case(1u, 3u); fail_next = 1u;
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 81u, NULL, 0u);
    check("flush TX refusal counts observed tail once", freeze_calls == 1u && device.produced == 123u
          && device.sent == 100u && device.dropped == 23u && device.pack_pos == 123u
          && find_response(ENF_CMD_STOP,81u,ENF_ST_OK,123u,100u,23u));
}
static void multi_packet(void)
{
    uint32_t max_count = ((ENF_MTU_PAYLOAD - 20u) / 2u - 7u) / 2u;
    init_case(1u, 3u); frozen_w = 1300u;
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 91u, NULL, 0u);
    check("multi-datagram frozen tail preserves every channel sample", freeze_calls == 1u
          && tail_is_exact(1u, 3u, 12u, 100u, 1300u) && device.sent == 1300u && device.dropped == 0u
          && find_response(ENF_CMD_STOP,91u,ENF_ST_OK,1300u,1300u,0u));
    init_case(1u, 3u); frozen_w = 600u; fail_next = 1u;
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 92u, NULL, 0u);
    check("one failed frozen datagram drops only its own grid and sends the suffix", freeze_calls == 1u
          && max_count < 500u && device.produced == 600u && device.pack_pos == 600u
          && device.dropped == max_count && device.sent == 600u - max_count
          && tail_is_exact(1u, 3u, 12u, 100u + max_count, 600u)
          && find_response(ENF_CMD_STOP,92u,ENF_ST_OK,600u,600u-max_count,max_count));
}
static void failure_refusal(void)
{
    uint8_t en = 1u;
    init_case(1u, 3u); freeze_failure = 1u; device.eos_pending = 1u; /* stale: never relabel it */
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 82u, NULL, 0u);
    check("freeze failure refuses STOP without sample reads or success EOS", freeze_calls == 1u
          && !device.streaming && !device.packed_raw && reads == 0u && device.sent == 100u
          && packets_count == 1u && find_response(ENF_CMD_STOP,82u,ENF_ST_BUSY,0u,0u,0u));
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 83u, NULL, 0u);
    check("unresolved freeze failure remains sticky on another STOP", freeze_calls == 1u
          && find_response(ENF_CMD_STOP,83u,ENF_ST_BUSY,0u,0u,0u));
    ENF_CtlDispatch(&device, ENF_CMD_START, 84u, NULL, 0u);
    check("unresolved freeze failure blocks a fresh START", engine_starts == 0u
          && find_response(ENF_CMD_START,84u,ENF_ST_BUSY,0u,0u,0u));
    ENF_CtlDispatch(&device, ENF_CMD_LOGIC_MAXPERF, 85u, &en, 1u);
    check("unresolved freeze failure blocks MAXPERF", device.logic.maxperf == 0u
          && find_response(ENF_CMD_LOGIC_MAXPERF,85u,ENF_ST_BUSY,0u,0u,0u));
    {
        const uint8_t set_inline[] = { ENF_TAG_LOGIC_MAXPERF, 1u, 1u };
        unsigned last;
        ENF_CtlDispatch(&device, ENF_CMD_SET_LOGIC, 96u, set_inline, sizeof(set_inline));
        check("freeze failure blocks inline SET_LOGIC MAXPERF", device.logic.maxperf == 0u
              && find_response(ENF_CMD_SET_LOGIC,96u,ENF_ST_BUSY,0u,0u,0u));
        device.logic.maxperf = 1u; /* a previously selected maxperf is no longer safe */
        ENF_CtlDispatch(&device, ENF_CMD_LOGIC_ARM, 97u, NULL, 0u); last = packets_count - 1u;
        check("freeze failure blocks stale MAXPERF finite LA arm", response(last,ENF_CMD_LOGIC_ARM,97u,ENF_ST_BUSY,2u)
              && logic_start_calls == 0u);
        ENF_CtlDispatch(&device, ENF_CMD_LOGIC_STREAM_ARM, 98u, NULL, 0u); last = packets_count - 1u;
        check("freeze failure blocks stale MAXPERF live LA arm", response(last,ENF_CMD_LOGIC_STREAM_ARM,98u,ENF_ST_BUSY,2u)
              && logic_stream_start_calls == 0u);
        device.logic.maxperf = 0u;
        ENF_CtlDispatch(&device, ENF_CMD_LOGIC_ARM, 99u, NULL, 0u); last = packets_count - 1u;
        check("ordinary finite LA can still arm after fault", device.logic_armed && logic_start_calls == 1u
              && packets[last][12] == ENF_CH_CTL_RESPONSE && packets[last][17] == ENF_ST_OK);
        device.logic_armed = 0u;
        ENF_CtlDispatch(&device, ENF_CMD_LOGIC_STREAM_ARM, 100u, NULL, 0u); last = packets_count - 1u;
        check("ordinary live LA can still arm after fault", device.logic_armed && logic_stream_start_calls == 1u
              && packets[last][12] == ENF_CH_CTL_RESPONSE && packets[last][17] == ENF_ST_OK);
    }
    init_case(0u, 1u); freeze_failure = 1u;
    ENF_CtlDispatch(&device, ENF_CMD_LOGIC_MAXPERF, 87u, &en, 1u);
    check("MAXPERF refuses if the live stream cannot freeze", freeze_calls == 1u
          && device.logic.maxperf == 0u && reads == 0u
          && find_response(ENF_CMD_LOGIC_MAXPERF,87u,ENF_ST_BUSY,0u,0u,0u));
}
static void retries(void)
{
    unsigned before;
    init_case(1u, 3u);
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 93u, NULL, 0u); before = packets_count;
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 93u, NULL, 0u);
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 94u, NULL, 0u);
    check("STOP retry and later idle STOP do not freeze or emit EOS twice", freeze_calls == 1u
          && packets_count == before + 2u && packets[before][12] == ENF_CH_CTL_RESPONSE
          && packets[before+1u][12] == ENF_CH_CTL_RESPONSE && !device.eos_pending);
    {
        uint8_t en = 1u;
        init_case(1u, 3u);
        ENF_CtlDispatch(&device, ENF_CMD_LOGIC_MAXPERF, 95u, &en, 1u); before = packets_count;
        ENF_CtlDispatch(&device, ENF_CMD_LOGIC_MAXPERF, 95u, &en, 1u);
        check("MAXPERF retry does not freeze or emit EOS twice", freeze_calls == 1u
              && packets_count == before + 1u && packets[before][12] == ENF_CH_CTL_RESPONSE && !device.eos_pending);
    }
}
static void legacy(void)
{
    init_case(0u, 1u); device.port = &legacy_port;
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 86u, NULL, 0u);
    check("legacy port keeps old stop ordering and known unobserved tail", engine_stops == 1u
          && freeze_calls == 0u && device.produced == 100u && device.sent == 100u
          && find_response(ENF_CMD_STOP,86u,ENF_ST_OK,100u,100u,0u));
    {
        uint8_t en = 1u;
        init_case(0u, 1u); device.port = &legacy_port;
        ENF_CtlDispatch(&device, ENF_CMD_LOGIC_MAXPERF, 89u, &en, 1u);
        check("legacy MAXPERF emits EOS after its response", engine_stops == 1u && packets_count == 2u
              && packets[0][12] == ENF_CH_CTL_RESPONSE && packets[0][17] == ENF_ST_OK
              && packets[1][5] == 9u && packets[1][12] == ENF_CH_END_OF_SESSION && !device.eos_pending);
    }
}
#ifndef ENF_STOP_PROBE_MAIN
#define ENF_STOP_PROBE_MAIN main
#endif
int ENF_STOP_PROBE_MAIN(void)
{
    static const uint8_t widths[] = {8u, 10u, 12u, 14u, 16u};
    unsigned wi, mask;
    for (wi = 0u; wi < sizeof(widths); wi++) for (mask = 1u; mask <= 7u; mask += 6u) {
        raw_case(0u, (uint8_t)mask, widths[wi], 100u, 0u);
        if (widths[wi] != 8u && widths[wi] != 16u)
            raw_case(1u, (uint8_t)mask, widths[wi], 100u, 0u);
    }
    raw_case(1u, 7u, 12u, 0xFFFFFFF4ull, 0u);
    raw_case(1u, 7u, 12u, 0x100000064ull, 0u);
    raw_case(1u, 3u, 12u, 100u, 1u);
    held_tail(); loss_and_k(); incomplete_window(); aggregate_modes(); clamped_and_stale(); backpressure(); multi_packet(); failure_refusal(); retries(); legacy();
    printf("STOP OBSERVED DRAIN: %u passed / %u failed; synthetic only\n", assertions-errors, errors);
    return errors ? 1 : 0;
}
