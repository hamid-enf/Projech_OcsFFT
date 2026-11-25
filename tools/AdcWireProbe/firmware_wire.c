/* Actual portable firmware sender, mocked engine/TX, independent bit reader.
 * NOT ARM, Cube, live UDP or board acquisition. All probe state is static. */
#include "enf_internal.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define DG_MAX 128u
#define SAMPLE_MAX 5000u
static ENF_Device device;
static uint8_t packets[DG_MAX][ENF_MTU_PAYLOAD];
static uint16_t lengths[DG_MAX];
static unsigned packets_count, errors, assertions, reads, fail_next;
static int unaligned_ch = -1;
static uint32_t unaligned_index;
static uint8_t failed_packet[ENF_MTU_PAYLOAD];
static uint16_t failed_length;
static unsigned force_helper_fail;
static unsigned engine_starts, engine_stops, reject_engine_start;
static uint32_t seed = 12u;

/* The reference compiler uses --wrap for this test-only fault injection.
 * Production code never knows about the wrapper. */
int __real_ENF_RawAdcPack(unsigned bits, const int16_t *samples, size_t count,
                          uint8_t *out, size_t capacity, size_t *written);
int __wrap_ENF_RawAdcPack(unsigned bits, const int16_t *samples, size_t count,
                          uint8_t *out, size_t capacity, size_t *written)
{
    if (force_helper_fail) { force_helper_fail--; return -1; }
    return __real_ENF_RawAdcPack(bits, samples, count, out, capacity, written);
}

/* Linked because the portable control file describes this board. The wire
 * probe itself needs no PWM capabilities. An opt-in fixture uses two
 * distinct pattern-capable fake timers to exercise output interlocks. */
#ifdef ENF_INTERLOCK_PATTERN_BOARD
const ENF_PwmBoardEntry ENF_PWM_BOARD[ENF_PWM_OUTPUT_COUNT] = {
    {1,1,0,ENF_PWM_FLAG_PATTERN}, {2,1,0,ENF_PWM_FLAG_PATTERN}
};
#else
const ENF_PwmBoardEntry ENF_PWM_BOARD[ENF_PWM_OUTPUT_COUNT] = {{0,0,0,0}};
#endif

static void check(const char *name, int ok)
{
    assertions++;
    if (!ok) { errors++; fprintf(stderr, "FAIL %s\n", name); }
}
static int16_t sample_value(uint8_t ch, uint32_t n, uint8_t bits)
{
    uint32_t code = (n * 731u + (uint32_t)ch * 193u + seed * 17u) & ((1u << bits) - 1u);
    int16_t v = (int16_t)((int32_t)(code << (16u - bits)) - 32768);
    if ((int)ch == unaligned_ch && n == unaligned_index)
        v = (int16_t)((uint16_t)v | 1u);
    return v;
}
static int16_t engine_sample(uint8_t ch, uint32_t n, uint8_t bits)
{ reads++; return sample_value(ch, n, bits); }
static uint32_t engine_status(void *ctx, uint32_t read_pos, uint32_t *lost)
{ (void)ctx; (void)read_pos; *lost = 0; return 0; }
static uint64_t engine_status64(void *ctx, uint64_t read_pos, uint64_t *lost)
{ (void)ctx; (void)read_pos; *lost = 0; return 0; }
static int16_t engine_sample64(uint8_t ch, uint64_t n, uint8_t bits)
{ return engine_sample(ch, (uint32_t)n, bits); }
static uint64_t now_us(void *ctx) { (void)ctx; return 1000000ull; }
static int start_engine(void *ctx, uint32_t rate, uint8_t bits, uint16_t sample_time)
{ (void)ctx; (void)rate; (void)bits; (void)sample_time; engine_starts++; return reject_engine_start ? -1 : 0; }
static void stop_engine(void *ctx) { (void)ctx; engine_stops++; }
static int send_packet(void *ctx, const uint8_t *dgram, uint16_t len)
{
    (void)ctx;
    if (len > ENF_MTU_PAYLOAD) { errors++; return -1; }
    if (fail_next) {
        fail_next--;
        memcpy(failed_packet, dgram, len); failed_length = len;
        return -1;
    }
    if (packets_count >= DG_MAX) { errors++; return -1; }
    memcpy(packets[packets_count], dgram, len);
    lengths[packets_count++] = len;
    return 0;
}
static const ENF_Port port = {
    .stream_send = send_packet,
    .now_us = now_us,
    .engine_status = engine_status,
    .engine_sample = engine_sample,
    .engine_start = start_engine,
    .engine_stop = stop_engine
};
static void setup(uint8_t bits, uint8_t mask)
{
    ENF_Init(&device, &port, "packed-probe");
    packets_count = reads = fail_next = force_helper_fail = 0;
    engine_starts = engine_stops = reject_engine_start = 0;
    failed_length = 0;
    unaligned_ch = -1; unaligned_index = 0;
    device.cfg.resolution = bits;
    device.cfg.channels = mask;
    device.cfg.transfer = ENF_TM_RAW;
    device.cfg.k = 1;
    device.cfg.rate = 1000000u;
    device.sid = 9;
    device.t0_us = 2000000ull;
    device.packed_raw = 1;
}
static uint16_t read16(const uint8_t *p) { return (uint16_t)(p[0] | ((uint16_t)p[1] << 8)); }
static uint32_t read32(const uint8_t *p)
{ return (uint32_t)p[0] | ((uint32_t)p[1] << 8) | ((uint32_t)p[2] << 16) | ((uint32_t)p[3] << 24); }
static uint64_t read64(const uint8_t *p) { return read32(p) | ((uint64_t)read32(p + 4) << 32); }
static unsigned popcount(unsigned x) { unsigned n=0; while (x) { n += x & 1u; x >>= 1; } return n; }

/* Strict independent bit reader; never calls product codec. */
static int verify_packets(uint8_t bits, uint8_t mask, uint32_t count, int expected_force_escape)
{
    uint32_t cursor = 0;
    unsigned pi;
    for (pi = 0; pi < packets_count; pi++) {
        const uint8_t *p = packets[pi];
        uint32_t off = 20u, chunk_count = 0u, wire_bits = 0u;
        uint8_t seen = 0;
        if (lengths[pi] < 27u || lengths[pi] > ENF_MTU_PAYLOAD || memcmp(p, "ENFS", 4) != 0
            || p[4] != 1u || p[5] != 9u || (read16(p+6) & 15u) != (1u | (7u<<1))
            || read32(p+8) != pi || read64(p+12) != 2000000ull + cursor) return 0;
        while (off < lengths[pi]) {
            uint32_t ch, len, cnt, b, i;
            if (off + 7u > lengths[pi]) return 0;
            ch = p[off]; len = read16(p+off+1u);
            if (ch > 2u || !(mask & (1u<<ch)) || (seen & (1u<<ch))
                || off + 3u + len > lengths[pi] || len < 4u || p[off+3u] != 1u) return 0;
            b = p[off+4u]; cnt = read16(p+off+5u);
            if ((b != bits && b != 16u) || cnt == 0 || len != 4u + (cnt*b + 7u)/8u
                || (chunk_count != 0u && cnt != chunk_count) || (wire_bits != 0u && b != wire_bits)) return 0;
            if ((cnt*b)%8u != 0u && (p[off + 3u + len - 1u] >> ((cnt*b)%8u)) != 0u) return 0;
            chunk_count = cnt; wire_bits = b; seen = (uint8_t)(seen | (1u<<ch));
            for (i = 0; i < cnt; i++) {
                uint32_t bit, value = 0;
                for (bit = 0; bit < b; bit++) {
                    uint32_t at = i*b + bit;
                    if (p[off+7u+(at/8u)] & (1u << (at%8u))) value |= 1u<<bit;
                }
                if ((int16_t)((int32_t)(value << (16u-b)) - 32768)
                    != sample_value((uint8_t)ch, cursor+i, bits)) return 0;
            }
            off += 3u + len;
        }
        if (off != lengths[pi] || seen != mask || chunk_count > count-cursor) return 0;
        if (unaligned_ch >= 0 && (mask & (1u << (unsigned)unaligned_ch))
            && unaligned_index >= cursor && unaligned_index < cursor + chunk_count) {
            if (wire_bits != 16u) return 0;
        } else if (!expected_force_escape && wire_bits != bits) return 0;
        cursor += chunk_count;
    }
    return cursor == count;
}
static void matrix(void)
{
    static const unsigned counts[] = {0,1,2,3,4,5,7,8,9,15,16,17,31,100,238,239,721,722,723,1000,3200};
    static const unsigned widths[] = {10,12,14};
    unsigned wi, mask, ci;
    for (wi = 0; wi < sizeof(widths)/sizeof(widths[0]); wi++)
    for (mask = 1; mask < 8; mask++)
    for (ci = 0; ci < sizeof(counts)/sizeof(counts[0]); ci++) {
        uint32_t n = counts[ci];
        setup((uint8_t)widths[wi], (uint8_t)mask);
        if (n > 2 && (ci % 2u) == 1u) {
            unaligned_index = n/2u;
            unaligned_ch = (mask & 2u) ? 1 : (mask & 1u) ? 0 : 2;
        }
        ENF_StreamDataBatch(&device, 0, n, 1);
        check("matrix exact data/MTU/grid/one read", verify_packets((uint8_t)widths[wi],(uint8_t)mask,n,0)
            && device.sent == n && device.dropped == 0 && device.pack_pos == n
            && reads == n * popcount(mask) && device.ses_dseq == packets_count);
    }
}
static void behavior(void)
{
    setup(10, 3);
    ENF_StreamDataBatch(&device, 0, 100, 0);
    check("short tail held until flush", packets_count == 0 && device.pack_pos == 0 && device.sent == 0 && reads == 0);
    ENF_StreamDataBatch(&device, 0, 100, 1);
    check("short tail flushed exactly", verify_packets(10,3,100,0) && device.pack_pos == 100 && reads == 200);

    setup(12, 7); fail_next = 1;
    ENF_StreamDataBatch(&device, 0, 238, 0);
    check("live backpressure retains grid and sequence", packets_count == 0 && failed_length > 0
        && device.pack_pos == 0 && device.sent == 0 && device.dropped == 0 && device.ses_dseq == 0);
    ENF_StreamDataBatch(&device, 0, 238, 0);
    check("live retry is byte-exact for stable snapshot", packets_count == 1 && lengths[0] == failed_length
        && memcmp(packets[0], failed_packet, failed_length) == 0 && verify_packets(12,7,238,0));

    setup(14, 3); fail_next = 1;
    ENF_StreamDataBatch(&device, 0, 11, 1);
    check("flush failure counted once on the shared grid", device.sent == 0 && device.dropped == 11
        && device.pack_pos == 11 && device.ses_dseq == 1 && packets_count == 1
        && packets[0][12] == ENF_CH_EVENT && packets[0][15] == ENF_EV_OVERFLOW);

    setup(10, 7); force_helper_fail = 1;
    ENF_StreamDataBatch(&device, 0, 19, 1);
    check("unexpected helper failure falls back without re-reading or losing bits", packets_count == 1
        && packets[0][24] == 16 && reads == 57 && verify_packets(10,7,19,1));

    setup(10, 1); device.packed_raw = 0;
    ENF_StreamDataBatch(&device, 0, 3, 1);
    check("legacy remains signed I16 when not opted in", packets_count == 1
        && ((read16(packets[0]+6) >> 1) & 7u) == ENF_FMT_I16
        && (int16_t)read16(packets[0]+23) == sample_value(0,0,10));
}
static int response(unsigned index, uint8_t cmd, uint8_t seq, uint8_t status, unsigned body_len)
{
    return index < packets_count && lengths[index] >= 18u + body_len
        && packets[index][5] == 0 && packets[index][12] == ENF_CH_CTL_RESPONSE
        && read16(packets[index]+13) == 3u + body_len
        && packets[index][15] == (uint8_t)(cmd | 0x80u)
        && packets[index][16] == seq && packets[index][17] == status;
}
static int advertised(unsigned index)
{
    unsigned o = 18u;
    if (!response(index, ENF_CMD_GET_INFO, 1, ENF_ST_OK, lengths[index]-18u)) return 0;
    while (o + 2u <= lengths[index]) {
        unsigned tag = packets[index][o], len = packets[index][o+1u];
        o += 2u;
        if (o + len > lengths[index]) return 0;
        if (tag == 0x60u) return len == 2u && packets[index][o] == 1u && packets[index][o+1u] == 7u;
        o += len;
    }
    return 0;
}
static void handshake(void)
{
    static const uint8_t pack10[] = {'P','K',1,10};
    static const uint8_t pack12[] = {'P','K',1,12};
    static const uint8_t pack8[] = {'P','K',1,8};
    static const uint8_t invalid[] = {'P','K',2,10};
    static const ENF_Port old_port = { .stream_send = send_packet, .now_us = now_us };
    static const ENF_Port unpaired_port = { .stream_send = send_packet, .now_us = now_us,
        .engine_start = start_engine, .engine_status = engine_status, .engine_sample64 = engine_sample64 };
    static const ENF_Port wide_port = { .stream_send = send_packet, .now_us = now_us,
        .engine_start = start_engine, .engine_status64 = engine_status64, .engine_sample64 = engine_sample64 };
    static const ENF_Port status_only_port = { .stream_send = send_packet, .now_us = now_us,
        .engine_start = start_engine, .engine_status64 = engine_status64 };
    static const ENF_Port hybrid_port = { .stream_send = send_packet, .now_us = now_us,
        .engine_start = start_engine, .engine_status64 = engine_status64, .engine_sample = engine_sample };
    setup(10,3); device.packed_raw = 0; device.has_config = 1;
    ENF_CtlDispatch(&device, ENF_CMD_GET_INFO, 1, NULL, 0);
    check("GET_INFO advertises version and supported widths", packets_count == 1 && advertised(0));
    packets_count=0;
    ENF_CtlDispatch(&device, ENF_CMD_START, 2, NULL, 0);
    check("legacy START has only SID and never enables packing", response(0, ENF_CMD_START,2,ENF_ST_OK,1)
        && device.streaming && !device.packed_raw && engine_starts == 1);
    packets_count=0;
    ENF_CtlDispatch(&device,ENF_CMD_STOP,3,NULL,0);
    check("legacy STOP clears session permission", !device.streaming && !device.packed_raw && engine_stops == 1);

    packets_count=0;
    ENF_CtlDispatch(&device,ENF_CMD_START,4,pack10,sizeof(pack10));
    check("packed START verifies explicit request and echoes selection", response(0,ENF_CMD_START,4,ENF_ST_OK,5)
        && device.streaming && device.packed_raw && packets[0][19]=='P' && packets[0][20]=='K'
        && packets[0][21]==1 && packets[0][22]==10 && engine_starts == 2);
    packets_count=0;
    ENF_CtlDispatch(&device,ENF_CMD_START,4,pack10,sizeof(pack10));
    check("packed START retry uses cached echo without rearming", response(0,ENF_CMD_START,4,ENF_ST_OK,5)
        && engine_starts==2 && device.packed_raw);
    packets_count=0; reads=0; device.produced=5; device.pack_pos=0;
    ENF_CtlDispatch(&device,ENF_CMD_STOP,5,NULL,0);
    check("STOP flushes packed tail before disabling the session", packets_count == 3
        && ((read16(packets[0]+6)>>1)&7u)==7u && read16(packets[0]+25)==5u
        && response(1,ENF_CMD_STOP,5,ENF_ST_OK,12) && !device.streaming && !device.packed_raw
        && device.sent==5 && device.dropped==0 && reads==10 && engine_stops==2);
    packets_count=0;
    ENF_CtlDispatch(&device,ENF_CMD_START,6,NULL,0);
    check("old host START after packed STOP is legacy without reconfiguration",
        response(0,ENF_CMD_START,6,ENF_ST_OK,1) && device.streaming && !device.packed_raw);
    packets_count=0; ENF_CtlDispatch(&device,ENF_CMD_STOP,7,NULL,0);

    packets_count=0; ENF_CtlDispatch(&device,ENF_CMD_START,8,invalid,sizeof(invalid));
    check("unknown START version refuses before engine", response(0,ENF_CMD_START,8,ENF_ST_PARAM,0)
        && !device.streaming && !device.packed_raw && engine_starts==3);
    packets_count=0; ENF_CtlDispatch(&device,ENF_CMD_START,9,pack12,sizeof(pack12));
    check("START width must match echoed config", response(0,ENF_CMD_START,9,ENF_ST_PARAM,0)
        && !device.streaming && engine_starts==3);
    packets_count=0; ENF_CtlDispatch(&device,ENF_CMD_START,10,pack8,sizeof(pack8));
    check("RAW8 cannot opt into incompatible packed form", response(0,ENF_CMD_START,10,ENF_ST_PARAM,0)
        && !device.streaming && engine_starts==3);
    device.cfg.transfer = ENF_TM_AVG;
    packets_count=0; ENF_CtlDispatch(&device,ENF_CMD_START,11,pack10,sizeof(pack10));
    check("aggregate modes cannot opt into RAW packing", response(0,ENF_CMD_START,11,ENF_ST_PARAM,0)
        && !device.streaming && engine_starts==3);
    device.cfg.transfer = ENF_TM_RAW; reject_engine_start=1;
    packets_count=0; ENF_CtlDispatch(&device,ENF_CMD_START,12,pack10,sizeof(pack10));
    check("engine refusal never arms packed session", response(0,ENF_CMD_START,12,ENF_ST_PARAM,0)
        && !device.streaming && !device.packed_raw);

    ENF_Init(&device,&old_port,"old-port"); packets_count=0;
    ENF_CtlDispatch(&device,ENF_CMD_GET_INFO,1,NULL,0);
    check("port without ADC engine does not advertise packing", packets_count==1 && !advertised(0));
    device.has_config=1; device.cfg.resolution=10; device.cfg.transfer=ENF_TM_RAW;
    packets_count=0; ENF_CtlDispatch(&device,ENF_CMD_START,2,pack10,sizeof(pack10));
    check("unsupported engine refuses opt-in", response(0,ENF_CMD_START,2,ENF_ST_UNSUPPORTED,0)
        && !device.streaming && !device.packed_raw);

    ENF_Init(&device,&unpaired_port,"unpaired"); packets_count=0;
    ENF_CtlDispatch(&device,ENF_CMD_GET_INFO,1,NULL,0);
    check("status32 plus sample64 without status64 is not advertised", packets_count==1 && !advertised(0));
    device.has_config=1; device.cfg.resolution=10; device.cfg.transfer=ENF_TM_RAW;
    packets_count=0; ENF_CtlDispatch(&device,ENF_CMD_START,2,pack10,sizeof(pack10));
    check("unpaired sample64 refuses packed START", response(0,ENF_CMD_START,2,ENF_ST_UNSUPPORTED,0)
        && !device.streaming && !device.packed_raw);
    packets_count=0; ENF_CtlDispatch(&device,ENF_CMD_START,3,NULL,0);
    check("unpaired sample64 refuses legacy START rather than emitting P0", response(0,ENF_CMD_START,3,ENF_ST_UNSUPPORTED,0)
        && !device.streaming);

    ENF_Init(&device,&status_only_port,"status-only"); packets_count=0;
    device.has_config=1; device.cfg.resolution=10; device.cfg.transfer=ENF_TM_RAW;
    ENF_CtlDispatch(&device,ENF_CMD_START,2,NULL,0);
    check("status64 without any sample hook refuses legacy START", response(0,ENF_CMD_START,2,ENF_ST_UNSUPPORTED,0)
        && !device.streaming);

    reject_engine_start=0;
    ENF_Init(&device,&wide_port,"wide"); packets_count=0;
    ENF_CtlDispatch(&device,ENF_CMD_GET_INFO,1,NULL,0);
    check("paired status64 and sample64 advertise packing", packets_count==1 && advertised(0));
    device.has_config=1; device.cfg.resolution=10; device.cfg.transfer=ENF_TM_RAW;
    packets_count=0; ENF_CtlDispatch(&device,ENF_CMD_START,2,pack10,sizeof(pack10));
    check("paired wide callbacks allow packed START", response(0,ENF_CMD_START,2,ENF_ST_OK,5)
        && device.streaming && device.packed_raw);

    ENF_Init(&device,&hybrid_port,"hybrid"); packets_count=0;
    ENF_CtlDispatch(&device,ENF_CMD_GET_INFO,1,NULL,0);
    check("wide status with legacy sample still advertises packing", packets_count==1 && advertised(0));
}
/* Independently decode one negotiated 10-bit, two-channel STOP tail.
 * This is intentionally not the product packer or the 36-frame oracle. */
static int negotiated_tail(unsigned index, uint8_t sid)
{
    unsigned off = 20u, ch, i, b;
    const uint8_t *p;
    if (index >= packets_count) return 0;
    p = packets[index];
    if (lengths[index] != 20u + 2u * (7u + 7u) || p[5] != sid
        || ((read16(p + 6u) >> 1) & 7u) != ENF_FMT_PACKED_RAW
        || read32(p + 8u) != 0u || read64(p + 12u) != 1000000ull) return 0;
    for (ch = 0; ch < 2u; ch++) {
        if (p[off] != ch || read16(p + off + 1u) != 11u
            || p[off + 3u] != 1u || p[off + 4u] != 10u
            || read16(p + off + 5u) != 5u || (p[off + 13u] & 0xfcu)) return 0;
        for (i = 0; i < 5u; i++) {
            unsigned v = 0u;
            for (b = 0; b < 10u; b++) {
                unsigned bit = i * 10u + b;
                if (p[off + 7u + bit / 8u] & (1u << (bit % 8u))) v |= 1u << b;
            }
            if ((int16_t)((int32_t)(v << 6u) - 32768) != sample_value((uint8_t)ch, i, 10u)) return 0;
        }
        off += 14u;
    }
    return off == lengths[index];
}

static void packed_stop_controls(void)
{
    static const uint8_t request[] = {'P','K',1u,10u};
    static const uint8_t on[] = {1u};
    static const uint8_t off[] = {0u};
    static const uint8_t inline_on[] = {ENF_TAG_LOGIC_MAXPERF,1u,1u};
    unsigned mode;

    setup(10u, 3u); device.has_config = 1u; device.packed_raw = 0u;
    ENF_CtlDispatch(&device, ENF_CMD_START, 60u, request, sizeof(request));
    packets_count = 0u; device.produced = 5u; device.pack_pos = 0u;
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 61u, NULL, 0u);
    check("negotiated STOP delivers every packed sample before ACK and EOS", packets_count == 3u
        && negotiated_tail(0u, 10u) && response(1u, ENF_CMD_STOP, 61u, ENF_ST_OK, 12u)
        && packets[2][5] == 10u && packets[2][12] == ENF_CH_END_OF_SESSION
        && !device.streaming && !device.packed_raw && device.sent == 5u && device.dropped == 0u);
    /* Fault-injected inconsistent state: the normal active STOP above already
     * clears the flag. A new sequence forces the idempotent command path. */
    device.packed_raw = 1u; packets_count = 0u;
    ENF_CtlDispatch(&device, ENF_CMD_STOP, 62u, NULL, 0u);
    check("idempotent STOP clears an artificially stale packed flag", packets_count == 1u
        && response(0u, ENF_CMD_STOP, 62u, ENF_ST_OK, 12u)
        && !device.streaming && !device.packed_raw && engine_stops == 1u);

    for (mode = 0u; mode < 2u; mode++) {
        uint8_t cmd = mode ? ENF_CMD_SET_LOGIC : ENF_CMD_LOGIC_MAXPERF;
        const uint8_t *payload = mode ? inline_on : on;
        uint16_t payload_len = mode ? (uint16_t)sizeof(inline_on) : (uint16_t)sizeof(on);
        const char *tail_name = mode ? "inline MAXPERF preserves negotiated packed tail"
                                     : "explicit MAXPERF preserves negotiated packed tail";
        const char *flag_name = mode ? "inline MAXPERF clears packed session permission"
                                     : "explicit MAXPERF clears packed session permission";
        setup(10u, 3u); device.has_config = 1u; device.packed_raw = 0u;
        ENF_CtlDispatch(&device, ENF_CMD_START, 70u, request, sizeof(request));
        packets_count = 0u; device.produced = 5u; device.pack_pos = 0u;
        ENF_CtlDispatch(&device, cmd, 71u, payload, payload_len);
        check(tail_name, packets_count == 3u && negotiated_tail(0u, 10u) && lengths[1] >= 18u
            && response(1u, cmd, 71u, ENF_ST_OK, lengths[1] - 18u)
            && packets[2][5] == 10u && packets[2][12] == ENF_CH_END_OF_SESSION
            && device.sent == 5u && device.dropped == 0u && engine_stops == 1u);
        check(flag_name, !device.streaming && !device.packed_raw && device.logic.maxperf == 1u);
        ENF_CtlDispatch(&device, cmd, 71u, payload, payload_len);
        check(mode ? "inline MAXPERF retry does not repeat packed tail or EOS"
                   : "explicit MAXPERF retry does not repeat packed tail or EOS",
              packets_count == 4u && lengths[3] >= 18u && response(3u, cmd, 71u, ENF_ST_OK, lengths[3] - 18u)
              && device.sent == 5u && engine_stops == 1u && !device.eos_pending);
        packets_count = 0u; ENF_CtlDispatch(&device, ENF_CMD_LOGIC_MAXPERF, 72u, off, sizeof(off));
        packets_count = 0u; ENF_CtlDispatch(&device, ENF_CMD_START, 73u, NULL, 0u);
        check(mode ? "legacy START after inline MAXPERF stays legacy"
                   : "legacy START after explicit MAXPERF stays legacy",
              response(0u, ENF_CMD_START, 73u, ENF_ST_OK, 1u)
              && device.streaming && !device.packed_raw && engine_starts == 2u);
    }
}
static void wr16_file(FILE *f, unsigned x)
{ fputc((int)(x & 255u),f); fputc((int)((x >> 8) & 255u),f); }
static void wr32_file(FILE *f, uint32_t x)
{ wr16_file(f,(unsigned)(x&65535u)); wr16_file(f,(unsigned)(x>>16)); }
static int write_fixture(const char *path)
{
    static const unsigned widths[] = {10,12,14};
    static const unsigned masks[] = {1,3,7};
    static const uint32_t counts[] = {1,31,723,2300};
    FILE *f = fopen(path,"wb"); unsigned wi, mi, ni, i;
    if (!f) return 0;
    fwrite("EWF1",1,4,f); wr32_file(f,36u);
    for (wi=0; wi<3; wi++) for (mi=0; mi<3; mi++) for (ni=0; ni<4; ni++) {
        setup((uint8_t)widths[wi],(uint8_t)masks[mi]);
        if (counts[ni] > 31u) { unaligned_ch = 0; unaligned_index = counts[ni]/2u; }
        ENF_StreamDataBatch(&device,0,counts[ni],1);
        if (!verify_packets((uint8_t)widths[wi],(uint8_t)masks[mi],counts[ni],0)) { fclose(f); return 0; }
        fputc((int)widths[wi],f); fputc((int)masks[mi],f);
        fputc(unaligned_ch < 0 ? 255 : unaligned_ch,f); wr32_file(f,unaligned_index);
        wr32_file(f,counts[ni]); wr16_file(f,packets_count);
        for (i=0; i<packets_count; i++) { wr16_file(f,lengths[i]); fwrite(packets[i],1,lengths[i],f); }
    }
    return fclose(f) == 0;
}
int main(int argc, char **argv)
{
    matrix(); behavior(); handshake(); packed_stop_controls();
    if (argc == 2) check("write firmware-produced fixture", write_fixture(argv[1]));
    printf("Packed firmware sender host: %u passed, %u failed (synthetic)\n",assertions-errors,errors);
    return errors ? 1 : 0;
}
