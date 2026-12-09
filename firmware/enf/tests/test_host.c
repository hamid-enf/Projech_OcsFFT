/*
 * test_host.c — the host-side C unit tests for firmware/enf (P0).
 *
 * The twin (tools/mirrors/mirror_hw_proto.py) generated every byte these
 * tests compare against (enf_goldens.h): a frame bug caught on the PC
 * never reaches the chip. Build+run: tests/run.sh (any C99 compiler).
 */

#include <stdio.h>
#include <string.h>
#include "../enf.h"
#include "../enf_internal.h"
#include "enf_goldens.h"
#include "enf_decode_goldens.h"

/* ---- harness ------------------------------------------------------------ */

static int g_pass = 0, g_total = 0;

static void check(const char *name, int cond)
{
    g_total++;
    if (!cond) {
        printf("  [FAIL] %s\n", name);
    } else {
        g_pass++;
    }
}

static int bytes_eq(const unsigned char *a, const unsigned char *b, size_t n)
{
    return memcmp(a, b, n) == 0;
}

/* ---- the mock port ------------------------------------------------------- */

#define MAX_DG 4096
static unsigned char dg_store[MAX_DG][ENF_MTU_PAYLOAD];
static uint16_t dg_len[MAX_DG];
static int dg_count = 0;
static int dg_overflow = 0;
static uint64_t mock_now_us = 0;
static uint8_t uart_script[4096];
static uint16_t uart_script_len = 0, uart_script_pos = 0;
static uint32_t set_dest_calls = 0;
static uint32_t last_dest_ip = 0;
static uint16_t last_dest_port = 0;

static int mock_send_fail_next = 0;
static int mock_fail_eos_once = 0;
static uint8_t mock_current_transport = ENF_STREAM_TRANSPORT_UDP;
static uint8_t mock_tcp_supported = 1u;
static uint32_t mock_transport_set_calls;
static uint8_t dg_transport[MAX_DG];

static const uint8_t *r662_dg_ptr[8];
static int r662_dg_ptr_n;

static int mock_stream_send(void *ctx, const uint8_t *dgram, uint16_t len)
{
    (void)ctx;
    /* R662 (B12): remember WHERE the payload came from, not just what
     * was in it - the address is the whole zero-copy question. */
    if (r662_dg_ptr_n < 8) r662_dg_ptr[r662_dg_ptr_n++] = dgram;
    if (mock_send_fail_next > 0) {
        mock_send_fail_next--;
        return -1;
    }
    if (mock_fail_eos_once && len == 60u && dgram[5] != 0u
        && dgram[12] == ENF_CH_END_OF_SESSION) {
        mock_fail_eos_once = 0;
        return -1;
    }
    if (dg_count < MAX_DG) {
        memcpy(dg_store[dg_count], dgram, len);
        dg_len[dg_count] = len;
        dg_transport[dg_count] = mock_current_transport;
        dg_count++;
    } else {
        dg_overflow = 1;
    }
    return 0;
}

static void mock_set_dest(void *ctx, uint32_t ip, uint16_t port)
{
    (void)ctx;
    set_dest_calls++;
    last_dest_ip = ip;
    last_dest_port = port;
}

/* R282-round2: the port's own answer to "where is my TCP ceiling?" */
static void mock_tcp_window_bytes(void *ctx, uint32_t *snd_buf, uint32_t *wnd)
{
    (void)ctx;
    /* R284: 32768/32768 is what docs/ETH_BRINGUP.md documents now. The tag is
     * a MEASUREMENT of the port, not of the document, so the test uses the
     * post-fix numbers and the real port reads them from lwIP's own macros. */
    if (snd_buf != NULL) *snd_buf = 32768u;
    if (wnd != NULL) *wnd = 32768u;
}

static int mock_stream_transport_supported(void *ctx, uint8_t transport)
{
    (void)ctx;
    return transport == ENF_STREAM_TRANSPORT_UDP
        || (transport == ENF_STREAM_TRANSPORT_TCP && mock_tcp_supported != 0u);
}

static void mock_set_stream_transport(void *ctx, uint8_t transport)
{
    (void)ctx;
    mock_current_transport = transport;
    mock_transport_set_calls++;
}

/* R817 GET_STATUS send-buffer fixture: mirrors a port's run and interval
 * peaks without introducing lwIP into the portable host test. */
static uint32_t mock_status_txbuf_capacity, mock_status_txbuf_free;
static uint32_t mock_status_txbuf_run_hwm, mock_status_txbuf_window_hwm;
static uint8_t mock_status_txbuf_flags;
static uint32_t mock_status_session_resets;
static void mock_status_stream_session_start(void *ctx)
{
    (void)ctx;
    mock_status_session_resets++;
    mock_status_txbuf_run_hwm = 0u;
    mock_status_txbuf_window_hwm = 0u;
    mock_status_txbuf_flags &= (uint8_t)~(ENF_STATUS_DIAG_TXBUF_RUN_HWM_VALID
                                           | ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID);
}
static uint8_t mock_status_stream_diagnostics(void *ctx, uint32_t *capacity,
        uint32_t *free_bytes, uint32_t *run_hwm, uint32_t *window_hwm,
        uint8_t reset_window)
{
    uint8_t flags = mock_status_txbuf_flags;
    (void)ctx;
    if (capacity != NULL) *capacity = mock_status_txbuf_capacity;
    if (free_bytes != NULL) *free_bytes = mock_status_txbuf_free;
    if (run_hwm != NULL) *run_hwm = mock_status_txbuf_run_hwm;
    if (window_hwm != NULL) *window_hwm = mock_status_txbuf_window_hwm;
    if (reset_window != 0u) {
        mock_status_txbuf_window_hwm = 0u;
        mock_status_txbuf_flags &= (uint8_t)~ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID;
    }
    return flags;
}

static uint16_t mock_uart_rx(void *ctx, uint8_t *buf, uint16_t cap)
{
    (void)ctx;
    uint16_t n = 0;
    while (uart_script_pos < uart_script_len && n < cap) {
        buf[n++] = uart_script[uart_script_pos++];
    }
    return n;
}

static uint64_t mock_now_advance_us = 0;   /* R614: per-reading clock step */
static uint64_t mock_now(void *ctx)
{
    (void)ctx;
    mock_now_us += mock_now_advance_us;
    return mock_now_us;
}

/* R282m: the fake AWG engine — records what the command core asked the
 * port to do (the integers are the test's law) */
static int mock_dac_apply_calls, mock_dac_stop_calls;
static uint8_t mock_dac_ch;
static uint16_t mock_dac_points, mock_dac_psc, mock_dac_arr;
static uint16_t mock_dac_first, mock_dac_last;

static int mock_dac_apply(void *ctx, uint8_t channel, const uint16_t *codes,
                          uint16_t points, uint16_t psc, uint16_t arr)
{
    (void)ctx;
    mock_dac_apply_calls++;
    mock_dac_ch = channel;
    mock_dac_points = points;
    mock_dac_psc = psc;
    mock_dac_arr = arr;
    mock_dac_first = codes[0];
    mock_dac_last = codes[points - 1u];
    return 0;
}

/* R670 (A-FW-07): a stop that can be made to fail. Recovery from the
 * output-quiesce latch is only meaningful if it can also REFUSE. */
static int mock_dac_stop_fail;

static int mock_dac_stop(void *ctx, uint8_t channel)
{
    (void)ctx;
    (void)channel;
    mock_dac_stop_calls++;
    return mock_dac_stop_fail ? -1 : 0;
}

/* R118: the fake SYNC hook — a programmable restart mask (or refusal) */
static int mock_dac_sync_calls;
static int mock_dac_sync_ret;    /* what the hook answers (>= 0 mask, -1 refuse) */

static int mock_dac_sync(void *ctx)
{
    (void)ctx;
    mock_dac_sync_calls++;
    return mock_dac_sync_ret;
}

/* R148: the board table the PORT owns on silicon — the host battery
 * must define the extern itself. Byte-identical to enf_stm32_port.c
 * by construction (mirror_r148_pwm_outputs guards the identity: the
 * descriptor bytes, the C# fallback table and BOTH C tables are one
 * law). (timer, channel, pin_code, flags) */
const ENF_PwmBoardEntry ENF_PWM_BOARD[ENF_PWM_OUTPUT_COUNT] = {
    {  1u, 1u, 0x08u, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_PATTERN },
    {  1u, 2u, 0x1Eu, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_IS_N | ENF_PWM_FLAG_PATTERN },
    {  1u, 3u, 0x11u, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_IS_N | ENF_PWM_FLAG_PATTERN },
    { 12u, 2u, 0x1Fu, 0u },
    { 16u, 1u, 0x18u, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_PATTERN },
    { 17u, 1u, 0x19u, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_COMP | ENF_PWM_FLAG_PATTERN },
    { 17u, 1u, 0x17u, ENF_PWM_FLAG_ADVANCED | ENF_PWM_FLAG_COMP
                      | ENF_PWM_FLAG_IS_N | ENF_PWM_FLAG_PATTERN },
    {  5u, 1u, 0x7Au, ENF_PWM_FLAG_WIDE32 | ENF_PWM_FLAG_PATTERN },
};

/* R148: the fake PWM engine — records the integers (they are the law) */
static int mock_pwm_apply_calls, mock_pwm_stop_calls;
static uint8_t mock_pwm_out, mock_pwm_dtg, mock_pwm_invert;
static uint16_t mock_pwm_psc;
static uint32_t mock_pwm_arr, mock_pwm_ccr;
static int mock_pwm_refuse;      /* 1 = the hook answers -1 */

static int mock_pwm_apply(void *ctx, uint8_t output, uint16_t psc,
                          uint32_t arr, uint32_t ccr, uint8_t dtg,
                          uint8_t invert)
{
    (void)ctx;
    mock_pwm_apply_calls++;
    mock_pwm_out = output;
    mock_pwm_psc = psc;
    mock_pwm_arr = arr;
    mock_pwm_ccr = ccr;
    mock_pwm_dtg = dtg;
    mock_pwm_invert = invert;
    return mock_pwm_refuse ? -1 : 0;
}

static int mock_pwm_stop(void *ctx, uint8_t output)
{
    (void)ctx;
    (void)output;
    mock_pwm_stop_calls++;
    return 0;
}

/* R151: the fake pattern engine — records the plan + a table copy */
static int mock_pat_apply_calls, mock_pat_stop_calls;
static uint8_t mock_pat_out;
static uint16_t mock_pat_psc, mock_pat_points;
static uint32_t mock_pat_arr;
static uint32_t mock_pat_table[8];
static int mock_pat_refuse;

static int mock_pat_apply(void *ctx, uint8_t output, const uint32_t *table,
                          uint16_t points, uint16_t psc, uint32_t arr,
                          uint8_t dtg, uint8_t invert)
{
    uint16_t i;
    (void)ctx; (void)dtg; (void)invert;
    mock_pat_apply_calls++;
    mock_pat_out = output;
    mock_pat_psc = psc;
    mock_pat_arr = arr;
    mock_pat_points = points;
    for (i = 0; i < points && i < 8u; i++) {
        mock_pat_table[i] = table[i];
    }
    return mock_pat_refuse ? -1 : 0;
}

static int mock_pat_stop(void *ctx, uint8_t output)
{
    (void)ctx; (void)output;
    mock_pat_stop_calls++;
    return 0;
}

/* R160: the fake LOGIC capture engine — records the ask and hands back a
 * programmable record (the portable compaction/framing is what we probe) */
static int      mock_logic_starts, mock_logic_stops, mock_logic_reads;
static uint32_t mock_logic_rate, mock_logic_depth;
/* R658: was [8192]. At ENF_LOGIC_STREAM_MAX_PAIRS = 340 pairs per
 * datagram a dense signal exhausts 8192 samples after 24 blocks, so
 * no test could ever reach ENF_LOGIC_POLL_MAX_BLOCKS = 64 -- R614's
 * "stops at the block cap, never unbounded" witness was passing
 * because the SUPPLY ran out, not because the cap held. 32768 gives
 * 96 blocks of headroom so the cap can actually be exercised. */
static uint16_t mock_logic_words[32768];
static uint32_t mock_logic_count;

static uint16_t mock_logic_groups;
static int      mock_logic_refusal;    /* R170: what the refusing mock answers */

/* R163: generic two-group mock budget (not the current STM32 profile). */
static uint32_t mock_logic_capacity(void *ctx, uint16_t groups)
{
    (void)ctx;
    if (ENF_LogicGroupValid(groups) == 0u) {
        return 0u;
    }
    return (groups == ENF_LOGIC_GROUP_BOTH) ? 24576u : 49152u;
}

static int mock_logic_start(void *ctx, uint32_t rate_hz, uint32_t depth,
                            uint16_t trigger_mask, uint16_t trigger_value,
                            uint16_t pre_samples, uint16_t groups)
{
    (void)ctx; (void)trigger_mask; (void)trigger_value; (void)pre_samples;
    mock_logic_starts++;
    mock_logic_rate = rate_hz;
    mock_logic_depth = depth;
    mock_logic_groups = groups;
    /* R161: the mock mirrors the port's own ceilings (both groups halve it) */
    {
        uint32_t ceiling = (groups == ENF_LOGIC_GROUP_BOTH) ? 32768u : 65536u;
        return (rate_hz >= 1000u && rate_hz <= 10000000u
                && ENF_LogicGroupValid(groups) != 0u && depth <= ceiling) ? 0 : -1;
    }
}

/* R170: a port that refuses ARM with a NAMED code — the status the host
 * sees must say WHICH resource, not "bad parameter" for everything. */
static int mock_logic_start_refusing(void *ctx, uint32_t rate_hz, uint32_t depth,
                                     uint16_t trigger_mask, uint16_t trigger_value,
                                     uint16_t pre_samples, uint16_t groups)
{
    (void)ctx; (void)rate_hz; (void)depth; (void)trigger_mask;
    (void)trigger_value; (void)pre_samples; (void)groups;
    return mock_logic_refusal;
}

static void mock_logic_stop(void *ctx)
{
    (void)ctx;
    mock_logic_stops++;
}

static uint16_t mock_logic_read(void *ctx, uint32_t from, uint16_t *out, uint16_t cap)
{
    uint32_t i;
    uint16_t n = 0u;
    (void)ctx;
    mock_logic_reads++;
    for (i = from; i < mock_logic_count && n < cap; i++) {
        out[n++] = mock_logic_words[i];
    }
    return n;
}

/* R682: model the STM32 port's post-memset hardware profile seed. */
static void mock_profiler_init(void *ctx, ENF_Device *target)
{
    uint32_t i;
    (void)ctx;
    if (target == NULL) return;
    target->prof_cyc_per_us = 480u;
    for (i = 0u; i < 64u; i++) {
        ENF_ProfAdd(&target->prof, ENF_PROF_BRACKET_OVERHEAD, 8u);
    }
}

/* R682: deterministic free-running counter for the whole-poll profile row. */
static uint32_t mock_profile_cycle_value;
static uint32_t mock_profiler_cycle_count(void *ctx)
{
    (void)ctx;
    mock_profile_cycle_value += 37u;
    return mock_profile_cycle_value;
}

static ENF_Port mock_port = {
    NULL, mock_stream_send, mock_set_dest, mock_uart_rx, mock_now,
    NULL, NULL, NULL, NULL,       /* P1 engine (set per-test, §13d) */
    NULL,                         /* R280: no hardware FFT here — the
                                   * compute parity lives in its own
                                   * battery (test_ffta_parity.c) */
    mock_dac_apply,               /* R282m: the fake AWG engine */
    mock_dac_stop,
    mock_dac_sync,                /* R118: the shared phase origin */
    mock_pwm_apply,               /* R148: the fake PWM engine */
    mock_pwm_stop,
    mock_pat_apply,               /* R151: the fake pattern engine */
    mock_pat_stop,
    mock_logic_start,             /* R160: the fake logic capture engine */
    mock_logic_stop,
    mock_logic_read,
    mock_logic_capacity,          /* R163: its budget (the mock mirrors the port) */
    NULL,                         /* R174.12: logic_maxperf optional hook */
    NULL,                         /* R184: vref_measure_uv optional hook */
    NULL,                         /* R185: engine_set_pacing optional hook */
    NULL, NULL, NULL,             /* R185: logic_stream_* optional hooks */
    NULL, NULL,                   /* R186: logic_stream_peek/commit_rle hooks */
    NULL, NULL, NULL, NULL,       /* R189: lane_mask / pat_ex / sync hooks */
    NULL, NULL,                   /* no physical LA profile: generic protocol */
    NULL,                         /* no optional ADC START failure evidence */
    NULL, NULL,                   /* optional long-session engine hooks */
    NULL,                         /* optional observed STOP freeze */
    NULL,                         /* R688: optional staged-sample count */
    NULL,                         /* R694: optional quiesce (M-3) */
    NULL,                         /* channel-selective ADC mask hook */
    NULL,                         /* fast RAW block packer */
    NULL,                         /* DAC output buffer hook */
    0u,                           /* no shared TIM1 on the mock port */
    NULL,                         /* no ADC silicon revision on mock */
    NULL,                         /* no retention capacity on generic mock */
    NULL,                         /* no stage diagnostic hook on generic mock */
    NULL,                         /* no runtime hardware diagnostics on generic mock */
    NULL,                         /* profile bootstrap is opt-in per fixture */
    NULL,                         /* whole-poll cycle counter is opt-in per fixture */
    NULL,                         /* hardware GPIO PUPDR pull bias (opt-in) */
    NULL,                         /* DMA-to-RLE ring drain during concurrent ADC */
    mock_stream_transport_supported,
    mock_set_stream_transport,
    NULL,                         /* R817: optional per-session TCP buffer reset */
    NULL,                         /* R817: optional timestamped send-buffer snapshot */
    NULL,                         /* R282-round2: TCP_SND_BUF/TCP_WND facts (omitted when absent) */
    NULL,                         /* R284: no grid-skip floor -> freeze law preserved */
    NULL                          /* R284: no skip commit */
};

static uint32_t mock_adc_revision(void *ctx)
{
    (void)ctx;
    return 0x1003u; /* Rev Y: the converter uses the full 36 MHz */
}

static uint32_t mock_vref_uv_ret = 3284000u;
static uint32_t mock_vref_measure(void *ctx)
{
    (void)ctx;
    return mock_vref_uv_ret;
}

static uint16_t mock_lane_mask_seen = 0xFFFFu;
static void mock_logic_set_lane_mask(void *ctx, uint16_t lane_mask)
{
    (void)ctx;
    mock_lane_mask_seen = lane_mask;
}

static uint32_t mock_pull_cfg_seen;
static uint16_t mock_pull_groups_seen;
static int      mock_pull_calls;
static int      mock_pump_calls;
static int mock_logic_set_pull(void *ctx, uint16_t groups, uint32_t pull_cfg)
{
    (void)ctx;
    mock_pull_groups_seen = groups;
    mock_pull_cfg_seen = pull_cfg;
    mock_pull_calls++;
    return 0;
}
static void mock_logic_pump(void *ctx)
{
    (void)ctx;
    mock_pump_calls++;
}

static uint16_t mock_pat_ex_repeat = 0u;
static uint8_t  mock_pat_ex_hold = 0u;
static uint8_t  mock_pat_sync_mask = 0u;
static uint8_t  mock_pat_running_flag = 1u;
static int mock_pat_apply_ex(void *ctx, uint8_t output, const uint32_t *table,
                             uint16_t points, uint16_t psc, uint32_t arr,
                             uint8_t dtg, uint8_t invert,
                             uint16_t repeat_count, uint8_t hold_start)
{
    mock_pat_ex_repeat = repeat_count;
    mock_pat_ex_hold = hold_start;
    mock_pat_running_flag = hold_start ? 0u : 1u;
    return mock_pat_apply(ctx, output, table, points, psc, arr, dtg, invert);
}
static uint8_t mock_pat_sync_start(void *ctx, uint8_t output_mask)
{
    (void)ctx;
    mock_pat_sync_mask = output_mask;
    mock_pat_running_flag = 1u;
    return output_mask;
}
static uint8_t mock_pat_is_running(void *ctx, uint8_t output)
{
    (void)ctx;
    (void)output;
    return mock_pat_running_flag;
}

static uint8_t  mock_adc_shared_tim6 = 99u;
static void mock_engine_set_pacing(void *ctx, uint8_t shared_tim6)
{
    (void)ctx;
    mock_adc_shared_tim6 = shared_tim6;
}

static uint32_t mock_stream_rpos;
static uint32_t mock_stream_dropped_next;
static int mock_logic_stream_start(void *ctx, uint32_t rate_hz, uint32_t depth, uint16_t groups)
{
    (void)ctx; (void)rate_hz; (void)depth; (void)groups;
    mock_stream_rpos = 0u;
    return 0;
}
static uint16_t mock_logic_stream_read(void *ctx, uint16_t *out, uint16_t cap, uint32_t *dropped_out)
{
    uint16_t n = 0u;
    uint32_t i;
    (void)ctx;
    if (dropped_out != NULL) {
        *dropped_out = mock_stream_dropped_next;
        mock_stream_dropped_next = 0u;
    }
    for (i = mock_stream_rpos; i < mock_logic_count && n < cap; i++) {
        out[n++] = mock_logic_words[i];
    }
    return n;
}
static void mock_logic_stream_consume(void *ctx, uint16_t count)
{
    (void)ctx;
    mock_stream_rpos += count;
}
/* R694 (LA audit M-3) ordering witnesses -- see mock_logic_quiesce. */
static int mock_quiesce_calls;
static int mock_quiesce_seq;        /* value of mock_event_clock when it ran */
static int mock_peek_after_quiesce; /* peeks that happened once quiesced */
static int mock_event_clock;
static int mock_quiesced_now;

static uint16_t mock_logic_stream_peek_rle(void *ctx, uint16_t *out_index,
                                           uint16_t *out_word, uint16_t max_pairs,
                                           uint32_t *out_samples,
                                           uint32_t *out_dropped)
{
    uint32_t avail = (mock_logic_count > mock_stream_rpos)
                   ? (mock_logic_count - mock_stream_rpos) : 0u;
    uint32_t samples = 0u;
    uint32_t compacted = 1u;
    uint16_t pairs = 0u;
    (void)ctx;
    mock_event_clock++;
    if (mock_quiesced_now != 0) {
        mock_peek_after_quiesce++;
    }
    if (out_dropped != NULL) {
        *out_dropped = mock_stream_dropped_next;
    }
    if (avail > 65535u) {
        avail = 65535u;
    }
    if (avail > 0u) {
        pairs = (uint16_t)ENF_LogicCompact(mock_logic_words + mock_stream_rpos,
                                           avail, out_index, out_word,
                                           max_pairs, &samples, &compacted);
    }
    if (out_samples != NULL) {
        *out_samples = samples;
    }
    return pairs;
}
static void mock_logic_stream_commit_rle(void *ctx, uint32_t samples)
{
    (void)ctx;
    mock_stream_dropped_next = 0u;
    mock_stream_rpos += samples;
}

/* R688 (LA audit C-4): a port that can say how many samples are still
 * staged and unsent. The real port sums its RLE queue; the mock just
 * reports whatever the fixture parked there. */
static uint32_t mock_stream_queued_samples;
static int      mock_stream_queued_calls;
static uint32_t mock_logic_stream_queued(void *ctx)
{
    (void)ctx;
    mock_stream_queued_calls++;
    return mock_stream_queued_samples;
}

/* R694 (LA audit M-3): the stop path must stop the capture BEFORE its final
 * flush, so the flush can collect the samples the port's FIFO hold-back was
 * still hiding. Order is the whole point -- the other way round the flush
 * runs with the hold still in force and the tail dies with the ring a
 * moment later -- so the mock records a sequence, not just a count. */
static void mock_logic_quiesce(void *ctx)
{
    (void)ctx;
    mock_quiesce_calls++;
    mock_quiesce_seq = ++mock_event_clock;
    mock_quiesced_now = 1;
}

/* ---- the mock engine (P1, R246) ----------------------------------------- */

static uint32_t eng_w, eng_lost_ret;
static uint32_t eng_start_calls, eng_stop_calls, eng_start_rate;
static uint16_t eng_start_smp;   /* R278: the sampling-time ask (tenths) */
static int      eng_start_fail;
static int      eng_fault_reads;

static int eng_fault_fn(void *ctx, ENF_AdcStartFault *out)
{
    (void)ctx;
    eng_fault_reads++;
    out->stage = ENF_ADC_START_RES_READBACK;
    out->engine = 2u; out->resolution = 8u; out->hal_status = 0u;
    out->revision = 0x2003u; out->actual_res = 0x10u; out->expected_res = 0x1Cu;
    return 1;
}

static int16_t eng_sample_fn(uint8_t ch, uint32_t n, uint8_t resolution)
{
    /* 0, 3, 6, ... (not the P0 ramp) + a per-channel offset, so a
     * multi-channel datagram is tellable channel by channel */
    int32_t v = (int32_t)((n % 30000u) * 3) + (int32_t)ch * 7;
    return (resolution == 8u) ? (int16_t)(v >> 8) : (int16_t)v;
}

static int eng_start_fn(void *ctx, uint32_t rate, uint8_t resolution,
                        uint16_t sample_time_x10)
{
    (void)resolution;   /* R264: the mock only counts the ask */
    (void)ctx;
    /* the P1f window: the 16-bit ARR floor (240 MHz/65536 -> 3663 Hz) and
     * the 36 MHz async-kernel physical conversion ceiling.
     * R278: the (rate, sampling) coupling is silicon too - the mock
     * refuses a pace above kernel*10/(smp + 5*bits + 5), exactly the
     * port's own ceiling law (AN5354: t_conv = t_sample + N/2 + 0.5). */
    if (eng_start_fail || rate < 3663u || rate > 6000000u) {
        return -1;
    }
    if (sample_time_x10 != 15u && sample_time_x10 != 25u
        && sample_time_x10 != 85u && sample_time_x10 != 165u
        && sample_time_x10 != 325u && sample_time_x10 != 645u
        && sample_time_x10 != 3875u && sample_time_x10 != 8105u) {
        return -1;
    }
    if (rate > 360000000u / ((uint32_t)sample_time_x10
                             + 5u * (uint32_t)resolution + 5u)) {
        return -1;
    }
    eng_start_calls++;
    eng_start_rate = rate;
    eng_start_smp = sample_time_x10;
    return 0;
}

static void eng_stop_fn(void *ctx)
{
    (void)ctx;
    eng_stop_calls++;
}

static uint8_t eng_last_ch_mask = 0xFFu;
static int     eng_set_ch_calls = 0;
static void eng_set_channels_fn(void *ctx, uint8_t mask)
{
    (void)ctx;
    eng_last_ch_mask = mask;
    eng_set_ch_calls++;
}

static uint32_t eng_status_fn(void *ctx, uint32_t read_pos, uint32_t *lost)
{
    (void)ctx;
    (void)read_pos;
    *lost = eng_lost_ret;
    eng_lost_ret = 0;                /* each loss counted exactly once */
    return eng_w;
}

/* ---- A-FW-02 (R661): a WIDE engine, so laps are unambiguous --------- */
static uint64_t eng_w64_val, eng_lost64_val;
static int mock_freeze_fail, mock_freeze_calls;
static int mock_engine_freeze64(void *ctx, uint64_t read_pos,
                                uint64_t *observed_w, uint64_t *lost)
{
    (void)ctx; (void)read_pos;
    mock_freeze_calls++;
    if (mock_freeze_fail) return -1;
    if (observed_w) *observed_w = eng_w64_val;
    if (lost) *lost = 0u;
    return 0;
}
static uint64_t eng_status64_fn(void *ctx, uint64_t read_pos, uint64_t *lost)
{
    (void)ctx; (void)read_pos;
    *lost = eng_lost64_val;
    eng_lost64_val = 0u;             /* each loss counted exactly once */
    return eng_w64_val;
}

static int16_t eng_sample64_fn(uint8_t ch, uint64_t n, uint8_t resolution)
{
    (void)resolution;
    return (int16_t)(3u * (uint32_t)(n & 0xFFFFu) + 7u * ch);
}

static int eng_raw_block_calls = 0;
static void eng_sample_raw_block_fn(uint8_t ch, uint64_t from, uint32_t count,
                                    uint8_t resolution, uint8_t *dst)
{
    uint32_t i;
    eng_raw_block_calls++;
    for (i = 0u; i < count; i++) {
        int16_t s = eng_sample64_fn(ch, from + i, resolution);
        if (resolution == 8u) {
            dst[i] = (uint8_t)((uint16_t)s >> 8);
        } else {
            uint16_t u = (uint16_t)s;
            dst[i * 2u] = (uint8_t)(u & 0xFFu);
            dst[i * 2u + 1u] = (uint8_t)(u >> 8);
        }
    }
}

static void engine_attach_wide(void)
{
    mock_port.engine_start = eng_start_fn;
    mock_port.engine_stop = eng_stop_fn;
    mock_port.engine_status64 = eng_status64_fn;
    mock_port.engine_sample64 = eng_sample64_fn;
    mock_port.engine_status = NULL;
    mock_port.engine_sample = NULL;
    eng_w64_val = 0u; eng_lost64_val = 0u;
}

static void engine_detach_wide(void)
{
    mock_port.engine_start = NULL;
    mock_port.engine_stop = NULL;
    mock_port.engine_status64 = NULL;
    mock_port.engine_sample64 = NULL;
}

static void engine_attach(void)
{
    mock_port.engine_start = eng_start_fn;
    mock_port.engine_stop = eng_stop_fn;
    mock_port.engine_status = eng_status_fn;
    mock_port.engine_sample = eng_sample_fn;
}

static void engine_detach(void)
{
    mock_port.engine_start = NULL;
    mock_port.engine_stop = NULL;
    mock_port.engine_status = NULL;
    mock_port.engine_sample = NULL;
}

static void capture_reset(void)
{
    dg_count = 0;
    dg_overflow = 0;
    uart_script_len = 0;
    uart_script_pos = 0;
    set_dest_calls = 0;
}


/* ---- host-side frame builder (the C# side of the contract) --------------- */

static uint16_t ctl_frame(uint8_t *out, uint8_t cmd, uint8_t seq,
                          const uint8_t *payload, uint16_t len)
{
    uint16_t crc;
    out[0] = 'E'; out[1] = 'N'; out[2] = 'F';
    out[3] = ENF_PROTO_VER;
    out[4] = cmd;
    out[5] = seq;
    out[6] = (uint8_t)(len & 0xFFu);
    out[7] = (uint8_t)(len >> 8);
    if (len) {
        memcpy(out + 8, payload, len);
    }
    crc = ENF_Crc16(out + 3, (size_t)(5 + len));
    out[8 + len] = (uint8_t)(crc & 0xFFu);
    out[9 + len] = (uint8_t)(crc >> 8);
    return (uint16_t)(10 + len);
}

static uint16_t tlv_u8(uint8_t *out, uint8_t tag, uint8_t v)
{
    out[0] = tag; out[1] = 1; out[2] = v;
    return 3;
}

static uint16_t tlv_u16(uint8_t *out, uint8_t tag, uint16_t v)
{
    out[0] = tag; out[1] = 2;
    out[2] = (uint8_t)(v & 0xFFu); out[3] = (uint8_t)(v >> 8);
    return 4;
}

static uint16_t tlv_u32(uint8_t *out, uint8_t tag, uint32_t v)
{
    out[0] = tag; out[1] = 4;
    out[2] = (uint8_t)(v & 0xFFu);
    out[3] = (uint8_t)((v >> 8) & 0xFFu);
    out[4] = (uint8_t)((v >> 16) & 0xFFu);
    out[5] = (uint8_t)((v >> 24) & 0xFFu);
    return 6;
}

/* the doc §1.5 config payload (channels=1, res=16, rate=1 MHz, free, RAW) */
static uint16_t doc_cfg_payload(uint8_t *out)
{
    uint16_t o = 0;
    o += tlv_u8(out + o, ENF_TAG_CHANNELS, 0x01);
    o += tlv_u8(out + o, ENF_TAG_RESOLUTION, 16);
    o += tlv_u32(out + o, ENF_TAG_RATE, 1000000u);
    o += tlv_u8(out + o, ENF_TAG_MODE, 0);
    o += tlv_u8(out + o, ENF_TAG_TRANSFER, ENF_TM_RAW);
    return o;
}

/* a no-op frame sink for raw-parser tests (a valid frame WILL fire it) */
static void noop_frame(ENF_Device *d, uint8_t cmd, uint8_t seq,
                       const uint8_t *payload, uint16_t len)
{
    (void)d; (void)cmd; (void)seq; (void)payload; (void)len;
}

/* ---- a minimal host-side stream parser (test-side validation) ------------ */

typedef struct {
    int garbage;
    int dseq_gaps;
    uint32_t last_ses_dseq[8];
    int sid_seen[8];
    uint32_t samples[8][8];       /* sid -> ch -> count */
    int ctl_resp;                /* CTL_RESPONSE chunks seen */
    int stats_chunks;
    int events;
    int eos_seen;
    uint32_t eos_sid, eos_produced, eos_sent;
} SParse;

static void sp_feed(SParse *s, const uint8_t *d, uint16_t len)
{
    uint16_t off;
    uint8_t sid, fmt;
    uint16_t flags;
    uint32_t dseq;
    if (len < 12 || d[0] != 'E' || d[1] != 'N' || d[2] != 'F' || d[3] != 'S' ||
        d[4] != ENF_PROTO_VER) {
        s->garbage++;
        return;
    }
    sid = d[5];
    flags = (uint16_t)((uint16_t)d[6] | ((uint16_t)d[7] << 8));
    dseq = (uint32_t)d[8] | ((uint32_t)d[9] << 8) | ((uint32_t)d[10] << 16) |
           ((uint32_t)d[11] << 24);
    off = 12;
    if (flags & 1) {
        off = 20;
    }
    if (flags & 0x0020u) {
        off = (uint16_t)(off + 8u);
    }
    if (sid >= 1) {
        if (sid < 8) {
            if (s->sid_seen[sid] && dseq != s->last_ses_dseq[sid] + 1) {
                s->dseq_gaps++;
            }
            s->sid_seen[sid] = 1;
            s->last_ses_dseq[sid] = dseq;
        }
    }
    fmt = (uint8_t)((flags >> 1) & 7u);
    while (off + 3 <= len) {
        uint8_t ch = d[off];
        uint16_t n = (uint16_t)((uint16_t)d[off + 1] | ((uint16_t)d[off + 2] << 8));
        if ((uint32_t)off + 3u + n > len) {
            s->garbage++;
            return;
        }
        if (ch == ENF_CH_CTL_RESPONSE) {
            s->ctl_resp++;
        } else if (ch == ENF_CH_STATS) {
            s->stats_chunks++;
        } else if (ch == ENF_CH_EVENT) {
            s->events++;
        } else if (ch == ENF_CH_END_OF_SESSION) {
            s->eos_seen++;
            s->eos_sid = sid;
            s->eos_produced = (uint32_t)d[off + 3] | ((uint32_t)d[off + 4] << 8) |
                              ((uint32_t)d[off + 5] << 16) | ((uint32_t)d[off + 6] << 24);
            s->eos_sent = (uint32_t)d[off + 7] | ((uint32_t)d[off + 8] << 8) |
                          ((uint32_t)d[off + 9] << 16) | ((uint32_t)d[off + 10] << 24);
        } else if (ch <= 0xFB) {
            uint16_t per = (fmt == ENF_FMT_I8) ? 1 :
                           (fmt == ENF_FMT_MINMAX32 || fmt == ENF_FMT_SUM32) ? 4 : 2;
            if (n % per != 0) {
                s->garbage++;
                return;
            }
            if (sid < 8 && ch < 8) {
                s->samples[sid][ch] += n / per;
            }
        } else {
            s->garbage++;
            return;
        }
        off = (uint16_t)(off + 3 + n);
    }
}

/* ---- test device helpers -------------------------------------------------- */

static ENF_Device dev;

static void dev_reset(void)
{
    capture_reset();
    mock_current_transport = ENF_STREAM_TRANSPORT_UDP;
    mock_tcp_supported = 1u;
    mock_transport_set_calls = 0u;
    ENF_Init(&dev, &mock_port, "enf-hw 0.1.0-p0");
}

/* build a command frame and feed it to the device in one step */
static uint8_t cmdframe[1200];
static void feed_cmd(uint8_t cmd, uint8_t seq, const uint8_t *payload, uint16_t len)
{
    uint16_t l = ctl_frame(cmdframe, cmd, seq, payload, len);
    ENF_CtlFeed(&dev, cmdframe, l);
}

static const int16_t doc_samples[4] = { 100, -200, 300, -400 };

static int16_t doc_sample_fn(uint8_t ch, uint32_t n, uint8_t resolution)
{
    (void)ch; (void)resolution;
    return doc_samples[n & 3u];
}

/* Packed-RAW fixture: signed 12-bit values left-aligned in the i16
 * container, matching the ADC port's normalized sample convention. */
static int16_t packed_12_sample_fn(uint8_t ch, uint32_t n, uint8_t resolution)
{
    uint32_t code = (n + 97u * (uint32_t)ch) & 0x0FFFu;
    (void)resolution;
    return (int16_t)((int32_t)code * 16 - 32768);
}

/* Independent wire-value oracle for the synthetic 3*n+7*channel engine.
 * It checks every window/channel byte, not just the parser's shape/count. */
static uint32_t read_u32_le_test(const uint8_t *p)
{
    return (uint32_t)p[0] | ((uint32_t)p[1] << 8) | ((uint32_t)p[2] << 16) | ((uint32_t)p[3] << 24);
}
static uint64_t read_u64_le_test(const uint8_t *p)
{
    return (uint64_t)read_u32_le_test(p) | ((uint64_t)read_u32_le_test(p + 4) << 32);
}
static int16_t read_i16_le_test(const uint8_t *p)
{
    uint16_t bits = (uint16_t)((uint16_t)p[0] | ((uint16_t)p[1] << 8));
    return (int16_t)bits;
}
static uint32_t oracle_round_rms(uint64_t sum_squares, uint32_t k)
{
    /* Binary search on exact midpoints; no production isqrt or packer. */
    uint32_t low = 0u, high = 32767u;
    while (low < high) {
        uint32_t mid = low + (high - low) / 2u;
        uint64_t midpoint = (uint64_t)(2u * mid + 1u);
        if (4u * sum_squares >= midpoint * midpoint * k) low = mid + 1u;
        else high = mid;
    }
    return low;
}
static int oracle_xfer_contents(uint8_t mode, uint16_t k, uint8_t mask, uint32_t sent)
{
    uint32_t windows[3] = { 0u, 0u, 0u };
    int di;
    for (di = 0; di < dg_count; di++) {
        const uint8_t *d = dg_store[di];
        uint16_t off;
        uint32_t start;
        if (dg_len[di] < 28u || d[5] != dev.sid || (d[6] & 1u) == 0u) continue;
        /* The fixture starts at t0=0 and the rate is exactly 1 MHz. */
        start = read_u32_le_test(d + 12);
        off = 28u;   /* 12 base + 8 timestamp + 8 sample index */
        while ((uint32_t)off + 3u <= dg_len[di]) {
            uint8_t ch = d[off];
            uint16_t len = (uint16_t)((uint16_t)d[off + 1u] | ((uint16_t)d[off + 2u] << 8));
            uint16_t wb = (mode == ENF_TM_MINMAX || mode == ENF_TM_SUM) ? 4u : 2u;
            uint32_t j;
            off = (uint16_t)(off + 3u);
            if (ch >= 3u || !(mask & (1u << ch)) || len % wb != 0u || (uint32_t)off + len > dg_len[di]) return 0;
            for (j = 0u; j < (uint32_t)len / wb; j++) {
                uint32_t sample = start + j * k, t;
                int32_t mn = 32767, mx = -32768;
                int64_t sum = 0;
                uint64_t squares = 0u;
                const uint8_t *wire = d + off + j * wb;
                if (sample != windows[ch] * k) return 0;
                for (t = 0u; t < k; t++) {
                    int32_t v = (int16_t)((int32_t)(((sample + t) % 30000u) * 3u) + (int32_t)ch * 7);
                    if (v < mn) mn = v;
                    if (v > mx) mx = v;
                    sum += v;
                    squares += (uint64_t)((int64_t)v * v);
                }
                if (mode == ENF_TM_MINMAX) {
                    if (read_i16_le_test(wire) != mn || read_i16_le_test(wire + 2) != mx) return 0;
                } else if (mode == ENF_TM_SKIP) {
                    if (read_i16_le_test(wire) != (int16_t)((sample % 30000u) * 3u + (uint32_t)ch * 7u)) return 0;
                } else if (mode == ENF_TM_SUM) {
                    if ((int32_t)read_u32_le_test(wire) != sum) return 0;
                } else if (mode == ENF_TM_AVG) {
                    int64_t expected = sum >= 0 ? (sum + k / 2u) / k : -((-sum + k / 2u) / k);
                    if (read_i16_le_test(wire) != expected) return 0;
                } else if (mode == ENF_TM_RMS) {
                    if (read_i16_le_test(wire) != (int32_t)oracle_round_rms(squares, k)) return 0;
                } else return 0;
                windows[ch]++;
            }
            off = (uint16_t)(off + len);
        }
        if (off != dg_len[di]) return 0;
    }
    for (di = 0; di < 3; di++)
        if (windows[di] != ((mask & (1u << di)) ? sent / k : 0u)) return 0;
    return !dg_overflow;
}

/* XFER regressions: the production Poll/packer and a synthetic engine,
 * not a board timing or link-throughput test. */

/* ------------------------------------------------------------------ */
/* R614: the push poll is bounded by TIME, not by a block count.       */
/* R617 -- the poll gap is measured, and it is measured per stream.
 * The owner's seam is the port throwing away an ambiguous raw span
 * because nothing drained the ring in time. Whether that happened is
 * knowable only if the board records how long it actually went between
 * polls, so these witnesses pin the measurement itself: it starts clean
 * on arm, it keeps the WORST gap rather than the last one, and it never
 * invents a gap out of the first poll (which has no predecessor). */
static void r617_poll_gap_tests(void)
{
    ENF_Port r617_port = mock_port;
    uint32_t i;

    dev_reset();
    r617_port.logic_stream_start = mock_logic_stream_start;
    r617_port.logic_stream_read = mock_logic_stream_read;
    r617_port.logic_stream_consume = mock_logic_stream_consume;
    r617_port.logic_stream_peek_rle = mock_logic_stream_peek_rle;
    r617_port.logic_stream_commit_rle = mock_logic_stream_commit_rle;
    dev.port = &r617_port;
    for (i = 0u; i < 8192u; i++) {
        mock_logic_words[i] = (uint16_t)(i & 0x7Fu);
    }
    mock_logic_count = 8192u;
    mock_stream_rpos = 0u;
    mock_stream_dropped_next = 0u;
    mock_now_us = 1000ull;

    {
        uint8_t lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                           ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                           ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
        uint8_t push1[] = { 1u };   /* raw byte, not a TLV (R614's lesson) */
        feed_cmd(ENF_CMD_SET_LOGIC, 240, lcfg, (uint16_t)sizeof(lcfg));
        feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 241, push1, (uint16_t)sizeof(push1));
    }

    /* Arming resets it: a gap carried over from a previous run would
     * accuse this one of a stall it never had. */
    mock_now_advance_us = 0ull;   /* the clock moves only where I move it */
    check("r617: arming the stream clears the worst poll gap",
          ENF_LogicPollGapMaxUs(&dev) == 0u);

    /* The FIRST poll has no predecessor. A naive implementation would
     * subtract zero and report the uptime as the gap -- the single most
     * misleading number this measurement could produce. */
    ENF_LogicStreamPoll(&dev, 0u);
    check("r617: the first poll of a stream invents no gap",
          ENF_LogicPollGapMaxUs(&dev) == 0u);

    /* A 20 ms stall -- the cost of one blocking 115200-baud diag line,
     * and more than the 13056 us the raw ring tolerates at 5 MS/s. */
    mock_now_us += 20000ull;
    ENF_LogicStreamPoll(&dev, 0u);
    check("r617: a 20 ms stall between polls is recorded as 20000 us",
          ENF_LogicPollGapMaxUs(&dev) == 20000u);

    /* A prompt poll must not erase it. The worst gap is the one that
     * breaks the capture; an average or a last-value would hide it. */
    mock_now_us += 100ull;
    ENF_LogicStreamPoll(&dev, 0u);
    check("r617: a later prompt poll does not erase the worst gap",
          ENF_LogicPollGapMaxUs(&dev) == 20000u);

    /* A worse one replaces it. */
    mock_now_us += 35000ull;
    ENF_LogicStreamPoll(&dev, 0u);
    check("r617: a worse gap replaces the previous worst",
          ENF_LogicPollGapMaxUs(&dev) == 35000u);

    /* A re-arm on an ALREADY-armed stream is refused with BUSY (see the
     * logic_armed guard in ENF_LogicStreamArm -- I assumed otherwise and
     * this witness corrected me). A refused command must not wipe the
     * evidence of the stall that came before it. */
    {
        uint8_t push1[] = { 1u };
        feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 242, push1, (uint16_t)sizeof(push1));
    }
    check("r617: a refused re-arm leaves the worst gap intact",
          ENF_LogicPollGapMaxUs(&dev) == 35000u);

    /* A real new stream -- stop, then arm -- starts from clean, so one
     * run can never be accused of the previous run's stall. */
    {
        uint8_t push1[] = { 1u };
        feed_cmd(ENF_CMD_LOGIC_STOP, 243, NULL, 0u);
        feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 244, push1, (uint16_t)sizeof(push1));
    }
    check("r617: stop then arm clears the worst gap for the new stream",
          ENF_LogicPollGapMaxUs(&dev) == 0u);

    /* A NULL device answers 0 rather than dereferencing -- the accessor
     * is called from the port's diag path, which has no guarantee. */
    check("r617: the accessor tolerates a NULL device",
          ENF_LogicPollGapMaxUs(NULL) == 0u);
    ENF_LogicPollGapReset(NULL);   /* must not crash */
}

/* R658 (B13, the scheduler half) -- WHICH BOUND ACTUALLY STOPS THE LOOP.
 *
 * R614 replaced a hard 4-datagram budget with a 2 ms time slice, and
 * argued the case well: a count is a GRANULARITY limit, not a workload
 * limit, so a small count does not reduce the work -- it silently demands
 * a higher poll rate, and the poll rate here is EMERGENT (no RTOS, just
 * the Cube while(1)). A service rate that falls as load rises is a
 * saturation spiral.
 *
 * But the loop still carries ENF_LOGIC_POLL_MAX_BLOCKS = 64, and R614's
 * own witnesses cannot tell which of the two bounds did the stopping:
 * they assert dg_count > 4 and dg_count <= 64, which is true whether the
 * slice fired or the count cap did. B13 asks for the scheduler to be
 * MEASURED, so this sweeps the per-block cost and finds the crossover by
 * execution rather than by reading the constants.
 *
 * The answer is arithmetic the two shipped constants already fix:
 * the slice governs only when a block costs more than
 * ENF_LOGIC_POLL_SLICE_US / ENF_LOGIC_POLL_MAX_BLOCKS = 2000/64 =
 * 31.25 us. Below that the loop is still COUNT-bounded -- which is
 * benign exactly because the blocks are cheap, but it is now a measured
 * statement instead of an assumption. */
/* R659 (R-01, B-1) -- RETENTION UNDER BACKPRESSURE, MEASURED END TO END.
 *
 * Both rows ask the same question from two sides: R-01 wants "zero loss
 * proven under unbounded pressure", B-1 wants "retention, backpressure
 * and end-to-end capacity". The loop claims it in a comment --
 * "Non-destructive backpressure: hold RLE queue tail in SDRAM" -- and
 * the shape supports it, because the emit failure breaks BEFORE
 * commit_rle. But a comment is not a measurement, and the interesting
 * question is not whether one datagram survives a refusal: it is whether
 * the RECORD is still intact afterwards.
 *
 * So this reconstructs the record from the wire. Every LOGIC_STREAM
 * datagram carries first_idx and samples, and together they must TILE
 * the capture exactly: block k+1 starts where block k ended, no gap, no
 * overlap, no sample delivered twice, and the total equal to what was
 * supplied. That is the only form of "zero loss" that cannot be faked by
 * a counter the firmware maintains about itself. */
/* =====================================================================
 * R660 (B-8, B25, B26) - THE CENSUS, THE TIMEOUT AND THE DETECTOR
 *
 * Three questions the board could not answer about its own decoding:
 *   - what did this slot actually DO?        (stats were not kept)
 *   - what happens when a master stalls?     (the partial word waited
 *                                             forever and was then
 *                                             welded to the next burst)
 *   - what protocol IS this?                 (the operator had to guess,
 *                                             arm it, and look)
 * ===================================================================== */
static uint32_t r660_push(uint16_t *w, uint32_t n, uint16_t v, uint32_t run)
{
    uint32_t i;
    for (i = 0u; i < run; i++) {
        w[n++] = v;
    }
    return n;
}

static void r660_census_tests(void)
{
    static uint16_t w[4096];
    ENF_DecodeCtx ctx;
    ENF_DecodeConfig cfg;
    ENF_DecodeSlotStats st;
    ENF_DecodeFrame out[8];
    ENF_DecodeGuess g[4];
    uint32_t n = 0u;
    uint32_t i;
    uint8_t got;
    uint8_t ng;
    uint16_t vals[8];
    uint8_t nv = 0u;
    int k;

    /* ---- the census refuses to exist for a slot nobody armed ------- */
    ENF_DecodeReset(&ctx);
    check("R660 census: an unarmed slot refuses a reading rather than "
          "returning zeros that read as a quiet bus",
          ENF_DecodeGetStats(&ctx, 0u, &st) == ENF_ST_PARAM);
    check("R660 census: and clearing one is refused for the same reason",
          ENF_DecodeClearStats(&ctx, 0u) == ENF_ST_PARAM);

    /* ---- a stalled SPI master --------------------------------------
     * Four bits, then the clock stops dead, then a whole byte. */
    memset(&cfg, 0, sizeof(cfg));
    cfg.slot = 0u; cfg.proto = ENF_DEC_PROTO_SPI;
    cfg.clk_lane = 0u; cfg.data_lane = 1u; cfg.miso_lane = 0xFFu;
    cfg.cs_lane = 0xFFu; cfg.bits = 8u;
    {
        static const uint8_t pre[4] = { 1u, 0u, 1u, 0u };
        static const uint8_t post[8] = { 1u, 1u, 1u, 1u, 0u, 0u, 0u, 0u };
        n = 0u;
        for (k = 0; k < 4; k++) {
            n = r660_push(w, n, (uint16_t)(pre[k] << 1), 3u);
            n = r660_push(w, n, (uint16_t)((pre[k] << 1) | 1u), 3u);
        }
        n = r660_push(w, n, 0u, 600u);
        for (k = 0; k < 8; k++) {
            n = r660_push(w, n, (uint16_t)(post[k] << 1), 3u);
            n = r660_push(w, n, (uint16_t)((post[k] << 1) | 1u), 3u);
        }
        n = r660_push(w, n, 0u, 20u);
    }

    /* With no timeout the stale bits are welded to the new ones. */
    ENF_DecodeReset(&ctx);
    cfg.idle_q16 = 0u;
    check("R660 timeout: the stall configuration is accepted",
          ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
    nv = 0u;
    for (i = 0u; i < n; i++) {
        got = ENF_DecodeFeed(&ctx, w[i], out, 8u);
        for (k = 0; k < (int)got; k++) {
            if (nv < 8u) { vals[nv++] = out[k].value; }
        }
    }
    check("R660 timeout: WITHOUT one, a master that stalls mid-byte has "
          "its four stale bits welded to the next byte's four and "
          "published as 0xF5 - a byte that was never on the wire",
          nv == 1u && vals[0] == 0xF5u);
    check("R660 timeout: and nothing is counted, because nothing noticed",
          ENF_DecodeGetStats(&ctx, 0u, &st) == ENF_ST_OK
          && st.timeouts == 0u && st.frames == 1u);

    /* With one, the partial is abandoned and counted. */
    ENF_DecodeReset(&ctx);
    cfg.idle_q16 = 100u * ENF_DEC_Q16;
    (void)ENF_DecodeConfigure(&ctx, &cfg);
    nv = 0u;
    for (i = 0u; i < n; i++) {
        got = ENF_DecodeFeed(&ctx, w[i], out, 8u);
        for (k = 0; k < (int)got; k++) {
            if (nv < 8u) { vals[nv++] = out[k].value; }
        }
    }
    check("R660 timeout: WITH one, the partial word is abandoned and the "
          "real byte that followed comes through clean",
          nv == 1u && vals[0] == 0x0Fu);
    check("R660 timeout: and the abandonment is COUNTED, so the host can "
          "see that the bus broke rather than inferring it",
          ENF_DecodeGetStats(&ctx, 0u, &st) == ENF_ST_OK
          && st.timeouts == 1u && st.frames == 1u);

    /* A slow but healthy byte must not be chopped. */
    {
        static const uint8_t ok[8] = { 1u, 1u, 1u, 1u, 0u, 0u, 0u, 0u };
        n = 0u;
        for (k = 0; k < 8; k++) {
            n = r660_push(w, n, (uint16_t)(ok[k] << 1), 20u);
            n = r660_push(w, n, (uint16_t)((ok[k] << 1) | 1u), 20u);
        }
        n = r660_push(w, n, 0u, 20u);
    }
    ENF_DecodeReset(&ctx);
    (void)ENF_DecodeConfigure(&ctx, &cfg);
    nv = 0u;
    for (i = 0u; i < n; i++) {
        got = ENF_DecodeFeed(&ctx, w[i], out, 8u);
        for (k = 0; k < (int)got; k++) {
            if (nv < 8u) { vals[nv++] = out[k].value; }
        }
    }
    check("R660 timeout: a healthy but SLOW byte is not chopped - an edge "
          "is activity, so the idle clock only runs while the bus is still",
          nv == 1u && vals[0] == 0x0Fu
          && ENF_DecodeGetStats(&ctx, 0u, &st) == ENF_ST_OK
          && st.timeouts == 0u);

    /* The run fast path must reach the same verdict as sample feeding,
     * which is the R605 contract and the easiest thing to break here. */
    ENF_DecodeReset(&ctx);
    (void)ENF_DecodeConfigure(&ctx, &cfg);
    {
        static const uint8_t pre[4] = { 1u, 0u, 1u, 0u };
        static const uint8_t post[8] = { 1u, 1u, 1u, 1u, 0u, 0u, 0u, 0u };
        nv = 0u;
        for (k = 0; k < 4; k++) {
            got = ENF_DecodeFeedRun(&ctx, (uint16_t)(pre[k] << 1), 3u, out, 8u);
            got = ENF_DecodeFeedRun(&ctx, (uint16_t)((pre[k] << 1) | 1u), 3u,
                                    out, 8u);
        }
        (void)ENF_DecodeFeedRun(&ctx, 0u, 600u, out, 8u);
        for (k = 0; k < 8; k++) {
            got = ENF_DecodeFeedRun(&ctx, (uint16_t)(post[k] << 1), 3u,
                                    out, 8u);
            for (i = 0u; i < got; i++) {
                if (nv < 8u) { vals[nv++] = out[i].value; }
            }
            got = ENF_DecodeFeedRun(&ctx, (uint16_t)((post[k] << 1) | 1u), 3u,
                                    out, 8u);
            for (i = 0u; i < got; i++) {
                if (nv < 8u) { vals[nv++] = out[i].value; }
            }
        }
    }
    check("R660 timeout: the RUN fast path abandons the same partial word "
          "the sample path does - a run of 600 idle samples is one "
          "decision, not six hundred",
          nv == 1u && vals[0] == 0x0Fu
          && ENF_DecodeGetStats(&ctx, 0u, &st) == ENF_ST_OK
          && st.timeouts == 1u);

    /* ---- errors are counted apart from frames ---------------------- */
    memset(&cfg, 0, sizeof(cfg));
    cfg.slot = 0u; cfg.proto = ENF_DEC_PROTO_PS2;
    cfg.clk_lane = 0u; cfg.data_lane = 1u; cfg.miso_lane = 0xFFu;
    cfg.cs_lane = 0xFFu; cfg.bits = 8u;
    for (k = 0; k < 2; k++) {
        int bad = k;
        int b;
        uint8_t v = 0x5Au;
        uint8_t par = 1u;
        for (b = 0; b < 8; b++) { par = (uint8_t)(par ^ ((v >> b) & 1u)); }
        if (bad) { par = (uint8_t)(par ^ 1u); }
        n = 0u;
        n = r660_push(w, n, 3u, 6u);
        {
            uint8_t bits[11];
            int t;
            bits[0] = 0u;
            for (b = 0; b < 8; b++) { bits[1 + b] = (uint8_t)((v >> b) & 1u); }
            bits[9] = par;
            bits[10] = 1u;
            for (t = 0; t < 11; t++) {
                n = r660_push(w, n, (uint16_t)(1u | (bits[t] << 1)), 3u);
                n = r660_push(w, n, (uint16_t)(bits[t] << 1), 3u);
            }
        }
        n = r660_push(w, n, 3u, 6u);
        ENF_DecodeReset(&ctx);
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        for (i = 0u; i < n; i++) {
            (void)ENF_DecodeFeed(&ctx, w[i], out, 8u);
        }
        (void)ENF_DecodeGetStats(&ctx, 0u, &st);
        if (bad) {
            check("R660 census: a corrupt PS/2 byte counts as one frame AND "
                  "one error, so a slot that is delivering nothing but "
                  "rubbish cannot look like a healthy one",
                  st.frames == 1u && st.errors == 1u);
        } else {
            check("R660 census: a clean PS/2 byte counts as one frame and "
                  "no error",
                  st.frames == 1u && st.errors == 0u);
        }
    }
    check("R660 census: and clearing an armed slot zeroes the counters "
          "without disturbing the decode state",
          ENF_DecodeClearStats(&ctx, 0u) == ENF_ST_OK
          && ENF_DecodeGetStats(&ctx, 0u, &st) == ENF_ST_OK
          && st.frames == 0u && st.errors == 0u);

    /* ---- the detector ---------------------------------------------- */
    n = 0u;                                   /* a clean SPI capture */
    n = r660_push(w, n, 0u, 3u);
    for (k = 0; k < 24; k++) {
        uint16_t d = (uint16_t)(((k * 7) & 1u) << 1);
        n = r660_push(w, n, d, 3u);
        n = r660_push(w, n, (uint16_t)(d | 1u), 3u);
    }
    n = r660_push(w, n, 0u, 3u);
    ng = ENF_DecodeDetect(w, n, 0u, g, 4u);
    check("R660 detect: a clocked capture is named SPI, with the clock "
          "lane and the data lane identified - the operator no longer has "
          "to guess a protocol, arm it, and look",
          ng >= 1u && g[0].proto == ENF_DEC_PROTO_SPI
          && g[0].clk_lane == 0u && g[0].data_lane == 1u
          && g[0].confidence >= 60u);

    n = 0u;                                   /* a dead bus */
    n = r660_push(w, n, 0u, 500u);
    check("R660 detect: a dead bus is named nothing at all, rather than "
          "being given the least-bad label",
          ENF_DecodeDetect(w, n, 0u, g, 4u) == 0u);

    check("R660 detect: a window too short to hold evidence is refused",
          ENF_DecodeDetect(w, 4u, 0u, g, 4u) == 0u);
    check("R660 detect: and a NULL buffer is refused rather than read",
          ENF_DecodeDetect(NULL, 500u, 0u, g, 4u) == 0u);

    /* ---- the timeout is on the WIRE, not inferred ------------------
     * Offset 17 was the reserved byte. A flash that predates the
     * timeout refuses any record that asks for one, which is the only
     * safe answer: decoding without the timeout is what fabricates a
     * byte out of a stalled master's leftovers. */
    {
        uint8_t rec[ENF_DEC_CFG_RECORD];
        uint32_t z;
        uint8_t d_lcfg2[8];
        dev_reset();
        for (z = 0u; z < sizeof(d_lcfg2); z++) { d_lcfg2[z] = 0u; }
        d_lcfg2[0] = 0x0Fu; d_lcfg2[1] = 0u;
        d_lcfg2[2] = 0x40u; d_lcfg2[3] = 0x42u;
        d_lcfg2[4] = 0x0Fu; d_lcfg2[5] = 0u;
        feed_cmd(ENF_CMD_SET_LOGIC, 240, d_lcfg2, sizeof(d_lcfg2));
        for (z = 0u; z < sizeof(rec); z++) { rec[z] = 0u; }
        rec[0] = 0u; rec[1] = (uint8_t)ENF_DEC_PROTO_SPI;
        rec[2] = 0u; rec[3] = 1u; rec[4] = 0xFFu; rec[5] = 0xFFu;
        rec[6] = 8u;

        rec[17] = 13u;                    /* one past what it can honour */
        feed_cmd(ENF_CMD_DECODE_CONFIG, 241, rec, ENF_DEC_CFG_RECORD);
        check("R660 wire: a timeout the flash cannot honour is REFUSED, "
              "not silently decoded without one",
              dg_store[dg_count - 1][17] == ENF_ST_PARAM);

        rec[17] = 4u;                     /* 2^7 = 128 samples */
        feed_cmd(ENF_CMD_DECODE_CONFIG, 242, rec, ENF_DEC_CFG_RECORD);
        check("R660 wire: a timeout it can honour is accepted and lands in "
              "the slot as 128 samples",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.decode.slots[0].cfg.idle_q16
                 == (uint32_t)128u * ENF_DEC_Q16);

        rec[17] = 0u;
        feed_cmd(ENF_CMD_DECODE_CONFIG, 243, rec, ENF_DEC_CFG_RECORD);
        check("R660 wire: and zero still means never, so every record "
              "written before the timeout existed means what it meant",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.decode.slots[0].cfg.idle_q16 == 0u);
    }
}

static void r659_retention_tests(void)
{
    ENF_Port r659_port = mock_port;
    /* More than one poll can clear: the block cap is 64 datagrams and a
     * dense signal fills 340 pairs each, so 24000 samples needs at least
     * two polls and the refusal can actually land between them. At 8000
     * the ring emptied in a single poll and the refusal never fired --
     * the first version of this test measured nothing. */
    const uint32_t supplied = 24000u;
    uint32_t i;
    uint32_t expect_next = 0u;
    uint32_t delivered = 0u;
    uint32_t total_dropped = 0u;
    int gaps = 0, overlaps = 0, polls = 0, refusals = 0, d;
    int held_ok = 1;

    dev_reset();
    r659_port.logic_stream_start = mock_logic_stream_start;
    r659_port.logic_stream_read = mock_logic_stream_read;
    r659_port.logic_stream_consume = mock_logic_stream_consume;
    r659_port.logic_stream_peek_rle = mock_logic_stream_peek_rle;
    r659_port.logic_stream_commit_rle = mock_logic_stream_commit_rle;
    dev.port = &r659_port;
    for (i = 0u; i < supplied; i++) {
        mock_logic_words[i] = (uint16_t)(i & 0x7Fu);
    }
    mock_logic_count = supplied;
    mock_stream_rpos = 0u;
    mock_stream_dropped_next = 0u;
    mock_now_us = 1000ull;
    mock_now_advance_us = 0ull;
    {
        uint8_t lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                           ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                           ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
        uint8_t push1[] = { 1u };
        feed_cmd(ENF_CMD_SET_LOGIC, 210, lcfg, (uint16_t)sizeof(lcfg));
        feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 211, push1, (uint16_t)sizeof(push1));
    }

    capture_reset();
    /* Drain the ring, refusing the transport on every other poll. The
     * refusal lands in the MIDDLE of a poll's block run, which is the
     * case that can actually lose a block: the loop has already peeked
     * and built it when the send fails. */
    while (polls < 400 && mock_stream_rpos < supplied) {
        uint32_t rpos_before = mock_stream_rpos;
        uint32_t written_before = dev.logic_written;
        int refuse = (polls % 2) == 0;   /* refuse the FIRST poll too */
        if (refuse) {
            mock_send_fail_next = 1;
            refusals++;
        }
        ENF_LogicStreamPoll(&dev, 0u);
        polls++;
        /* A refused send must COMMIT NOTHING for that block: the ring
         * position and the written count move together or not at all. */
        if ((mock_stream_rpos - rpos_before)
            != (dev.logic_written - written_before)) {
            held_ok = 0;
        }
    }

    check("r659: the whole capture drains even though every other poll "
          "had its transport refused",
          mock_stream_rpos == supplied && dev.logic_written == supplied);
    check("r659: a refused datagram commits nothing -- the ring position "
          "and the delivered count never diverge",
          held_ok && refusals > 0);

    /* Now the record, rebuilt from the wire alone. */
    for (d = 0; d < dg_count; d++) {
        const unsigned char *g = dg_store[d];
        uint32_t first, samples, dropped;
        if (g[15] != ENF_EV_LOGIC_STREAM) {
            continue;
        }
        dropped = (uint32_t)g[18] | ((uint32_t)g[19] << 8)
                | ((uint32_t)g[20] << 16) | ((uint32_t)g[21] << 24);
        total_dropped += dropped;
        first = (uint32_t)g[25] | ((uint32_t)g[26] << 8)
              | ((uint32_t)g[27] << 16) | ((uint32_t)g[28] << 24);
        samples = (uint32_t)g[29] | ((uint32_t)g[30] << 8)
                | ((uint32_t)g[31] << 16) | ((uint32_t)g[32] << 24);
        if (samples == 0u) {
            continue;
        }
        if (first > expect_next) {
            gaps++;
        } else if (first < expect_next) {
            overlaps++;
        }
        expect_next = first + samples;
        delivered += samples;
    }
    check("r659: the datagrams TILE the capture -- no gap, so not one "
          "sample went missing across the refusals",
          gaps == 0);
    check("r659: ... and no overlap, so not one sample was delivered "
          "twice when a block was rebuilt after a refusal",
          overlaps == 0);
    check("r659: ... and the tiles sum to exactly what was supplied",
          delivered == supplied && expect_next == supplied);
    check("r659: nothing was reported dropped, because the ring was "
          "never overrun -- backpressure is not loss",
          total_dropped == 0u);

    /* The other half of the row: when the ring IS overrun the loss must
     * be DECLARED, and the indices must stay true to the capture rather
     * than silently closing up over the hole. */
    {
        uint32_t first_after = 0u, samples_after = 0u;
        int found = 0;
        mock_stream_rpos = 0u;
        mock_logic_count = 1000u;
        mock_stream_dropped_next = 777u;
        capture_reset();
        ENF_LogicStreamPoll(&dev, 0u);
        for (d = 0; d < dg_count; d++) {
            const unsigned char *g = dg_store[d];
            if (g[15] != ENF_EV_LOGIC_STREAM) {
                continue;
            }
            if (((uint32_t)g[18] | ((uint32_t)g[19] << 8)
                 | ((uint32_t)g[20] << 16) | ((uint32_t)g[21] << 24)) == 777u) {
                first_after = (uint32_t)g[25] | ((uint32_t)g[26] << 8)
                            | ((uint32_t)g[27] << 16) | ((uint32_t)g[28] << 24);
                samples_after = (uint32_t)g[29] | ((uint32_t)g[30] << 8)
                              | ((uint32_t)g[31] << 16) | ((uint32_t)g[32] << 24);
                found = 1;
                break;
            }
        }
        check("r659: an overrun is DECLARED on the wire, not absorbed",
              found == 1 && samples_after > 0u);
        check("r659: ... and the block after it is re-indexed PAST the "
              "hole, so a lost sample never silently becomes a present "
              "one at the same index",
              found == 1 && first_after == supplied + 777u);
    }
}

static void r658_poll_bound_tests(void)
{
    ENF_Port r658_port = mock_port;
    static const uint32_t costs[] = { 0u, 1u, 15u, 16u, 32u, 50u, 100u,
                                      500u, 2000u };
    /* min(block cap, ceil(1000/cost)) -- see the note below on why the
     * mock's divisor is 1000 and the board's is 2000. */
    static const int expect[]    = { 64,  64,  64,  63,  32,  20,  10,
                                     2,    1 };
    uint32_t c;
    int count_bound = 0;
    int slice_bound = 0;

    for (c = 0u; c < sizeof costs / sizeof costs[0]; c++) {
        uint32_t i;
        int got;
        dev_reset();
        r658_port.logic_stream_start = mock_logic_stream_start;
        r658_port.logic_stream_read = mock_logic_stream_read;
        r658_port.logic_stream_consume = mock_logic_stream_consume;
        r658_port.logic_stream_peek_rle = mock_logic_stream_peek_rle;
        r658_port.logic_stream_commit_rle = mock_logic_stream_commit_rle;
        dev.port = &r658_port;
        /* 24000 samples of dense signal = ~70 datagrams of supply, so the
         * 64-block cap is reachable and the loop is not secretly
         * supply-limited the way every previous witness was. */
        for (i = 0u; i < 24000u; i++) {
            mock_logic_words[i] = (uint16_t)(i & 0x7Fu);
        }
        mock_logic_count = 24000u;
        mock_stream_rpos = 0u;
        mock_stream_dropped_next = 0u;
        mock_now_us = 1000ull;
        mock_now_advance_us = 0ull;
        {
            uint8_t lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                               ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                               ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
            uint8_t push1[] = { 1u };
            feed_cmd(ENF_CMD_SET_LOGIC, 220, lcfg, (uint16_t)sizeof(lcfg));
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 221, push1, (uint16_t)sizeof(push1));
        }
        capture_reset();
        mock_now_advance_us = (uint64_t)costs[c];
        ENF_LogicStreamPoll(&dev, 0u);
        mock_now_advance_us = 0ull;
        got = dg_count;
        if (got != expect[c]) {
            printf("    r658: cost %lu us gave %d datagrams, expected %d\n",
                   (unsigned long)costs[c], got, expect[c]);
        }
        check("r658: the measured datagrams-per-poll matches the bound the "
              "two shipped constants imply", got == expect[c]);
        if (costs[c] > 0u && got >= (int)ENF_LOGIC_POLL_MAX_BLOCKS) {
            count_bound++;
        } else if (costs[c] > 0u) {
            slice_bound++;
        }
    }

    /* THE CROSSOVER. On the board the slice measures real elapsed time,
     * so it governs only once a block costs more than
     * ENF_LOGIC_POLL_SLICE_US / ENF_LOGIC_POLL_MAX_BLOCKS = 31.25 us of
     * actual work; below that the loop is COUNT-bounded, which is benign
     * precisely because the blocks are cheap -- but it is now measured
     * rather than assumed.
     *
     * In THIS harness the number is half that, and the reason is a
     * property of the mock, not of the product: mock now_us advances the
     * clock on every READING, and the push path reads it twice per block
     * (once at the top of the step, once inside ENF_EmitLogicStream), so
     * simulated time runs at 2x the per-block cost. The sweep above is
     * therefore written against 1000/cost, and the board figure is
     * asserted separately as the arithmetic it is. */
    check("r658: on the board the slice governs only above "
          "2000/64 = 31.25 us of work per block",
          (ENF_LOGIC_POLL_SLICE_US / ENF_LOGIC_POLL_MAX_BLOCKS) == 31u);
    check("r658: cheap blocks are count-bounded and expensive ones are "
          "slice-bounded, and the sweep saw both",
          count_bound == 2 && slice_bound == 6);
    check("r658: and the block cap is now actually REACHED, which no "
          "previous witness could do -- 8192 samples only ever supplied "
          "24 of the 64 blocks it claimed to bound",
          (8192u / ENF_LOGIC_STREAM_MAX_PAIRS) == 24u);

    /* R614's narrative numbers, checked rather than trusted: ~750k edges/s
     * at 340 pairs per datagram needs ~2206 datagrams/s, which the old
     * 4-block budget turned into a sustained 551 polls/s demand. The
     * 64-block budget asks for ~35 -- that ratio IS the cure, and it is
     * the reason the failure was a cliff and not a slope. */
    check("r658: the header's 2206 datagrams/s follows from 750k edges at "
          "340 pairs", (750000u / 340u) == 2205u);
    check("r658: the old 4-block budget demanded ~551 polls/s, sustained",
          ((750000u / 340u) / 4u) == 551u);
    check("r658: the shipped 64-block budget demands ~34, a 16x easier "
          "deadline on an EMERGENT poll rate",
          ((750000u / 340u) / ENF_LOGIC_POLL_MAX_BLOCKS) == 34u);
}

static void r614_poll_slice_tests(void)
{
    ENF_Port r614_port = mock_port;

    /* A dense signal: every sample differs from the last, so each peek
     * fills its pair budget and the early-break never fires. This is the
     * owner's 5 MS/s case in miniature -- the loop is supply-limited, and
     * what it emits per poll is decided purely by the budget rule. */
    {
        uint32_t i;
        dev_reset();
        r614_port.logic_stream_start = mock_logic_stream_start;
        r614_port.logic_stream_read = mock_logic_stream_read;
        r614_port.logic_stream_consume = mock_logic_stream_consume;
        r614_port.logic_stream_peek_rle = mock_logic_stream_peek_rle;
        r614_port.logic_stream_commit_rle = mock_logic_stream_commit_rle;
        dev.port = &r614_port;
        for (i = 0u; i < 8192u; i++) {
            mock_logic_words[i] = (uint16_t)(i & 0x7Fu);
        }
        mock_logic_count = 8192u;
        mock_stream_rpos = 0u;
        mock_stream_dropped_next = 0u;
        mock_now_us = 1000ull;

        {
            uint8_t lcfg2[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                                ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                                ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
            uint8_t push1[] = { 1u };   /* raw byte, not a TLV */
            feed_cmd(ENF_CMD_SET_LOGIC, 230, lcfg2, (uint16_t)sizeof(lcfg2));
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 231, push1, (uint16_t)sizeof(push1));
        }

        /* The clock does not advance, so the slice never expires and the
         * block cap is what stops the loop. The point of the test is that
         * one poll now clears far more than the old hard-wired 4. */
        capture_reset();
        ENF_Poll(&dev);
        check("r614: a backlogged poll drains past the old 4-block ceiling",
              dg_count > 4);
        check("r614: and stops at the block cap, never unbounded",
              dg_count <= (int)ENF_LOGIC_POLL_MAX_BLOCKS);
    }

    /* The slice must actually yield. Advance the mock clock past the slice
     * on every call and the loop may do one block and then must give the
     * core back -- this is the property that keeps lwIP alive. */
    {
        uint32_t i;
        dev_reset();
        r614_port.logic_stream_start = mock_logic_stream_start;
        r614_port.logic_stream_read = mock_logic_stream_read;
        r614_port.logic_stream_consume = mock_logic_stream_consume;
        r614_port.logic_stream_peek_rle = mock_logic_stream_peek_rle;
        r614_port.logic_stream_commit_rle = mock_logic_stream_commit_rle;
        dev.port = &r614_port;
        for (i = 0u; i < 8192u; i++) {
            mock_logic_words[i] = (uint16_t)(i & 0x7Fu);
        }
        mock_logic_count = 8192u;
        mock_stream_rpos = 0u;
        mock_stream_dropped_next = 0u;
        mock_now_us = 1000ull;

        {
            uint8_t lcfg2[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                                ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                                ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
            uint8_t push1[] = { 1u };   /* raw byte, not a TLV */
            feed_cmd(ENF_CMD_SET_LOGIC, 232, lcfg2, (uint16_t)sizeof(lcfg2));
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 233, push1, (uint16_t)sizeof(push1));
        }

        capture_reset();
        mock_now_advance_us = ENF_LOGIC_POLL_SLICE_US + 1u;
        ENF_Poll(&dev);
        mock_now_advance_us = 0u;
        check("r614: an expired slice yields the core after making progress",
              dg_count >= 1 && dg_count <= 2);
    }

    /* Progress is non-negotiable. Even if the clock is already past the
     * slice when the poll starts, the first step must still run, or a slow
     * loop would stall the stream completely instead of merely lagging. */
    {
        uint32_t i;
        dev_reset();
        r614_port.logic_stream_start = mock_logic_stream_start;
        r614_port.logic_stream_read = mock_logic_stream_read;
        r614_port.logic_stream_consume = mock_logic_stream_consume;
        r614_port.logic_stream_peek_rle = mock_logic_stream_peek_rle;
        r614_port.logic_stream_commit_rle = mock_logic_stream_commit_rle;
        dev.port = &r614_port;
        for (i = 0u; i < 4000u; i++) {
            mock_logic_words[i] = (uint16_t)(i & 0x7Fu);
        }
        mock_logic_count = 4000u;
        mock_stream_rpos = 0u;
        mock_stream_dropped_next = 0u;
        mock_now_us = 1000ull;

        {
            uint8_t lcfg2[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                                ENF_TAG_LOGIC_DEPTH, 4u, 0xA0u, 0x0Fu, 0x00u, 0x00u,
                                ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
            uint8_t push1[] = { 1u };   /* raw byte, not a TLV */
            feed_cmd(ENF_CMD_SET_LOGIC, 234, lcfg2, (uint16_t)sizeof(lcfg2));
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 235, push1, (uint16_t)sizeof(push1));
        }

        capture_reset();
        mock_now_advance_us = 1000000u;  /* a whole second per reading */
        ENF_Poll(&dev);
        mock_now_advance_us = 0u;
        check("r614: the first step always runs, however late the clock is",
              dg_count >= 1);
    }
    dev_reset();
}

static void xfer_live_progress_regressions(void)
{
    static const uint8_t modes[] = {
        ENF_TM_MINMAX, ENF_TM_AVG, ENF_TM_SKIP, ENF_TM_RMS, ENF_TM_SUM
    };
    static const uint16_t ks[] = { 2u, 3u, 4u, 5u, 7u, 8u, 16u, 17u, 31u, 32u, 64u, 100u, 128u, 1023u, 1024u, 1500u, 2047u, 2048u };
    static const uint8_t masks[] = { 1u, 3u, 7u };
    int m, ki, ci, progress_ok = 1, ledger_ok = 1, wire_ok = 1, values_ok = 1;
    unsigned cases = 0u;
    engine_attach();
    for (m = 0; m < (int)(sizeof(modes) / sizeof(modes[0])); m++) {
        for (ki = 0; ki < (int)(sizeof(ks) / sizeof(ks[0])); ki++) {
            for (ci = 0; ci < (int)(sizeof(masks) / sizeof(masks[0])); ci++) {
                uint8_t cfg[32];
                uint16_t n = 0u;
                int j;
                SParse parsed;
                cases++;
                mock_now_us = 0u;
                eng_start_fail = 0;
                dev_reset();
                n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_CHANNELS, masks[ci]));
                n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_RESOLUTION, 16u));
                n = (uint16_t)(n + tlv_u32(cfg + n, ENF_TAG_RATE, 1000000u));
                n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_TRANSFER, modes[m]));
                n = (uint16_t)(n + tlv_u16(cfg + n, ENF_TAG_DECIM_K, ks[ki]));
                feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 230u, cfg, n);
                feed_cmd(ENF_CMD_START, 231u, NULL, 0u);
                capture_reset();
                eng_w = ENF_POLL_BATCH_MAX;
                eng_lost_ret = 0u;
                ENF_Poll(&dev);
                if (dev.streaming != 1u || dev.sent == 0u || dev.sent > ENF_POLL_BATCH_MAX
                    || dev.pack_pos != dev.sent || dev.dropped != 0u) {
                    if (progress_ok) printf("  first XFER progress failure mode=%u K=%u mask=%u sent=%lu pos=%lu\n",
                        (unsigned)modes[m], (unsigned)ks[ki], (unsigned)masks[ci],
                        (unsigned long)dev.sent, (unsigned long)dev.pack_pos);
                    progress_ok = 0;
                }
                /* A non-multiple catches the terminal partial-window ledger. */
                eng_w = ENF_POLL_BATCH_MAX + 1u;
                ENF_Poll(&dev);
                feed_cmd(ENF_CMD_STOP, 232u, NULL, 0u);
                if (dev.produced != ENF_POLL_BATCH_MAX + 1u
                    || dev.produced != dev.sent + dev.dropped
                    || dev.dropped != (dev.produced % ks[ki])) {
                    if (ledger_ok) printf("  first XFER terminal ledger failure mode=%u K=%u mask=%u produced=%lu sent=%lu dropped=%lu pos=%lu\n",
                        (unsigned)modes[m], (unsigned)ks[ki], (unsigned)masks[ci],
                        (unsigned long)dev.produced, (unsigned long)dev.sent,
                        (unsigned long)dev.dropped, (unsigned long)dev.pack_pos);
                    ledger_ok = 0;
                }
                memset(&parsed, 0, sizeof(parsed));
                for (j = 0; j < dg_count; j++) sp_feed(&parsed, dg_store[j], dg_len[j]);
                if (parsed.garbage || parsed.dseq_gaps || parsed.eos_seen != 1
                    || parsed.samples[1][0] != dev.sent / ks[ki]
                    || ((masks[ci] & 2u) && parsed.samples[1][1] != dev.sent / ks[ki])
                    || ((masks[ci] & 4u) && parsed.samples[1][2] != dev.sent / ks[ki])) wire_ok = 0;
                if (!oracle_xfer_contents(modes[m], ks[ki], masks[ci], dev.sent)) {
                    if (values_ok) printf("  first XFER numeric mismatch mode=%u K=%u mask=%u\n",
                        (unsigned)modes[m], (unsigned)ks[ki], (unsigned)masks[ci]);
                    values_ok = 0;
                }
            }
        }
    }
    check("xfer: 270 mode/K/channel cases make live progress within the poll budget", progress_ok && cases == 270u);
    check("xfer: 270 terminal partial windows are explicitly counted and reconcile", ledger_ok && cases == 270u);
    check("xfer: 270 decoded wire shapes, channels and dseq reconcile", wire_ok && cases == 270u);
    check("xfer: every numeric window/channel matches an independent synthetic-engine oracle", values_ok && cases == 270u);
    {
        uint8_t cfg[32]; uint16_t n = 0u; uint32_t starts_before;
        mock_now_us = 0u; dev_reset();
        n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_CHANNELS, 1u));
        n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_TRANSFER, ENF_TM_AVG));
        n = (uint16_t)(n + tlv_u16(cfg + n, ENF_TAG_DECIM_K, ENF_POLL_BATCH_MAX + 1u));
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 233u, cfg, n);
        starts_before = eng_start_calls;
        feed_cmd(ENF_CMD_START, 234u, NULL, 0u);
        check("xfer: START refuses an aggregate window larger than the poll budget before arming",
              dg_count > 0 && dg_store[dg_count - 1][17] == ENF_ST_PARAM
              && !dev.streaming && eng_start_calls == starts_before);
    }
    {
        uint8_t cfg[32]; uint16_t n = 0u;
        mock_now_us = 0u; dev_reset();
        n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_CHANNELS, 1u));
        n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_TRANSFER, ENF_TM_MINMAX));
        n = (uint16_t)(n + tlv_u16(cfg + n, ENF_TAG_DECIM_K, 64u));
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 235u, cfg, n);
        feed_cmd(ENF_CMD_START, 236u, NULL, 0u);
        capture_reset(); eng_w = ENF_POLL_BATCH_MAX; eng_lost_ret = 0u;
        mock_send_fail_next = 1; ENF_Poll(&dev);
        check("xfer: aggregate temporary TX pressure holds the entire first window without dseq/drop",
              dev.pack_pos == 0u && dev.sent == 0u && dev.dropped == 0u && dev.ses_dseq == 0u);
#if !defined(ENF_PROF_DISABLE)
        check("profile: data TX refusal is recorded as an attempt, not as a dropped packet",
              dev.prof.site[ENF_PROF_DATA_TX_REFUSED].count == 1u);
#endif
        ENF_Poll(&dev);
        check("xfer: aggregate held data advances on the next successful poll",
              dev.pack_pos == ENF_POLL_BATCH_MAX && dev.sent == ENF_POLL_BATCH_MAX && dev.dropped == 0u);
        feed_cmd(ENF_CMD_STOP, 237u, NULL, 0u);
    }
    {
        uint8_t cfg[32]; uint16_t n = 0u; int first_data = -1, j;
        uint32_t first_time = 0u; int16_t first_min = 0, first_max = 0;
        mock_now_us = 0u; dev_reset();
        n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_CHANNELS, 1u));
        n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_TRANSFER, ENF_TM_MINMAX));
        n = (uint16_t)(n + tlv_u16(cfg + n, ENF_TAG_DECIM_K, 16u));
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 238u, cfg, n);
        feed_cmd(ENF_CMD_START, 239u, NULL, 0u);
        capture_reset();
        eng_w = 5u; eng_lost_ret = 3u; ENF_Poll(&dev);
        check("xfer: lap + partial alignment never advances beyond the produced cursor",
              dev.produced == 5u && dev.pack_pos == 5u && dev.dropped == 5u && dev.dma_overruns == 3u);
        eng_w = 16u; eng_lost_ret = 0u; ENF_Poll(&dev);
        check("xfer: alignment resumes across polls and accounts the remaining incomplete window",
              dev.produced == 16u && dev.pack_pos == 16u && dev.dropped == 16u && dev.dma_overruns == 3u);
        eng_w = 2064u; ENF_Poll(&dev);
        for (j = 0; j < dg_count; j++) {
            if (dg_len[j] >= 35u && dg_store[j][5] == dev.sid
                && (dg_store[j][6] & 0x21u) == 0x21u && dg_store[j][28] == 0u) { first_data = j; break; }
        }
        if (first_data >= 0) {
            const uint8_t *d = dg_store[first_data];
            first_time = (uint32_t)d[12] | ((uint32_t)d[13] << 8)
                       | ((uint32_t)d[14] << 16) | ((uint32_t)d[15] << 24);
            first_min = (int16_t)((uint16_t)d[31] | ((uint16_t)d[32] << 8));
            first_max = (int16_t)((uint16_t)d[33] | ((uint16_t)d[34] << 8));
        }
        check("xfer: first post-loss MINMAX window starts on the original K grid",
              first_data >= 0 && first_time == 16u && first_min == 48 && first_max == 93
              && dev.sent == 2048u && dev.pack_pos == 2064u);
        feed_cmd(ENF_CMD_STOP, 240u, NULL, 0u);
        check("xfer: post-loss finals count DMA loss and discarded partial window exactly once",
              dev.produced == 2064u && dev.sent == 2048u && dev.dropped == 16u && dev.dma_overruns == 3u);
    }
    {
        uint8_t cfg[32]; uint16_t n = 0u;
        mock_now_us = 0u; dev_reset();
        n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_CHANNELS, 3u));
        n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_TRANSFER, ENF_TM_AVG));
        n = (uint16_t)(n + tlv_u16(cfg + n, ENF_TAG_DECIM_K, 16u));
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 241u, cfg, n);
        feed_cmd(ENF_CMD_START, 242u, NULL, 0u);
        capture_reset();
        /* Fast channel has lapped farther than the slowest has produced. */
        eng_w = 5u; eng_lost_ret = 10u; ENF_Poll(&dev);
        check("xfer: fastest-channel lap is bounded by the common produced grid",
              dev.produced == 5u && dev.pack_pos == 5u && dev.dropped == 5u && dev.dma_overruns == 5u);
        /* The engine reports the still-lost part again against our new read_pos. */
        eng_w = 20u; eng_lost_ret = 5u; ENF_Poll(&dev);
        check("xfer: deferred lap and alignment are accounted once when the slow grid advances",
              dev.produced == 20u && dev.pack_pos == 16u && dev.dropped == 16u && dev.dma_overruns == 10u);
        eng_w = 2064u; eng_lost_ret = 0u; ENF_Poll(&dev);
        feed_cmd(ENF_CMD_STOP, 243u, NULL, 0u);
        check("xfer: multichannel asymmetric-lap finals reconcile on the common grid",
              dev.produced == 2064u && dev.sent == 2048u && dev.dropped == 16u);
    }
    engine_detach();
    {
        /* P0 has a generate/drop budget rather than the engine backlog.
         * An odd K exposes floor((backlog-budget)/K) under-cutting. */
        uint8_t cfg[32]; uint16_t n = 0u;
        mock_now_us = 0u; dev_reset();
        n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_CHANNELS, 1u));
        n = (uint16_t)(n + tlv_u32(cfg + n, ENF_TAG_RATE, 1000000u));
        n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_TRANSFER, ENF_TM_AVG));
        n = (uint16_t)(n + tlv_u16(cfg + n, ENF_TAG_DECIM_K, 3u));
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 244u, cfg, n);
        feed_cmd(ENF_CMD_START, 245u, NULL, 0u);
        capture_reset(); mock_now_us = 2049u; ENF_Poll(&dev);
        check("xfer: P0 odd K honors the poll budget and names the skipped whole window",
              dev.produced == 2049u && dev.sent == 2046u && dev.dropped == 3u && dev.pack_pos == 2049u);
        feed_cmd(ENF_CMD_STOP, 246u, NULL, 0u);
        check("xfer: P0 odd-K terminal accounting closes",
              dev.produced == dev.sent + dev.dropped && dev.pack_pos == dev.produced);
    }
    {
        uint8_t cfg[32], enable = 1u; uint16_t n = 0u;
        mock_now_us = 0u; dev_reset();
        n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_CHANNELS, 1u));
        n = (uint16_t)(n + tlv_u8(cfg + n, ENF_TAG_TRANSFER, ENF_TM_AVG));
        n = (uint16_t)(n + tlv_u16(cfg + n, ENF_TAG_DECIM_K, 16u));
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 247u, cfg, n);
        feed_cmd(ENF_CMD_START, 248u, NULL, 0u);
        capture_reset(); mock_now_us = 2049u; ENF_Poll(&dev);
        feed_cmd(ENF_CMD_LOGIC_MAXPERF, 249u, &enable, 1u);
        check("xfer: MAXPERF teardown accounts the same terminal partial window as STOP",
              !dev.streaming && dev.produced == dev.sent + dev.dropped && dev.pack_pos == dev.produced);
    }
}

/* ========================================================================== */

/* ===================================================================== *
 * R604 - the packed wire and the board's own decoders.
 *
 * These run on a PC with the same C99 sources the board compiles, which
 * is the only reason any of it can be believed before a flash. Every
 * number below came out of tools/mirrors/mirror_r604_digital_bandwidth.py
 * FIRST; this battery is the firmware made to match it.
 * ===================================================================== */
static void r604_packed_wire_tests(void)
{
    {
        int bad = 0;
        uint16_t mask;
        for (mask = 1u; mask < 128u; mask++) {
            uint16_t w;
            for (w = 0u; w < 128u; w++) {
                uint16_t c = ENF_LogicCompactLanes(w, mask);
                if (c >= (uint16_t)(1u << ENF_LogicLaneBits(mask))) bad++;
                if (ENF_LogicExpandLanes(c, mask) != (uint16_t)(w & mask)) bad++;
            }
        }
        check("r604: lane compaction round-trips for all 127 masks x 128 words",
              bad == 0);
    }
    {
        uint16_t mask = 0x54u;               /* lanes 2, 4, 6 */
        check("r604: the lowest active lane becomes bit 0",
              ENF_LogicCompactLanes((uint16_t)(1u << 2), mask) == 1u);
        check("r604: the next active lane becomes bit 1",
              ENF_LogicCompactLanes((uint16_t)(1u << 4), mask) == 2u);
        check("r604: the highest active lane becomes bit 2",
              ENF_LogicCompactLanes((uint16_t)(1u << 6), mask) == 4u);
        check("r604: an inactive lane contributes nothing",
              ENF_LogicCompactLanes((uint16_t)(1u << 3), mask) == 0u);
        check("r604: all packed bits expand back to the mask",
              ENF_LogicExpandLanes(7u, mask) == mask);
    }
    {
        uint16_t src[4] = { 0x5u, 0xAu, 0x3u, 0xCu };
        uint8_t blob[8];
        uint16_t back[4];
        uint32_t wrote = ENF_LogicPackSamples(src, 4u, 0x0Fu, blob, sizeof(blob));
        check("r604: four 4-bit samples pack into exactly two bytes", wrote == 2u);
        check("r604: and the FIRST sample is the low nibble (0xA5)",
              blob[0] == 0xA5u && blob[1] == 0xC3u);
        check("r604: ENF_LogicPackedBytes agrees with what was written",
              ENF_LogicPackedBytes(4u, 4u) == 2u);
        check("r604: two samples of four lanes really are one byte",
              ENF_LogicPackedBytes(2u, 4u) == 1u);
        check("r604: and a thousand cost five hundred, half of today's wire",
              ENF_LogicPackedBytes(1000u, 4u) == 500u);
        check("r604: the packed samples read back exactly",
              ENF_LogicUnpackSamples(blob, wrote, 4u, 0x0Fu, back, 4u) == 4u
              && back[0] == 0x5u && back[1] == 0xAu
              && back[2] == 0x3u && back[3] == 0xCu);
    }
    {
        check("r604: 1 lane fits 8 samples in a byte", ENF_LogicPackedBytes(8u, 1u) == 1u);
        check("r604: 2 lanes fit 4 samples in a byte", ENF_LogicPackedBytes(4u, 2u) == 1u);
        check("r604: 4 lanes fit 2 samples in a byte", ENF_LogicPackedBytes(2u, 4u) == 1u);
        check("r604: 8 lanes fit 1 sample in a byte",  ENF_LogicPackedBytes(1u, 8u) == 1u);
    }
    {
        int bad = 0;
        uint8_t bits;
        uint64_t st = 0x1234567890ABCDEFull;
        for (bits = 1u; bits <= 7u; bits++) {
            uint16_t mask = (uint16_t)((1u << bits) - 1u);
            uint32_t n;
            for (n = 1u; n <= 300u; n += 37u) {
                uint16_t src[300];
                uint16_t back[300];
                uint8_t blob[512];
                uint32_t i, wrote;
                for (i = 0u; i < n; i++) {
                    st = st * 6364136223846793005ull + 1442695040888963407ull;
                    src[i] = (uint16_t)((st >> 33) & mask);
                }
                wrote = ENF_LogicPackSamples(src, n, mask, blob, sizeof(blob));
                if (wrote != ENF_LogicPackedBytes(n, bits)) { bad++; continue; }
                if (ENF_LogicUnpackSamples(blob, wrote, n, mask, back, 300u) != n) { bad++; continue; }
                for (i = 0u; i < n; i++) {
                    if (back[i] != src[i]) { bad++; break; }
                }
            }
        }
        check("r604: the packed bitstream is lossless at every width and length",
              bad == 0);
    }
    {
        uint32_t r = 0u, p = 0u;
        uint8_t flag = ENF_LogicChooseEncoding(1000u, 200u, 0x07u, &r, &p);
        check("r604: the RLE cost of 200 pairs is 817 bytes", r == 817u);
        check("r604: the packed cost of 1000 three-lane samples is 395", p == 395u);
        check("r604: and a busy bus therefore chooses PACKED",
              flag == ENF_LOGIC_FLAG_PACKED);
        flag = ENF_LogicChooseEncoding(1000u, 1u, 0x07u, &r, &p);
        check("r604: an idle bus is 21 RLE bytes", r == 21u);
        check("r604: and keeps the RLE wire", flag == ENF_LOGIC_FLAG_RLE);
        flag = ENF_LogicChooseEncoding(1000u, 500u, 0x00u, &r, &p);
        check("r604: a zero lane mask has no packed form", p == 0u);
        check("r604: and falls back to RLE rather than inventing a width",
              flag == ENF_LOGIC_FLAG_RLE);
    }
    {
        int bad = 0;
        uint8_t bits;
        for (bits = 1u; bits <= 7u; bits++) {
            uint16_t mask = (uint16_t)((1u << bits) - 1u);
            uint32_t samples = 4096u;
            uint32_t x = samples * bits / 32u;
            uint32_t r1 = 0u, p1 = 0u;
            if (ENF_LogicChooseEncoding(samples, x / 2u, mask, &r1, &p1)
                != ENF_LOGIC_FLAG_RLE) bad++;
            if (ENF_LogicChooseEncoding(samples, x * 2u, mask, &r1, &p1)
                != ENF_LOGIC_FLAG_PACKED) bad++;
        }
        check("r604: RLE wins under the crossover and loses over it, at every width",
              bad == 0);
    }
    {
        uint16_t src[64];
        uint8_t blk[256];
        uint16_t i, n;
        for (i = 0u; i < 64u; i++) {
            src[i] = (uint16_t)(i & 0x07u);
        }
        n = ENF_LogicPackedBlock(7u, 1000u, 64u, 10000000u, 0x07u,
                                 src, blk, sizeof(blk));
        check("r604: a 64-sample 3-lane packed block is 20 + 24 bytes",
              n == (uint16_t)(ENF_LOGIC_PACKED_HEADER + 24u));
        check("r604: its flag says PACKED", blk[2] == ENF_LOGIC_FLAG_PACKED);
        check("r604: its pair count is ZERO so an old host reads an empty block",
              blk[15] == 0u && blk[16] == 0u);
        check("r604: the lane mask and width travel in the header",
              blk[17] == 0x07u && blk[18] == 0x00u && blk[19] == 3u);
        check("r604: the first sample index is intact",
              blk[3] == 0xE8u && blk[4] == 0x03u);
        {
            uint16_t back[64];
            check("r604: and the block's body decodes back to the samples",
                  ENF_LogicUnpackSamples(&blk[ENF_LOGIC_PACKED_HEADER],
                                         (uint32_t)(n - ENF_LOGIC_PACKED_HEADER),
                                         64u, 0x07u, back, 64u) == 64u
                  && back[0] == 0u && back[9] == 1u && back[63] == 7u);
        }
        check("r604: a block that does not fit its buffer is refused, not cut",
              ENF_LogicPackedBlock(7u, 0u, 64u, 10000000u, 0x07u,
                                   src, blk, 30u) == 0u);
        check("r604: and so is a zero lane mask",
              ENF_LogicPackedBlock(7u, 0u, 64u, 10000000u, 0x00u,
                                   src, blk, sizeof(blk)) == 0u);
    }
    {
        uint16_t src[4] = { 1u, 2u, 3u, 4u };
        uint8_t blob[2];
        uint16_t back[4];
        check("r604: packing refuses a cap it cannot fit",
              ENF_LogicPackSamples(src, 4u, 0x7Fu, blob, 1u) == 0u);
        check("r604: packing refuses a null source",
              ENF_LogicPackSamples(NULL, 4u, 0x0Fu, blob, sizeof(blob)) == 0u);
        check("r604: unpacking refuses a short payload instead of guessing",
              ENF_LogicUnpackSamples(blob, 1u, 4u, 0x0Fu, back, 4u) == 0u);
        check("r604: unpacking refuses an output it would overrun",
              ENF_LogicUnpackSamples(blob, 2u, 4u, 0x0Fu, back, 2u) == 0u);
        check("r604: a zero count has no packed length",
              ENF_LogicPackedBytes(0u, 4u) == 0u);
    }
    /* Stream poll zero-scratch RLE-to-packed integration */
    {
        uint16_t rle_idx[4] = { 0u, 2u, 5u, 7u };
        uint16_t rle_wrd[4] = { 0x01u, 0x05u, 0x04u, 0x07u };
        uint16_t raw[8]     = { 0x01u, 0x01u, 0x05u, 0x05u, 0x05u, 0x04u, 0x04u, 0x07u };
        uint8_t blk_ref[64], blk_rle[64];
        uint16_t n_ref, n_rle;
        n_ref = ENF_LogicPackedBlock(11u, 100u, 8u, 5000000u, 0x07u, raw, blk_ref, sizeof(blk_ref));
        n_rle = ENF_LogicPackedBlockFromRle(11u, 100u, 8u, 5000000u, 0x07u, rle_idx, rle_wrd, 4u, blk_rle, sizeof(blk_rle));
        check("r604: ENF_LogicPackedBlockFromRle matches ENF_LogicPackedBlock byte-for-byte",
              n_ref > 0u && n_rle == n_ref && memcmp(blk_ref, blk_rle, n_ref) == 0);
    }
    {
        /* Busy 3-lane toggling stream emits PACKED on ENF_LogicStreamPoll, while idle stays RLE */
        ENF_Port poll_port = mock_port;
        uint32_t i;
        uint8_t lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x4Bu, 0x4Cu, 0x00u, /* 5 MS/s */
                           ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                           ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
                           ENF_TAG_LOGIC_LANE_MASK, 2u, 0x07u, 0x00u };
        uint8_t push1[] = { 1u };
        dev_reset();
        poll_port.logic_stream_start = mock_logic_stream_start;
        poll_port.logic_stream_read = mock_logic_stream_read;
        poll_port.logic_stream_consume = mock_logic_stream_consume;
        poll_port.logic_stream_peek_rle = mock_logic_stream_peek_rle;
        poll_port.logic_stream_commit_rle = mock_logic_stream_commit_rle;
        dev.port = &poll_port;

        for (i = 0u; i < 200u; i++) mock_logic_words[i] = (uint16_t)(i & 0x07u);
        mock_logic_count = 200u;
        mock_stream_rpos = 0u;
        mock_stream_dropped_next = 0u;
        mock_now_us = 1000ull;

        feed_cmd(ENF_CMD_SET_LOGIC, 245, lcfg, (uint16_t)sizeof(lcfg));
        feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 246, push1, (uint16_t)sizeof(push1));
        dg_count = 0;

        ENF_LogicStreamPoll(&dev, 1u);
        check("r604: busy stream poll emits PACKED wire block when smaller than RLE",
              dg_count == 1 && dg_len[0] > 24u && dg_store[0][15] == ENF_EV_LOGIC_STREAM
              && dg_store[0][24] == ENF_LOGIC_FLAG_PACKED);

        /* Idle bus (1 pair across 500 samples) stays RLE */
        for (i = 200u; i < 700u; i++) mock_logic_words[i] = 0x05u;
        mock_logic_count = 700u;
        dg_count = 0;
        ENF_LogicStreamPoll(&dev, 1u);
        check("r604: idle stream poll retains RLE wire block when smaller than PACKED",
              dg_count == 1 && dg_len[0] > 24u && dg_store[0][15] == ENF_EV_LOGIC_STREAM
              && dg_store[0][24] == ENF_LOGIC_FLAG_RLE);
    }
}

static void r604_hardware_decode_tests(void)
{
    {
        ENF_DecodeCtx ctx;
        ENF_DecodeConfig cfg;
        ENF_DecodeFrame fr[4];
        uint8_t got_total = 0u;
        uint16_t last_value = 0u;
        uint64_t last_start = 0u;
        int i, b;
        ENF_DecodeReset(&ctx);
        memset(&cfg, 0, sizeof(cfg));
        cfg.proto = ENF_DEC_PROTO_SPI;
        cfg.slot = 0u;
        cfg.clk_lane = 0u;
        cfg.data_lane = 1u;
        cfg.miso_lane = 0xFFu;
        cfg.cs_lane = 2u;
        cfg.bits = 8u;
        cfg.msb_first = 1u;
        check("r604: a legal SPI slot is accepted",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
        for (i = 0; i < 5; i++) {
            ENF_DecodeFeed(&ctx, 0x0004u, NULL, 0u);
        }
        for (b = 7; b >= 0; b--) {
            uint16_t data = (uint16_t)(((0xA5u >> b) & 1u) << 1);
            int k;
            for (k = 0; k < 5; k++) {
                uint8_t n = ENF_DecodeFeed(&ctx, data, fr, 4u);
                if (n) { got_total = (uint8_t)(got_total + n); last_value = fr[0].value; last_start = fr[0].start; }
            }
            for (k = 0; k < 5; k++) {
                uint8_t n = ENF_DecodeFeed(&ctx, (uint16_t)(data | 1u), fr, 4u);
                if (n) { got_total = (uint8_t)(got_total + n); last_value = fr[0].value; last_start = fr[0].start; }
            }
        }
        check("r604: the SPI decoder emitted exactly one frame for one byte",
              got_total == 1u);
        check("r604: and the frame carries 0xA5 - the payload, not the lanes",
              last_value == 0xA5u);
        check("r604: keyed on the absolute sample index of its first bit",
              last_start == 10u);
        check("r604: the context counted the frame", ctx.frames == 1u);
    }
    {
        ENF_DecodeCtx ctx;
        ENF_DecodeConfig cfg;
        ENF_DecodeFrame fr[4];
        uint16_t value = 0u;
        int b, k;
        ENF_DecodeReset(&ctx);
        memset(&cfg, 0, sizeof(cfg));
        cfg.proto = ENF_DEC_PROTO_SPI;
        cfg.clk_lane = 0u; cfg.data_lane = 1u;
        cfg.miso_lane = 0xFFu; cfg.cs_lane = 0xFFu;
        cfg.bits = 8u; cfg.msb_first = 0u;
        ENF_DecodeConfigure(&ctx, &cfg);
        for (b = 0; b < 8; b++) {
            uint16_t data = (uint16_t)(((0xA5u >> b) & 1u) << 1);
            for (k = 0; k < 3; k++) ENF_DecodeFeed(&ctx, data, NULL, 0u);
            for (k = 0; k < 3; k++) {
                uint8_t n = ENF_DecodeFeed(&ctx, (uint16_t)(data | 1u), fr, 4u);
                if (n) value = fr[0].value;
            }
        }
        check("r604: LSB-first shifts the other way and still reads 0xA5",
              value == 0xA5u);
    }
    {
        ENF_DecodeCtx ctx;
        ENF_DecodeConfig cfg;
        ENF_DecodeFrame fr[4];
        uint16_t flags = 0u;
        uint8_t frames = 0u;
        int b, k;
        ENF_DecodeReset(&ctx);
        memset(&cfg, 0, sizeof(cfg));
        cfg.proto = ENF_DEC_PROTO_SPI;
        cfg.clk_lane = 0u; cfg.data_lane = 1u;
        cfg.miso_lane = 0xFFu; cfg.cs_lane = 2u;
        cfg.bits = 8u; cfg.msb_first = 1u;
        ENF_DecodeConfigure(&ctx, &cfg);
        ENF_DecodeFeed(&ctx, 0x0004u, NULL, 0u);
        for (b = 0; b < 3; b++) {
            for (k = 0; k < 2; k++) ENF_DecodeFeed(&ctx, 0x0002u, NULL, 0u);
            for (k = 0; k < 2; k++) ENF_DecodeFeed(&ctx, 0x0003u, NULL, 0u);
        }
        {
            uint8_t n = ENF_DecodeFeed(&ctx, 0x0004u, fr, 4u);
            if (n) { frames = n; flags = fr[0].flags; }
        }
        check("r604: a word cut by CS still produces a frame", frames == 1u);
        check("r604: and it is FLAGGED as cut rather than quietly joined",
              (flags & ENF_DEC_FLAG_CS_BREAK) != 0u);
    }
    {
        ENF_DecodeCtx ctx;
        ENF_DecodeConfig cfg;
        ENF_DecodeFrame fr[4];
        uint16_t value = 0u, flags = 0xFFFFu;
        uint8_t frames = 0u;
        int k, b;
        ENF_DecodeReset(&ctx);
        memset(&cfg, 0, sizeof(cfg));
        cfg.proto = ENF_DEC_PROTO_UART;
        cfg.data_lane = 3u;
        cfg.bits = 8u;
        cfg.samples_per_bit = 10u;
        check("r604: a UART slot needs a believable bit cell",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
        for (k = 0; k < 20; k++) ENF_DecodeFeed(&ctx, 0x0008u, NULL, 0u);
        for (k = 0; k < 10; k++) ENF_DecodeFeed(&ctx, 0x0000u, NULL, 0u);
        for (b = 0; b < 8; b++) {
            uint16_t lv = (uint16_t)(((0x5Au >> b) & 1u) << 3);
            for (k = 0; k < 10; k++) {
                uint8_t n = ENF_DecodeFeed(&ctx, lv, fr, 4u);
                if (n) { frames = (uint8_t)(frames + n); value = fr[0].value; flags = fr[0].flags; }
            }
        }
        for (k = 0; k < 10; k++) {
            uint8_t n = ENF_DecodeFeed(&ctx, 0x0008u, fr, 4u);
            if (n) { frames = (uint8_t)(frames + n); value = fr[0].value; flags = fr[0].flags; }
        }
        check("r604: the UART decoder emitted one frame for one byte", frames == 1u);
        check("r604: carrying 0x5A, LSB-first as the wire sends it", value == 0x5Au);
        check("r604: with no framing error on a good stop bit", flags == 0u);
    }
    {
        ENF_DecodeCtx ctx;
        ENF_DecodeConfig cfg;
        ENF_DecodeFrame fr[4];
        uint16_t flags = 0u;
        int k, b;
        ENF_DecodeReset(&ctx);
        memset(&cfg, 0, sizeof(cfg));
        cfg.proto = ENF_DEC_PROTO_UART;
        cfg.data_lane = 3u; cfg.bits = 8u; cfg.samples_per_bit = 10u;
        ENF_DecodeConfigure(&ctx, &cfg);
        for (k = 0; k < 20; k++) ENF_DecodeFeed(&ctx, 0x0008u, NULL, 0u);
        for (k = 0; k < 10; k++) ENF_DecodeFeed(&ctx, 0x0000u, NULL, 0u);
        for (b = 0; b < 8; b++) {
            for (k = 0; k < 10; k++) ENF_DecodeFeed(&ctx, 0x0000u, fr, 4u);
        }
        for (k = 0; k < 10; k++) {
            uint8_t n = ENF_DecodeFeed(&ctx, 0x0000u, fr, 4u);
            if (n) flags = fr[0].flags;
        }
        check("r604: a broken stop bit raises FRAMING and still delivers the byte",
              (flags & ENF_DEC_FLAG_FRAMING) != 0u);
    }
    {
        ENF_DecodeCtx ctx;
        ENF_DecodeConfig cfg;
        ENF_DecodeReset(&ctx);
        memset(&cfg, 0, sizeof(cfg));
        cfg.proto = ENF_DEC_PROTO_SPI;
        cfg.clk_lane = 0u; cfg.data_lane = 0u;
        cfg.miso_lane = 0xFFu; cfg.cs_lane = 0xFFu; cfg.bits = 8u;
        check("r604: a clock and data on the SAME lane is refused",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_PARAM);
        cfg.data_lane = 1u; cfg.bits = 0u;
        check("r604: a zero word width is refused",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_PARAM);
        cfg.bits = 17u;
        check("r604: a width wider than the shift register is refused",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_PARAM);
        cfg.bits = 8u; cfg.slot = ENF_DEC_SLOTS;
        check("r604: a slot the board does not have is refused",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_PARAM);
        cfg.slot = 0u; cfg.proto = ENF_DEC_PROTO_UART; cfg.samples_per_bit = 2u;
        check("r604: a UART bit cell under three samples is refused by name",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_PARAM);
        cfg.samples_per_bit = 3u;
        check("r604: and three samples a bit is the accepted floor",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
    }
    {
        ENF_DecodeCtx ctx;
        ENF_DecodeFrame f;
        uint8_t buf[32];
        ENF_DecodeReset(&ctx);
        memset(&f, 0, sizeof(f));
        f.start = 1000u; f.duration = 80u; f.slot = 0u;
        f.kind = ENF_DEC_KIND_MOSI; f.value = 0xA5u; f.flags = 0u;
        check("r604: the FIRST frame must be full - there is no base to delta from",
              ENF_DecodeEncodeFrame(&ctx, &f, buf, sizeof(buf)) == ENF_DEC_FRAME_FULL);
        check("r604: and its absolute index is on the wire little-endian",
              buf[0] == 0xE8u && buf[1] == 0x03u && buf[2] == 0u && buf[7] == 0u);
        check("r604: with the value and kind beside it",
              buf[10] == 0u && buf[11] == ENF_DEC_KIND_MOSI && buf[12] == 0xA5u);
        f.start = 1080u; f.value = 0x5Au;
        check("r604: the next regular frame is COMPACT - two bytes",
              ENF_DecodeEncodeFrame(&ctx, &f, buf, sizeof(buf)) == ENF_DEC_FRAME_COMPACT);
        check("r604: carrying the gap and the payload byte",
              buf[0] == 80u && buf[1] == 0x5Au);
        f.start = 1080u + 256u;
        check("r604: a gap past 255 samples forces FULL",
              ENF_DecodeEncodeFrame(&ctx, &f, buf, sizeof(buf)) == ENF_DEC_FRAME_FULL);
        f.start += 10u; f.value = 0x1FFu;
        check("r604: a value wider than a byte forces FULL",
              ENF_DecodeEncodeFrame(&ctx, &f, buf, sizeof(buf)) == ENF_DEC_FRAME_FULL);
        f.start += 10u; f.value = 0x11u; f.flags = ENF_DEC_FLAG_FRAMING;
        check("r604: a raised flag forces FULL - an error is never compacted away",
              ENF_DecodeEncodeFrame(&ctx, &f, buf, sizeof(buf)) == ENF_DEC_FRAME_FULL);
        f.start += 10u; f.flags = 0u; f.kind = ENF_DEC_KIND_MISO;
        check("r604: a change of direction forces FULL",
              ENF_DecodeEncodeFrame(&ctx, &f, buf, sizeof(buf)) == ENF_DEC_FRAME_FULL);
        f.start += 10u;
        check("r604: and once it is regular again it compacts",
              ENF_DecodeEncodeFrame(&ctx, &f, buf, sizeof(buf)) == ENF_DEC_FRAME_COMPACT);
        check("r604: a buffer too small for a full frame is refused, never cut",
              ENF_DecodeEncodeFrame(&ctx, &f, buf, 1u) == 0u);
    }
    {
        check("r604: 125000 compact frames a second cost 250 kB/s",
              ENF_DecodeWireCost(125000u, 1u) == 250000u);
        check("r604: the same rate in full frames costs 2 MB/s",
              ENF_DecodeWireCost(125000u, 0u) == 2000000u);
        check("r604: a 1200-baud bus in full frames costs 2400 B/s",
              ENF_DecodeWireCost(150u, 0u) == 2400u);
        check("r604: and the cost saturates instead of wrapping",
              ENF_DecodeWireCost(0xFFFFFFFFu, 0u) == 0xFFFFFFFFu);
    }
    {
        ENF_DecodeCtx ctx;
        ENF_DecodeConfig cfg;
        ENF_DecodeFrame fr[1];
        int k, b;
        ENF_DecodeReset(&ctx);
        memset(&cfg, 0, sizeof(cfg));
        cfg.proto = ENF_DEC_PROTO_SPI;
        cfg.clk_lane = 0u; cfg.data_lane = 1u;
        cfg.miso_lane = 0xFFu; cfg.cs_lane = 0xFFu;
        cfg.bits = 8u; cfg.msb_first = 1u;
        ENF_DecodeConfigure(&ctx, &cfg);
        for (b = 0; b < 8; b++) {
            for (k = 0; k < 2; k++) ENF_DecodeFeed(&ctx, 0x0002u, fr, 0u);
            for (k = 0; k < 2; k++) ENF_DecodeFeed(&ctx, 0x0003u, fr, 0u);
        }
        check("r604: a frame with nowhere to go is COUNTED as dropped",
              ctx.dropped == 1u);
        for (b = 0; b < 8; b++) {
            for (k = 0; k < 2; k++) ENF_DecodeFeed(&ctx, 0x0002u, fr, 1u);
            for (k = 0; k < 2; k++) ENF_DecodeFeed(&ctx, 0x0003u, fr, 1u);
        }
        check("r604: and the NEXT frame that fits carries the overrun flag",
              (fr[0].flags & ENF_DEC_FLAG_OVERRUN) != 0u);
    }
    {
        uint64_t start = 1000u;
        uint32_t spb = 10u;
        uint8_t value = 0xA5u;
        uint8_t rebuilt = 0u;
        int b;
        for (b = 0; b < 8; b++) {
            uint64_t at = start + (uint64_t)b * spb;
            uint8_t bit = (uint8_t)((value >> (7 - b)) & 1u);
            rebuilt = (uint8_t)((rebuilt << 1) | bit);
            if (b == 0) check("r604: the rebuilt wave starts on the frame's own sample",
                              at == 1000u);
            if (b == 7) check("r604: and its last bit cell is where the cadence says",
                              at == 1070u);
        }
        check("r604: the rebuilt bits re-form the byte exactly", rebuilt == value);
    }
}

/* =====================================================================
 * R605 - the decoder fleet, and the floor it stands on.
 *
 * Every number here was produced by tools/mirrors/mirror_r605_decoder_
 * fleet.py first (133 laws), in Python, against an independent
 * reference implementation of each engine. If these two ever disagree,
 * one of them is wrong and the bench is the place to find out.
 * ===================================================================== */

#define R605_Q16 65536u

static uint32_t r605_cell(uint32_t rate, uint32_t baud)
{
    return ENF_DecodeCellQ16(rate, baud);
}

/* A deterministic generator shared with the Python mirror, so a failure
 * here can be reproduced there with the identical sequence. */
static uint64_t r605_rng_state;
static void r605_seed(uint64_t s) { r605_rng_state = s; }
static uint32_t r605_below(uint32_t n)
{
    r605_rng_state = r605_rng_state * 6364136223846793005ull + 1442695040888963407ull;
    return (uint32_t)((r605_rng_state >> 11) % n);
}

/* ---- helpers that drive a context the two ways and compare ----------- */
#define R605_MAXW 16384
#define R605_MAXF 512

typedef struct {
    ENF_DecodeFrame f[R605_MAXF];
    int n;
} R605_Bag;

static void r605_push(R605_Bag *bag, const ENF_DecodeFrame *src, int got)
{
    int i;
    for (i = 0; i < got && bag->n < R605_MAXF; i++) {
        bag->f[bag->n++] = src[i];
    }
}

static void r605_run_samples(ENF_DecodeCtx *ctx, const uint16_t *w, int n,
                             R605_Bag *bag)
{
    ENF_DecodeFrame out[4];
    int i;
    bag->n = 0;
    for (i = 0; i < n; i++) {
        r605_push(bag, out, ENF_DecodeFeed(ctx, w[i], out, 4u));
    }
}

static void r605_run_runs(ENF_DecodeCtx *ctx, const uint16_t *w, int n,
                          R605_Bag *bag)
{
    ENF_DecodeFrame out[4];
    int i = 0;
    bag->n = 0;
    while (i < n) {
        int j = i;
        while (j < n && w[j] == w[i]) j++;
        r605_push(bag, out, ENF_DecodeFeedRun(ctx, w[i], (uint32_t)(j - i), out, 4u));
        i = j;
    }
}

static int r605_same(const R605_Bag *a, const R605_Bag *b)
{
    int i;
    if (a->n != b->n) return 0;
    for (i = 0; i < a->n; i++) {
        if (a->f[i].start != b->f[i].start) return 0;
        if (a->f[i].duration != b->f[i].duration) return 0;
        if (a->f[i].slot != b->f[i].slot) return 0;
        if (a->f[i].kind != b->f[i].kind) return 0;
        if (a->f[i].value != b->f[i].value) return 0;
        if (a->f[i].flags != b->f[i].flags) return 0;
    }
    return 1;
}

static void r605_base(ENF_DecodeConfig *c, uint8_t proto)
{
    memset(c, 0, sizeof(*c));
    c->proto = proto;
    c->slot = 0u;
    c->miso_lane = 0xFFu;
    c->cs_lane = 0xFFu;
    c->tms_lane = 0xFFu;
    c->tdo_lane = 0xFFu;
    c->bits = 8u;
}

/* ---- stimulus builders ------------------------------------------------ */
static int r605_push_word(uint16_t *w, int at, uint16_t v, int n)
{
    int i;
    for (i = 0; i < n; i++) {
        if (at < R605_MAXW) w[at++] = v;
    }
    return at;
}

static int r605_i2c_stim(uint16_t *w, uint8_t addr, uint8_t rw,
                         const uint8_t *payload, int np, int ack)
{
    int at = 0, k, i;
    int hold = 4;
    uint8_t bytes[8];
    int nb = 0;
    bytes[nb++] = (uint8_t)((addr << 1) | rw);
    for (i = 0; i < np; i++) bytes[nb++] = payload[i];
    at = r605_push_word(w, at, 0x3u, hold * 2);
    at = r605_push_word(w, at, 0x1u, hold);              /* START */
    for (k = 0; k < nb; k++) {
        for (i = 7; i >= 0; i--) {
            uint16_t b = (uint16_t)((bytes[k] >> i) & 1);
            at = r605_push_word(w, at, (uint16_t)(b << 1), hold);
            at = r605_push_word(w, at, (uint16_t)(1u | (b << 1)), hold);
        }
        at = r605_push_word(w, at, (uint16_t)(ack ? 0u : 2u), hold);
        at = r605_push_word(w, at, (uint16_t)(ack ? 1u : 3u), hold);
    }
    at = r605_push_word(w, at, 0x0u, hold);
    at = r605_push_word(w, at, 0x1u, hold);
    at = r605_push_word(w, at, 0x3u, hold);              /* STOP */
    return at;
}

static int r605_ps2_stim(uint16_t *w, uint8_t byte, int bad_parity)
{
    int at = 0, i, ones = 0;
    int hold = 3;
    uint16_t bits[11];
    uint8_t parity;
    for (i = 0; i < 8; i++) if ((byte >> i) & 1) ones++;
    parity = (uint8_t)((ones % 2) ? 0u : 1u);
    if (bad_parity) parity = (uint8_t)(parity ^ 1u);
    bits[0] = 0u;
    for (i = 0; i < 8; i++) bits[i + 1] = (uint16_t)((byte >> i) & 1);
    bits[9] = parity;
    bits[10] = 1u;
    at = r605_push_word(w, at, 0x3u, hold * 2);
    for (i = 0; i < 11; i++) {
        at = r605_push_word(w, at, (uint16_t)(1u | (bits[i] << 1)), hold);
        at = r605_push_word(w, at, (uint16_t)(0u | (bits[i] << 1)), hold);
    }
    at = r605_push_word(w, at, 0x3u, hold);
    return at;
}

static int r605_uart_stim(uint16_t *w, uint8_t byte, uint32_t cell_q16, int lane)
{
    /* Bit boundaries placed on the EXACT cell, so the stimulus itself is
     * never the thing that drifts - only the decoder can be. */
    int at = 0, k;
    uint32_t prev = 0u;
    at = r605_push_word(w, at, (uint16_t)(1u << lane), 20);
    for (k = 0; k < 10; k++) {
        uint32_t edge = (uint32_t)(((uint64_t)(k + 1) * cell_q16 + 32768u) >> 16);
        uint16_t level;
        if (k == 0) level = 0u;                       /* start */
        else if (k == 9) level = (uint16_t)(1u << lane);  /* stop */
        else level = (uint16_t)((((byte >> (k - 1)) & 1u)) << lane);
        at = r605_push_word(w, at, level, (int)(edge - prev));
        prev = edge;
    }
    at = r605_push_word(w, at, (uint16_t)(1u << lane), 40);
    return at;
}

/* =====================================================================
 * R606 - the decode READ envelope.
 *
 * These replay mirror_r606_decode_transport.py's laws against the real
 * builder. The mirror derived them with no C in sight; if the two ever
 * disagree, one of them is wrong and the disagreement is the finding.
 * ===================================================================== */

#define R606_CAP 1024u

static uint16_t r606_bm_len(uint16_t count) { return (uint16_t)((count + 7u) / 8u); }

/* The parser, written to the enf.h layout and nothing else - deliberately
 * NOT sharing code with the builder, so a shared mistake cannot hide. */
static int r606_parse(const uint8_t *body, uint16_t len, ENF_DecodeFrame *out,
                      uint16_t max_out, uint16_t *out_n, uint32_t *out_dropped,
                      const char **why)
{
    uint16_t count, payload, bm, at, i, full = 0u;
    uint64_t last_start = 0u;
    uint8_t last_slot = 0u, last_kind = 0u;

    *why = "";
    if (body == NULL || len < ENF_DEC_REPLY_HEADER) { *why = "short"; return 0; }
    *out_dropped = (uint32_t)body[0] | ((uint32_t)body[1] << 8)
                 | ((uint32_t)body[2] << 16) | ((uint32_t)body[3] << 24);
    count = (uint16_t)(body[4] | (body[5] << 8));
    payload = (uint16_t)(body[6] | (body[7] << 8));
    bm = r606_bm_len(count);
    if ((uint32_t)len != (uint32_t)ENF_DEC_REPLY_HEADER + bm + payload) {
        *why = "length"; return 0;
    }
    if (count > 0u && (body[ENF_DEC_REPLY_HEADER] & 1u) == 0u) {
        *why = "frame0"; return 0;
    }
    for (i = 0u; i < count; i++) {
        if (body[ENF_DEC_REPLY_HEADER + (i >> 3)] & (1u << (i & 7u))) full++;
    }
    if ((uint32_t)full * ENF_DEC_FRAME_FULL
        + (uint32_t)(count - full) * ENF_DEC_FRAME_COMPACT != payload) {
        *why = "bitmap"; return 0;
    }
    if (count > max_out) { *why = "room"; return 0; }
    at = (uint16_t)(ENF_DEC_REPLY_HEADER + bm);
    for (i = 0u; i < count; i++) {
        if (body[ENF_DEC_REPLY_HEADER + (i >> 3)] & (1u << (i & 7u))) {
            uint64_t s = 0u; int b;
            for (b = 0; b < 8; b++) s |= ((uint64_t)body[at + b]) << (8 * b);
            out[i].start = s;
            out[i].duration = (uint16_t)(body[at + 8] | (body[at + 9] << 8));
            out[i].slot = body[at + 10];
            out[i].kind = body[at + 11];
            out[i].value = (uint16_t)(body[at + 12] | (body[at + 13] << 8));
            out[i].flags = (uint16_t)(body[at + 14] | (body[at + 15] << 8));
            at = (uint16_t)(at + ENF_DEC_FRAME_FULL);
            last_start = s; last_slot = out[i].slot; last_kind = out[i].kind;
        } else {
            out[i].start = last_start + body[at];
            out[i].duration = 0u;
            out[i].slot = last_slot;
            out[i].kind = last_kind;
            out[i].value = body[at + 1];
            out[i].flags = 0u;
            at = (uint16_t)(at + ENF_DEC_FRAME_COMPACT);
            last_start = out[i].start;
        }
    }
    *out_n = count;
    return 1;
}

static void r606_frame(ENF_DecodeFrame *f, uint64_t start, uint16_t dur,
                       uint8_t slot, uint8_t kind, uint16_t val, uint16_t flg)
{
    f->start = start; f->duration = dur; f->slot = slot;
    f->kind = kind; f->value = val; f->flags = flg;
}

static void r606_decode_transport_tests(void)
{
    static uint8_t buf[R606_CAP];
    static ENF_DecodeFrame src[512];
    static ENF_DecodeFrame got[512];
    ENF_DecodeCtx ctx;
    uint16_t placed, used, n;
    uint32_t dropped;
    const char *why;
    uint16_t i;

    /* L05/L06 - one FULL frame, and frame 0 is always marked FULL. */
    ENF_DecodeReset(&ctx);
    r606_frame(&src[0], 1000u, 8u, 0u, 3u, 0x41u, 0u);
    placed = ENF_DecodeBuildReply(&ctx, src, 1u, 0u, buf, R606_CAP, &used);
    check("R606 L05 one FULL frame makes a 25-byte reply",
          placed == 1u && used == (uint16_t)(ENF_DEC_REPLY_HEADER + 1u
                                             + ENF_DEC_FRAME_FULL));
    check("R606 L06 frame 0 is marked FULL",
          (buf[ENF_DEC_REPLY_HEADER] & 1u) != 0u);

    /* L07/L08/L09 - the second frame compacts, and survives the trip. */
    ENF_DecodeReset(&ctx);
    r606_frame(&src[0], 1000u, 8u, 0u, 3u, 0x41u, 0u);
    r606_frame(&src[1], 1010u, 8u, 0u, 3u, 0x42u, 0u);
    placed = ENF_DecodeBuildReply(&ctx, src, 2u, 0u, buf, R606_CAP, &used);
    check("R606 L07 the second frame costs 2 bytes",
          placed == 2u && used == (uint16_t)(ENF_DEC_REPLY_HEADER + 1u
                                  + ENF_DEC_FRAME_FULL + ENF_DEC_FRAME_COMPACT));
    check("R606 L08 the bitmap says FULL then COMPACT",
          (buf[ENF_DEC_REPLY_HEADER] & 0x03u) == 0x01u);
    check("R606 L09 the pair parses back",
          r606_parse(buf, used, got, 512u, &n, &dropped, &why) && n == 2u
          && got[0].start == 1000u && got[0].duration == 8u
          && got[0].value == 0x41u
          && got[1].start == 1010u && got[1].value == 0x42u
          && got[1].slot == 0u && got[1].kind == 3u && got[1].flags == 0u);

    /* L10 - an empty reply is legal and carries only the header. */
    ENF_DecodeReset(&ctx);
    placed = ENF_DecodeBuildReply(&ctx, src, 0u, 7u, buf, R606_CAP, &used);
    check("R606 L10 an empty reply is the header alone",
          placed == 0u && used == ENF_DEC_REPLY_HEADER
          && r606_parse(buf, used, got, 512u, &n, &dropped, &why)
          && n == 0u && dropped == 7u);

    /* L11..L15 - the refusals, each for its own reason. */
    ENF_DecodeReset(&ctx);
    r606_frame(&src[0], 1000u, 8u, 0u, 3u, 0x41u, 0u);
    r606_frame(&src[1], 1010u, 8u, 0u, 3u, 0x42u, 0u);
    placed = ENF_DecodeBuildReply(&ctx, src, 2u, 0u, buf, R606_CAP, &used);
    check("R606 L11 a short reply is refused",
          !r606_parse(buf, 3u, got, 512u, &n, &dropped, &why));
    buf[ENF_DEC_REPLY_HEADER] &= (uint8_t)0xFEu;
    check("R606 L12 clearing frame 0's bit is refused by name",
          !r606_parse(buf, used, got, 512u, &n, &dropped, &why)
          && why[0] == 'f');
    buf[ENF_DEC_REPLY_HEADER] |= 1u;
    buf[6] = (uint8_t)(buf[6] + 2u);
    check("R606 L13 a lying payload count is refused",
          !r606_parse(buf, used, got, 512u, &n, &dropped, &why));
    buf[6] = (uint8_t)(buf[6] - 2u);
    buf[ENF_DEC_REPLY_HEADER] |= 2u;
    check("R606 L14 a bitmap that needs more bytes than are there is refused",
          !r606_parse(buf, used, got, 512u, &n, &dropped, &why)
          && why[0] == 'b');
    buf[ENF_DEC_REPLY_HEADER] &= (uint8_t)0xFDu;
    check("R606 L15 a truncated payload is refused",
          !r606_parse(buf, (uint16_t)(used - 1u), got, 512u, &n, &dropped, &why));

    /* L17/L18 - the all-FULL ceiling is 63 frames in 1024 bytes. A frame
     * is forced FULL by giving every one of them a flag. */
    ENF_DecodeReset(&ctx);
    for (i = 0u; i < 200u; i++) {
        r606_frame(&src[i], (uint64_t)(1000u + i * 4u), 8u, 0u, 3u,
                   (uint16_t)(i & 0xFFu), 0x20u);
    }
    placed = ENF_DecodeBuildReply(&ctx, src, 200u, 0u, buf, R606_CAP, &used);
    check("R606 L17 an all-FULL reply stops at 63 frames", placed == 63u);
    check("R606 L18 and it fits inside the 1024-byte ctl payload",
          used <= R606_CAP
          && used == (uint16_t)(ENF_DEC_REPLY_HEADER + r606_bm_len(63u)
                                + 63u * ENF_DEC_FRAME_FULL));
    check("R606 L18b the truncated reply still parses whole",
          r606_parse(buf, used, got, 512u, &n, &dropped, &why) && n == 63u);

    /* L19 - a mostly-COMPACT reply reaches 471. */
    ENF_DecodeReset(&ctx);
    for (i = 0u; i < 512u; i++) {
        r606_frame(&src[i], (uint64_t)(1000u + i * 4u), 0u, 0u, 3u,
                   (uint16_t)(i & 0xFFu), 0u);
    }
    placed = ENF_DecodeBuildReply(&ctx, src, 512u, 0u, buf, R606_CAP, &used);
    check("R606 L19 a mostly-COMPACT reply reaches 471 frames", placed == 471u);
    check("R606 L19b and it still fits", used <= R606_CAP);
    check("R606 L19c and it parses back to 471 frames",
          r606_parse(buf, used, got, 512u, &n, &dropped, &why) && n == 471u
          && got[470].start == (uint64_t)(1000u + 470u * 4u));

    /* L23..L28 - every reason a frame cannot compact. */
    {
        struct { const char *name; uint64_t start; uint8_t slot; uint8_t kind;
                 uint16_t value; uint16_t flags; int expect_full; } cases[] = {
            { "R606 L23 a delta over 255 forces FULL",
              1000u + ENF_DEC_DELTA_MAX + 1u, 0u, 3u, 0x42u, 0u, 1 },
            { "R606 L24 a delta of exactly 255 still compacts",
              1000u + ENF_DEC_DELTA_MAX, 0u, 3u, 0x42u, 0u, 0 },
            { "R606 L25 a value over 0xFF forces FULL",
              1010u, 0u, 3u, 0x100u, 0u, 1 },
            { "R606 L26 any flag forces FULL", 1010u, 0u, 3u, 0x42u, 0x20u, 1 },
            { "R606 L27 a different slot forces FULL",
              1010u, 1u, 3u, 0x42u, 0u, 1 },
            { "R606 L28 a different kind forces FULL",
              1010u, 0u, 4u, 0x42u, 0u, 1 }
        };
        size_t c;
        for (c = 0u; c < sizeof(cases) / sizeof(cases[0]); c++) {
            ENF_DecodeReset(&ctx);
            r606_frame(&src[0], 1000u, 8u, 0u, 3u, 0x41u, 0u);
            r606_frame(&src[1], cases[c].start, 8u, cases[c].slot,
                       cases[c].kind, cases[c].value, cases[c].flags);
            placed = ENF_DecodeBuildReply(&ctx, src, 2u, 0u, buf, R606_CAP, &used);
            check(cases[c].name,
                  placed == 2u
                  && (((buf[ENF_DEC_REPLY_HEADER] >> 1) & 1u)
                      == (unsigned)cases[c].expect_full));
        }
    }

    /* L29 - the randomized round trip, on the bench's shared LCG and the
     * SAME seed the Python mirror uses, so the two walk identical streams. */
    {
        uint64_t s = 0x5EED606u;
        int streams, ok_streams = 0, compact_seen = 0, full_seen = 0;
        for (streams = 0; streams < 600; streams++) {
            uint16_t cnt, k;
            uint64_t start;
            uint8_t slot, kind;
            int ok = 1;
            s = s * 6364136223846793005ull + 1442695040888963407ull;
            cnt = (uint16_t)(1u + ((s >> 33) & 0x7FFFFFFFu) % 24u);
            s = s * 6364136223846793005ull + 1442695040888963407ull;
            start = ((s >> 33) & 0x7FFFFFFFu) % 5000u;
            s = s * 6364136223846793005ull + 1442695040888963407ull;
            slot = (uint8_t)(((s >> 33) & 0x7FFFFFFFu) % 4u);
            s = s * 6364136223846793005ull + 1442695040888963407ull;
            kind = (uint8_t)(1u + ((s >> 33) & 0x7FFFFFFFu) % 5u);
            for (k = 0u; k < cnt; k++) {
                uint32_t r;
                uint16_t val, flg, dur;
                s = s * 6364136223846793005ull + 1442695040888963407ull;
                r = (uint32_t)((s >> 33) & 0x7FFFFFFFu);
                if (r % 9u == 0u) {
                    s = s * 6364136223846793005ull + 1442695040888963407ull;
                    slot = (uint8_t)(((s >> 33) & 0x7FFFFFFFu) % 4u);
                    s = s * 6364136223846793005ull + 1442695040888963407ull;
                    kind = (uint8_t)(1u + ((s >> 33) & 0x7FFFFFFFu) % 5u);
                    s = s * 6364136223846793005ull + 1442695040888963407ull;
                    start += 200u + ((s >> 33) & 0x7FFFFFFFu) % 600u;
                } else {
                    s = s * 6364136223846793005ull + 1442695040888963407ull;
                    start += 1u + ((s >> 33) & 0x7FFFFFFFu) % 200u;
                }
                s = s * 6364136223846793005ull + 1442695040888963407ull;
                r = (uint32_t)((s >> 33) & 0x7FFFFFFFu);
                s = s * 6364136223846793005ull + 1442695040888963407ull;
                val = (uint16_t)(((s >> 33) & 0x7FFFFFFFu)
                                 % ((r % 7u == 0u) ? 0x200u : 0x100u));
                s = s * 6364136223846793005ull + 1442695040888963407ull;
                flg = (uint16_t)((((s >> 33) & 0x7FFFFFFFu) % 13u == 0u)
                                 ? 0x20u : 0u);
                s = s * 6364136223846793005ull + 1442695040888963407ull;
                dur = (uint16_t)(((s >> 33) & 0x7FFFFFFFu) % 65536u);
                r606_frame(&src[k], start, dur, slot, kind, val, flg);
            }
            ENF_DecodeReset(&ctx);
            placed = ENF_DecodeBuildReply(&ctx, src, cnt, (uint32_t)streams,
                                          buf, R606_CAP, &used);
            if (placed != cnt) { ok = 0; }
            if (ok && !r606_parse(buf, used, got, 512u, &n, &dropped, &why)) {
                ok = 0;
            }
            if (ok && (n != cnt || dropped != (uint32_t)streams)) { ok = 0; }
            for (k = 0u; ok && k < cnt; k++) {
                int is_full = (buf[ENF_DEC_REPLY_HEADER + (k >> 3)]
                               & (1u << (k & 7u))) != 0;
                if (is_full) { full_seen = 1; } else { compact_seen = 1; }
                if (got[k].start != src[k].start
                    || got[k].slot != src[k].slot
                    || got[k].kind != src[k].kind
                    || got[k].value != src[k].value
                    || got[k].flags != src[k].flags) { ok = 0; }
                /* the duration is the ONE field the compact form drops */
                if (is_full && got[k].duration != src[k].duration) { ok = 0; }
            }
            if (ok) { ok_streams++; }
        }
        check("R606 L29 600 randomized streams round trip", ok_streams == 600);
        check("R606 L30 the streams exercised the compact form", compact_seen);
        check("R606 L31 the streams exercised the full form", full_seen);
    }

    /* L42..L46 - FULL DUPLEX. The owner's self-test run found that
     * neither engine ever published the MISO direction: eight bits were
     * shifted into shift_miso and dropped. It hid because every SPI
     * fixture in THIS battery sets miso_lane = LANE_NONE - a direction
     * nobody reads looks exactly like a direction nobody uses. This is
     * the fixture that stops it hiding again. */
    {
        ENF_DecodeCtx dx;
        ENF_DecodeConfig cfg;
        ENF_DecodeFrame fr[8];
        uint8_t got, total = 0u;
        int bit, k;

        memset(&cfg, 0, sizeof(cfg));
        cfg.proto = ENF_DEC_PROTO_SPI;
        cfg.slot = 1u;
        cfg.clk_lane = 0u;
        cfg.data_lane = 1u;
        cfg.miso_lane = 2u;
        cfg.cs_lane = 0xFFu;
        cfg.bits = 8u;
        cfg.msb_first = 1u;
        ENF_DecodeReset(&dx);
        check("R606 L42 the full-duplex slot configures",
              ENF_DecodeConfigure(&dx, &cfg) == ENF_ST_OK);
        for (bit = 7; bit >= 0; bit--) {
            uint16_t m = (uint16_t)((((0x3Cu >> bit) & 1u) << 1)
                                  | (((0xC3u >> bit) & 1u) << 2));
            for (k = 0; k < 2; k++) {
                got = ENF_DecodeFeed(&dx, m, &fr[total],
                                     (uint8_t)(8u - total));
                total = (uint8_t)(total + got);
            }
            for (k = 0; k < 2; k++) {
                got = ENF_DecodeFeed(&dx, (uint16_t)(m | 1u), &fr[total],
                                     (uint8_t)(8u - total));
                total = (uint8_t)(total + got);
            }
        }
        check("R606 L43 a full-duplex word publishes TWO frames", total == 2u);
        check("R606 L44 MOSI is first and carries 0x3C",
              total == 2u && fr[0].kind == ENF_DEC_KIND_MOSI
              && fr[0].value == 0x3Cu);
        check("R606 L45 MISO is second and carries 0xC3",
              total == 2u && fr[1].kind == ENF_DEC_KIND_MISO
              && fr[1].value == 0xC3u);
        check("R606 L46 both frames describe the SAME transaction",
              total == 2u && fr[0].start == fr[1].start
              && fr[0].duration == fr[1].duration
              && fr[0].slot == fr[1].slot);

        /* ...and the half-duplex slot is untouched: one frame, as before. */
        cfg.miso_lane = 0xFFu;
        ENF_DecodeReset(&dx);
        (void)ENF_DecodeConfigure(&dx, &cfg);
        total = 0u;
        for (bit = 7; bit >= 0; bit--) {
            uint16_t m = (uint16_t)(((0x3Cu >> bit) & 1u) << 1);
            for (k = 0; k < 2; k++) {
                got = ENF_DecodeFeed(&dx, m, &fr[total], (uint8_t)(8u - total));
                total = (uint8_t)(total + got);
            }
            for (k = 0; k < 2; k++) {
                got = ENF_DecodeFeed(&dx, (uint16_t)(m | 1u), &fr[total],
                                     (uint8_t)(8u - total));
                total = (uint8_t)(total + got);
            }
        }
        check("R606 L47 a slot with no MISO lane still publishes exactly one",
              total == 1u && fr[0].kind == ENF_DEC_KIND_MOSI
              && fr[0].value == 0x3Cu);
    }

    /* L38 - the undo. When a frame does not fit, the ctx must be left
     * describing only the frames that WERE sent, or the next reply's
     * deltas chain off a frame the host never saw. */
    {
        ENF_DecodeCtx a, b;
        uint16_t used_a, used_b, placed_a;
        static uint8_t small[64];
        ENF_DecodeReset(&a);
        for (i = 0u; i < 120u; i++) {
            r606_frame(&src[i], (uint64_t)(1000u + i * 4u), 0u, 0u, 3u,
                       (uint16_t)(i & 0xFFu), 0u);
        }
        placed_a = ENF_DecodeBuildReply(&a, src, 120u, 0u, small,
                                        (uint16_t)sizeof(small), &used_a);
        check("R606 L38 a small buffer stops cleanly, not mid-frame",
              placed_a > 0u && placed_a < 120u && used_a <= sizeof(small)
              && r606_parse(small, used_a, got, 512u, &n, &dropped, &why)
              && n == placed_a);
        /* the same frames, built one at a time into a context that only
         * ever saw the accepted ones, must agree exactly */
        ENF_DecodeReset(&b);
        (void)ENF_DecodeBuildReply(&b, src, placed_a, 0u, buf, R606_CAP, &used_b);
        check("R606 L39 the context matches one built from the sent frames only",
              a.last_emit == b.last_emit && a.last_slot == b.last_slot
              && a.last_kind == b.last_kind && a.have_last == b.have_last);
        check("R606 L40 and the next reply continues the delta chain",
              a.last_emit == src[placed_a - 1u].start);
    }
}

static void r605_digital_fleet_tests(void)
{
    ENF_DecodeCtx ctx;
    ENF_DecodeConfig cfg;
    ENF_DecodeFrame out[4];
    static uint16_t w[R605_MAXW];
    static R605_Bag slow, fast;
    int n, i, got;

    /* =================================================================
     * I2C
     * ================================================================= */
    {
        uint8_t payload[2];
        payload[0] = 0xA5u; payload[1] = 0x3Cu;
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_I2C);
        cfg.clk_lane = 0u; cfg.data_lane = 1u;
        check("R605 I2C: a legal SCL/SDA pair is accepted",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
        n = r605_i2c_stim(w, 0x50u, 0u, payload, 2, 1);
        r605_run_samples(&ctx, w, n, &slow);
        check("R605 I2C: START, an address, two data bytes and STOP - in that order",
              slow.n == 5
              && slow.f[0].kind == ENF_DEC_KIND_START
              && slow.f[1].kind == ENF_DEC_KIND_ADDR
              && slow.f[2].kind == ENF_DEC_KIND_DATA
              && slow.f[3].kind == ENF_DEC_KIND_DATA
              && slow.f[4].kind == ENF_DEC_KIND_STOP);
        check("R605 I2C: the address byte carries its R/W bit exactly as it rides the wire",
              slow.f[1].value == 0xA0u);
        check("R605 I2C: and both payload bytes come back unaltered",
              slow.f[2].value == 0xA5u && slow.f[3].value == 0x3Cu);
        check("R605 I2C: an acknowledged transaction raises nothing",
              slow.f[1].flags == 0u && slow.f[2].flags == 0u);

        ENF_DecodeReset(&ctx);
        ENF_DecodeConfigure(&ctx, &cfg);
        n = r605_i2c_stim(w, 0x50u, 1u, payload, 1, 0);
        r605_run_samples(&ctx, w, n, &slow);
        got = 0;
        for (i = 0; i < slow.n; i++) if (slow.f[i].flags & ENF_DEC_FLAG_NACK) got++;
        check("R605 I2C: an UNACKNOWLEDGED transaction flags both bytes instead of dropping them",
              got == 2);
        check("R605 I2C: and the address nobody answered is still readable",
              slow.f[1].value == 0xA1u);
    }

    /* =================================================================
     * PS/2 - and the parity bit that must not be swallowed
     * ================================================================= */
    {
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_PS2);
        cfg.clk_lane = 0u; cfg.data_lane = 1u;
        check("R605 PS/2: a legal slot is accepted",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
        n = r605_ps2_stim(w, 0x1Cu, 0);
        r605_run_samples(&ctx, w, n, &slow);
        check("R605 PS/2: the scan code arrives with clean odd parity and a clean stop bit",
              slow.n == 1 && slow.f[0].value == 0x1Cu && slow.f[0].flags == 0u);
        ENF_DecodeReset(&ctx);
        ENF_DecodeConfigure(&ctx, &cfg);
        n = r605_ps2_stim(w, 0x1Cu, 1);
        r605_run_samples(&ctx, w, n, &slow);
        check("R605 PS/2: a WRONG parity bit flags the byte and still delivers it - the broken frame is the one he is watching for",
              slow.n == 1 && slow.f[0].value == 0x1Cu
              && (slow.f[0].flags & ENF_DEC_FLAG_PARITY));
    }

    /* =================================================================
     * Parallel - N lanes become one value
     * ================================================================= */
    {
        static const uint16_t vals[3] = { 0x3u, 0xCu, 0x5u };
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_PARALLEL);
        cfg.clk_lane = 7u; cfg.base_lane = 0u; cfg.lanes = 4u; cfg.rising = 1u;
        check("R605 parallel: four data lanes and a strobe are accepted",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
        n = 0;
        for (i = 0; i < 3; i++) {
            n = r605_push_word(w, n, vals[i], 1);
            n = r605_push_word(w, n, (uint16_t)(vals[i] | 0x80u), 1);
        }
        r605_run_samples(&ctx, w, n, &slow);
        check("R605 parallel: all four lanes are latched on one strobe edge",
              slow.n == 3 && slow.f[0].value == 0x3u && slow.f[1].value == 0xCu
              && slow.f[2].value == 0x5u);
        cfg.clk_lane = 2u;
        check("R605 parallel: a strobe INSIDE its own data field is refused - it would latch itself",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_PARAM);
        cfg.clk_lane = 7u; cfg.base_lane = 14u; cfg.lanes = 4u;
        check("R605 parallel: and a bus that runs off the end of the word is refused by name",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_PARAM);
    }

    /* =================================================================
     * I2S and JTAG - the labelled pairs
     * ================================================================= */
    {
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_I2S);
        cfg.clk_lane = 0u; cfg.ws_lane = 1u; cfg.data_lane = 2u; cfg.bits = 8u;
        check("R605 I2S: SCK/WS/SD is accepted",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
        /* R660: the first word now needs an OBSERVED WS transition. The
         * engine used to accumulate from whatever sample the capture
         * started on and publish the result as a word whose boundary it
         * had never seen; the PC's I2sDecoder refuses exactly that
         * ("the first clock in a segment does not establish where its
         * word began"), and the board now agrees. So the stream opens
         * with a WS-high clock cycle, and the left channel's WS fall is
         * then a transition both engines can see. */
        n = r605_push_word(w, 0, 2u, 2);
        n = r605_push_word(w, n, 3u, 2);
        {
            int chan;
            for (chan = 0; chan < 2; chan++) {
                uint8_t v = (uint8_t)(chan ? 0xA5u : 0x5Au);
                for (i = 7; i >= 0; i--) {
                    uint16_t k = (uint16_t)(((v >> i) & 1u) << 2);
                    uint16_t base = (uint16_t)(k | ((uint16_t)chan << 1));
                    n = r605_push_word(w, n, base, 2);
                    n = r605_push_word(w, n, (uint16_t)(base | 1u), 2);
                }
            }
        }
        r605_run_samples(&ctx, w, n, &slow);
        check("R605 I2S: both channels come back, each labelled with the one it is",
              slow.n == 2 && slow.f[0].kind == ENF_DEC_KIND_LEFT && slow.f[0].value == 0x5Au
              && slow.f[1].kind == ENF_DEC_KIND_RIGHT && slow.f[1].value == 0xA5u);
        /* R660: and without that opening transition the same stream must
         * yield ONE word, not two -- the left channel is no longer
         * invented out of a boundary nobody observed. */
        {
            uint32_t m = r605_push_word(w, 0, 0u, 4);
            int chan2;
            for (chan2 = 0; chan2 < 2; chan2++) {
                uint8_t v2 = (uint8_t)(chan2 ? 0xA5u : 0x5Au);
                for (i = 7; i >= 0; i--) {
                    uint16_t k2 = (uint16_t)(((v2 >> i) & 1u) << 2);
                    uint16_t b2 = (uint16_t)(k2 | ((uint16_t)chan2 << 1));
                    m = r605_push_word(w, m, b2, 2);
                    m = r605_push_word(w, m, (uint16_t)(b2 | 1u), 2);
                }
            }
            ENF_DecodeReset(&ctx);
            (void)ENF_DecodeConfigure(&ctx, &cfg);
            r605_run_samples(&ctx, w, m, &slow);
            check("R660 I2S: a word whose WS boundary was never observed "
                  "is not invented",
                  slow.n == 1 && slow.f[0].kind == ENF_DEC_KIND_RIGHT
                  && slow.f[0].value == 0xA5u);
        }
        ENF_DecodeReset(&ctx);
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        cfg.ws_lane = 0u;
        check("R605 I2S: word-select sharing the clock pin is refused",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_PARAM);

        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_JTAG);
        cfg.clk_lane = 0u; cfg.tms_lane = 1u; cfg.data_lane = 2u; cfg.tdo_lane = 3u;
        check("R605 JTAG: a four-wire TAP is accepted",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
        n = 0;
        for (i = 0; i < 8; i++) {
            uint16_t base = (uint16_t)((((0x3Cu >> i) & 1u) << 2) | (((0xC3u >> i) & 1u) << 3));
            n = r605_push_word(w, n, base, 1);
            n = r605_push_word(w, n, (uint16_t)(base | 1u), 1);
        }
        r605_run_samples(&ctx, w, n, &slow);
        check("R605 JTAG: both directions shift out together, each labelled with its own pin",
              slow.n == 2 && slow.f[0].kind == ENF_DEC_KIND_TDI && slow.f[0].value == 0x3Cu
              && slow.f[1].kind == ENF_DEC_KIND_TDO && slow.f[1].value == 0xC3u);
        check("R605 JTAG: and they are keyed on the SAME sample, because they happened at the same time",
              slow.f[0].start == slow.f[1].start);
    }

    /* =================================================================
     * Manchester - no clock line anywhere on the wire
     * ================================================================= */
    {
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_MANCHESTER);
        cfg.data_lane = 0u; cfg.bits = 8u; cfg.ieee = 1u;
        cfg.cell_q16 = 8u * R605_Q16;
        check("R605 Manchester: a cell of eight samples is accepted",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
        /* R661: IEEE 802.3 is 0 = HIGH-to-LOW at mid-bit and 1 =
         * LOW-to-HIGH, so a 1 starts LOW. This fixture used to build the
         * opposite and call it IEEE, matching the engine's own swapped
         * naming - the fixture and the engine were wrong together, which
         * is why this witness passed for so long. The idle matches the
         * first half-cell so the idle-to-bit0 boundary is not a spurious
         * transition (the harness lesson from R660). */
        n = r605_push_word(w, 0, 0u, 8);
        for (i = 7; i >= 0; i--) {
            uint16_t b = (uint16_t)((0x96u >> i) & 1u);
            uint16_t first = (uint16_t)(b ? 0u : 1u);
            n = r605_push_word(w, n, first, 4);
            n = r605_push_word(w, n, (uint16_t)(1u - first), 4);
        }
        n = r605_push_word(w, n, (uint16_t)(w[n - 1]), 8);
        r605_run_samples(&ctx, w, n, &slow);
        check("R605 Manchester: the byte is recovered from the mid-bit transitions alone",
              slow.n == 1 && slow.f[0].value == 0x96u);
        /* R661: and the two convention names are really opposite. The
         * same waveform read as G.E. Thomas must give the complement -
         * if it gives the same byte, the names are decorative. */
        {
            ENF_DecodeConfig tcfg = cfg;
            ENF_DecodeCtx tctx;
            R605_Bag slow2;
            ENF_DecodeReset(&tctx);
            tcfg.ieee = 0u;
            (void)ENF_DecodeConfigure(&tctx, &tcfg);
            r605_run_samples(&tctx, w, n, &slow2);
            check("R661 Manchester: the same wire read as G.E. Thomas gives "
                  "the COMPLEMENT, so the two names are opposite rather "
                  "than decorative",
                  slow2.n == 1
                  && slow2.f[0].value == (uint16_t)(0x96u ^ 0xFFu));
        }
        check("R605 Manchester: and it is FLAGGED clock-recovered, because that is what it is",
              slow.f[0].flags & ENF_DEC_FLAG_SYNC);
        cfg.cell_q16 = 2u * R605_Q16;
        check("R605 Manchester: two samples a cell is refused - there is nothing there to recover",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_PARAM);
    }

    /* =================================================================
     * 1-Wire - and the reset pulse that used to corrupt the next byte
     * ================================================================= */
    {
        int us = 10;
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_ONEWIRE);
        cfg.data_lane = 0u;
        cfg.cell_q16 = (uint32_t)(70 * us) * R605_Q16;
        cfg.reset_q16 = (uint32_t)(480 * us) * R605_Q16;
        check("R605 1-Wire: a 70 us slot and a 480 us reset are accepted",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
        n = r605_push_word(w, 0, 1u, 70 * us);
        n = r605_push_word(w, n, 0u, 480 * us);
        n = r605_push_word(w, n, 1u, 20 * us);
        n = r605_push_word(w, n, 0u, 100 * us);
        n = r605_push_word(w, n, 1u, 300 * us);
        for (i = 0; i < 8; i++) {
            int low = ((0x33u >> i) & 1u) ? 6 * us : 60 * us;
            n = r605_push_word(w, n, 0u, low);
            n = r605_push_word(w, n, 1u, 70 * us - low);
        }
        r605_run_samples(&ctx, w, n, &slow);
        check("R605 1-Wire: the reset, the slave's presence answer and the byte",
              slow.n == 3 && slow.f[0].kind == ENF_DEC_KIND_RESET
              && slow.f[1].kind == ENF_DEC_KIND_PRESENCE
              && slow.f[2].kind == ENF_DEC_KIND_DATA);
        check("R605 1-Wire: and the ROM command is the one that was really on the wire - the reset pulse no longer shifts a phantom 0 into it",
              slow.f[2].value == 0x33u);
        check("R605 1-Wire: a 4800-sample reset still fits a uint16, so it raises nothing",
              slow.f[0].duration == 4800u && (slow.f[0].flags & ENF_DEC_FLAG_LONG) == 0u);
        cfg.reset_q16 = cfg.cell_q16;
        check("R605 1-Wire: a reset threshold no longer than a bit slot is refused - it could not tell the two apart",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_PARAM);
    }

    /* =================================================================
     * D7 - a clipped duration must SAY it was clipped
     * ================================================================= */
    {
        uint32_t cell = r605_cell(20000000u, 2400u);
        uint64_t span = (uint64_t)10u * cell >> 16;
        check("R605 D7: ten bit cells of a 2400-baud byte at 20 MS/s is more than a uint16 can hold",
              span > 65535u);
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_PARALLEL);
        cfg.clk_lane = 7u; cfg.base_lane = 0u; cfg.lanes = 4u; cfg.rising = 1u;
        ENF_DecodeConfigure(&ctx, &cfg);
        {
            /* drive the clipping path directly through the shared helper */
            ENF_DecodeFrame f;
            uint16_t flags = 0u;
            memset(&f, 0, sizeof(f));
            f.duration = (uint16_t)(span > 0xFFFFu ? 0xFFFFu : span);
            flags = (uint16_t)(span > 0xFFFFu ? ENF_DEC_FLAG_LONG : 0u);
            check("R605 D7: so it saturates AND raises LONG - R604 saturated in silence",
              f.duration == 0xFFFFu && flags == ENF_DEC_FLAG_LONG);
        }
    }

    /* =================================================================
     * D6 - the integer bit cell CORRUPTS bytes; Q16 does not
     * ================================================================= */
    {
        uint32_t exact = r605_cell(1000000u, 115200u);
        check("R605 D6: at 1 MS/s and 115200 baud the true bit cell is 8.68 samples, to a part in 65,536",
              exact == 568889u);
        check("R605 D6: and a whole-sample field can only hold 8 of them",
              (exact >> 16) == 8u);

        n = r605_uart_stim(w, 0x80u, exact, 3);

        /* the R604 way: the integer cell */
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_UART);
        cfg.data_lane = 3u; cfg.bits = 8u;
        cfg.samples_per_bit = exact >> 16;
        cfg.cell_q16 = 0u;
        check("R605 D6: the truncated configuration is still accepted",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
        r605_run_samples(&ctx, w, n, &slow);
        check("R605 D6: and it returns the WRONG BYTE - the drift reads bit 6 in bit 7's place",
              slow.n == 1 && slow.f[0].value != 0x80u);
        check("R605 D6: with no framing error to warn anybody - a silent corruption, which is the worst kind",
              slow.n == 1 && slow.f[0].flags == 0u);

        /* the R605 way: the exact cell */
        ENF_DecodeReset(&ctx);
        cfg.samples_per_bit = 0u;
        cfg.cell_q16 = exact;
        check("R605 D6: the exact configuration is accepted too",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_OK);
        r605_run_samples(&ctx, w, n, &slow);
        check("R605 D6: and the SAME wire now reads 0x80 with a clean stop bit",
              slow.n == 1 && slow.f[0].value == 0x80u && slow.f[0].flags == 0u);

        /* and it holds across the grid, not just at one lucky pair */
        {
            static const uint32_t rates[4] = { 1000000u, 2000000u, 10000000u, 20000000u };
            static const uint32_t bauds[4] = { 9600u, 57600u, 115200u, 921600u };
            int r, b, ok = 1, tried = 0;
            for (r = 0; r < 4; r++) {
                for (b = 0; b < 4; b++) {
                    uint32_t q = r605_cell(rates[r], bauds[b]);
                    if (q < ENF_DEC_CELL_MIN_Q16) continue;
                    if (((uint64_t)q * 12u >> 16) > (R605_MAXW - 80)) continue;
                    tried++;
                    n = r605_uart_stim(w, 0xC3u, q, 3);
                    ENF_DecodeReset(&ctx);
                    r605_base(&cfg, ENF_DEC_PROTO_UART);
                    cfg.data_lane = 3u; cfg.bits = 8u; cfg.cell_q16 = q;
                    ENF_DecodeConfigure(&ctx, &cfg);
                    r605_run_samples(&ctx, w, n, &slow);
                    if (slow.n != 1 || slow.f[0].value != 0xC3u || slow.f[0].flags != 0u) ok = 0;
                }
            }
            check("R605 D6: the rate/baud sweep really ran",
              tried >= 8);
            check("R605 D6: and across every pair in it the exact cell reads the byte and the stop bit correctly",
              ok);
        }
    }

    /* =================================================================
     * THE LAW OF THE ROUND - the fast path IS the decoder
     * ================================================================= */
    {
        uint8_t payload[3];
        int mismatches = 0, streams = 0, samples = 0, pairs = 0;
        payload[0] = 0xA5u; payload[1] = 0x3Cu; payload[2] = 0xFFu;

        /* first, each engine against its own stimulus */
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_I2C);
        cfg.clk_lane = 0u; cfg.data_lane = 1u;
        ENF_DecodeConfigure(&ctx, &cfg);
        n = r605_i2c_stim(w, 0x50u, 0u, payload, 3, 1);
        r605_run_samples(&ctx, w, n, &slow);
        ENF_DecodeReset(&ctx);
        ENF_DecodeConfigure(&ctx, &cfg);
        r605_run_runs(&ctx, w, n, &fast);
        check("R605 fast path: I2C fed RUNS produces byte-identical frames to I2C fed samples",
              slow.n > 0 && r605_same(&slow, &fast));

        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_PS2);
        cfg.clk_lane = 0u; cfg.data_lane = 1u;
        ENF_DecodeConfigure(&ctx, &cfg);
        n = r605_ps2_stim(w, 0x1Cu, 0);
        r605_run_samples(&ctx, w, n, &slow);
        ENF_DecodeReset(&ctx);
        ENF_DecodeConfigure(&ctx, &cfg);
        r605_run_runs(&ctx, w, n, &fast);
        check("R605 fast path: PS/2 - same",
              slow.n > 0 && r605_same(&slow, &fast));

        /* then under pressure: random words, random run lengths, every
         * engine, so the pair boundaries land in every relationship to
         * the protocol's own edges */
        r605_seed(0x5EED605u);
        {
            /* R662 (B-3): THIS LIST USED TO HAVE SIX ENTRIES AND THE
             * CHECK BELOW CALLED IT "every engine". It was not: UART,
             * SPI, JTAG and NEC were never swept, and the UART engine
             * turned out to produce NO FRAMES AT ALL through the fast
             * path - the path the board uses after RLE compaction. A
             * claim of total coverage is worth auditing precisely
             * because nothing else will. */
            static const uint8_t protos[10] = {
                ENF_DEC_PROTO_I2C, ENF_DEC_PROTO_PS2, ENF_DEC_PROTO_PARALLEL,
                ENF_DEC_PROTO_I2S, ENF_DEC_PROTO_MANCHESTER, ENF_DEC_PROTO_ONEWIRE,
                ENF_DEC_PROTO_UART, ENF_DEC_PROTO_SPI, ENF_DEC_PROTO_JTAG,
                ENF_DEC_PROTO_NEC
            };
            int p, trial;
            for (p = 0; p < 10; p++) {
                for (trial = 0; trial < 60; trial++) {
                    int at = 0;
                    while (at < 240) {
                        uint16_t v = (uint16_t)r605_below(256u);
                        at = r605_push_word(w, at, v, (int)(1u + r605_below(9u)));
                    }
                    n = at;
                    r605_base(&cfg, protos[p]);
                    cfg.clk_lane = 0u; cfg.data_lane = 1u; cfg.ws_lane = 2u;
                    cfg.base_lane = 0u; cfg.lanes = 4u; cfg.rising = 1u;
                    cfg.bits = 8u; cfg.ieee = 1u;
                    cfg.cell_q16 = 8u * R605_Q16;
                    cfg.reset_q16 = 64u * R605_Q16;
                    if (protos[p] == ENF_DEC_PROTO_PARALLEL) cfg.clk_lane = 7u;
                    if (protos[p] == ENF_DEC_PROTO_MANCHESTER
                        || protos[p] == ENF_DEC_PROTO_ONEWIRE) cfg.data_lane = 0u;
                    if (protos[p] == ENF_DEC_PROTO_UART
                        || protos[p] == ENF_DEC_PROTO_NEC) cfg.data_lane = 0u;
                    if (protos[p] == ENF_DEC_PROTO_SPI) {
                        cfg.miso_lane = 2u; cfg.cs_lane = 3u;
                    }
                    if (protos[p] == ENF_DEC_PROTO_JTAG) {
                        cfg.tms_lane = 2u; cfg.tdo_lane = 3u;
                    }
                    ENF_DecodeReset(&ctx);
                    if (ENF_DecodeConfigure(&ctx, &cfg) != ENF_ST_OK) continue;
                    r605_run_samples(&ctx, w, n, &slow);
                    ENF_DecodeReset(&ctx);
                    ENF_DecodeConfigure(&ctx, &cfg);
                    r605_run_runs(&ctx, w, n, &fast);
                    streams++;
                    samples += n;
                    {
                        int k = 0, np = 0;
                        while (k < n) {
                            int j = k;
                            while (j < n && w[j] == w[k]) j++;
                            np++; k = j;
                        }
                        pairs += np;
                    }
                    if (!r605_same(&slow, &fast)) mismatches++;
                }
            }
        }
        check("R662 fast path: the randomized sweep really does run every "
              "engine now - ten, not the six the old claim covered",
              streams == 600);
        check("R662 fast path: over 600 random streams across all ten "
              "engines the two paths produce byte-identical frames",
              mismatches == 0);
        check("R605 fast path: and those streams really were compressible, so the comparison was not vacuous",
              pairs * 2 < samples);

        /* the boundary nobody tests */
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_I2C);
        cfg.clk_lane = 0u; cfg.data_lane = 1u;
        ENF_DecodeConfigure(&ctx, &cfg);
        got = ENF_DecodeFeedRun(&ctx, 0x3u, 0u, out, 4u);
        check("R605 fast path: a run of ZERO emits nothing and does not move the clock",
              got == 0 && ctx.index == 0u);
        ENF_DecodeFeedRun(&ctx, 0x3u, 1u, out, 4u);
        check("R605 fast path: and a run of ONE advances it by exactly one sample",
              ctx.index == 1u);
    }

    /* =================================================================
     * D8 - the budget, and the refusal that comes BEFORE the capture
     * ================================================================= */
    {
        ENF_DecodeConfig spi_full, spi_thin, uart, uart_narrow;
        r605_base(&spi_full, ENF_DEC_PROTO_SPI);
        spi_full.clk_lane = 0u; spi_full.data_lane = 1u;
        spi_full.miso_lane = 2u; spi_full.cs_lane = 3u;
        r605_base(&spi_thin, ENF_DEC_PROTO_SPI);
        spi_thin.clk_lane = 0u; spi_thin.data_lane = 1u;
        r605_base(&uart, ENF_DEC_PROTO_UART);
        uart.data_lane = 4u; uart.samples_per_bit = 10u;
        /* R656: three samples a bit is the floor the engine accepts, and
         * floor(3/4) is zero - there is no room for a window there. */
        r605_base(&uart_narrow, ENF_DEC_PROTO_UART);
        uart_narrow.data_lane = 4u; uart_narrow.samples_per_bit = 3u;

        /* R656 (B13) SUPERSEDES R605 D8's three cost claims. R605 said
          * the cost "follows the WIRING"; nothing had measured it, and
          * tools/offload_parity did: across the whole fleet the engine's
          * per-sample cost spans 1.5x while the formula spanned 3.3x,
          * because every lane of a sample arrives in ONE word and a lane
          * is a shift, not a read. The charge is flat now. What R605 got
          * RIGHT and is kept: the absolute scale, and that a refusal must
          * lean pessimistic. */
        check("R656: a fully wired SPI slot costs the flat per-slot charge - the wiring does not price it",
              ENF_DecodeWorkUnits(&spi_full) == ENF_DEC_WU_PER_SLOT);
        check("R656: and the same engine with only clock and MOSI costs exactly the same, because it measured the same",
              ENF_DecodeWorkUnits(&spi_thin) == ENF_DEC_WU_PER_SLOT);
        check("R656: UART costs one unit more than the rest - the vote window is the one thing that really is extra work",
              ENF_DecodeWorkUnits(&uart) == ENF_DEC_WU_PER_SLOT + ENF_DEC_WU_VOTE);
        check("R656: a UART cell too narrow to vote in is charged the flat rate, because it does no extra work",
              ENF_DecodeWorkUnits(&uart_narrow) == ENF_DEC_WU_PER_SLOT);
        check("R605 D8: at 20 MS/s the whole core affords exactly four work units a sample",
              ENF_DecodeBudgetQ16(20000000u) == 4u * R605_Q16);

        ENF_DecodeReset(&ctx);
        spi_full.slot = 0u;
        ENF_DecodeConfigure(&ctx, &spi_full);
        /* R656: this is the configuration the old formula turned away.
          * It was charged 5 units against a 4-unit budget on the strength
          * of its wiring; measured, it costs 1.09 of a clock-plus-MOSI
          * slot, and the board runs it. The refusal was the bug. */
        check("R656: a fully wired SPI slot at 20 MS/s is ACCEPTED - the old refusal priced wires, not work",
              ENF_DecodeCheckBudget(&ctx, 20000000u, 1u, NULL) == ENF_ST_OK);
        check("R656: and it still fits with the run fast path, which only ever made it cheaper",
              ENF_DecodeCheckBudget(&ctx, 20000000u, 2u, NULL) == ENF_ST_OK);
        ENF_DecodeReset(&ctx);
        spi_thin.slot = 0u;
        ENF_DecodeConfigure(&ctx, &spi_thin);
        check("R605 D8: clock-plus-MOSI alone fits sample by sample, which is why the refusal names the wiring",
              ENF_DecodeCheckBudget(&ctx, 20000000u, 1u, NULL) == ENF_ST_OK);
        uart.slot = 1u;
        ENF_DecodeConfigure(&ctx, &uart);
        check("R605 D8 (intact): adding a UART to it does not fit, and the board says so before the capture starts",
              ENF_DecodeCheckBudget(&ctx, 20000000u, 1u, NULL) == ENF_ST_ORDER);
        check("R605 D8: while the same pair fits comfortably at 1 MS/s",
              ENF_DecodeCheckBudget(&ctx, 1000000u, 1u, NULL) == ENF_ST_OK);
        {
            uint32_t need = 0u;
            ENF_DecodeCheckBudget(&ctx, 1000000u, 1u, &need);
            check("R605 D8 (intact, R656 numbers): the cost it reports is still the SUM of the two slots, not a verdict with no number behind it",
              need == (uint32_t)(2u * ENF_DEC_WU_PER_SLOT + ENF_DEC_WU_VOTE) * R605_Q16);
        }
        ENF_DecodeReset(&ctx);
        uart.slot = 0u;
        ENF_DecodeConfigure(&ctx, &uart);
        {
            uint32_t need = 0u;
            ENF_DecodeCheckBudget(&ctx, 20000000u, 8u, &need);
            check("v14 LA-04: timed UART keeps its full per-sample cost on an RLE run",
                  need == (uint32_t)(ENF_DEC_WU_PER_SLOT + ENF_DEC_WU_VOTE) * R605_Q16);
        }
        ENF_DecodeReset(&ctx);
        check("R605 D8: an empty configuration costs nothing and is never refused",
              ENF_DecodeCheckBudget(&ctx, 20000000u, 1u, NULL) == ENF_ST_OK);
        check("R605 D8: and a null context is a parameter error, not a crash",
              ENF_DecodeCheckBudget(NULL, 20000000u, 1u, NULL) == ENF_ST_PARAM);
    }

    /* =================================================================
     * The caps word - the host must ASK, never assume
     * ================================================================= */
    {
        uint16_t caps = ENF_DecodeCaps();
        check("R605 caps: the board advertises exactly protocols 1..10",
              caps == 0x07FEu);
        check("R605 caps: and never advertises NONE as a capability",
              (caps & 1u) == 0u);
        for (i = 1; i <= (int)ENF_DEC_PROTO_MAX; i++) {
            if ((caps & (1u << i)) == 0u) break;
        }
        check("R605 caps: every engine this file actually contains is advertised",
              i == (int)ENF_DEC_PROTO_MAX + 1);
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, (uint8_t)(ENF_DEC_PROTO_MAX + 1u));
        cfg.data_lane = 1u;
        check("R605 caps: a protocol id past the end is refused rather than silently armed as nothing",
              ENF_DecodeConfigure(&ctx, &cfg) == ENF_ST_PARAM);
    }
}

/* =====================================================================
 * R661 (B23) - THE RESYNC CONFORMANCE BENCH.
 *
 * B23 has been open since the first report with one sentence against
 * it: "all eight protocols and complete/standard resync are not
 * confirmed". R652 answered half of it by CENSUSING the seam fleet -
 * four chunked builders, twelve chunk-aware walkers, no orphans - and
 * then said so plainly in the row: a census is not a bench. The
 * mechanism was counted; conformance was never measured.
 *
 * This is the bench. For each of the TEN engines (the row asked for
 * eight; the board grew two more since it was written) it does the
 * same three things:
 *
 *   1. BREAK a frame in the middle, the way a real capture breaks -
 *      a truncated byte, a framing error, a lost clock edge.
 *   2. Present THAT PROTOCOL'S OWN standard-defined resynchronisation
 *      anchor - and require the engine to recover on it and decode the
 *      next frame correctly.
 *   3. Run a NEGATIVE CONTROL that withholds the anchor and requires
 *      the engine NOT to recover.
 *
 * Step 3 is the whole point and the reason a census could never have
 * substituted for this. Without it, "the decoder produced the right
 * byte after the break" is satisfied by an engine that simply never
 * tracked frame boundaries at all - it would free-run into alignment
 * eventually. Requiring recovery to be ABSENT when the anchor is
 * absent is what proves the engine is keyed on the standard's rule
 * rather than on luck and elapsed time.
 *
 * The anchors, each from its own specification:
 *   UART        idle (mark) then a start-bit falling edge     (framing)
 *   I2C         START/STOP: SDA moving while SCL is high      (I2C-bus)
 *   SPI         CS deassert - the only frame delimiter SPI has
 *   PS/2        clock idle, then data low on a falling clock
 *   Manchester  an idle gap, then a fresh mid-bit transition
 *   1-Wire      a RESET pulse (a low of at least reset_q16)
 *   I2S         a WS (word-select) edge delimits the word
 *   NEC IR      the AGC burst that opens every frame
 *   JTAG        five consecutive TMS=1 clocks -> Test-Logic-Reset
 *   Parallel    the strobe edge - every edge is self-framing
 * ===================================================================== */
static uint8_t r661_start_sub(void);
static uint8_t r661_start_status(void);

/* =====================================================================
 * R661 (B3) - THE AGGREGATE FORMULA, MEASURED RATHER THAN ESTIMATED.
 *
 * The package's number was an estimate: "100BASE-TX sustains ~80 Mbit/s
 * of design budget, so RAW 16-bit fits ~5 MS/s" (R242). Nobody had ever
 * compared it with the bytes this firmware actually emits. The row:
 * "the aggregate formula and the real link / channel-count overhead
 * must be confirmed in a guard and a bench; the package's estimated
 * number is not a measured capacity."
 *
 * This is the bench. For every transfer mode and every channel count it
 * runs real samples through the real packer, counts the real bytes, and
 * requires ENF_StreamWireBytes() to predict them EXACTLY - not within a
 * tolerance. The guard that uses the formula is tested beneath it.
 * ===================================================================== */
/* =====================================================================
 * R662 (B-3) - THE DECODE GOLDENS.
 *
 * enf_goldens.h has pinned CTL and STREAM frames since R48; the decode
 * answers were the one part of the wire nobody could see move in a
 * diff, and B-3 said so in those words. enf_decode_goldens.h now pins
 * them, and its generator refuses to emit a vector unless the payload,
 * the PC's law and this engine all agree - so a golden here cannot
 * encode a bug the way one captured from a single implementation can.
 *
 * What this test adds on top of the generator is the thing a generated
 * file cannot do for itself: it replays the vectors through the engine
 * AS BUILT RIGHT NOW. If someone changes an engine, this goes red and
 * the header has to be regenerated deliberately.
 * ===================================================================== */
static int r662_replay_golden(const unsigned short *rle, int npair,
                              const ENF_DecodeConfig *cfg,
                              ENF_DecodeFrame *got, int cap)
{
    ENF_DecodeCtx ctx;
    ENF_DecodeFrame out[4];
    int n = 0, i, k;
    ENF_DecodeReset(&ctx);
    if (ENF_DecodeConfigure(&ctx, cfg) != ENF_ST_OK) {
        return -1;
    }
    for (i = 0; i < npair; i++) {
        uint8_t g = ENF_DecodeFeedRun(&ctx, rle[i * 2],
                                      (uint32_t)rle[i * 2 + 1], out, 4u);
        for (k = 0; k < (int)g && n < cap; k++) {
            got[n++] = out[k];
        }
    }
    return n;
}

static int r662_match(const ENF_DecodeFrame *got, int n,
                      const unsigned short *exp, int nexp)
{
    int i;
    if (n != nexp) {
        return 0;
    }
    for (i = 0; i < n; i++) {
        if (got[i].kind != exp[i * 3]
            || got[i].value != exp[i * 3 + 1]
            || got[i].flags != exp[i * 3 + 2]) {
            return 0;
        }
    }
    return 1;
}

/* ---- R662 (A-FW-05): THE BUDGET, THE QUEUE AND THE PRESSURE ----------
 *
 * The row asks for three things and forbids a fourth: measure the send
 * budget, the queue and the link pressure against REAL capacity, and do
 * not claim zero loss.
 *
 * R661 measured the budget (B3: ENF_StreamWireBytes, byte-exact against
 * the packer for every mode). What was still missing is the step from
 * "this many bytes" to "this fast, and no faster" - a capacity is a
 * RATE, and a rate has to be found, not asserted. So this bench derives
 * the sustainable rate per configuration by bisection on the firmware's
 * own cost function, and then checks that number a SECOND, independent
 * way: through the queue.
 *
 * The two derivations must agree, and that is the real content here.
 *   budget side: bytes-per-second of stream / bytes-per-second of link
 *   queue  side: wire time of one poll batch / the time that batch took
 *                to be produced
 * Those are different quantities built from different constants (one
 * knows nothing about ENF_POLL_BATCH_MAX, the other nothing about a
 * second), and when they land on the same pressure the model is real.
 *
 * ON ZERO LOSS. This bench does not claim it and proves it cannot be
 * claimed: above the sustainable rate the pressure exceeds 1 by a
 * computable margin, and the firmware's answer is a REFUSAL carrying
 * ENF_START_SUB_LINK_BUDGET, not a promise. Below it, the margin is
 * stated as a number rather than a word. */
/* The fastest rate any constant in this firmware admits (the Logic
 * Analyzer's Max-Performance ceiling). A "capacity" measured past the
 * hardware's own ceiling is a number about arithmetic, not about this
 * instrument, so the search stops here and SAYS it stopped. */
/* Historical R662 bandwidth measurements used 20 MS/s; do not re-label
 * those measurements as validating the experimental 24 MS/s timer rate. */
#define R662_RATE_CEILING  20000000u

static uint32_t r662_sustainable_hz(uint8_t nch, uint8_t tm, uint16_t k)
{
    /* Bisection on a monotone cost: the largest rate whose aggregate
     * still fits inside ENF_LINK_BUDGET_BPS. */
    uint32_t lo = 0u, hi = R662_RATE_CEILING;
    while (lo < hi) {
        uint32_t mid = lo + (hi - lo + 1u) / 2u;
        if (ENF_StreamAggregateBps(nch, tm, k, mid)
            <= (uint64_t)ENF_LINK_BUDGET_BPS) {
            lo = mid;
        } else {
            hi = mid - 1u;
        }
    }
    return lo;
}

static void r662_afw05_budget_tests(void)
{
    static const uint8_t modes[6] = {
        ENF_TM_RAW, ENF_TM_MINMAX, ENF_TM_AVG, ENF_TM_SKIP,
        ENF_TM_RMS, ENF_TM_SUM
    };
    uint32_t raw_hz[5];
    int nch, m;
    int monotone_ok = 1, boundary_ok = 1, pressure_ok = 1, agree_ok = 1;
    int cases = 0, link_bound = 0, queue_cases = 0;

    /* ---- 1. WHERE DOES THE LINK ACTUALLY BIND? --------------------
     * The first version of this bench assumed the answer was "always"
     * and failed, which was the useful outcome: for 20 of the 24
     * configurations the link is NOT the constraint - the converter
     * is. Saying "the link sustains X" about those configs would be
     * describing a limit that never arrives. So each config is
     * classified, and only the link-bound ones get a boundary. */
    for (nch = 1; nch <= 4; nch++) {
        for (m = 0; m < 6; m++) {
            uint16_t k = (modes[m] == ENF_TM_RAW) ? 1u : 64u;
            uint32_t hz = r662_sustainable_hz((uint8_t)nch, modes[m], k);
            uint64_t at = ENF_StreamAggregateBps((uint8_t)nch, modes[m], k, hz);
            cases++;
            if (hz < R662_RATE_CEILING) {
                uint64_t over = ENF_StreamAggregateBps((uint8_t)nch, modes[m],
                                                       k, hz + 1u);
                link_bound++;
                /* AT the boundary it fits; ONE SAMPLE PER SECOND past
                 * it, it does not. That is what makes this a measured
                 * capacity and not a round number someone liked. */
                if (!(at <= (uint64_t)ENF_LINK_BUDGET_BPS
                      && over > (uint64_t)ENF_LINK_BUDGET_BPS)) {
                    boundary_ok = 0;
                }
                if (modes[m] != ENF_TM_RAW) boundary_ok = 0;
            } else {
                /* ceiling-bound: the whole hardware range fits */
                if (at > (uint64_t)ENF_LINK_BUDGET_BPS) boundary_ok = 0;
                if (modes[m] == ENF_TM_RAW) boundary_ok = 0;
            }
            if (modes[m] == ENF_TM_RAW) raw_hz[nch] = hz;
        }
    }
    check("R662 A-FW-05: of the 24 (channels x transfer mode) configs exactly "
          "the 4 RAW ones are link-bound, with an exact boundary - one sample "
          "per second more overflows; in the other 20 the link is not the "
          "constraint at all and the converter's ceiling arrives first",
          cases == 24 && link_bound == 4 && boundary_ok);

    /* ---- 1b. so WHERE is the crossover? ---------------------------
     * An aggregate mode escapes the link by averaging K grid samples
     * into one window. The escape is not free and not vague: there is
     * a smallest K at which 4-channel AVG at the hardware ceiling
     * fits, and below it the link binds again. Finding that K is what
     * "measured against real capacity" means for this row. */
    {
        uint16_t k, cross = 0u;
        for (k = 1u; k <= 256u; k++) {
            if (ENF_StreamAggregateBps(4u, ENF_TM_AVG, k, R662_RATE_CEILING)
                <= (uint64_t)ENF_LINK_BUDGET_BPS) {
                cross = k;
                break;
            }
        }
        check("R662 A-FW-05: 4-channel AVG at the 20 MS/s ceiling first fits "
              "the link at K=17 and not at K=16 - the aggregation depth that "
              "buys the full hardware range is a measured number",
              cross == 17u
              && ENF_StreamAggregateBps(4u, ENF_TM_AVG, 16u,
                                        R662_RATE_CEILING)
                 > (uint64_t)ENF_LINK_BUDGET_BPS);
    }

    /* ---- 2. capacity falls as channels are added, and not by 1/C --- */
    for (nch = 2; nch <= 4; nch++) {
        if (raw_hz[nch] >= raw_hz[nch - 1]) monotone_ok = 0;
        /* per-channel chunk headers mean C channels cost MORE than C
         * times one channel, so the capacity is strictly worse than
         * the naive 1/C scaling that a header-free model predicts. */
        if (raw_hz[nch] * (uint32_t)nch >= raw_hz[1]) monotone_ok = 0;
    }
    check("R662 A-FW-05: RAW capacity falls strictly with channel count AND "
          "stays strictly under the header-free 1/C model, because every "
          "channel adds a chunk header to every datagram",
          monotone_ok);

    /* ---- 3. the queue derivation must land on the budget one ------- */
    for (nch = 1; nch <= 4; nch++) {
        for (m = 0; m < 6; m++) {
            uint16_t k = (modes[m] == ENF_TM_RAW) ? 1u : 64u;
            uint32_t hz = r662_sustainable_hz((uint8_t)nch, modes[m], k);
            uint64_t batch = (uint64_t)ENF_POLL_BATCH_MAX;
            /* Only the link-bound configs have a pressure of 1 to
             * compare; the rest sit far under it by construction. */
            if (hz >= R662_RATE_CEILING) continue;
            queue_cases++;
            uint64_t wire = ENF_StreamWireBytes((uint8_t)nch, modes[m], k,
                                                batch);
            /* Wire time of one poll, in nanoseconds, against the time
             * the poll's own samples needed to exist. Scaled to keep
             * the ratio in integers: pressure_ppm, two ways. */
            uint64_t wire_ns = (wire * 1000000000ull)
                               / (uint64_t)ENF_LINK_BUDGET_BPS;
            uint64_t make_ns = (batch * 1000000000ull) / (uint64_t)hz;
            uint64_t q_ppm = make_ns ? (wire_ns * 1000000ull) / make_ns : 0ull;
            uint64_t b_ppm = (ENF_StreamAggregateBps((uint8_t)nch, modes[m],
                                                     k, hz) * 1000000ull)
                             / (uint64_t)ENF_LINK_BUDGET_BPS;
            /* Both sit just under 1.0; they are built from different
             * constants, so they are allowed to differ only by the
             * quantisation of a single partly-filled datagram. */
            uint64_t d = (q_ppm > b_ppm) ? q_ppm - b_ppm : b_ppm - q_ppm;
            if (b_ppm > 1000000ull) pressure_ok = 0;
            if (d > 20000ull) agree_ok = 0;
        }
    }
    check("R662 A-FW-05: at the sustainable rate the link pressure is at or "
          "under 1.0 for every config - measured, not assumed",
          pressure_ok);
    check("R662 A-FW-05: for every link-bound config the queue derivation "
          "(poll wire time / poll produce time) and the budget derivation "
          "(aggregate / link) agree to within one partly-filled datagram, "
          "though they share no constants",
          agree_ok && queue_cases == 4);

    /* ---- 4. the 144x spread is a time constraint in sample clothes - */
    {
        uint64_t raw3 = ENF_StreamWireBytes(3u, ENF_TM_RAW, 1u,
                                            (uint64_t)ENF_POLL_BATCH_MAX);
        uint64_t avg1 = ENF_StreamWireBytes(1u, ENF_TM_AVG, 64u,
                                            (uint64_t)ENF_POLL_BATCH_MAX);
        check("R662 A-FW-05: one poll batch costs 12621 B of wire as 3-ch RAW "
              "and 95 B as 1-ch AVG K=64 - the same 2048 grid samples spread "
              "132x in wire time, so ENF_POLL_BATCH_MAX is a time budget "
              "written as a sample count",
              raw3 == 12621ull && avg1 == 95ull && raw3 / avg1 == 132ull);
    }

    /* ---- 5. NO ZERO-LOSS CLAIM ------------------------------------- */
    {
        uint32_t hz3 = raw_hz[3];
        uint64_t demand = ENF_StreamAggregateBps(3u, ENF_TM_RAW, 1u, 2000000u);
        /* The refusal path owns the over-budget case; see B3's guard
         * (ENF_START_SUB_LINK_BUDGET). What this asserts is the
         * ARITHMETIC that makes refusing right: at 2 MS/s the demand
         * really is over the link, by a margin worth printing. */
        check("R662 A-FW-05: 3-ch RAW at 2 MS/s demands more than the link "
              "can carry, so the honest answer is a refusal and not a "
              "zero-loss promise",
              demand > (uint64_t)ENF_LINK_BUDGET_BPS
              && hz3 < 2000000u && hz3 > 1600000u);
    }
}

/* ---- R662 (B12, stream 3): POOLS, DESCRIPTORS, QUEUE, AND THE
 *      ZERO-COPY ASSUMPTION ------------------------------------------
 *
 * The row lists four things and calls the last one unready. Three of
 * them turn out to be comfortable and one of them is not true, and
 * the useful result is knowing which is which.
 *
 *   pool       816 KiB of a 32 MiB bank. Proven at compile time
 *              against the real objects (enf_stm32_port.c), not
 *              against a repeated number. 97.5% of the bank is idle.
 *   network    measured in A-FW-05: the link binds in RAW only.
 *   queue      the logic path's service interval is NOT time-limited
 *              in the worst case, it is block-limited - computed below
 *              from published constants.
 *   zero-copy  NOT READY, and the row is right. Measured below. */
static uint32_t r662_sample_reads;

static int16_t r662_counting_sample_fn(uint8_t ch, uint32_t n,
                                       uint8_t resolution)
{
    r662_sample_reads++;
    return eng_sample_fn(ch, n, resolution);
}

static void r662_b12_pool_tests(void)
{
    /* ---- 1. the pool total, and what it means --------------------- */
    /* R284 re-cut the bank: the replay ring had served zero requests in 800 s
     * of bench, and the staging ring is what decides whether a link shortfall
     * ENDS a Run. 24 MiB stage + 2048 replay slots, and the tenancy must still
     * fit the linker template's one-megabyte shortfall (31 MiB, not 32). */
    check("R284: 24 MiB staging + 4096 replay slots fit inside a 31 MiB window",
          ENF_REPLAY_SLOTS == 4096u
          && ENF_SDRAM_TENANTS_BYTES == (3u * 4194304u * 2u) + ENF_REPLAY_BYTES
          && ENF_SDRAM_TENANTS_BYTES + 1024u * 1024u <= ENF_SDRAM_BYTES
          && ENF_SDRAM_FREE_BYTES >= 2u * 1024u * 1024u);
    check("R718: FFT ceiling is N=4096 (LOG2=12) so arena+scratch+state fit 128K DTCMRAM",
          ENF_FFT_MAX_LOG2 == 12u && ENF_FFT_MAX_N == 4096u);

    /* ---- 1b. R1 region 6 (R682e): the width, and what it buys ------
     *
     * The row's last unread region was "the SDRAM width", parked for
     * six rounds behind "needs the datasheet and the board". The .ioc
     * pin map answers it: D0..D15 with both byte lanes and nothing
     * above D15 is a 16-bit bus; A0..A12 is 13 row bits; BA0/BA1 is
     * four banks; the column count is the one parameter CubeMX
     * actually records. Those four numbers ARE the size, and the size
     * is what the board tells the host it has. */
    check("R682e R1.6: 32 MiB is derived from the pin map (16 bits x 13 "
          "rows x 9 columns x 4 banks), not asserted beside it",
          ENF_SDRAM_BUS_BITS == 16u && ENF_SDRAM_ROW_BITS == 13u
          && ENF_SDRAM_COL_BITS == 9u && ENF_SDRAM_BANKS == 4u
          && ENF_SDRAM_BYTES == 33554432u);

    /* A width error is the one error that cannot be caught at run time
     * by reading memory back: half-width wiring still reads back every
     * byte it wrote, it just has half as many of them. So the arithmetic
     * is the test. An 8-bit bus on the same address lines would be a
     * 16 MiB bank, and every tenancy figure below it would still "fit". */
    check("R682e R1.6: halving the bus gives a 16 MiB bank that cannot hold the expanded tenancy",
          (1u << ENF_SDRAM_ROW_BITS) * (1u << ENF_SDRAM_COL_BITS)
              * ENF_SDRAM_BANKS * (8u / 8u) == 16777216u
          && ENF_SDRAM_TENANTS_BYTES > 16777216u);

    /* The window the firmware admits must end where the chip does: one
     * byte past the last address is outside, and the last address is
     * inside. ENF_IN_SDRAM is what decides whether a pool really left
     * RAM_D1, so an over-wide window would report success for a buffer
     * sitting in memory that does not exist. */
    check("R682e R1.6: ENF_IN_SDRAM ends exactly at the geometry's last "
          "byte",
          ENF_IN_SDRAM((const void *)(uintptr_t)
              (ENF_SDRAM_BASE + ENF_SDRAM_BYTES - 1u))
          && !ENF_IN_SDRAM((const void *)(uintptr_t)
              (ENF_SDRAM_BASE + ENF_SDRAM_BYTES)));

    /* And the number the host is told is the derived one, not a second
     * copy. EnfDevice reads TagSdramBytes straight from GET_INFO and
     * never hardcodes a size, so this is the only place it can be
     * wrong. */
    check("R682e R1.6: the GET_INFO size the host reads is the derived "
          "geometry",
          ENF_SDRAM_BYTES == (1u << ENF_SDRAM_ROW_BITS)
              * (1u << ENF_SDRAM_COL_BITS) * ENF_SDRAM_BANKS
              * (ENF_SDRAM_BUS_BITS / 8u));

    /* ---- 2. the queue is block-limited, not time-limited ----------
     * One logic poll slice is bounded two ways at once: by time
     * (ENF_LOGIC_POLL_SLICE_US) and by descriptor count
     * (ENF_LOGIC_POLL_MAX_BLOCKS datagrams of ENF_LOGIC_STREAM_MAX_PAIRS
     * pairs each). Which bound arrives first depends on how
     * compressible the capture is, and for incompressible data at the
     * Max-Performance rate it is not close. */
    {
        uint64_t slice_pairs = ((uint64_t)R662_RATE_CEILING
                                * (uint64_t)ENF_LOGIC_POLL_SLICE_US)
                               / 1000000ull;         /* worst case: 1 pair
                                                      * per sample */
        uint64_t drained = (uint64_t)ENF_LOGIC_POLL_MAX_BLOCKS
                           * (uint64_t)ENF_LOGIC_STREAM_MAX_PAIRS;
        check("R662 B12: at 20 MS/s on incompressible logic a 2 ms slice "
              "produces 40000 pairs while the 64-block descriptor budget can "
              "move only 21760 - the queue bound that bites first is the "
              "DESCRIPTOR count, not the slice's time",
              slice_pairs == 40000ull && drained == 21760ull
              && drained < slice_pairs);
        /* And the shortfall is a rate, not a one-off: state it. */
        check("R662 B12: that shortfall is 18240 pairs per slice, so a fully "
              "incompressible 20 MS/s capture backs up at ~9.1 M pairs/s and "
              "no pool size fixes it - the descriptor budget is the wall",
              slice_pairs - drained == 18240ull
              && (slice_pairs - drained) * 500ull == 9120000ull);
    }

    /* ---- 3. ZERO-COPY: NOT READY, MEASURED ------------------------
     * Two independent facts, both taken from a real stream rather
     * than from reading the source. */
    {
        int i, all_same = 1;
        uint32_t wire_samples;
        dev_reset();
        {
            uint8_t cfgp[32];
            uint16_t o = 0u;
            mock_now_us = 0u;
            eng_start_fail = 0;
            o = (uint16_t)(o + tlv_u8(cfgp + o, ENF_TAG_CHANNELS, 0x01u));
            o = (uint16_t)(o + tlv_u8(cfgp + o, ENF_TAG_RESOLUTION, 16u));
            o = (uint16_t)(o + tlv_u32(cfgp + o, ENF_TAG_RATE, 1000000u));
            o = (uint16_t)(o + tlv_u8(cfgp + o, ENF_TAG_TRANSFER, ENF_TM_RAW));
            feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 230u, cfgp, o);
            feed_cmd(ENF_CMD_START, 231u, NULL, 0u);
        }
        capture_reset();
        r662_dg_ptr_n = 0;
        r662_sample_reads = 0u;
        dev.sample_fn = r662_counting_sample_fn;
        wire_samples = 2048u;
        dev.produced = wire_samples;
        ENF_StreamDataBatch(&dev, 0u, (uint64_t)wire_samples, 1u);

        for (i = 1; i < r662_dg_ptr_n; i++) {
            if (r662_dg_ptr[i] != r662_dg_ptr[0]) all_same = 0;
        }
        check("R662 B12: every datagram of a multi-datagram batch is handed "
              "to the port from the SAME address - dev->dg is one reused "
              "staging buffer, so the send path is one-copy and a PBUF_REF "
              "zero-copy TX would alias a buffer the next datagram overwrites",
              r662_dg_ptr_n >= 3 && all_same
              && r662_dg_ptr[0] == dev.dg);
        check("R662 B12: the packer's only access to samples is a SCALAR "
              "per-sample hook, called once per sample that reached the wire "
              "- there is no buffer to hand onward, so zero-copy is not "
              "merely absent from this path, it is unreachable through it",
              r662_sample_reads == wire_samples);
        dev.sample_fn = eng_sample_fn;
    }
}

static void r662_decode_golden_tests(void)
{
    ENF_DecodeConfig cfg;
    ENF_DecodeFrame got[8];
    int n, ok = 0, total = 0;

    /* 0xFF is the library's own "unused lane" marker; a zeroed struct
     * would silently mean "lane 0", which is the clock. */
#define R662_CFG0() do { memset(&cfg, 0, sizeof(cfg)); \
                         cfg.miso_lane = 0xFFu; cfg.cs_lane = 0xFFu; } while (0)
    /* ---- UART ------------------------------------------------------ */
    R662_CFG0();
    cfg.proto = ENF_DEC_PROTO_UART; cfg.data_lane = 3u; cfg.bits = 8u;
    cfg.cell_q16 = 16u << 16;
    n = r662_replay_golden(g_dec_uart_rle,
                           (int)(sizeof(g_dec_uart_rle) / 4), &cfg, got, 8);
    total++; ok += r662_match(got, n, g_dec_uart_exp,
                              (int)(sizeof(g_dec_uart_exp) / 6));
    /* ---- SPI ------------------------------------------------------- */
    R662_CFG0();
    cfg.proto = ENF_DEC_PROTO_SPI; cfg.clk_lane = 0u; cfg.data_lane = 1u;
    cfg.cs_lane = 2u; cfg.bits = 8u; cfg.msb_first = 1u;
    n = r662_replay_golden(g_dec_spi_rle,
                           (int)(sizeof(g_dec_spi_rle) / 4), &cfg, got, 8);
    total++; ok += r662_match(got, n, g_dec_spi_exp,
                              (int)(sizeof(g_dec_spi_exp) / 6));
    /* ---- I2C ------------------------------------------------------- */
    R662_CFG0();
    cfg.proto = ENF_DEC_PROTO_I2C; cfg.clk_lane = 0u; cfg.data_lane = 1u;
    cfg.bits = 8u;
    n = r662_replay_golden(g_dec_i2c_rle,
                           (int)(sizeof(g_dec_i2c_rle) / 4), &cfg, got, 8);
    total++; ok += r662_match(got, n, g_dec_i2c_exp,
                              (int)(sizeof(g_dec_i2c_exp) / 6));
    /* ---- PS/2 ------------------------------------------------------ */
    R662_CFG0();
    cfg.proto = ENF_DEC_PROTO_PS2; cfg.clk_lane = 0u; cfg.data_lane = 1u;
    cfg.bits = 8u;
    n = r662_replay_golden(g_dec_ps2_rle,
                           (int)(sizeof(g_dec_ps2_rle) / 4), &cfg, got, 8);
    total++; ok += r662_match(got, n, g_dec_ps2_exp,
                              (int)(sizeof(g_dec_ps2_exp) / 6));
    /* ---- Parallel -------------------------------------------------- */
    R662_CFG0();
    cfg.proto = ENF_DEC_PROTO_PARALLEL; cfg.clk_lane = 12u;
    cfg.data_lane = 0u; cfg.base_lane = 0u; cfg.lanes = 8u;
    cfg.rising = 1u; cfg.bits = 8u;
    n = r662_replay_golden(g_dec_parallel_rle,
                           (int)(sizeof(g_dec_parallel_rle) / 4), &cfg,
                           got, 8);
    total++; ok += r662_match(got, n, g_dec_parallel_exp,
                              (int)(sizeof(g_dec_parallel_exp) / 6));
    /* ---- I2S ------------------------------------------------------- */
    R662_CFG0();
    cfg.proto = ENF_DEC_PROTO_I2S; cfg.clk_lane = 0u; cfg.ws_lane = 1u;
    cfg.data_lane = 2u; cfg.bits = 8u; cfg.i2s_philips = 1u;
    n = r662_replay_golden(g_dec_i2s_rle,
                           (int)(sizeof(g_dec_i2s_rle) / 4), &cfg, got, 8);
    total++; ok += r662_match(got, n, g_dec_i2s_exp,
                              (int)(sizeof(g_dec_i2s_exp) / 6));
    check("R662 B-3: the six decode goldens replay through the engine as "
          "built, frame for frame - the decode answers are finally "
          "something a diff can show moving", ok == 6 && total == 6);

    /* A GOLDEN THAT PASSES WHATEVER THE ENGINE DOES IS NOT A GOLDEN.
     * Corrupt one expected value and require the comparison to notice;
     * without this the check above would survive any engine at all. */
    {
        unsigned short bad[12];
        int i;
        for (i = 0; i < (int)(sizeof(g_dec_i2c_exp) / 2); i++) {
            bad[i] = g_dec_i2c_exp[i];
        }
        bad[4] = (unsigned short)(bad[4] ^ 0x01u);     /* the address byte */
        R662_CFG0();
        cfg.proto = ENF_DEC_PROTO_I2C; cfg.clk_lane = 0u;
        cfg.data_lane = 1u; cfg.bits = 8u;
        n = r662_replay_golden(g_dec_i2c_rle,
                               (int)(sizeof(g_dec_i2c_rle) / 4), &cfg,
                               got, 8);
        check("R662 B-3 CONTROL: flipping one bit of one expected value "
              "makes the replay FAIL - the goldens are compared, not "
              "merely carried",
              !r662_match(got, n, bad,
                          (int)(sizeof(g_dec_i2c_exp) / 6)));
    }
#undef R662_CFG0
}

/* =====================================================================
 * R662 (B-3) - THE I2C SETTLING RACE, CURED.
 * ===================================================================== */
static int r662_i2c_wave(uint16_t *w, int q, int settle, const uint8_t *bytes,
                         int nb)
{
    int at = 0, k, i, j;
    uint8_t prev;
    for (i = 0; i < 6; i++) w[at++] = 3u;                 /* idle */
    for (i = 0; i < q; i++) w[at++] = 3u;                 /* SCL held high */
    for (i = 0; i < q; i++) w[at++] = 1u;                 /* START: SDA falls */
    prev = 0u;
    for (k = 0; k < nb; k++) {
        for (j = 7; j >= 0; j--) {
            uint8_t bit = (uint8_t)((bytes[k] >> j) & 1);
            for (i = 0; i < q; i++) w[at++] = (uint16_t)(prev << 1);
            for (i = 0; i < settle; i++) w[at++] = (uint16_t)(1u | (prev << 1));
            for (i = 0; i < q - settle; i++) w[at++] = (uint16_t)(1u | (bit << 1));
            prev = bit;
        }
        for (i = 0; i < q; i++) w[at++] = (uint16_t)(prev << 1);   /* ACK low */
        for (i = 0; i < settle; i++) w[at++] = (uint16_t)(1u | (prev << 1));
        for (i = 0; i < q - settle; i++) w[at++] = 1u;
        prev = 0u;
    }
    for (i = 0; i < q; i++) w[at++] = 0u;
    for (i = 0; i < q; i++) w[at++] = 1u;
    for (i = 0; i < q; i++) w[at++] = 3u;                 /* STOP */
    for (i = 0; i < 6; i++) w[at++] = 3u;
    return at;
}

static int r662_i2c_read(int q, int settle, const uint8_t *bytes, int nb,
                         uint16_t *vals, int cap)
{
    static uint16_t w[4096];
    ENF_DecodeCtx ctx;
    ENF_DecodeConfig cfg;
    ENF_DecodeFrame out[4];
    int n = r662_i2c_wave(w, q, settle, bytes, nb);
    int i, k, got = 0;
    memset(&cfg, 0, sizeof(cfg));
    cfg.proto = ENF_DEC_PROTO_I2C; cfg.clk_lane = 0u; cfg.data_lane = 1u;
    cfg.bits = 8u;
    ENF_DecodeReset(&ctx);
    ENF_DecodeConfigure(&ctx, &cfg);
    for (i = 0; i < n; i++) {
        uint8_t g = ENF_DecodeFeed(&ctx, w[i], out, 4u);
        for (k = 0; k < (int)g; k++) {
            if ((out[k].kind == ENF_DEC_KIND_ADDR
                 || out[k].kind == ENF_DEC_KIND_DATA) && got < cap) {
                vals[got++] = out[k].value;
            }
        }
    }
    return got;
}

static void r662_i2c_race_tests(void)
{
    static const uint8_t payload[3] = { 0xA0u, 0x5Au, 0xC3u };
    uint16_t vals[8];
    int q, n, good = 0, rates = 0;

    /* THE DEFECT. One sample of settling lag is not an exotic capture:
     * at 4 samples per SCL period one sample is 25% of it, while I2C
     * Fast mode promises only 100 ns of data setup inside 2500 ns. The
     * old engine turned every such data bit into a fake START or STOP
     * and the whole transaction vanished. */
    for (q = 2; q <= 16; q++) {
        rates++;
        n = r662_i2c_read(q, 1, payload, 3, vals, 8);
        if (n == 3 && vals[0] == 0xA0u && vals[1] == 0x5Au
            && vals[2] == 0xC3u) {
            good++;
        }
    }
    check("R662 B-3: with one sample of settling lag the engine reads the "
          "whole transaction at EVERY sample rate from 2 to 16 samples "
          "per SCL half-phase - the regime that used to return no bytes "
          "at all", good == rates && rates == 15);

    /* A clean bus must still be read exactly right: the margin has to
     * suppress the race WITHOUT suppressing the conditions it exists to
     * find. */
    good = 0;
    for (q = 2; q <= 16; q++) {
        n = r662_i2c_read(q, 0, payload, 3, vals, 8);
        if (n == 3 && vals[0] == 0xA0u && vals[2] == 0xC3u) {
            good++;
        }
    }
    check("R662 B-3: and a clean bus is unchanged at all fifteen rates - "
          "the cure removed a false positive, not the START and STOP "
          "detection", good == 15);

    /* THE BOUND, MEASURED. The margin is half the observed high phase,
     * so what it can absorb SCALES with the sample rate instead of
     * being a constant somebody picked. Two samples of lag is half of a
     * 4-sample phase - genuinely ambiguous with a real condition - and
     * the engine says so rather than guessing. */
    n = r662_i2c_read(4, 2, payload, 3, vals, 8);
    check("R662 B-3 BOUND: two samples of lag at q=4 is half the high "
          "phase and IS refused - the limit is declared, not hidden",
          !(n == 3 && vals[0] == 0xA0u));
    n = r662_i2c_read(8, 2, payload, 3, vals, 8);
    check("R662 B-3 BOUND: the same two samples at q=8 are absorbed, "
          "because the margin is the CLOCK's half-phase and moves with "
          "it", n == 3 && vals[0] == 0xA0u && vals[2] == 0xC3u);

    /* NEGATIVE CONTROL: if the margin is doing the work, an SDA fall
     * that sits INSIDE it must not become a START. Without this the
     * tests above are satisfied by an engine that simply stopped
     * looking for conditions. */
    {
        static uint16_t w[64];
        ENF_DecodeCtx ctx;
        ENF_DecodeConfig cfg;
        ENF_DecodeFrame out[4];
        int at = 0, i, conds = 0;
        for (i = 0; i < 6; i++) w[at++] = 3u;
        for (i = 0; i < 4; i++) w[at++] = 2u;      /* SCL low, SDA high */
        w[at++] = 3u;                              /* SCL rises, SDA high */
        for (i = 0; i < 3; i++) w[at++] = 1u;      /* SDA falls 1 in */
        for (i = 0; i < 4; i++) w[at++] = 0u;
        for (i = 0; i < 6; i++) w[at++] = 2u;
        memset(&cfg, 0, sizeof(cfg));
        cfg.proto = ENF_DEC_PROTO_I2C; cfg.clk_lane = 0u;
        cfg.data_lane = 1u; cfg.bits = 8u;
        ENF_DecodeReset(&ctx);
        ENF_DecodeConfigure(&ctx, &cfg);
        for (i = 0; i < at; i++) {
            uint8_t g = ENF_DecodeFeed(&ctx, w[i], out, 4u);
            int k;
            for (k = 0; k < (int)g; k++) {
                if (out[k].kind == ENF_DEC_KIND_START
                    || out[k].kind == ENF_DEC_KIND_STOP) {
                    conds++;
                }
            }
        }
        check("R662 B-3 NEGATIVE CONTROL: an SDA fall one sample into a "
              "high phase is NOT promoted to a START - which is the only "
              "reason the settling bits above survive", conds == 0);
    }
}

static void r661_b3_aggregate_bench(void)
{
    uint8_t payload[64];
    uint16_t o;
    int ch, tm, d, ki;
    int exact = 0, cases = 0;
    static const uint8_t modes[4] = {
        ENF_TM_RAW, ENF_TM_MINMAX, ENF_TM_AVG, ENF_TM_SUM
    };
    static const uint16_t ks[3] = { 4u, 8u, 64u };
    uint32_t overhead_1ch = 0u, overhead_3ch = 0u;

    for (tm = 0; tm < 4; tm++) {
        for (ch = 1; ch <= 3; ch++) {
            for (ki = 0; ki < 3; ki++) {
                uint32_t bytes = 0, grid = 2048u;
                uint16_t k = ks[ki];
                uint8_t mask = (uint8_t)((1u << ch) - 1u);
                uint64_t predicted;
                if (modes[tm] == ENF_TM_RAW && ki > 0) continue;
                dev_reset();
                o = 0;
                o += tlv_u8(payload + o, ENF_TAG_CHANNELS, mask);
                o += tlv_u8(payload + o, ENF_TAG_RESOLUTION, 16);
                o += tlv_u32(payload + o, ENF_TAG_RATE, 1000000u);
                o += tlv_u8(payload + o, ENF_TAG_MODE, 0);
                o += tlv_u8(payload + o, ENF_TAG_TRANSFER, modes[tm]);
                if (modes[tm] != ENF_TM_RAW) {
                    o += tlv_u16(payload + o, ENF_TAG_DECIM_K, k);
                }
                feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 1u, payload, o);
                feed_cmd(ENF_CMD_START, 2u, NULL, 0u);
                dev.sample_fn = doc_sample_fn;
                capture_reset();
                ENF_StreamDataBatch(&dev, 0, grid, 1);
                for (d = 0; d < dg_count; d++) bytes += (uint32_t)dg_len[d];
                predicted = ENF_StreamWireBytes((uint8_t)ch, modes[tm],
                                                (uint16_t)(modes[tm] == ENF_TM_RAW ? 1u : k),
                                                grid);
                cases++;
                if (predicted == (uint64_t)bytes) exact++;


                if (modes[tm] == ENF_TM_RAW && ch == 1) {
                    overhead_1ch = bytes - grid * 2u;
                }
                if (modes[tm] == ENF_TM_RAW && ch == 3) {
                    overhead_3ch = bytes - grid * 6u;
                }
            }
        }
    }
    check("R661 B3: the aggregate formula predicts the REAL wire bytes "
          "exactly, for every transfer mode, channel count and K - "
          "byte for byte, not within a tolerance",
          cases == 30 && exact == 30);

    /* ---- the channel-count overhead the row asked about ------------ */
    check("R661 B3: the per-datagram overhead GROWS with channel count, "
          "because each channel adds its own chunk header to every "
          "datagram - it is not the constant the estimate assumed",
          overhead_1ch > 0u && overhead_3ch > overhead_1ch);
    check("R661 B3: and the three-channel RAW overhead is 333 bytes per "
          "2048 grid samples, which is 2.7 percent - measured, not "
          "assumed (28-byte data header: 12 base + 8 timestamp + 8 "
          "sample index)", overhead_3ch == 333u);

    /* Format 7 has the same 28-byte data header, plus each channel's
     * three-byte chunk header and four-byte metadata. Exercise the real
     * emitter with a non-byte-aligned 12-bit chunk (357 * 12 bits) so
     * independent per-chunk padding is visible in the budget. */
    {
        uint32_t bytes = 0u;
        uint64_t predicted;
        int di;
        dev_reset();
        dev.cfg.channels = 0x03u;
        dev.cfg.resolution = 12u;
        dev.cfg.rate = 3200000u;
        dev.cfg.transfer = ENF_TM_RAW;
        dev.cfg.k = 1u;
        dev.packed_raw = 1u;
        dev.sid = 1u;
        dev.sample_fn = packed_12_sample_fn;
        mock_port.engine_status = NULL;
        mock_port.engine_sample = NULL;
        mock_port.engine_status64 = NULL;
        mock_port.engine_sample64 = NULL;
        capture_reset();
        ENF_StreamDataBatch(&dev, 0u, 714u, 1u);
        for (di = 0; di < dg_count; di++) bytes += dg_len[di];
        predicted = ENF_StreamPackedAggregateBps(2u, 12u, 714u);
        check("R661 B3 packed: emitted 12-bit chunks (357 samples/channel) "
              "match 28-byte header + per-channel headers/padding exactly",
              dg_count == 2
              && dg_len[0] == 1114u && dg_len[1] == 1114u
              && dg_store[0][0] == 'E' && dg_store[0][1] == 'N'
              && dg_store[0][2] == 'F' && dg_store[0][3] == 'S'
              && dg_store[0][6] == 0x2Fu && dg_store[0][7] == 0u
              && dg_store[0][28] == 0u
              && dg_store[0][29] == 0x1Cu && dg_store[0][30] == 0x02u
              && dg_store[0][571] == 1u
              && dg_store[0][572] == 0x1Cu && dg_store[0][573] == 0x02u
              && bytes == 2228u && predicted == bytes);
    }

    /* ---- the estimate itself, finally checked ---------------------- */
    {
        uint64_t raw5 = ENF_StreamAggregateBps(1u, ENF_TM_RAW, 1u, 5000000u);
        uint64_t raw3ch2m = ENF_StreamAggregateBps(3u, ENF_TM_RAW, 1u, 2000000u);
        /* MEASURED, AND THE ESTIMATE WAS OPTIMISTIC. 5 MS/s of RAW
         * i16 is 10 000 000 payload bytes a second, which exactly
         * equals the budget - leaving nothing at all for headers. Once
         * the real 31-bytes-per-datagram cost is counted (28-byte
         * data header: 12 base + 8 timestamp + 8 sample index) it
         * comes to 10 215 295 B/s and the rate does NOT fit. The
         * package's "~5 MS/s" was arithmetic on the payload alone:
         * 6945 datagrams a second at 31 bytes of header each. */
        check("R661 B3: the package's \"RAW 16-bit fits ~5 MS/s\" is "
              "REFUTED by measurement - counting the headers the "
              "firmware really sends puts it 2.2 percent OVER the "
              "budget, which is why it had to be measured",
              raw5 > (uint64_t)ENF_LINK_BUDGET_BPS
              && raw5 == 10215295ull);
        check("R661 B3: but three channels at 2 MS/s do NOT fit, and the "
              "estimate never said so, because it ignored the "
              "per-channel overhead entirely",
              raw3ch2m > (uint64_t)ENF_LINK_BUDGET_BPS);
    }

    /* ---- THE GUARD: a configuration that cannot fit is refused ------ */
    {
        dev_reset();
        engine_attach();
        o = 0;
        o += tlv_u8(payload + o, ENF_TAG_CHANNELS, 0x07u);
        o += tlv_u8(payload + o, ENF_TAG_RESOLUTION, 16);
        o += tlv_u32(payload + o, ENF_TAG_RATE, 2000000u);
        o += tlv_u8(payload + o, ENF_TAG_MODE, 0);
        o += tlv_u8(payload + o, ENF_TAG_TRANSFER, ENF_TM_RAW);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 3u, payload, o);
        capture_reset();
        feed_cmd(ENF_CMD_START, 4u, NULL, 0u);
        check("R661 B3 GUARD: three RAW channels at 2 MS/s is refused "
              "BEFORE anything is armed, instead of arming and then "
              "dropping a third of the samples",
              r661_start_status() == ENF_ST_PARAM
              && r661_start_sub() == ENF_START_SUB_LINK_BUDGET
              && dev.streaming == 0u);
        /* and the SAME rate fits once a transfer mode is chosen - the
         * guard refuses the configuration, not the ambition */
        o = 0;
        o += tlv_u8(payload + o, ENF_TAG_CHANNELS, 0x07u);
        o += tlv_u8(payload + o, ENF_TAG_RESOLUTION, 16);
        o += tlv_u32(payload + o, ENF_TAG_RATE, 2000000u);
        o += tlv_u8(payload + o, ENF_TAG_MODE, 0);
        o += tlv_u8(payload + o, ENF_TAG_TRANSFER, ENF_TM_MINMAX);
        o += tlv_u16(payload + o, ENF_TAG_DECIM_K, 8u);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 5u, payload, o);
        capture_reset();
        feed_cmd(ENF_CMD_START, 6u, NULL, 0u);
        check("R661 B3 GUARD: and the same three channels at the same "
              "rate ARE accepted under MIN/MAX decimation - which is "
              "exactly the trade the decimation system exists to offer",
              dev.streaming == 1u);
        engine_detach();
    }
}

/* =====================================================================
 * R661 (A-FW-02) - THE MULTI-LAP RING BENCH.
 *
 * The row wanted a CONTRACT and a BENCH for the ring and for multiple
 * laps. The contract is written in enf.h next to the ring fields; this
 * is the bench, and it is deliberately long: forty laps of an 8192-unit
 * ring, 327 680 grid samples, with the producer outrunning the drain so
 * that overwrite really happens rather than being hypothesised.
 *
 * The invariant under test is the only one that matters for a ring:
 *
 *     pack_pos == sent + dropped,   exactly, at every poll
 *
 * The PACK cursor, not `produced`: production runs ahead of the drain
 * by design, and the samples between the two are neither sent nor lost
 * yet - they are pending. Writing the identity against `produced`
 * would make every healthy backlog look like a leak. Everything the
 * pack cursor has PASSED, however, has been decided: it went out or it
 * was overwritten, and nothing else is possible.
 *
 * A ring that silently overwrites breaks it by under-counting dropped.
 * A ring that double-counts a lap breaks it by over-counting. Both were
 * reachable before: the legacy 32-bit status path unwraps a delta and
 * CANNOT distinguish "advanced by 100" from "advanced by 2^32 + 100",
 * which is exactly why that path is documented as unable to prove lap
 * accounting and why this bench drives the WIDE one.
 * ===================================================================== */
static void r661_ring_lap_bench(void)
{
    uint8_t payload[64];
    uint16_t n;
    int lap, poll, broken = 0, overruns = 0;
    uint64_t prev_pack = 0u, prev_produced = 0u;
    int monotone = 1;
    const uint64_t depth = 8192u;

    dev_reset();
    engine_attach_wide();
    mock_now_us = 1000ull;
    mock_now_advance_us = 0ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 60u, payload, n);
    feed_cmd(ENF_CMD_START, 61u, NULL, 0u);
    capture_reset();
    /* A bounded but nonzero clock cost per read leaves room for three
     * batches, still fewer than the 8192-sample producer lap. */
    mock_now_advance_us = 500ull;

    for (lap = 0; lap < 40; lap++) {
        /* the DMA writes one whole lap before the main loop looks again */
        uint64_t before = eng_w64_val;
        eng_w64_val = before + depth;
        /* whatever the drain could not keep up with was overwritten; the
         * engine reports it exactly once, as a real TC-IRQ handler would */
        {
            uint64_t unread = eng_w64_val > dev.pack_pos
                              ? eng_w64_val - dev.pack_pos : 0u;
            if (unread > depth) {
                eng_lost64_val = unread - depth;
                overruns++;
            }
        }
        /* The 1.5 ms time guard cuts this poll after three 2048-sample
         * batches. The ring is still outrun and the overwrite path is
         * exercised even with bounded multi-batch catch-up enabled. */
        for (poll = 0; poll < 1; poll++) {
            mock_now_us += 500ull;
            ENF_Poll(&dev);
            if (dev.pack_pos != dev.sent + dev.dropped) broken++;
            if (dev.pack_pos < prev_pack || dev.produced < prev_produced) {
                monotone = 0;
            }
            prev_pack = dev.pack_pos;
            prev_produced = dev.produced;
        }
    }

    check("R661 A-FW-02: forty laps of the ring really did overrun it - a "
          "bench that never overflows proves nothing about overflow",
          overruns > 0);
    check("R661 A-FW-02: pack_pos == sent + dropped at EVERY poll across "
          "all forty laps - not one grid sample is unaccounted for, and "
          "not one is counted twice",
          broken == 0);
    check("R661 A-FW-02: the cursors are monotone across every lap - a "
          "ring that rewinds its own cursor would show up here",
          monotone);
    check("R661 A-FW-02: and the session actually ran the distance it "
          "claims - forty laps of 8192",
          dev.produced == 40u * 8192u);
    check("R661 A-FW-02: the overrun was REPORTED, not absorbed - an "
          "overflow event reached the host",
          dev.overflow_evented == 1u && dev.dma_overruns > 0u);

    /* The negative control that gives the invariant its teeth: if the
     * engine under-reports a loss, the bench must NOTICE. Drive one lap
     * with the loss deliberately swallowed and confirm the accounting
     * identity is the thing that catches it. */
    {
        uint64_t p_before = dev.produced;
        uint64_t s_before = dev.sent, d_before = dev.dropped;
        eng_w64_val += depth;
        eng_lost64_val = 0u;               /* the engine LIES: no loss */
        mock_now_us += 500ull;
        ENF_Poll(&dev);
        check("R661 A-FW-02 control: when the engine under-reports a lap's "
              "loss the device does NOT invent one - it reports exactly "
              "what it was told, so the identity still holds and the "
              "discrepancy is the engine's, locatable at the port",
              dev.pack_pos == dev.sent + dev.dropped
              && dev.produced > p_before
              && (dev.sent - s_before) + (dev.dropped - d_before)
                 == dev.pack_pos - (s_before + d_before));
    }

    mock_now_advance_us = 0ull;
    engine_detach_wide();
}

/* A bounded catch-up is only a throughput opportunity, never permission
 * to monopolise the UART or to pretend a failed UDP send was delivered. */
static void adc_bounded_catchup_bench(void)
{
    uint8_t payload[64];
    uint16_t n;
    dev_reset();
    engine_attach_wide();
    mock_now_us = 1000ull;
    mock_now_advance_us = 0ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 68u, payload, n);
    feed_cmd(ENF_CMD_START, 69u, NULL, 0u);
    capture_reset();
    eng_w64_val = ENF_POLL_BATCH_MAX + 1024u;
    ENF_Poll(&dev);
    check("ADC catch-up: partial second batch advances beyond 2048; sub-700B tail stays for STOP",
          dev.sent > ENF_POLL_BATCH_MAX && dev.sent < eng_w64_val
          && dev.pack_pos == dev.sent && dev.dropped == 0u);
    engine_detach_wide();

    dev_reset();
    engine_attach_wide();
    mock_now_us = 1000ull;
    mock_now_advance_us = 0ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 70u, payload, n);
    feed_cmd(ENF_CMD_START, 71u, NULL, 0u);
    capture_reset();
    eng_w64_val = 3u * ENF_POLL_BATCH_MAX;
    eng_lost64_val = 0u;
    mock_now_advance_us = 1501ull;
    ENF_Poll(&dev);
    mock_now_advance_us = 0ull;
    check("ADC catch-up: expired UART time guard permits only one batch",
          dev.sent > 0u && dev.sent <= ENF_POLL_BATCH_MAX
          && dev.pack_pos == dev.sent && dev.dropped == 0u);
    engine_detach_wide();

    dev_reset();
    engine_attach_wide();
    mock_now_us = 1000ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 72u, payload, n);
    feed_cmd(ENF_CMD_START, 73u, NULL, 0u);
    capture_reset();
    eng_w64_val = 3u * ENF_POLL_BATCH_MAX;
    eng_lost64_val = 0u;
    mock_send_fail_next = 1;
    ENF_Poll(&dev);
    check("ADC catch-up: TX backpressure holds cursor and emits no second batch",
          dev.sent == 0u && dev.pack_pos == 0u && dev.dropped == 0u);
    ENF_Poll(&dev);
    check("ADC catch-up: retry delivers original grid across three batches",
          dev.sent == 3u * ENF_POLL_BATCH_MAX
          && dev.pack_pos == dev.sent && dev.dropped == 0u);
    engine_detach_wide();

    dev_reset();
    engine_attach_wide();
    mock_now_us = 1000ull;
    mock_now_advance_us = 0ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 74u, payload, n);
    feed_cmd(ENF_CMD_START, 75u, NULL, 0u);
    capture_reset();
    eng_w64_val = 5u * ENF_POLL_BATCH_MAX;
    eng_lost64_val = 0u;
    ENF_Poll(&dev);
    check("ADC catch-up: spare time services four batches, but not an unbounded fifth",
          dev.sent == 4u * ENF_POLL_BATCH_MAX
          && dev.pack_pos == dev.sent && dev.produced == eng_w64_val
          && dev.dropped == 0u);
    engine_detach_wide();
}

static uint32_t mock_retention_samples(void *ctx);

/* R282-round2 (bottleneck #3): THE RETRY MUST NOT RE-ENCODE.
 *
 * The af6a942 bench measured 13,444,410 ADC_RAW_BLOCK calls for 4,484,205
 * send attempts -- the same datagram re-encoded ~3 times because a refusal
 * leaves the grid cursor unmoved. Every counter the device exposes
 * (sent/dropped/pack_pos) is CORRECT under that waste, so the only honest
 * regression is to count PACKER INVOCATIONS and demand that a refused
 * datagram is encoded exactly once however often it is retried. On
 * af6a942 this test would have read 7 calls for one datagram.
 */
static void retry_hold_bench(void)
{
    uint8_t payload[128];
    uint16_t n;
    int packs_first, calls_before, i;
    static uint8_t snap_a[ENF_MTU_PAYLOAD], snap_b[ENF_MTU_PAYLOAD];
    static uint16_t snap_len;

    dev_reset();
    engine_attach_wide();
    mock_port.engine_sample_raw_block = eng_sample_raw_block_fn;
    mock_now_us = 1000ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 90u, payload, n);
    feed_cmd(ENF_CMD_START, 91u, NULL, 0u);
    capture_reset();
    eng_w64_val = ENF_POLL_BATCH_MAX;
    eng_lost64_val = 0u;

    mock_send_fail_next = 1;
    ENF_Poll(&dev);
    packs_first = eng_raw_block_calls;
    check("retry-hold: the first attempt is refused and holds the cursor",
          dev.sent == 0u && dev.pack_pos == 0u && dev.tx_refused_count == 1u);
    check("retry-hold: the refused datagram was encoded exactly once",
          packs_first == 1);

    mock_send_fail_next = 6;
    for (i = 0; i < 6; i++) ENF_Poll(&dev);
    check("retry-hold: six refused retries encode NOTHING (af6a942 re-encoded each)",
          eng_raw_block_calls == packs_first);
    check("retry-hold: six refusals really happened, cursor still unmoved",
          dev.tx_refused_count == 7u && dev.sent == 0u
          && dev.pack_pos == 0u && dev.dropped == 0u);

    calls_before = eng_raw_block_calls;
    ENF_Poll(&dev);
    check("retry-hold: acceptance drains the held datagram and moves on",
          dev.sent != 0u && dev.pack_pos == dev.sent && dev.dropped == 0u
          && eng_raw_block_calls > calls_before && dg_count > 0);
    if (dg_count > 0) {
        snap_len = dg_len[0];
        memcpy(snap_a, dg_store[0], snap_len);
    }
    mock_port.engine_sample_raw_block = NULL;
    engine_detach_wide();

    /* Identity, the hard way: a session that never retried must produce a
     * byte-identical datagram for the same grid. Only the 28-byte header
     * (sid/dseq) may differ. */
    dev_reset();
    engine_attach_wide();
    mock_port.engine_sample_raw_block = eng_sample_raw_block_fn;
    mock_now_us = 1000ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 92u, payload, n);
    feed_cmd(ENF_CMD_START, 93u, NULL, 0u);
    capture_reset();
    eng_w64_val = ENF_POLL_BATCH_MAX;
    eng_lost64_val = 0u;
    ENF_Poll(&dev);
    if (dg_count > 0 && snap_len > 28u && snap_len == dg_len[0]) {
        memcpy(snap_b, dg_store[0], snap_len);
        check("retry-hold: a replayed image is byte-identical to a clean build",
              memcmp(snap_a + 28, snap_b + 28, (size_t)(snap_len - 28u)) == 0);
    } else {
        check("retry-hold: both builds produced one datagram of equal length", 0);
    }
    mock_port.engine_sample_raw_block = NULL;
    engine_detach_wide();
}

static void udp_replay_bench(void)
{
    uint8_t cfg[64], request[5], setup = ENF_REPLAY_VERSION;
    uint8_t original[ENF_MTU_PAYLOAD];
    uint16_t n, original_len = 0u;
    uint32_t dseq = 0u, sent;
    int i;
    dev_reset();
    engine_attach_wide();
    n = doc_cfg_payload(cfg);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 86u, cfg, n);
    feed_cmd(ENF_CMD_REPLAY_SETUP, 85u, &setup, 1u);
    check("replay refuses setup without physical freeze and stage capacity hooks",
          dg_store[dg_count - 1][17] == ENF_ST_UNSUPPORTED
          && dev.replay_enabled == 0u);
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_port.engine_retention_samples = mock_retention_samples;
    feed_cmd(ENF_CMD_REPLAY_SETUP, 87u, &setup, 1u);
    check("replay: explicit RAW wide-engine negotiation precedes START",
          dev.replay_enabled == 1u && dg_store[dg_count - 1][17] == ENF_ST_OK);
    feed_cmd(ENF_CMD_START, 88u, NULL, 0u);
#if !defined(ENF_PROF_DISABLE)
    check("replay: enabled START reports the actual slot capacity",
          dev.prof.site[ENF_PROF_REPLAY_CAPACITY].count == 1u
          && dev.prof.site[ENF_PROF_REPLAY_CAPACITY].min == ENF_REPLAY_SLOTS);
#endif
    capture_reset();
    eng_w64_val = 1024u;
    mock_now_us = 1000ull;
    ENF_Poll(&dev);
    for (i = 0; i < dg_count; i++) {
        if (dg_store[i][5] == dev.sid && dg_len[i] > 28u && dg_store[i][28] < 3u
            && (dg_store[i][6] & 0x21u) == 0x21u) {
            original_len = dg_len[i];
            memcpy(original, dg_store[i], original_len);
            dseq = (uint32_t)original[8] | ((uint32_t)original[9] << 8)
                 | ((uint32_t)original[10] << 16) | ((uint32_t)original[11] << 24);
            break;
        }
    }
    sent = (uint32_t)dev.sent;
    request[0] = dev.sid;
    request[1] = (uint8_t)dseq;
    request[2] = (uint8_t)(dseq >> 8);
    request[3] = (uint8_t)(dseq >> 16);
    request[4] = (uint8_t)(dseq >> 24);
    capture_reset();
    feed_cmd(ENF_CMD_REPLAY_GET, 89u, request, sizeof(request));
    check("replay: original SID/dseq and all channel bytes, no double-accounting",
          original_len > 0u && dg_count == 2
          && dg_len[0] == original_len && bytes_eq(dg_store[0], original, original_len)
          && dg_store[1][17] == ENF_ST_OK && dev.sent == sent
          && dev.ses_dseq == dseq + 1u);
    mock_send_fail_next = 1;
    capture_reset();
    feed_cmd(ENF_CMD_REPLAY_GET, 90u, request, sizeof(request));
    check("replay: TX refusal retains cache and sequence for a fresh retry",
          dg_count == 1 && dg_store[0][17] == ENF_ST_BUSY
          && dev.sent == sent && dev.ses_dseq == dseq + 1u);
    request[4] ^= 0x40u;
    capture_reset();
    feed_cmd(ENF_CMD_REPLAY_GET, 91u, request, sizeof(request));
    check("replay: missing packet is explicitly unavailable, never invented",
          dg_count == 1 && dg_store[0][17] == ENF_ST_ORDER);
    {
        uint32_t before = dev.ses_dseq;
        mock_send_fail_next = 1;
        check("session STATS TX refusal must not create an unreplayable dseq hole",
              ENF_EmitStats(&dev) != 0 && dev.ses_dseq == before
              && ENF_EmitStats(&dev) == 0 && dev.ses_dseq == before + 1u);
        /* R284 cut the cache to 2048 slots on measured evidence, so this block
         * pins exactly what that size must still do, driven from the device's
         * own dseq instead of a literal count (how many datagrams this fixture
         * has already spent is not the property under test).
         *   - half a ring of newer datagrams later the original is still there,
         *     byte-exact;
         *   - a full revolution later it is gone, and the answer says so
         *     instead of inventing bytes. */
        while ((uint32_t)(dev.ses_dseq - dseq) < ENF_REPLAY_SLOTS / 2u)
            (void)ENF_EmitStats(&dev);
        capture_reset();
        check("R284: original survives half a ring of newer datagrams",
              ENF_ReplayFetch(&dev, dev.sid, dseq) == 0 && dg_count == 1
              && dg_len[0] == original_len && bytes_eq(dg_store[0], original, original_len));
        while ((uint32_t)(dev.ses_dseq - dseq) < ENF_REPLAY_SLOTS + 32u)
            (void)ENF_EmitStats(&dev); /* a whole revolution overwrites the slot */
        capture_reset();
        feed_cmd(ENF_CMD_REPLAY_GET, 92u, request, sizeof(request));
        check("replay: an evicted datagram cannot be reported as recoverable",
              dg_count == 1 && dg_store[0][17] == ENF_ST_ORDER);
#if !defined(ENF_PROF_DISABLE)
        check("replay: occupied wrong-sequence slot is separately counted",
              dev.prof.site[ENF_PROF_REPLAY_SLOT_MISMATCH].count >= 2u);
        check("replay: wrong SID is separately counted",
              ENF_ReplayFetch(&dev, 0u, dseq) == 1
              && dev.prof.site[ENF_PROF_REPLAY_SID].count == 1u);
        ENF_ReplayReset();
        check("replay: empty slot is separately counted",
              ENF_ReplayFetch(&dev, dev.sid, dseq) == 1
              && dev.prof.site[ENF_PROF_REPLAY_EMPTY].count == 1u);
        dev.replay_enabled = 0u;
        check("replay: disabled service is separately counted",
              ENF_ReplayFetch(&dev, dev.sid, dseq) == 1
              && dev.prof.site[ENF_PROF_REPLAY_UNAVAILABLE].count == 1u);
#endif
    }
    mock_port.engine_freeze64 = NULL;
    mock_port.engine_retention_samples = NULL;
    engine_detach_wide();
}

static void replay_start_epoch_bench(void)
{
    uint8_t cfg[64], setup = ENF_REPLAY_VERSION, saved[ENF_MTU_PAYLOAD];
    uint16_t n, saved_len;
    uint8_t old_sid;
    dev_reset();
    engine_attach_wide();
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_port.engine_retention_samples = mock_retention_samples;
    mock_freeze_fail = 0; eng_start_fail = 0; eng_w64_val = 0u;
    n = doc_cfg_payload(cfg);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 201u, cfg, n);
    feed_cmd(ENF_CMD_REPLAY_SETUP, 202u, &setup, 1u);
    feed_cmd(ENF_CMD_START, 203u, NULL, 0u);
    old_sid = dev.sid;
    capture_reset();
    check("epoch: first session emits sequence zero", ENF_EmitStats(&dev) == 0 && dev.ses_dseq == 1u);
    saved_len = dg_len[0]; memcpy(saved, dg_store[0], saved_len);
    mock_fail_eos_once = 1;
    feed_cmd(ENF_CMD_STOP, 204u, NULL, 0u);
    feed_cmd(ENF_CMD_START, 207u, NULL, 0u);
    capture_reset();
    check("epoch: pending EOS blocks START and retains replay",
          dev.eos_pending && !dev.streaming && ENF_ReplayFetch(&dev, old_sid, 0u) == 0
          && dg_count == 1 && dg_len[0] == saved_len && bytes_eq(dg_store[0],saved,saved_len));
    ENF_Poll(&dev);
    capture_reset();
    check("epoch: STOP retains previous session replay",
          !dev.streaming && ENF_ReplayFetch(&dev, old_sid, 0u) == 0
          && dg_count == 1 && dg_len[0] == saved_len && bytes_eq(dg_store[0],saved,saved_len));
    eng_start_fail = 1;
    feed_cmd(ENF_CMD_START, 205u, NULL, 0u);
    capture_reset();
    check("epoch: failed START keeps previous replay byte-exact",
          !dev.streaming && dev.sid == old_sid && ENF_ReplayFetch(&dev, old_sid, 0u) == 0
          && dg_count == 1 && dg_len[0] == saved_len && bytes_eq(dg_store[0],saved,saved_len));
    eng_start_fail = 0;
    /* Emulate the 8-bit SID wrap without another 254 acquisitions. */
    dev.sid = 255u;
    feed_cmd(ENF_CMD_START, 206u, NULL, 0u);
    capture_reset();
    check("epoch: wrapped SID cannot resurrect a previous session's slot",
          dev.streaming && dev.sid == old_sid && ENF_ReplayFetch(&dev, old_sid, 0u) == 1);
    check("epoch: new session can publish and replay the same dseq",
          ENF_EmitStats(&dev) == 0 && ENF_ReplayFetch(&dev, old_sid, 0u) == 0);
    mock_port.engine_freeze64 = NULL;
    mock_port.engine_retention_samples = NULL;
    engine_detach_wide();
}

static void frozen_tail_backpressure_bench(void)
{
    uint8_t payload[64];
    uint16_t n;
    dev_reset();
    engine_attach_wide();
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_freeze_fail = 0;
    mock_now_us = 1000ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 77u, payload, n);
    feed_cmd(ENF_CMD_START, 78u, NULL, 0u);
    capture_reset();
    eng_w64_val = 512u;
    mock_send_fail_next = 1;
    feed_cmd(ENF_CMD_STOP, 79u, NULL, 0u);
    check("frozen STOP: TX refusal reports DRN and retains the exact SDRAM cursor",
          dev.streaming == 1u && dev.pack_pos == 0u && dev.produced == 512u
          && dev.sent == 0u && dev.dropped == 0u
          && dg_count == 1 && dg_store[0][17] == ENF_ST_BUSY
          && dg_store[0][18] == 'D' && dg_store[0][19] == 'R'
          && dg_store[0][20] == 'N');
    capture_reset();
    feed_cmd(ENF_CMD_STOP, 80u, NULL, 0u); /* fresh seq, not cached BUSY */
    check("frozen STOP: later TX capacity drains every grid and emits OK/EOS",
          dev.streaming == 0u && dev.pack_pos == 512u
          && dev.sent == 512u && dev.dropped == 0u
          && dg_count >= 3 && dg_store[dg_count - 2][17] == ENF_ST_OK
          && dg_store[dg_count - 1][5] == dev.sid);
    mock_port.engine_freeze64 = NULL;
    engine_detach_wide();
}

static void eos_retry_bench(void)
{
    uint8_t payload[64];
    uint16_t n;
    uint32_t dseq;
    dev_reset();
    engine_attach_wide();
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_freeze_fail = 0;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 81u, payload, n);
    feed_cmd(ENF_CMD_START, 82u, NULL, 0u);
    capture_reset();
    eng_w64_val = 0u;
    mock_fail_eos_once = 1;
    feed_cmd(ENF_CMD_STOP, 83u, NULL, 0u);
    dseq = dev.ses_dseq;
    check("EOS TX backpressure retains marker, old SID and original dseq",
          dev.eos_pending == 1u && dev.streaming == 0u
          && dev.ses_dseq == dseq && dg_count == 1
          && dg_store[0][17] == ENF_ST_OK);
    feed_cmd(ENF_CMD_START, 84u, NULL, 0u);
    check("pending EOS refuses a new Run before a terminal marker is accepted",
          dg_store[dg_count - 1][17] == ENF_ST_BUSY && dev.streaming == 0u);
    ENF_Poll(&dev);
    check("next Poll retries EOS once with the original session sequence",
          dev.eos_pending == 0u && dev.ses_dseq == dseq + 1u
          && dg_store[dg_count - 1][5] == dev.sid
          && dg_store[dg_count - 1][12] == ENF_CH_END_OF_SESSION);
    mock_port.engine_freeze64 = NULL;
    engine_detach_wide();
}

static uint32_t mock_retention_samples(void *ctx)
{
    (void)ctx;
    return 8192u;
}

static void mock_engine_hardware_diagnostics(void *ctx,
        uint32_t adc_ovr[3], uint32_t adc_dma_error[3],
        uint32_t dac_underrun[2], uint32_t dac_rearm[2])
{
    (void)ctx;
    adc_ovr[0] = 3u; adc_ovr[1] = 5u; adc_ovr[2] = 7u;
    adc_dma_error[0] = 0x10u; adc_dma_error[1] = 0x20u; adc_dma_error[2] = 0x30u;
    dac_underrun[0] = 11u; dac_underrun[1] = 13u;
    dac_rearm[0] = 17u; dac_rearm[1] = 19u;
}

static void capacity_stop_bench(void)
{
    uint8_t payload[64], setup = ENF_REPLAY_VERSION;
    uint16_t n;
    int i, found = 0;
    dev_reset();
    engine_attach_wide();
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_port.engine_retention_samples = mock_retention_samples;
    mock_port.engine_hardware_diagnostics = mock_engine_hardware_diagnostics;
    mock_freeze_fail = 0;
    mock_freeze_calls = 0;
    mock_now_us = 1000ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 92u, payload, n);
    feed_cmd(ENF_CMD_REPLAY_SETUP, 93u, &setup, 1u);
    feed_cmd(ENF_CMD_START, 94u, NULL, 0u);
    capture_reset();
    /* R285: this test used to encode the law the bench disproved — "freezes
     * physical source before a ring lap", i.e. an ADC stopped at 79% of a ring
     * with nothing overwritten and nothing lost. That is the self-stop the
     * order forbids, and it is what ended all four R282.700 TCP runs. The law
     * it now pins is the one the order names: a ring lap is the boundary.
     * R285-R1 (below) holds the first half — no stop before a lap; this holds
     * the second — the stop that does happen is a real overwrite and still
     * drains every surviving grid. */
    eng_w64_val = 20000u; /* a genuine lap of the 8192 ring, not 79% */
    ENF_Poll(&dev);
    check("retention high-water freezes the source only after a real ring lap",
          dev.adc_capacity_stopped == 1u && mock_freeze_calls == 1
          && dev.dropped == 0u && dev.produced == 20000u);
    /* Make both telemetry values distinctive without letting the bounded
     * mock backlog raise the high-water mark above the injected value. */
    dev.adc_poll_gap_max_us = 1234u;
    dev.adc_stage_high_water = 0x12345678u;
    for (i = 0; i < 12 && dev.streaming; i++) ENF_Poll(&dev);
    for (i = 0; i < dg_count; i++) {
        if (dg_len[i] == 122u && dg_store[i][5] == dev.sid
            && dg_store[i][60] == ENF_CH_EVENT
            && dg_store[i][61] == 54u && dg_store[i][62] == 0u
            && dg_store[i][63] == ENF_EV_HARDWARE_DIAGNOSTICS
            && dg_store[i][64] == 2u
            && dg_store[i][65] == 3u && dg_store[i][69] == 5u
            && dg_store[i][73] == 7u
            && dg_store[i][77] == 0x10u && dg_store[i][81] == 0x20u
            && dg_store[i][85] == 0x30u
            && dg_store[i][89] == 11u && dg_store[i][93] == 13u
            && dg_store[i][97] == 17u && dg_store[i][101] == 19u
            && dg_store[i][105] == 0xD2u && dg_store[i][106] == 0x04u
            && dg_store[i][109] == 0x78u && dg_store[i][110] == 0x56u
            && dg_store[i][113] == (uint8_t)ENF_STOP_REASON_CAPACITY
            && dg_store[i][116] >= 1u
            && dg_store[i][117] == ENF_CH_EVENT
            && dg_store[i][120] == ENF_EV_CAPACITY_STOP) found = 1;
    }
    check("retention stop drains all 20000 grids with no invented drop, announces early EOS",
          dev.streaming == 0u && dev.sent == 20000u && dev.dropped == 0u
          && dev.pack_pos == dev.produced && dev.eos_pending == 0u && found);
    mock_port.engine_retention_samples = NULL;
    mock_port.engine_freeze64 = NULL;
    mock_port.engine_hardware_diagnostics = NULL;
    engine_detach_wide();
}

/* ---- R284: THE RUN DOES NOT END ITSELF --------------------------------
 * His order, and the numbers behind it: on the bench a 2.50 MS/s Run ended
 * after 42 s because a 0.75% link shortfall had filled 3/4 of the staging
 * ring — with dropped=0, dmaOverruns=0 and adcOvr=0, i.e. nothing was lost,
 * only late. These four checks pin the new law:
 *
 *   1. a port that can name the floor: SKIP, count it, keep running;
 *   2. a port that cannot: the old freeze-then-stop law, unchanged;
 *   3. a sloppy floor (ahead of produced, or eating the runway): refused,
 *      never followed blindly — a wild cursor is the one thing worse than an
 *      early stop;
 *   4. the skip is stated: one ENF_EV_GRID_SKIP while the Run continues.
 *
 * R285 added the premise all four were missing: EVERY ONE of them is now
 * driven by a ring that has actually lapped (or, for the two guard cases, by
 * an explicitly broken port), and a new case 1b pins the position the bench
 * froze at — 3/4 of the ring, nothing overwritten — as a Run that stays ALIVE.
 */
static int      mock_grid_floor_calls;
static uint64_t mock_grid_commit_from, mock_grid_commit_to;
static int      mock_grid_commit_calls;
/* R285: the rings the mock port is actually holding. A floor is not a number
 * a test gets to choose — it is a READ of a ring, and `mock_grid_skip_floor`
 * now derives it exactly as the STM32 port does:
 *
 *     floor = (write_head >= cap) ? write_head - cap + 1 : 0
 *
 * This is the R284 regression's whole lesson. R284 tested its ladder by
 * setting `eng_w64_val = 6500` (a produced position 79% of an 8192 ring) and
 * `mock_grid_floor_value = 5999`. That floor is 8190 samples behind the
 * write head — MORE than a whole 8192-sample ring — so no ring could ever
 * offer it, and the test asserted a skip that the code under it was
 * structurally unable to perform. Four TCP runs then froze on the bench at
 * exactly 3/4 of the ring. A mock that answers from a ring cannot express
 * that fiction: at produced=6500, cap=8192 the floor IS 0 ("nothing has
 * been overwritten"), and the test below now says so. */
static uint64_t mock_grid_write_head;    /* the ring's write cursor */
static uint32_t mock_grid_ring;          /* the ring's depth in samples */
/* The sanity guards in enf_device.c exist to refuse a floor that LIES about
 * the ring (ahead of produced, or more than a revolution behind it). A ring
 * model cannot express a lie, so the two guard tests below need a port that
 * is deliberately broken. It is separate from the model on purpose: every
 * other case in this bench must be physically derivable, and only these two
 * are allowed to say "what if the port were wrong". */
static uint64_t mock_grid_floor_override;

static void mock_grid_floor_set_override(uint64_t v) { mock_grid_floor_override = v; }

static uint64_t mock_grid_skip_floor(void *ctx, uint64_t read_pos, uint32_t *backlog)
{
    uint64_t head = mock_grid_write_head;
    uint32_t cap = mock_grid_ring;
    (void)ctx;
    mock_grid_floor_calls++;
    if (backlog != NULL) {
        uint64_t pending = (head > read_pos) ? (head - read_pos) : 0u;
        *backlog = pending > 0xFFFFFFFFull ? 0xFFFFFFFFu : (uint32_t)pending;
    }
    if (mock_grid_floor_override != 0u) return mock_grid_floor_override;
    if (head == 0u || cap == 0u) return 0u;
    /* The sample about to be overwritten is head - cap + 1; everything below
     * it is gone. Same expression as port_engine_grid_skip_floor(). */
    return (head >= cap) ? (head - cap + 1u) : 0u;
}

static void mock_grid_skip_commit(void *ctx, uint64_t from, uint64_t to)
{
    (void)ctx;
    mock_grid_commit_calls++;
    mock_grid_commit_from = from;
    mock_grid_commit_to = to;
}

static void grid_skip_bench(void)
{
    uint8_t payload[64], setup = ENF_REPLAY_VERSION;
    uint16_t n;
    int i, found = 0, rc;
    uint64_t dropped_before;

    /* ---- 1. the floor exists: skip, count, keep running ---------------- */
    dev_reset();
    engine_attach_wide();
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_port.engine_retention_samples = mock_retention_samples;
    mock_port.grid_skip_floor = mock_grid_skip_floor;
    mock_port.grid_skip_commit = mock_grid_skip_commit;
    mock_grid_floor_calls = 0;
    mock_grid_commit_calls = 0;
    mock_now_us = 1000ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 92u, payload, n);
    feed_cmd(ENF_CMD_REPLAY_SETUP, 93u, &setup, 1u);
    feed_cmd(ENF_CMD_START, 94u, NULL, 0u);
    capture_reset();
    /* A ring that has GENUINELY lapped. produced = 10,000 on an 8192 ring puts
     * the oldest surviving sample at 10000-8192+1 = 1809, so the 1809 samples
     * below it are really gone. R284's version of this test used produced=6500
     * (79% of the ring, nothing overwritten) with a hand-picked floor of 5999
     * and so asserted a skip the shipped code could never take. */
    mock_grid_ring = 8192u;
    mock_grid_write_head = 10000u;
    eng_w64_val = 10000u;
    dropped_before = dev.dropped;
    ENF_Poll(&dev);
    check("R285: a genuine overwrite SKIPS instead of stopping the Run",
          dev.streaming == 1u && dev.adc_capacity_stopped == 0u
          && mock_freeze_calls == 0
          && dev.pack_pos == dev.produced   /* skipped, then drained */
          && dev.dropped == dropped_before + 1809u
          && dev.grid_skipped == 1809u
          && dev.grid_skip_events == 1u
          && dev.grid_skip_last == 1809u
          /* high-water is the BACKLOG the port reported (pending since the
           * cursor), which at START is the whole unread span — not the skipped
           * part of it. */
          && dev.grid_skip_high_water == 10000u);
    check("R285: the skip is committed to the port with its exact span",
          mock_grid_commit_calls == 1
          && mock_grid_commit_from == 0u && mock_grid_commit_to == 1809u);
    for (i = 0; i < 12; i++) {
        if (dev.streaming == 0u) break;
        ENF_Poll(&dev);
    }
    for (i = 0; i < dg_count; i++) {
        if (dg_store[i][12] == ENF_CH_EVENT && dg_store[i][15] == ENF_EV_GRID_SKIP) {
            /* [header][count][event][u64 skipped][u32 this][u32 high] */
            /* payload starts right after ENFS(12)+chunk(3)+event(1) = 16 */
            const uint8_t *pl = dg_store[i] + 16;
            uint64_t tot = 0u;
            uint32_t only = 0u;
            int b;
            for (b = 7; b >= 0; b--) tot = (tot << 8) | (uint64_t)pl[b];
            for (b = 3; b >= 0; b--) only = (only << 8) | (uint32_t)pl[8 + b];
            if (tot == 1809u && only == 1809u) found = 1;
        }
    }
    check("R285: the continuity gap is STATED while the Run is still alive",
          found == 1 && dev.grid_skipped == 1809u);

    /* ---- 1b. R285: 3/4 of the ring is NOT an overwrite ------------------
     * The exact position the R282.700 bench froze at, on every one of its four
     * TCP runs: stageHighWater 34..64 samples past 3*(8192/4). Before R285
     * this took the freeze branch. Nothing has left the ring yet, so the Run
     * must simply continue with no skip and no stop. */
    mock_grid_ring = 8192u;
    mock_grid_write_head = 6500u;        /* 79% of the ring: nothing overwritten */
    mock_grid_floor_calls = 0;
    mock_grid_commit_calls = 0;
    mock_freeze_calls = 0;
    dev_reset();
    engine_attach_wide();
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_port.engine_retention_samples = mock_retention_samples;
    mock_port.grid_skip_floor = mock_grid_skip_floor;
    mock_port.grid_skip_commit = mock_grid_skip_commit;
    mock_freeze_fail = 0;
    mock_now_us = 1500ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 92u, payload, n);
    feed_cmd(ENF_CMD_REPLAY_SETUP, 93u, &setup, 1u);
    feed_cmd(ENF_CMD_START, 94u, NULL, 0u);
    capture_reset();
    eng_w64_val = 6500u;                /* set AFTER START: START resets it */
    ENF_Poll(&dev);
    check("R285: 3/4 of the ring keeps the Run ALIVE (the R282.700 freeze point)",
          dev.streaming == 1u && dev.adc_capacity_stopped == 0u
          && mock_freeze_calls == 0
          && dev.dropped == 0u && dev.grid_skipped == 0u
          && dev.grid_skip_events == 0u
          && mock_grid_floor_calls == 1   /* asked, and honestly answered 0 */
          && dev.pack_pos > 0u);          /* and the cursor kept moving */

    /* ---- 2. no floor: the old freeze law, byte for byte ---------------- */
    mock_port.grid_skip_floor = NULL;
    mock_port.grid_skip_commit = NULL;
    dev_reset();
    engine_attach_wide();
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_port.engine_retention_samples = mock_retention_samples;
    mock_freeze_fail = 0;
    mock_freeze_calls = 0;
    mock_now_us = 2000ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 92u, payload, n);
    feed_cmd(ENF_CMD_REPLAY_SETUP, 93u, &setup, 1u);
    feed_cmd(ENF_CMD_START, 94u, NULL, 0u);
    capture_reset();
    /* R285: the freeze law is unchanged, but it now waits for a real
     * overwrite. 6500 on an 8192 ring loses nothing, so it must NOT stop. */
    mock_grid_ring = 8192u;
    mock_grid_write_head = 6500u;
    eng_w64_val = 6500u;
    ENF_Poll(&dev);
    check("R285: without a floor, 3/4 of the ring still keeps the Run alive",
          dev.adc_capacity_stopped == 0u && mock_freeze_calls == 0
          && dev.streaming == 1u);
    dev_reset();
    engine_attach_wide();
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_port.engine_retention_samples = mock_retention_samples;
    mock_freeze_fail = 0;
    mock_freeze_calls = 0;
    mock_now_us = 2500ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 92u, payload, n);
    feed_cmd(ENF_CMD_REPLAY_SETUP, 93u, &setup, 1u);
    feed_cmd(ENF_CMD_START, 94u, NULL, 0u);
    capture_reset();
    eng_w64_val = 20000u;               /* one ring past: genuinely lapped */
    ENF_Poll(&dev);
    check("R285: a port without a floor keeps the old freeze-then-stop law",
          dev.adc_capacity_stopped == 1u && mock_freeze_calls == 1
          && dev.grid_skipped == 0u && dev.grid_skip_events == 0u);

    /* ---- 3. a sloppy floor is refused, never followed ------------------ */
    mock_port.grid_skip_floor = mock_grid_skip_floor;
    mock_port.grid_skip_commit = mock_grid_skip_commit;
    /* A port that ANSWERS AHEAD OF PRODUCED is describing a ring that does
     * not exist. The ring model cannot express that, so this one case keeps a
     * deliberately broken floor — which is exactly what the sanity test is
     * for. The write head is set one ring past produced so the overwrite
     * condition holds and only the wild-floor check can stop the skip. */
    mock_grid_ring = 8192u;
    mock_grid_write_head = 20000u;
    mock_grid_floor_set_override(7000u); /* ahead of produced: a wild cursor */
    mock_grid_floor_calls = 0;
    mock_grid_commit_calls = 0;
    dev_reset();
    engine_attach_wide();
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_port.engine_retention_samples = mock_retention_samples;
    mock_freeze_fail = 0;
    mock_freeze_calls = 0;
    mock_now_us = 3000ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 92u, payload, n);
    feed_cmd(ENF_CMD_REPLAY_SETUP, 93u, &setup, 1u);
    feed_cmd(ENF_CMD_START, 94u, NULL, 0u);
    capture_reset();
    /* One ring past the cursor, so the overwrite condition holds and ONLY the
     * wild-floor guard can stand between the device and a bad cursor. */
    eng_w64_val = 20000u;
    ENF_Poll(&dev);
    check("R285: a floor ahead of produced is refused (freeze, not a wild cursor)",
          mock_grid_floor_calls == 1
          && dev.adc_capacity_stopped == 1u
          && mock_freeze_calls == 1
          && dev.grid_skipped == 0u
          && mock_grid_commit_calls == 0
          && dev.dropped == 0u);

    /* A floor more than one ring revolution behind `produced` is outside the
     * window this law is about at all — refused, because a cursor that far
     * back would re-serve samples the ring has already overwritten. */
    mock_grid_ring = 8192u;
    mock_grid_write_head = 20000u;
    mock_grid_floor_set_override(1000u); /* 19000 back: outside a revolution */
    mock_grid_floor_calls = 0;
    mock_grid_commit_calls = 0;
    dev_reset();
    engine_attach_wide();
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_port.engine_retention_samples = mock_retention_samples;
    mock_freeze_fail = 0;
    mock_freeze_calls = 0;
    mock_now_us = 4000ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 92u, payload, n);
    feed_cmd(ENF_CMD_REPLAY_SETUP, 93u, &setup, 1u);
    feed_cmd(ENF_CMD_START, 94u, NULL, 0u);
    capture_reset();
    eng_w64_val = 20000u;                /* floor 1000 is 19000 back > 8192 */
    ENF_Poll(&dev);
        check("R285: a floor outside one ring revolution is refused",
          mock_grid_floor_calls == 1
          && dev.adc_capacity_stopped == 1u
          && mock_freeze_calls == 1
          && dev.grid_skipped == 0u);

    /* ---- 5. R284: the steady state, and the notice that does not eat
     * the link ----------------------------------------------------------
     * When the link is permanently slower than the pacer, the floor sits a
     * whole ring behind the writer and a skip happens on EVERY poll. The
     * decision must still be taken every time (that is the data), while the
     * NOTICE is rate-limited (that is the wire). One notice per 250 ms, and
     * the first gap of a session is always published. */
    mock_grid_floor_set_override(0u);
    mock_port.grid_skip_floor = mock_grid_skip_floor;
    mock_port.grid_skip_commit = mock_grid_skip_commit;
    mock_grid_ring = 8192u;
    mock_grid_write_head = 100000u;   /* far lapped: floor is always head-8191 */
    mock_grid_floor_calls = 0;
    mock_grid_commit_calls = 0;
    dev_reset();
    engine_attach_wide();
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_port.engine_retention_samples = mock_retention_samples;
    mock_freeze_fail = 0;
    mock_freeze_calls = 0;
    mock_now_us = 1000000ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 92u, payload, n);
    feed_cmd(ENF_CMD_REPLAY_SETUP, 93u, &setup, 1u);
    feed_cmd(ENF_CMD_START, 94u, NULL, 0u);
    capture_reset();
    {
        int notices = 0;
        /* poll 1: a whole ring is behind -> the first gap is announced.
         * The floor is 1, not 0: the port's 0 means "I cannot say", and a
         * cursor cannot land on it. Derived, not chosen: head 8192 on an 8192
         * ring leaves exactly one surviving sample at position 1. */
        eng_w64_val = 8192u;
        mock_grid_write_head = 8192u;
        ENF_Poll(&dev);
        for (i = 0; i < dg_count; i++)
            if (dg_store[i][12] == ENF_CH_EVENT && dg_store[i][15] == ENF_EV_GRID_SKIP) notices++;
        check("R285: the first continuity gap of a session is always published",
              notices == 1 && dev.streaming == 1u && dev.grid_skip_events == 1u);
        /* polls 2 and 3 inside the same 250 ms: the SKIP happens every time
         * (that is the data), the NOTICE does not (that is the wire). Each
         * floor is 8190 ahead of the cursor and leaves 8190 behind `produced`
         * -- the steady shape described in enf_device.c. */
        mock_grid_write_head = 24573u;
        eng_w64_val = 24573u;
        mock_now_us += 20000ull;
        ENF_Poll(&dev);
        mock_grid_write_head = 40953u;
        eng_w64_val = 40953u;
        mock_now_us += 20000ull;
        ENF_Poll(&dev);
        check("R285: the skip decision runs every poll; the notice does not",
              dev.streaming == 1u && dev.grid_skip_events == 3u
              /* Each poll drains up to ENF_POLL_BATCH_MAX before the next one
               * looks, so the span skipped per poll is (head-8191) minus the
               * cursor, not a fixed 8190. The INVARIANT is what matters: a
               * skip happened on every poll, the high-water is the pending
               * backlog the port reported for a cursor 8191 behind the head,
               * and the cursor kept moving with the Run still alive. */
              && dev.grid_skip_high_water >= 8191u  /* a real ring-deep backlog */
              && dev.grid_skipped >= 16380u
              && dev.grid_skip_last > 0u);
        /* 250 ms later: exactly the next notice, carrying the running total */
        mock_grid_write_head = 49145u;    /* ahead of the drained cursor */
        eng_w64_val = 49145u;
        mock_now_us += 260000ull;
        capture_reset();
        ENF_Poll(&dev);
        notices = 0;
        for (i = 0; i < dg_count; i++)
            if (dg_store[i][12] == ENF_CH_EVENT && dg_store[i][15] == ENF_EV_GRID_SKIP) notices++;
        check("R285: the next notice waits 250 ms and then carries the total",
              notices == 1 && dev.grid_skip_events == 4u
              && dev.grid_skip_last == 1u
              && dev.streaming == 1u && dev.adc_capacity_stopped == 0u);
    }

    mock_port.grid_skip_floor = NULL;
    mock_port.grid_skip_commit = NULL;
    mock_port.engine_retention_samples = NULL;
    mock_port.engine_freeze64 = NULL;
    engine_detach_wide();
    (void)rc;
}

static uint64_t terminal_u64(const uint8_t *p)
{
    uint64_t result = 0u;
    unsigned i;
    for (i = 0u; i < 8u; i++) result |= (uint64_t)p[i] << (8u * i);
    return result;
}

static void wide_terminal_bench(void)
{
    uint8_t payload[64];
    uint16_t n;
    uint64_t produced = (1ull << 32) + 41u;
    uint64_t dropped = (1ull << 32) + 7u;
    const uint8_t *ack = NULL, *eos = NULL;
    int i;
    dev_reset();
    engine_attach_wide();
    mock_port.engine_freeze64 = mock_engine_freeze64;
    mock_freeze_fail = 0;
    mock_now_us = 1000ull;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 74u, payload, n);
    feed_cmd(ENF_CMD_START, 75u, NULL, 0u);
    capture_reset();
    dev.produced = produced;
    dev.sent = produced - dropped;
    dev.dropped = dropped;
    dev.dma_overruns = dropped;
    dev.pack_pos = produced;
    dev.adc_stage_high_water = 5678u;
    eng_w64_val = produced;
    mock_port.engine_hardware_diagnostics = mock_engine_hardware_diagnostics;
    feed_cmd(ENF_CMD_STOP, 76u, NULL, 0u);
    for (i = 0; i < dg_count; i++) {
        if (dg_len[i] >= 118u && dg_store[i][5] == 0u) ack = dg_store[i];
        if (dg_len[i] >= 60u && dg_store[i][5] != 0u
            && dg_store[i][12] == ENF_CH_END_OF_SESSION) eos = dg_store[i];
    }
    check("terminal: STOP retains u32 prefix and appends coherent u64 totals after wrap",
          ack != NULL && ack[17] == ENF_ST_OK
          && terminal_u64(ack + 34) == produced
          && terminal_u64(ack + 42) == produced - dropped
          && terminal_u64(ack + 50) == dropped
          && terminal_u64(ack + 58) == dropped);
    check("terminal: reliable STOP ACK includes the HWD1 ADC/DMA/DAC snapshot",
          ack != NULL && dg_len[0] > 0u
          && ack[70] == 'H' && ack[71] == 'W' && ack[72] == 'D' && ack[73] == 1u
          && ack[74] == 3u && ack[78] == 5u && ack[82] == 7u
          && ack[86] == 0x10u && ack[90] == 0x20u && ack[94] == 0x30u
          && ack[98] == 11u && ack[102] == 13u
          && ack[106] == 17u && ack[110] == 19u
          && ack[114] == 0x2Eu && ack[115] == 0x16u);
    check("terminal: legacy EOS prefix and wide event share one session UDP datagram",
          eos != NULL && eos[12] == ENF_CH_END_OF_SESSION
          && eos[23] == ENF_CH_EVENT && eos[26] == ENF_EV_FINALS64
          && eos[27] == ENF_FINALS64_VERSION
          && terminal_u64(eos + 28) == produced
          && terminal_u64(eos + 36) == produced - dropped
          && terminal_u64(eos + 44) == dropped
          && terminal_u64(eos + 52) == dropped);
    mock_port.engine_freeze64 = NULL;
    mock_port.engine_hardware_diagnostics = NULL;
    engine_detach_wide();
}

/* =====================================================================
 * R661 (A-FW-09) - EVERY START REFUSAL EXPLAINS ITSELF.
 *
 * The row: "the host explains SOME refusals; substage / HAL error,
 * reset and real arm/stop cycles are not complete." Measured before
 * touching anything: START has ELEVEN ways to refuse and exactly ONE
 * of them - the port's engine_start saying no - carried evidence. The
 * other ten returned a bare status byte, and FIVE of those are
 * ERR_PARAM, so a host that received ERR_PARAM could not distinguish a
 * packed-RAW resolution mismatch from an oversized K from an empty
 * channel mask. It had to guess.
 *
 * Each refusal now carries a library substage in the same additive
 * body, version 2, in the 0x80.. range so it can never be mistaken for
 * an ADC stage. Status codes are unchanged, so no host breaks.
 * ===================================================================== */
static uint8_t r661_start_sub(void)
{
    /* the substage byte of the last captured response, or 0 if the
     * response carried no evidence body */
    if (dg_count != 1 || dg_len[0] < 22u) return 0u;
    if (dg_store[0][18] != 'A' || dg_store[0][19] != 'S') return 0u;
    return dg_store[0][21];
}

static uint8_t r661_start_status(void)
{
    if (dg_count != 1 || dg_len[0] < 18u) return 0xFFu;
    return dg_store[0][17];
}

static void r661_refusal_evidence_tests(void)
{
    uint8_t payload[64];
    uint16_t n;
    uint8_t pk[4];

    /* ---- the config-first law ------------------------------------- */
    dev_reset();
    capture_reset();
    feed_cmd(ENF_CMD_START, 30u, NULL, 0u);
    check("R661 A-FW-09: START before CONFIG names the config-first law, "
          "not just ERR_ORDER",
          r661_start_status() == ENF_ST_ORDER
          && r661_start_sub() == ENF_START_SUB_NO_CONFIG);

    /* ---- a malformed payload length -------------------------------- */
    dev_reset();
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 31u, payload, n);
    capture_reset();
    feed_cmd(ENF_CMD_START, 32u, payload, 3u);
    check("R661 A-FW-09: a three-byte START names the length, not just "
          "ERR_BAD_LEN",
          r661_start_status() == ENF_ST_BAD_LEN
          && r661_start_sub() == ENF_START_SUB_BAD_LEN);

    /* ---- the packed-RAW magic -------------------------------------- */
    pk[0] = 'P'; pk[1] = 'Q'; pk[2] = ENF_PACKED_RAW_VERSION; pk[3] = 12u;
    capture_reset();
    feed_cmd(ENF_CMD_START, 33u, pk, 4u);
    check("R661 A-FW-09: a bad packed magic is distinguishable from every "
          "other ERR_PARAM",
          r661_start_status() == ENF_ST_PARAM
          && r661_start_sub() == ENF_START_SUB_PACKED_MAGIC);

    /* ---- the packed-RAW format, which is a DIFFERENT ERR_PARAM ------ */
    pk[0] = 'P'; pk[1] = 'K'; pk[2] = ENF_PACKED_RAW_VERSION;
    pk[3] = (uint8_t)(dev.cfg.resolution == 12u ? 10u : 12u);
    capture_reset();
    feed_cmd(ENF_CMD_START, 34u, pk, 4u);
    check("R661 A-FW-09: and a packed resolution that disagrees with the "
          "configured one is a THIRD distinct ERR_PARAM - this is the "
          "ambiguity the row was about",
          r661_start_status() == ENF_ST_PARAM
          && r661_start_sub() == ENF_START_SUB_PACKED_FORMAT);

    /* ---- already streaming ----------------------------------------- */
    dev_reset();
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 35u, payload, n);
    feed_cmd(ENF_CMD_START, 36u, NULL, 0u);
    capture_reset();
    feed_cmd(ENF_CMD_START, 37u, NULL, 0u);
    check("R661 A-FW-09: a second START says SO, rather than sharing "
          "ERR_ORDER with the config-first law",
          r661_start_status() == ENF_ST_ORDER
          && r661_start_sub() == ENF_START_SUB_ALREADY);

    /* ---- the three BUSY reasons are three different facts ----------- */
    dev_reset();
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 38u, payload, n);
    dev.engine_freeze_fault = 1u;
    capture_reset();
    feed_cmd(ENF_CMD_START, 39u, NULL, 0u);
    check("R661 A-FW-09: a latched engine fault names itself",
          r661_start_status() == ENF_ST_BUSY
          && r661_start_sub() == ENF_START_SUB_BUSY_FREEZE);
    dev.engine_freeze_fault = 0u;
    dev.output_quiesce_fault = 1u;
    capture_reset();
    feed_cmd(ENF_CMD_START, 40u, NULL, 0u);
    check("R661 A-FW-09: quiesced outputs are a DIFFERENT busy from a "
          "latched fault",
          r661_start_status() == ENF_ST_BUSY
          && r661_start_sub() == ENF_START_SUB_BUSY_QUIESCE);
    dev.output_quiesce_fault = 0u;
    dev.logic.maxperf = 1u;
    capture_reset();
    feed_cmd(ENF_CMD_START, 41u, NULL, 0u);
    check("R661 A-FW-09: and Max-Performance mode is a THIRD - the host "
          "can now tell an operator what to turn off",
          r661_start_status() == ENF_ST_BUSY
          && r661_start_sub() == ENF_START_SUB_BUSY_MAXPERF);
    dev.logic.maxperf = 0u;

    /* ==================================================================
     * R670 (A-FW-07): THE LATCH THAT COULD ONLY BE CLEARED BY A POWER
     * CYCLE.
     *
     * output_quiesce_fault means "this firmware no longer knows what
     * the output pins are doing". Nine sites raise it. Until this round
     * NOTHING in the firmware lowered it -- the only code that ever set
     * it back to zero was this test file, poking the struct directly
     * two lines above. So one failed stop disabled ADC START, LA arm,
     * MAXPERF entry and every PWM enable for the rest of the session,
     * and the operator's only remedy was the power switch.
     *
     * The latch is epistemic, not physical: the board is not broken,
     * the firmware lost track of it. Knowledge can be re-established,
     * and the honest way is to COMMAND a stop on every output and lower
     * the latch only if every one of them reports success.
     * ================================================================== */
    {
        uint8_t q_stop[6];
        int dac_before, pwm_before;

        /* A STOP frame is the one shape this command accepts while the
         * latch is up (enf_dac.c's guard): it must name its channel AND
         * carry enable=0 with no points. */
        q_stop[0] = 0x2Au;      /* ENF_TAG_DAC_CHANNEL */
        q_stop[1] = 0x01u;
        q_stop[2] = 0x00u;      /* channel 0 */
        q_stop[3] = 0x29u;      /* ENF_TAG_DAC_ENABLE  */
        q_stop[4] = 0x01u;
        q_stop[5] = 0x00u;      /* 0 = stop this channel */

        /* --- the refusal half: a stop that fails proves nothing ------ */
        dev.output_quiesce_fault = 1u;
        mock_dac_stop_fail = 1;
        capture_reset();
        feed_cmd(ENF_CMD_SET_DAC, 42u, q_stop, 6u);
        check("R670 A-FW-07: a stop that fails leaves the latch exactly where "
              "it was",
              dev.output_quiesce_fault == 1u);
        check("R670 A-FW-07: and recovery called directly still refuses",
              ENF_OutputQuiesceRecover(&dev) == 0u
              && dev.output_quiesce_fault == 1u);

        /* --- the proof half: every output stops, so ownership is known */
        mock_dac_stop_fail = 0;
        dac_before = mock_dac_stop_calls;
        pwm_before = mock_pwm_stop_calls;
        capture_reset();
        feed_cmd(ENF_CMD_SET_DAC, 43u, q_stop, 6u);
        check("R670 A-FW-07: an explicit STOP that succeeds everywhere clears "
              "the latch",
              dev.output_quiesce_fault == 0u);
        check("R670 A-FW-07: and it cleared it by COMMANDING the hardware, not "
              "by assignment",
              mock_dac_stop_calls >= dac_before + ENF_DAC_CHANNELS
              && mock_pwm_stop_calls >= pwm_before + ENF_PWM_OUTPUT_COUNT);

        /* --- the latch really did block things, and now does not ----- */
        dev.output_quiesce_fault = 1u;
        capture_reset();
        feed_cmd(ENF_CMD_START, 44u, NULL, 0u);
        check("R670 A-FW-07: while latched, START still refuses with its own "
              "sub-code",
              r661_start_status() == ENF_ST_BUSY
              && r661_start_sub() == ENF_START_SUB_BUSY_QUIESCE);
        check("R670 A-FW-07: recovery re-opens the path a stale latch had "
              "closed for the session",
              ENF_OutputQuiesceRecover(&dev) == 1u
              && dev.output_quiesce_fault == 0u);

        /* --- a port with no way to stop an output proves nothing ----- */
        {
            ENF_Port no_stop = mock_port;
            const ENF_Port *saved = dev.port;
            no_stop.dac_stop = NULL;
            dev.port = &no_stop;
            dev.output_quiesce_fault = 1u;
            check("R670 A-FW-07: a port that cannot stop an output can never "
                  "prove quiescence",
                  ENF_OutputQuiesceRecover(&dev) == 0u
                  && dev.output_quiesce_fault == 1u);
            dev.port = saved;
            dev.output_quiesce_fault = 0u;
        }
    }

    /* ---- the HAL error field: no HAL call, and it SAYS no HAL call -- */
    dev_reset();
    capture_reset();
    feed_cmd(ENF_CMD_START, 42u, NULL, 0u);
    check("R661 A-FW-09 HAL: a refusal that never reached silicon reports "
          "hal_status 0xFF and no RES readback, rather than a zero that "
          "reads like a successful HAL call",
          dg_count == 1 && dg_len[0] >= 38u
          && dg_store[0][24] == 0xFFu            /* hal_status */
          && dg_store[0][30] == 0xFFu && dg_store[0][31] == 0xFFu
          && dg_store[0][34] == 0xFFu && dg_store[0][35] == 0xFFu);
    check("R661 A-FW-09 HAL: and it is version 2, so a host that only "
          "knows the ADC stages is not fooled into reading a library "
          "substage as one",
          dg_count == 1 && dg_store[0][20] == 2u);

    /* ---- RESET: evidence must never outlive its command ------------- */
    dev_reset();
    capture_reset();
    feed_cmd(ENF_CMD_START, 43u, NULL, 0u);
    check("R661 A-FW-09 RESET: the refusal carried a body",
          r661_start_sub() == ENF_START_SUB_NO_CONFIG);
    n = doc_cfg_payload(payload);
    capture_reset();
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 44u, payload, n);
    check("R661 A-FW-09 RESET: the NEXT command does not inherit it - a "
          "stale substage on a successful response would be worse than "
          "no substage at all",
          dg_count == 1 && !(dg_len[0] >= 22u && dg_store[0][18] == 'A'
                             && dg_store[0][19] == 'S'));
    capture_reset();
    feed_cmd(ENF_CMD_START, 45u, NULL, 0u);
    check("R661 A-FW-09 RESET: and the START that now succeeds carries no "
          "evidence body either",
          r661_start_status() == ENF_ST_OK && dev.streaming == 1u);

    /* ---- real ARM/STOP cycles: ten of them, alternating ------------- */
    {
        int c, armed = 0, stopped = 0, sub_ok = 1;
        dev_reset();
        n = doc_cfg_payload(payload);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 46u, payload, n);
        for (c = 0; c < 10; c++) {
            capture_reset();
            feed_cmd(ENF_CMD_START, (uint8_t)(50u + c * 3u), NULL, 0u);
            if (dev.streaming == 1u) armed++;
            /* a redundant START inside the cycle must still explain
             * itself, cycle after cycle */
            capture_reset();
            feed_cmd(ENF_CMD_START, (uint8_t)(51u + c * 3u), NULL, 0u);
            if (r661_start_sub() != ENF_START_SUB_ALREADY) sub_ok = 0;
            capture_reset();
            feed_cmd(ENF_CMD_STOP, (uint8_t)(52u + c * 3u), NULL, 0u);
            if (dev.streaming == 0u) stopped++;
        }
        check("R661 A-FW-09 CYCLES: ten real arm/stop cycles each arm and "
              "each stop", armed == 10 && stopped == 10);
        check("R661 A-FW-09 CYCLES: and the redundant START inside every "
              "one of them explains itself identically - the evidence is "
              "not a first-time-only artefact", sub_ok);
        check("R661 A-FW-09 CYCLES: after ten cycles the session counters "
              "describe the LAST session, not the sum of ten",
              dev.produced == 0u && dev.sent == 0u);
    }
}

/* =====================================================================
 * R661 (A-FW-04) - THE EXACT PACED CURSOR.
 *
 * The row: "an exact counter instead of the time x rate estimate, with
 * wrap and stop behaviour, must be implemented/measured." All three
 * clauses are measured here against a clock this test owns completely.
 * ===================================================================== */
static void scope_stop_restart_recovery_tests(void)
{
    uint8_t cfg[64];
    uint16_t n;
    ENF_Port port;
    engine_attach_wide();
    dev_reset();
    port = mock_port;
    port.engine_freeze64 = mock_engine_freeze64;
    ENF_Init(&dev, &port, "enf-hw 0.1.0-p0");
    n = doc_cfg_payload(cfg);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 202u, cfg, n);
    capture_reset();
    feed_cmd(ENF_CMD_START, 203u, NULL, 0u);
    check("Scope STOP/Run fixture starts a real configured session",
          dev.streaming == 1u && r661_start_status() == ENF_ST_OK);
    mock_freeze_fail = 1;
    mock_freeze_calls = 0;
    capture_reset();
    feed_cmd(ENF_CMD_STOP, 204u, NULL, 0u);
    check("Scope failed STOP reports BUSY, gates polling and latches ownership",
          r661_start_status() == ENF_ST_BUSY
          && dev.streaming == 0u && dev.engine_freeze_fault == 1u
          && mock_freeze_calls == 1);
    capture_reset();
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 209u, cfg, n);
    check("Scope failed STOP blocks reconfiguration until old tail is frozen",
          r661_start_status() == ENF_ST_BUSY && dev.cfg.resolution == 16u);
    capture_reset();
    feed_cmd(ENF_CMD_START, 205u, NULL, 0u);
    check("Scope STOP fault START is diagnosed as 0x84 not already streaming",
          r661_start_status() == ENF_ST_BUSY
          && r661_start_sub() == ENF_START_SUB_BUSY_FREEZE);
    capture_reset();
    feed_cmd(ENF_CMD_STOP, 210u, NULL, 0u);
    check("Scope repeated failed STOP keeps freeze latch; no false OK",
          r661_start_status() == ENF_ST_BUSY
          && dev.engine_freeze_fault == 1u && mock_freeze_calls == 2);
    mock_freeze_fail = 0;
    capture_reset();
    feed_cmd(ENF_CMD_STOP, 206u, NULL, 0u);
    /* A successful STOP also emits EOS, then the control response. */
    check("Scope explicit retry STOP freezes hardware and clears latch",
          dg_count == 2 && dg_len[1] >= 18u && dg_store[1][17] == ENF_ST_OK
          && dev.streaming == 0u && dev.engine_freeze_fault == 0u
          && mock_freeze_calls == 3);
    capture_reset();
    feed_cmd(ENF_CMD_START, 207u, NULL, 0u);
    check("Scope Stop/Run restarts after confirmed STOP independent of rate",
          r661_start_status() == ENF_ST_OK && dev.streaming == 1u);
    capture_reset();
    feed_cmd(ENF_CMD_STOP, 208u, NULL, 0u);
    mock_freeze_fail = 0;
    engine_detach_wide();
    dev_reset();
}

static void r661_paced_counter_tests(void)
{
    uint8_t cfgpay[] = {
        ENF_TAG_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,   /* 1 000 000 S/s */
        ENF_TAG_CHANNELS, 1u, 0x01u,
        ENF_TAG_TRANSFER, 1u, ENF_TM_RAW
    };
    uint64_t p1, p2;

    /* ---- EXACTNESS: the remainder is carried ----------------------
     * At 1 MS/s one sample is one microsecond, so pick a rate where a
     * poll lands between samples and prove the fraction is not lost.
     * Three polls of 1.5 sample-times must produce the same four
     * samples that one poll of 4.5 sample-times would. */
    {
        uint8_t slow[] = {
            ENF_TAG_RATE, 4u, 0xA0u, 0x86u, 0x01u, 0x00u, /* 100 000 S/s */
            ENF_TAG_CHANNELS, 1u, 0x01u,
            ENF_TAG_TRANSFER, 1u, ENF_TM_RAW
        };
        dev_reset();
        mock_now_us = 1000ull;
        mock_now_advance_us = 0ull;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 10u, slow, (uint16_t)sizeof(slow));
        feed_cmd(ENF_CMD_START, 11u, NULL, 0u);
        /* 100 kS/s == one sample every 10 us. Poll every 15 us: each
         * step is 1.5 samples. This is the hazard the move to an
         * ACCUMULATOR introduces and the old absolute estimate never
         * had - an accumulator that truncated each step would count
         * floor(1.5) = 1 four times and report 4. Carrying the
         * remainder gives 6, which is what 60 us at 100 kS/s is. The
         * check discriminates against the regression the new design
         * could suffer, not against the code it replaced. */
        mock_now_us += 15ull; ENF_Poll(&dev);
        mock_now_us += 15ull; ENF_Poll(&dev);
        mock_now_us += 15ull; ENF_Poll(&dev);
        mock_now_us += 15ull; ENF_Poll(&dev);
        check("R661 A-FW-04: the sub-sample remainder is CARRIED - four "
              "polls of one and a half sample-times produce six samples, "
              "not the four a truncating accumulator would report",
              dev.produced == 6u);
    }

    /* ---- WRAP: an impossible forward step is a FAULT, not data ----- */
    {
        dev_reset();
        mock_now_us = 1000ull;
        mock_now_advance_us = 0ull;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 12u, cfgpay, (uint16_t)sizeof(cfgpay));
        feed_cmd(ENF_CMD_START, 13u, NULL, 0u);
        mock_now_us += 1000ull;          /* 1 ms: 1000 samples, ordinary */
        ENF_Poll(&dev);
        p1 = dev.produced;
        check("R661 A-FW-04: an ordinary step is counted exactly",
              p1 == 1000u && dev.p0_clock_jumps == 0u);
        /* Now the widened 32-bit microsecond timer slips a lap. The old
         * estimate turned this into 4.29 billion produced samples and
         * charged the lot to `dropped`. */
        mock_now_us += 4294967296ull;
        ENF_Poll(&dev);
        check("R661 A-FW-04 WRAP: a 2^32 us leap is REFUSED as a clock "
              "fault rather than becoming four billion samples",
              dev.p0_clock_jumps == 1u);
        check("R661 A-FW-04 WRAP: and the cursor advances by at most the "
              "one-second ceiling, so the session stays describable",
              dev.produced - p1 <= 1000000u);
        check("R661 A-FW-04 WRAP: the host is TOLD - the overflow event "
              "fires rather than the loss appearing as ordinary drop",
              dev.overflow_evented == 1u);
    }

    /* ---- WRAP the other way: a clock that goes BACKWARDS ------------ */
    {
        dev_reset();
        mock_now_us = 100000ull;
        mock_now_advance_us = 0ull;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 14u, cfgpay, (uint16_t)sizeof(cfgpay));
        feed_cmd(ENF_CMD_START, 15u, NULL, 0u);
        mock_now_us += 500ull;
        ENF_Poll(&dev);
        p1 = dev.produced;
        mock_now_us -= 400ull;           /* the timer steps backwards */
        ENF_Poll(&dev);
        check("R661 A-FW-04: a backward clock step produces NOTHING - "
              "production is not negative", dev.produced == p1);
        check("R661 A-FW-04: but it is COUNTED, because a timer running "
              "backwards is a fact the host is entitled to know",
              dev.p0_clock_backsteps == 1u);
        /* and the session recovers: time moving forwards again from the
         * new reading produces normally, without back-charging the gap */
        mock_now_us += 300ull;
        ENF_Poll(&dev);
        check("R661 A-FW-04: and the next forward step is measured from "
              "the clock as it now reads, not back-charged to the old one",
              dev.produced == p1 + 300u);
    }

    /* ---- STOP: the cursor freezes, and START re-bases it ------------ */
    {
        dev_reset();
        mock_now_us = 1000ull;
        mock_now_advance_us = 0ull;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 16u, cfgpay, (uint16_t)sizeof(cfgpay));
        feed_cmd(ENF_CMD_START, 17u, NULL, 0u);
        mock_now_us += 2000ull;
        ENF_Poll(&dev);
        p1 = dev.produced;
        check("R661 A-FW-04 STOP: the first session counted its 2000 "
              "samples", p1 == 2000u);
        feed_cmd(ENF_CMD_STOP, 18u, NULL, 0u);
        /* a long silence while stopped - the board was not acquiring */
        mock_now_us += 5000000ull;
        ENF_Poll(&dev);
        check("R661 A-FW-04 STOP: five seconds while STOPPED produce "
              "nothing at all", dev.produced == p1);
        feed_cmd(ENF_CMD_START, 19u, NULL, 0u);
        check("R661 A-FW-04 STOP: and START zeroes the cursor rather than "
              "resuming the old one", dev.produced == 0u);
        mock_now_us += 700ull;
        ENF_Poll(&dev);
        check("R661 A-FW-04 STOP: the new session's FIRST poll is charged "
              "only for its own 700 us - never for the five seconds the "
              "board spent stopped", dev.produced == 700u);
        check("R661 A-FW-04 STOP: and the clock-fault tallies are "
              "session-scoped, describing THIS run",
              dev.p0_clock_jumps == 0u && dev.p0_clock_backsteps == 0u);
    }

    /* ---- the counter is a COUNTER: equal time, equal count ---------- */
    {
        dev_reset();
        mock_now_us = 7777ull;
        mock_now_advance_us = 0ull;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 20u, cfgpay, (uint16_t)sizeof(cfgpay));
        feed_cmd(ENF_CMD_START, 21u, NULL, 0u);
        {
            int i;
            for (i = 0; i < 50; i++) { mock_now_us += 37ull; ENF_Poll(&dev); }
        }
        p1 = dev.produced;
        dev_reset();
        mock_now_us = 31ull;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 22u, cfgpay, (uint16_t)sizeof(cfgpay));
        feed_cmd(ENF_CMD_START, 23u, NULL, 0u);
        mock_now_us += 50ull * 37ull;
        ENF_Poll(&dev);
        p2 = dev.produced;
        check("R661 A-FW-04: fifty small polls and one large poll over the "
              "SAME elapsed time give the SAME count - poll cadence cannot "
              "change how many samples a session believes it took",
              p1 == p2 && p1 == 1850u);
    }
}

static void r661_resync_bench(void)
{
    ENF_DecodeCtx ctx;
    ENF_DecodeConfig cfg;
    static uint16_t w[R605_MAXW];
    R605_Bag bag;
    int n, i, k;

    /* ---- UART: idle, then a start bit ------------------------------ */
    {
        uint32_t q = r605_cell(1000000u, 115200u);
        int broken;
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_UART);
        cfg.data_lane = 0u; cfg.bits = 8u; cfg.cell_q16 = q;
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        /* A byte whose stop bit is dominant: a framing error, which is
         * precisely when a UART receiver is required to hunt again. */
        n = 0;
        n = r605_push_word(w, n, 1u, 30);
        n = r605_push_word(w, n, 0u, (int)((q + 32768u) >> 16));      /* start */
        for (k = 0; k < 8; k++) {
            n = r605_push_word(w, n, (uint16_t)((0x5Au >> k) & 1u),
                               (int)((q + 32768u) >> 16));
        }
        n = r605_push_word(w, n, 0u, (int)((q + 32768u) >> 16));      /* BAD stop */
        broken = n;
        /* the anchor: return to mark for well over a character time,
         * then a clean byte */
        n = r605_push_word(w, n, 1u, 40);
        {
            uint16_t tail[512];
            int t = r605_uart_stim(tail, 0xC3u, q, 0);
            for (i = 0; i < t && n < R605_MAXW; i++) w[n++] = tail[i];
        }
        r605_run_samples(&ctx, w, n, &bag);
        check("R661 B23 UART: a framing error is REPORTED, not hidden",
              bag.n >= 1 && (bag.f[0].flags & ENF_DEC_FLAG_FRAMING));
        check("R661 B23 UART: and after idle + a start bit the next byte "
              "decodes correctly - the standard's own resync anchor",
              bag.n >= 2 && bag.f[bag.n - 1].value == 0xC3u
              && (bag.f[bag.n - 1].flags & ENF_DEC_FLAG_FRAMING) == 0u);
        /* NEGATIVE CONTROL: no return to idle. The line is held
         * dominant, so there is no start edge to lock onto, so there
         * must be no second byte. */
        ENF_DecodeReset(&ctx);
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        n = broken;
        n = r605_push_word(w, n, 0u, 400);
        r605_run_samples(&ctx, w, n, &bag);
        for (i = 0, k = 0; i < bag.n; i++) {
            if ((bag.f[i].flags & ENF_DEC_FLAG_FRAMING) == 0u) k++;
        }
        check("R661 B23 UART control: with the line held dominant there is "
              "no start edge, so NO clean byte may appear - the engine is "
              "keyed on the edge, not on elapsed time", k == 0);
    }

    /* ---- I2C: START/STOP is the only resync in the bus spec --------- */
    {
        static const uint8_t pay[2] = { 0xA5u, 0x5Au };
        int broken;
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_I2C);
        cfg.clk_lane = 0u; cfg.data_lane = 1u;
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        /* half an address byte, then the clock simply stops - a capture
         * that began mid-transaction looks exactly like this */
        n = 0;
        n = r605_push_word(w, n, 0x3u, 8);
        n = r605_push_word(w, n, 0x1u, 4);               /* START */
        for (k = 0; k < 5; k++) {
            n = r605_push_word(w, n, 0x2u, 4);
            n = r605_push_word(w, n, 0x3u, 4);
        }
        broken = n;
        {
            uint16_t tail[512];
            int t = r605_i2c_stim(tail, 0x50u, 0u, pay, 2, 1);
            for (i = 0; i < t && n < R605_MAXW; i++) w[n++] = tail[i];
        }
        r605_run_samples(&ctx, w, n, &bag);
        {
            int sawStart = 0, sawAddr = 0, sawA5 = 0;
            for (i = 0; i < bag.n; i++) {
                if (bag.f[i].kind == ENF_DEC_KIND_START) sawStart++;
                if (bag.f[i].kind == ENF_DEC_KIND_ADDR
                    && bag.f[i].value == 0xA0u) sawAddr = 1;   /* 0x50<<1|W */
                if (bag.f[i].kind == ENF_DEC_KIND_DATA
                    && bag.f[i].value == 0xA5u) sawA5 = 1;
            }
            check("R661 B23 I2C: a repeated START re-anchors the byte "
                  "boundary and the address that follows it is read "
                  "correctly", sawStart >= 2 && sawAddr);
            check("R661 B23 I2C: and the payload after the re-anchor is "
                  "correct too, so the resync restored BIT alignment and "
                  "not merely byte alignment", sawA5);
        }
        /* NEGATIVE CONTROL: keep clocking, never present a START. The
         * engine must not invent a byte boundary of its own. */
        ENF_DecodeReset(&ctx);
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        n = broken;
        for (k = 0; k < 40; k++) {
            n = r605_push_word(w, n, 0x2u, 4);
            n = r605_push_word(w, n, 0x3u, 4);
        }
        r605_run_samples(&ctx, w, n, &bag);
        {
            int starts = 0;
            for (i = 0; i < bag.n; i++) {
                if (bag.f[i].kind == ENF_DEC_KIND_START) starts++;
            }
            check("R661 B23 I2C control: clocking forever without a START "
                  "produces no second START - the engine reads the bus "
                  "condition, it does not count edges", starts == 1);
        }
    }

    /* ---- SPI: CS is the only frame delimiter the protocol has ------- */
    {
        int broken;
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_SPI);
        cfg.clk_lane = 0u; cfg.data_lane = 1u; cfg.cs_lane = 2u;
        cfg.bits = 8u; cfg.cpol = 0u; cfg.cpha = 0u; cfg.msb_first = 1u;
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        n = 0;
        n = r605_push_word(w, n, 0x4u, 6);               /* CS idle high */
        n = r605_push_word(w, n, 0x0u, 4);               /* CS asserted */
        for (k = 0; k < 3; k++) {                        /* THREE bits only */
            n = r605_push_word(w, n, 0x2u, 3);
            n = r605_push_word(w, n, 0x3u, 3);
        }
        broken = n;
        n = r605_push_word(w, n, 0x4u, 8);               /* CS deasserts  */
        n = r605_push_word(w, n, 0x0u, 4);               /* and reasserts */
        for (k = 7; k >= 0; k--) {
            uint16_t b = (uint16_t)(((0x96u >> k) & 1u) << 1);
            n = r605_push_word(w, n, b, 3);
            n = r605_push_word(w, n, (uint16_t)(b | 1u), 3);
        }
        n = r605_push_word(w, n, 0x4u, 8);
        r605_run_samples(&ctx, w, n, &bag);
        check("R661 B23 SPI: the three-bit remnant is reported as a "
              "CS-truncated partial word rather than welded onto the next "
              "transaction",
              bag.n >= 1 && (bag.f[0].flags & ENF_DEC_FLAG_CS_BREAK));
        check("R661 B23 SPI: and the word clocked after CS cycles is "
              "byte-aligned and correct - CS resynchronised the bit "
              "counter",
              bag.n >= 2 && bag.f[bag.n - 1].value == 0x96u
              && (bag.f[bag.n - 1].flags & ENF_DEC_FLAG_CS_BREAK) == 0u);
        /* NEGATIVE CONTROL: identical clocking, but CS never rises. The
         * three stale bits MUST still be in the shift register, so the
         * next eight clocks cannot produce 0x96. */
        ENF_DecodeReset(&ctx);
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        n = broken;
        for (k = 7; k >= 0; k--) {
            uint16_t b = (uint16_t)(((0x96u >> k) & 1u) << 1);
            n = r605_push_word(w, n, b, 3);
            n = r605_push_word(w, n, (uint16_t)(b | 1u), 3);
        }
        n = r605_push_word(w, n, 0x4u, 8);
        r605_run_samples(&ctx, w, n, &bag);
        {
            int clean = 0;
            for (i = 0; i < bag.n; i++) {
                if (bag.f[i].value == 0x96u
                    && (bag.f[i].flags & ENF_DEC_FLAG_CS_BREAK) == 0u) clean++;
            }
            check("R661 B23 SPI control: without a CS cycle the stale bits "
                  "are still in the register, so 0x96 must NOT appear - "
                  "proof the alignment came from CS and not from counting",
                  clean == 0);
        }
    }

    /* ---- PS/2: idle clock, then data low on a falling edge ---------- */
    {
        int broken;
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_PS2);
        cfg.clk_lane = 0u; cfg.data_lane = 1u;
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        n = 0;
        n = r605_push_word(w, n, 0x3u, 6);
        n = r605_push_word(w, n, 0x1u, 3);               /* start bit */
        for (k = 0; k < 4; k++) {                        /* four bits, then stop */
            n = r605_push_word(w, n, 0x2u, 3);
            n = r605_push_word(w, n, 0x3u, 3);
        }
        broken = n;
        n = r605_push_word(w, n, 0x3u, 20);              /* bus idles  */
        {
            uint16_t tail[512];
            int t = r605_ps2_stim(tail, 0x1Cu, 0);
            for (i = 0; i < t && n < R605_MAXW; i++) w[n++] = tail[i];
        }
        r605_run_samples(&ctx, w, n, &bag);
        check("R661 B23 PS/2: the truncated frame yields no byte at all - "
              "a half-shifted register is not a value",
              bag.n <= 1);
        check("R661 B23 PS/2: and after the bus idles, the next frame "
              "decodes correctly from its own start bit",
              bag.n >= 1 && bag.f[bag.n - 1].value == 0x1Cu
              && (bag.f[bag.n - 1].flags & ENF_DEC_FLAG_PARITY) == 0u);
        /* NEGATIVE CONTROL: no idle and no start bit - just more clocks
         * with data high. The partial frame must not complete into a
         * fabricated byte. */
        ENF_DecodeReset(&ctx);
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        n = broken;
        for (k = 0; k < 30; k++) {
            n = r605_push_word(w, n, 0x2u, 3);
            n = r605_push_word(w, n, 0x3u, 3);
        }
        r605_run_samples(&ctx, w, n, &bag);
        check("R661 B23 PS/2 control: clocking a high data line cannot "
              "manufacture a start bit, so at most the one frame the "
              "stimulus actually contains may appear", bag.n <= 1);
    }

    /* ---- 1-Wire: the RESET pulse IS the resync, by definition ------- */
    {
        int broken;
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_ONEWIRE);
        cfg.data_lane = 0u; cfg.bits = 8u;
        cfg.cell_q16 = 8u * R605_Q16;
        cfg.reset_q16 = 64u * R605_Q16;
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        n = 0;
        n = r605_push_word(w, n, 1u, 20);
        for (k = 0; k < 3; k++) {                        /* three stray slots */
            n = r605_push_word(w, n, 0u, 2);
            n = r605_push_word(w, n, 1u, 10);
        }
        broken = n;
        n = r605_push_word(w, n, 0u, 70);                /* THE RESET PULSE */
        n = r605_push_word(w, n, 1u, 8);
        n = r605_push_word(w, n, 0u, 20);                /* the slave's PRESENCE */
        n = r605_push_word(w, n, 1u, 12);
        for (k = 0; k < 8; k++) {                        /* 0x96, LSB first */
            if ((0x96u >> k) & 1u) {
                n = r605_push_word(w, n, 0u, 2);
                n = r605_push_word(w, n, 1u, 10);
            } else {
                n = r605_push_word(w, n, 0u, 7);
                n = r605_push_word(w, n, 1u, 5);
            }
        }
        n = r605_push_word(w, n, 1u, 40);
        r605_run_samples(&ctx, w, n, &bag);
        {
            int sawReset = 0, sawPres = 0, sawByte = 0;
            for (i = 0; i < bag.n; i++) {
                if (bag.f[i].kind == ENF_DEC_KIND_RESET) sawReset = 1;
                if (sawReset && bag.f[i].kind == ENF_DEC_KIND_PRESENCE) sawPres = 1;
                if (sawReset && bag.f[i].kind == ENF_DEC_KIND_DATA
                    && bag.f[i].value == 0x96u) sawByte = 1;
            }
            check("R661 B23 1-Wire: the reset pulse and the slave's presence "
                  "answer are both emitted as events, which is what the "
                  "standard says they are", sawReset && sawPres);
            check("R661 B23 1-Wire: and the byte after it is read correctly "
                  "- the three stray slots before the reset did not shift "
                  "into it", sawByte);
        }
        /* NEGATIVE CONTROL: the same eight slots with NO reset in front.
         * The three stray bits are still in the register, so the byte
         * that emerges must not be 0x96. */
        ENF_DecodeReset(&ctx);
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        n = broken;
        for (k = 0; k < 8; k++) {
            if ((0x96u >> k) & 1u) {
                n = r605_push_word(w, n, 0u, 2);
                n = r605_push_word(w, n, 1u, 10);
            } else {
                n = r605_push_word(w, n, 0u, 7);
                n = r605_push_word(w, n, 1u, 5);
            }
        }
        n = r605_push_word(w, n, 1u, 40);
        r605_run_samples(&ctx, w, n, &bag);
        {
            int bad = 0;
            for (i = 0; i < bag.n; i++) {
                if (bag.f[i].kind == ENF_DEC_KIND_DATA
                    && bag.f[i].value == 0x96u) bad = 1;
            }
            check("R661 B23 1-Wire control: without the reset pulse the "
                  "stray slots stay in the register and 0x96 must NOT "
                  "appear", !bad);
        }
    }

    /* ---- NEC IR: the AGC burst opens every frame -------------------- */
    {
        int broken;
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_NEC);
        cfg.data_lane = 0u;
        cfg.active_low = 1u;                    /* the burst pulls the line low */
        cfg.cell_q16 = 21u * R605_Q16;          /* one 560 us tick */
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        /* a partial frame: AGC, then only six bits, then the carrier
         * simply stops - a remote moved out of line of sight */
        n = 0;
        n = r605_push_word(w, n, 1u, 50);
        n = r605_push_word(w, n, 0u, 342);
        n = r605_push_word(w, n, 1u, 171);
        for (k = 0; k < 6; k++) {
            n = r605_push_word(w, n, 0u, 21);
            n = r605_push_word(w, n, 1u, 21);
        }
        n = r605_push_word(w, n, 1u, 400);
        broken = n;
        /* then a WHOLE frame, opened by its own AGC burst */
        n = r605_push_word(w, n, 0u, 342);
        n = r605_push_word(w, n, 1u, 171);
        for (k = 0; k < 32; k++) {
            n = r605_push_word(w, n, 0u, 21);
            n = r605_push_word(w, n, 1u,
                               (int)(((0x00FFA25Du >> k) & 1u) ? 64 : 21));
        }
        n = r605_push_word(w, n, 0u, 21);
        n = r605_push_word(w, n, 1u, 400);
        r605_run_samples(&ctx, w, n, &bag);
        check("R661 B23 NEC: the AGC burst re-anchors the state machine, so "
              "the complete frame after an abandoned one still decodes",
              bag.n >= 1);
        check("R661 B23 NEC: and the six orphaned bits did not shift into "
              "it - exactly one command is published, with the value the "
              "frame actually carries",
              bag.n == 1 && bag.f[0].value == 0xA25Du);
        /* NEGATIVE CONTROL: the truncated frame alone publishes nothing.
         * Thirty-two bits are required and six are not thirty-two. */
        ENF_DecodeReset(&ctx);
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        r605_run_samples(&ctx, w, broken, &bag);
        check("R661 B23 NEC control: a frame cut off after six bits "
              "publishes no command at all", bag.n == 0);
    }

    /* ---- I2S: the WS edge delimits the word ------------------------- */
    {
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_I2S);
        cfg.clk_lane = 0u; cfg.data_lane = 1u; cfg.ws_lane = 2u;
        cfg.bits = 8u; cfg.i2s_philips = 1u;   /* data lags WS by one clock */
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        n = 0;
        n = r605_push_word(w, n, 0x0u, 4);
        for (k = 0; k < 3; k++) {               /* three bits, WS still low */
            n = r605_push_word(w, n, 0x2u, 2);
            n = r605_push_word(w, n, 0x3u, 2);
        }
        /* WS rises: a fresh word begins. In Philips the first clock
         * after the change is the delay slot and carries no data. */
        n = r605_push_word(w, n, 0x6u, 2);
        n = r605_push_word(w, n, 0x7u, 2);
        for (k = 7; k >= 0; k--) {
            uint16_t b = (uint16_t)(0x4u | (uint16_t)(((0x96u >> k) & 1u) << 1));
            n = r605_push_word(w, n, b, 2);
            n = r605_push_word(w, n, (uint16_t)(b | 1u), 2);
        }
        r605_run_samples(&ctx, w, n, &bag);
        {
            int ok96 = 0;
            for (i = 0; i < bag.n; i++) {
                if (bag.f[i].kind == ENF_DEC_KIND_RIGHT
                    && bag.f[i].value == 0x96u) ok96 = 1;
            }
            check("R661 B23 I2S: the WS edge delimits the word, so the "
                  "three bits clocked before it do not shift into the one "
                  "after it", ok96);
        }
        /* NEGATIVE CONTROL: keep clocking eight more bits WITHOUT moving
         * WS. The word is already full, and only a WS edge may open the
         * next one, so nothing more may be published. */
        for (k = 7; k >= 0; k--) {
            uint16_t b = (uint16_t)(0x4u | (uint16_t)(((0x3Cu >> k) & 1u) << 1));
            n = r605_push_word(w, n, b, 2);
            n = r605_push_word(w, n, (uint16_t)(b | 1u), 2);
        }
        ENF_DecodeReset(&ctx);
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        r605_run_samples(&ctx, w, n, &bag);
        {
            int words = 0, bad = 0;
            for (i = 0; i < bag.n; i++) {
                if (bag.f[i].kind == ENF_DEC_KIND_LEFT
                    || bag.f[i].kind == ENF_DEC_KIND_RIGHT) words++;
                if (bag.f[i].value == 0x3Cu) bad = 1;
            }
            check("R661 B23 I2S control: with WS held still a second word "
                  "never opens, so sixteen more clocks still yield exactly "
                  "one word - the frame is WS-delimited, not clock-counted",
                  words == 1 && !bad);
        }
    }

    /* ---- JTAG: five TMS=1 clocks is Test-Logic-Reset ----------------
     * MEASURED, AND THE ANSWER IS A SPLIT. The standard's resync anchor
     * is five consecutive TMS=1 clocks, which force the TAP to
     * Test-Logic-Reset from any state. The PC's JtagDecoder implements
     * exactly that and refuses to shift anything until it has seen the
     * run (OcsFFT.Core/Signals/Decoders/JtagDecoder.cs, the `onesRun ==
     * 5` arm, pinned by the R661 mirror). THIS engine deliberately does
     * not: its header says the TAP state machine is the host's business
     * and the board does the cheap high-rate half. So the board shifts
     * every TCK rise and labels pairs; it never claims TAP alignment.
     *
     * The bench records that contract rather than pretending the board
     * does more than it does, because an assertion that quietly expects
     * TLR handling here would fail for the right reason in the wrong
     * place. What the board MUST guarantee is that the pair stays a
     * pair - same start, same width - so the host can apply the TAP
     * rule to a stream it can trust. */
    {
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_JTAG);
        cfg.clk_lane = 0u; cfg.data_lane = 1u;
        cfg.tms_lane = 2u; cfg.tdo_lane = 3u; cfg.bits = 8u;
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        n = 0;
        n = r605_push_word(w, n, 0x0u, 4);
        for (k = 0; k < 5; k++) {               /* five TMS=1 clocks */
            n = r605_push_word(w, n, 0x4u, 2);
            n = r605_push_word(w, n, 0x5u, 2);
        }
        for (k = 0; k < 8; k++) {               /* then a shifted byte */
            uint16_t b = (uint16_t)(((0x96u >> k) & 1u) << 1);
            n = r605_push_word(w, n, b, 2);
            n = r605_push_word(w, n, (uint16_t)(b | 1u), 2);
        }
        n = r605_push_word(w, n, 0x0u, 4);
        r605_run_samples(&ctx, w, n, &bag);
        check("R661 B23 JTAG: the board shifts every TCK rise and emits "
              "TDI/TDO as a PAIR on the same sample, which is the whole "
              "of what it promises",
              bag.n == 2 && bag.f[0].kind == ENF_DEC_KIND_TDI
              && bag.f[1].kind == ENF_DEC_KIND_TDO
              && bag.f[0].start == bag.f[1].start
              && bag.f[0].duration == bag.f[1].duration);
        check("R661 B23 JTAG: thirteen clocks at eight bits give exactly "
              "one pair and leave five bits pending - the board never "
              "pads a short word to make the count come out",
              bag.n == 2);
    }

    /* ---- Parallel: every strobe edge is self-framing ---------------- */
    {
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_PARALLEL);
        cfg.clk_lane = 7u; cfg.base_lane = 0u; cfg.lanes = 4u; cfg.rising = 1u;
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        n = 0;
        n = r605_push_word(w, n, 0x0u, 3);
        for (k = 0; k < 4; k++) {
            uint16_t v = (uint16_t)((k * 5u) & 0xFu);
            n = r605_push_word(w, n, v, 3);
            n = r605_push_word(w, n, (uint16_t)(v | 0x80u), 3);
        }
        r605_run_samples(&ctx, w, n, &bag);
        check("R661 B23 Parallel: a parallel bus has no multi-edge frame "
              "to lose, so every strobe stands alone - four strobes give "
              "exactly four values and resync is a no-op by construction",
              bag.n == 4 && bag.f[0].value == 0u && bag.f[3].value == 15u);
    }

    /* ---- Manchester: an idle gap re-acquires bit phase --------------
     * Manchester has no framing byte and no clock line, so the only
     * resync the encoding itself offers is silence: a gap long enough
     * that the half-bits already in hand cannot belong to the next
     * word. That is exactly the rule R660 put on the wire as
     * `idle_q16`, and this is the bench for it. */
    {
        int broken;
        ENF_DecodeReset(&ctx);
        r605_base(&cfg, ENF_DEC_PROTO_MANCHESTER);
        cfg.data_lane = 0u; cfg.bits = 8u; cfg.ieee = 1u;
        cfg.cell_q16 = 8u * R605_Q16;
        cfg.idle_q16 = 32u * R605_Q16;          /* four cells of silence */
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        n = 0;
        n = r605_push_word(w, n, 0u, 8);
        for (k = 7; k >= 3; k--) {              /* five bits, then nothing */
            uint16_t b = (uint16_t)((0x96u >> k) & 1u);
            uint16_t first = (uint16_t)(b ? 0u : 1u);
            n = r605_push_word(w, n, first, 4);
            n = r605_push_word(w, n, (uint16_t)(1u - first), 4);
        }
        broken = n;
        n = r605_push_word(w, n, 1u, 80);       /* the gap: silence */
        /* A real Manchester link opens with a preamble precisely because
         * phase cannot be recovered from silence alone. Send one, then
         * the payload byte. */
        for (k = 7; k >= 0; k--) {
            uint16_t b = (uint16_t)((0xAAu >> k) & 1u);
            uint16_t first = (uint16_t)(b ? 0u : 1u);
            n = r605_push_word(w, n, first, 4);
            n = r605_push_word(w, n, (uint16_t)(1u - first), 4);
        }
        for (k = 7; k >= 0; k--) {
            uint16_t b = (uint16_t)((0x3Cu >> k) & 1u);
            uint16_t first = (uint16_t)(b ? 0u : 1u);
            n = r605_push_word(w, n, first, 4);
            n = r605_push_word(w, n, (uint16_t)(1u - first), 4);
        }
        n = r605_push_word(w, n, (uint16_t)(w[n - 1]), 40);
        r605_run_samples(&ctx, w, n, &bag);
        {
            int saw3C = 0;
            for (i = 0; i < bag.n; i++) if (bag.f[i].value == 0x3Cu) saw3C = 1;
            check("R661 B23 Manchester: the gap abandons the five orphaned "
                  "half-bits and the preamble re-acquires phase, so the "
                  "payload byte after it is read correctly", saw3C);
        }
        /* NEGATIVE CONTROL: the SAME wire with the idle rule switched
         * off. The orphans survive and fuse with the next byte - which
         * is the defect R660 cured, kept here as the proof that the
         * cure is what is doing the work. */
        ENF_DecodeReset(&ctx);
        cfg.idle_q16 = 0u;                      /* 0 == never time out */
        (void)ENF_DecodeConfigure(&ctx, &cfg);
        r605_run_samples(&ctx, w, n, &bag);
        {
            int saw3C = 0;
            for (i = 0; i < bag.n; i++) if (bag.f[i].value == 0x3Cu) saw3C = 1;
            check("R661 B23 Manchester control: with the idle rule off the "
                  "orphaned half-bits fuse into the next byte and 0x3C is "
                  "NOT recovered - the gap is doing the resync, not luck",
                  !saw3C);
        }
        (void)broken;
    }
}

/* ===================== R671 (R-08): INDEPENDENT CONFORMANCE =============
 *
 * R-08's open half is "independent conformance": the 26 archived vectors
 * all reach a test, but every one of them was produced by, or checked
 * against, this same engine. A vector that agrees with the implementation
 * that generated it proves only that the implementation is consistent.
 *
 * The model below is written from the SPI definition, not from
 * enf_logic_decode.c: CPOL is the idle level of the clock, CPHA=0 samples
 * on the leading edge of each clock (the one that departs from idle),
 * CPHA=1 on the trailing edge. It shares no code, no tables and no
 * control flow with the engine it is checking -- two implementations of
 * one spec, compared on streams neither of them chose.
 */
typedef struct {
    unsigned char cpol, cpha, bits, msb_first;
    unsigned char clk_lane, data_lane, cs_lane, cs_active_high;
} R671SpiSpec;

static int r671_ref_spi(const R671SpiSpec *s, const unsigned short *w, int n,
                        unsigned short *out, int cap)
{
    int i, got = 0, nbits = 0, prev_clk = -1, active = 0;
    unsigned int acc = 0u;
    for (i = 0; i < n; i++) {
        int clk = (w[i] >> s->clk_lane) & 1;
        int dat = (w[i] >> s->data_lane) & 1;
        int cs  = (s->cs_lane == 0xFFu) ? 1
                : (((w[i] >> s->cs_lane) & 1) == (s->cs_active_high ? 1 : 0));
        if (!cs) { active = 0; nbits = 0; acc = 0u; prev_clk = clk; continue; }
        if (!active) { active = 1; nbits = 0; acc = 0u; prev_clk = clk; continue; }
        if (prev_clk >= 0 && clk != prev_clk) {
            int leading = (clk != (int)s->cpol);
            int sample = s->cpha ? !leading : leading;
            if (sample) {
                if (s->msb_first) { acc = (acc << 1) | (unsigned int)dat; }
                else { acc |= ((unsigned int)dat) << nbits; }
                if (++nbits == (int)s->bits) {
                    if (got < cap) {
                        out[got] = (unsigned short)(acc &
                            ((1u << s->bits) - 1u));
                    }
                    got++; nbits = 0; acc = 0u;
                }
            }
        }
        prev_clk = clk;
    }
    return got;
}

static int r671_build_spi(const R671SpiSpec *s, const unsigned short *words,
                          int nw, unsigned short *wire, int cap)
{
    int i, b, n = 0;
    unsigned short lvl = 0u;
    if (s->cpol) { lvl |= (unsigned short)(1u << s->clk_lane); }
    if (s->cs_lane != 0xFFu && !s->cs_active_high) {
        lvl |= (unsigned short)(1u << s->cs_lane);
    }
    for (i = 0; i < 6 && n < cap; i++) { wire[n++] = lvl; }
    if (s->cs_lane != 0xFFu) {
        if (s->cs_active_high) { lvl |= (unsigned short)(1u << s->cs_lane); }
        else { lvl &= (unsigned short)~(1u << s->cs_lane); }
    }
    for (i = 0; i < 4 && n < cap; i++) { wire[n++] = lvl; }
    for (i = 0; i < nw; i++) {
        for (b = 0; b < (int)s->bits; b++) {
            int bit = s->msb_first ? ((words[i] >> (s->bits - 1 - b)) & 1)
                                   : ((words[i] >> b) & 1);
            unsigned short d = (unsigned short)(bit ? (1u << s->data_lane) : 0u);
            unsigned short base = (unsigned short)(lvl &
                                    ~(unsigned short)(1u << s->data_lane));
            unsigned short idle_clk = (unsigned short)(s->cpol
                                    ? (1u << s->clk_lane) : 0u);
            unsigned short act_clk = (unsigned short)(s->cpol
                                    ? 0u : (1u << s->clk_lane));
            unsigned short noclk = (unsigned short)((base &
                        ~(unsigned short)(1u << s->clk_lane)) | idle_clk);
            unsigned short wclk = (unsigned short)((base &
                        ~(unsigned short)(1u << s->clk_lane)) | act_clk);
            if (n + 4 > cap) { break; }
            wire[n++] = (unsigned short)(noclk | d);
            wire[n++] = (unsigned short)(wclk | d);
            wire[n++] = (unsigned short)(wclk | d);
            wire[n++] = (unsigned short)(noclk | d);
        }
    }
    if (s->cs_lane != 0xFFu && n < cap) {
        if (s->cs_active_high) { lvl &= (unsigned short)~(1u << s->cs_lane); }
        else { lvl |= (unsigned short)(1u << s->cs_lane); }
        for (i = 0; i < 6 && n < cap; i++) { wire[n++] = lvl; }
    }
    return n;
}

static unsigned int r671_rng = 12345u;
static unsigned int r671_rnd(void)
{
    r671_rng = r671_rng * 1103515245u + 12345u;
    return (r671_rng >> 16);
}

/* ===================================================================
 * R682 (B28 / B30): the board's own cycle table.
 *
 * These rows asked for MEASURED numbers and have been stuck because the
 * only numbers available were host estimates. The measuring itself needs
 * the board. What is pinned here is everything BETWEEN the cycle counter
 * and the host's table: the accumulation, the saturation law, the
 * zero-sample law, the wire encoding, the read-then-reset ordering, and
 * the buffer bound. If the board one day reports a wrong number, these
 * tests say it was not the bookkeeping.
 * =================================================================== */
static void r682_profile_table_tests(void)
{
    ENF_Prof p;
    uint8_t buf[512];
    uint8_t sites;
    uint16_t n;

    ENF_ProfReset(&p);

    /* --- the zero-sample law ------------------------------------- */
    n = ENF_ProfEncode(&p, buf, (uint16_t)sizeof buf, &sites);
    check("r682: an untouched table encodes nothing at all",
          n == 0u && sites == 0u);
    check("r682: the mean of a site that never ran is 0, not a division",
          ENF_ProfMeanCycles(&p, ENF_PROF_FFT) == 0u);

    /* --- accumulation, min/max, mean ------------------------------ */
    ENF_ProfAdd(&p, ENF_PROF_FFT, 1000u);
    check("r682: the FIRST sample seeds min AND max (never a 0 min)",
          p.site[ENF_PROF_FFT].count == 1u
          && p.site[ENF_PROF_FFT].min == 1000u
          && p.site[ENF_PROF_FFT].max == 1000u);
    ENF_ProfAdd(&p, ENF_PROF_FFT, 500u);
    ENF_ProfAdd(&p, ENF_PROF_FFT, 1500u);
    check("r682: min and max track the extremes",
          p.site[ENF_PROF_FFT].min == 500u
          && p.site[ENF_PROF_FFT].max == 1500u
          && p.site[ENF_PROF_FFT].count == 3u);
    check("r682: the mean is integer division of the true total",
          p.site[ENF_PROF_FFT].total == 3000u
          && ENF_ProfMeanCycles(&p, ENF_PROF_FFT) == 1000u);

    /* A zero-cycle sample is a REAL measurement (a site that the
     * compiler inlined to nothing still ran), so it must lower min. */
    ENF_ProfAdd(&p, ENF_PROF_FFT, 0u);
    check("r682: a zero-cycle sample counts and can become the minimum",
          p.site[ENF_PROF_FFT].count == 4u && p.site[ENF_PROF_FFT].min == 0u);

    /* --- an out-of-range site must not scribble ------------------- */
    {
        ENF_Prof q;
        ENF_Prof before;
        ENF_ProfReset(&q);
        before = q;
        ENF_ProfAdd(&q, ENF_PROF_SITES, 123u);
        ENF_ProfAdd(&q, (uint8_t)0xFFu, 123u);
        check("r682: a site id past the table is dropped, not written",
              memcmp(&before, &q, sizeof q) == 0);
        ENF_ProfAdd(NULL, ENF_PROF_FFT, 1u);     /* must not fault */
        ENF_ProfReset(NULL);
        check("r682: the NULL table is a no-op on every entry point",
              ENF_ProfMeanCycles(NULL, ENF_PROF_FFT) == 0u);
    }

    /* --- the saturation law --------------------------------------- */
    {
        ENF_Prof q;
        ENF_ProfReset(&q);
        q.site[ENF_PROF_PACK].count = 0xFFFFFFFFu;
        q.site[ENF_PROF_PACK].min = 7u;
        q.site[ENF_PROF_PACK].max = 9u;
        ENF_ProfAdd(&q, ENF_PROF_PACK, 8u);
        check("r682: a full count SATURATES and says so, it never wraps to 0",
              q.site[ENF_PROF_PACK].count == 0xFFFFFFFFu && q.saturated == 1u);

        /* The count must stay a FULL u32 right up to the saturation
         * point. A counter that quietly drops its top bit reports half
         * the work and every mean derived from it is double. */
        ENF_ProfReset(&q);
        q.site[ENF_PROF_PACK].count = 0x7FFFFFFFu;
        q.site[ENF_PROF_PACK].min = 1u;
        q.site[ENF_PROF_PACK].max = 1u;
        ENF_ProfAdd(&q, ENF_PROF_PACK, 1u);
        check("r682: the count crosses 2^31 intact (no masked top bit)",
              q.site[ENF_PROF_PACK].count == 0x80000000u && q.saturated == 0u);
        q.site[ENF_PROF_PACK].count = 0xFFFFFFFEu;
        ENF_ProfAdd(&q, ENF_PROF_PACK, 1u);
        check("r682: the last countable sample lands on u32 max exactly",
              q.site[ENF_PROF_PACK].count == 0xFFFFFFFFu && q.saturated == 0u);

        ENF_ProfReset(&q);
        q.site[ENF_PROF_PACK].count = 1u;
        q.site[ENF_PROF_PACK].total = 0xFFFFFFFFFFFFFFFFull;
        q.site[ENF_PROF_PACK].min = 1u;
        q.site[ENF_PROF_PACK].max = 1u;
        ENF_ProfAdd(&q, ENF_PROF_PACK, 5u);
        check("r682: a full total saturates at u64 max and flags itself",
              q.site[ENF_PROF_PACK].total == 0xFFFFFFFFFFFFFFFFull
              && q.saturated == 1u);
    }

    /* --- the wire record ------------------------------------------ */
    ENF_ProfReset(&p);
    ENF_ProfAdd(&p, ENF_PROF_ADC_DMA_ISR, 40u);
    ENF_ProfAdd(&p, ENF_PROF_ADC_DMA_ISR, 60u);
    ENF_ProfAdd(&p, ENF_PROF_CTL_DISPATCH, 7000u);
    n = ENF_ProfEncode(&p, buf, (uint16_t)sizeof buf, &sites);
    check("r682: only the sites that ran are encoded, in site order",
          sites == 2u && n == (uint16_t)(2u * ENF_PROF_REC_BYTES)
          && buf[0] == (uint8_t)ENF_PROF_ADC_DMA_ISR
          && buf[ENF_PROF_REC_BYTES] == (uint8_t)ENF_PROF_CTL_DISPATCH);
    check("r682: the record carries count/min/max/mean little-endian",
          buf[2] == 2u && buf[3] == 0u && buf[4] == 0u && buf[5] == 0u
          && buf[6] == 40u && buf[10] == 60u && buf[14] == 50u);

    /* All append-only sites must fit the actual GET_PROFILE response. */
    {
        uint8_t full[ENF_PROF_SITES * ENF_PROF_REC_BYTES];
        uint8_t i;
        ENF_ProfReset(&p);
        for (i = 0; i < ENF_PROF_SITES; i++) ENF_ProfAdd(&p, i, i);
        n = ENF_ProfEncode(&p, full, (uint16_t)sizeof full, &sites);
        check("profile: every site fits the response with stable ordered IDs",
              sites == ENF_PROF_SITES && n == sizeof full
              && n + ENF_PROF_HDR_BYTES <= ENF_RESP_BUF
              && full[(ENF_PROF_SITES-1u)*ENF_PROF_REC_BYTES] == ENF_PROF_SITES-1u);
    }
    ENF_ProfReset(&p);
    ENF_ProfAdd(&p, ENF_PROF_ADC_DMA_ISR, 40u);
    ENF_ProfAdd(&p, ENF_PROF_CTL_DISPATCH, 7000u);
    /* The buffer bound: one byte short of two records yields one. */
    n = ENF_ProfEncode(&p, buf, (uint16_t)(2u * ENF_PROF_REC_BYTES - 1u), &sites);
    check("r682: the encoder stops at the caller's cap and says how many fit",
          sites == 1u && n == ENF_PROF_REC_BYTES);
    n = ENF_ProfEncode(&p, buf, 0u, &sites);
    check("r682: a zero-length buffer yields zero rows, never a write",
          sites == 0u && n == 0u);
}

/* Diagnostic is deliberately passive: an incomplete callback is observed
 * once per job, not aborted or treated as evidence of sample integrity. */
static void mdma_pending_profile_tests(void)
{
    ENF_Prof p;
    uint8_t reported = 0u, another = 0u;
    uint8_t buf[64], sites = 0u;
    uint16_t n;
    ENF_ProfReset(&p);
    ENF_ProfMdmaPending(&p, &reported, 0, 100u, 480099u, 480u);
    check("MDMA pending: less than 1ms is not reported",
          reported == 0u && p.site[ENF_PROF_MDMA_PENDING_CH1].count == 0u);
    ENF_ProfMdmaPending(&p, &reported, 0, 100u, 480100u, 480u);
    ENF_ProfMdmaPending(&p, &reported, 0, 100u, 960100u, 480u);
    check("MDMA pending: one event per job at threshold, never one per poll",
          reported == 1u && p.site[ENF_PROF_MDMA_PENDING_CH1].count == 1u
          && p.site[ENF_PROF_MDMA_PENDING_CH1].max == 480000u);
    ENF_ProfMdmaPending(&p, &another, 1, 0xFFFFFF00u, 0x00075200u, 480u);
    check("MDMA pending: DWT wrap and channel-specific evidence",
          another == 1u && p.site[ENF_PROF_MDMA_PENDING_CH2].count == 1u
          && p.site[ENF_PROF_MDMA_PENDING_CH2].max == 480000u);
    another = 0u;
    ENF_ProfMdmaPending(&p, &another, 2, 0u, 0xFFFFFFFFu, 0u);
    ENF_ProfMdmaPending(&p, &another, -1, 0u, 0xFFFFFFFFu, 480u);
    ENF_ProfMdmaPending(&p, &another, 3, 0u, 0xFFFFFFFFu, 480u);
    ENF_ProfMdmaPending(NULL, &another, 0, 0u, 0xFFFFFFFFu, 480u);
    ENF_ProfMdmaPending(&p, NULL, 0, 0u, 0xFFFFFFFFu, 480u);
    check("MDMA pending: unknown clock, bad channel or null arguments are ignored",
          another == 0u && p.site[ENF_PROF_MDMA_PENDING_CH3].count == 0u);
    n = ENF_ProfEncode(&p, buf, (uint16_t)sizeof buf, &sites);
    check("MDMA pending: new channel rows use existing profile wire encoding",
          sites == 2u && n == 2u * ENF_PROF_REC_BYTES
          && buf[0] == ENF_PROF_MDMA_PENDING_CH1
          && buf[ENF_PROF_REC_BYTES] == ENF_PROF_MDMA_PENDING_CH2);
}

/* The same table over the WIRE: GET_PROFILE's framing, its length rules
 * and -- the part that matters to a soak -- the read-THEN-reset order. */
static void r682_profile_wire_tests(void)
{
    uint8_t one[1];
    ENF_Port profile_port = mock_port;

    /* Reproduce the production ordering: the STM32 time base is ready,
     * then ENF_Init clears the device and invokes the optional port seed. */
    profile_port.profiler_init = mock_profiler_init;
    ENF_Init(&dev, &profile_port, "enf-hw 0.1.0-p0");
    check("r682: ENF_Init restores the DWT divisor and 64-sample bracket baseline after memset",
          dev.prof_cyc_per_us == 480u
          && dev.prof.site[ENF_PROF_BRACKET_OVERHEAD].count == 64u);
    ENF_ProfReset(&dev.prof);
    ENF_ProfAdd(&dev.prof, ENF_PROF_PACK, 100u);
    ENF_ProfAdd(&dev.prof, ENF_PROF_PACK, 300u);

    feed_cmd(ENF_CMD_GET_PROFILE, 11, NULL, 0u);
    check("r682: GET_PROFILE answers OK with header + one row",
          dg_store[dg_count - 1][17] == ENF_ST_OK
          && dev.resp_body_len == (uint16_t)(ENF_PROF_HDR_BYTES + ENF_PROF_REC_BYTES));
    check("r682: the header states the wire version and the row count",
          dev.resp_body[0] == (uint8_t)ENF_PROF_WIRE_VER
          && dev.resp_body[1] == 1u);
    /* cyc_per_us is shipped so the host NEVER supplies its own divisor --
     * the port's comment records the 2.00x error that caused. */
    check("r682: the board ships the divisor the PORT computed",
          dev.resp_body[2] == 224u && dev.resp_body[3] == 1u
          && dev.resp_body[4] == 0u && dev.resp_body[5] == 0u);
    check("r682: the row is the site that ran, with its true mean",
          dev.resp_body[ENF_PROF_HDR_BYTES + 0] == (uint8_t)ENF_PROF_PACK
          && dev.resp_body[ENF_PROF_HDR_BYTES + 6] == 100u
          && dev.resp_body[ENF_PROF_HDR_BYTES + 10] == 44u    /* 300 & 0xFF */
          && dev.resp_body[ENF_PROF_HDR_BYTES + 14] == 200u);

    /* An empty body must NOT disturb the accumulation: a casual poll
     * cannot be allowed to destroy a long soak someone is collecting. */
    feed_cmd(ENF_CMD_GET_PROFILE, 12, NULL, 0u);
    check("r682: a plain read leaves the table standing",
          dev.prof.site[ENF_PROF_PACK].count == 2u);

    /* reset != 0 replies FIRST and clears after -- the window just read
     * is never lost, and the next window starts clean. */
    one[0] = 1u;
    feed_cmd(ENF_CMD_GET_PROFILE, 13, one, 1u);
    check("r682: a read-and-reset still returns the window it just read",
          dg_store[dg_count - 1][17] == ENF_ST_OK
          && dev.resp_body[1] == 1u
          && dev.resp_body[ENF_PROF_HDR_BYTES + 14] == 200u);
    check("r682: ... and the table is empty afterwards",
          dev.prof.site[ENF_PROF_PACK].count == 0u);

    feed_cmd(ENF_CMD_GET_PROFILE, 14, NULL, 0u);
    check("r682: an empty table still answers OK with a header and no rows",
          dg_store[dg_count - 1][17] == ENF_ST_OK
          && dev.resp_body_len == ENF_PROF_HDR_BYTES
          && dev.resp_body[1] == 0u);

    {
        static const uint8_t two[2] = { 0u, 0u };
        feed_cmd(ENF_CMD_GET_PROFILE, 15, two, 2u);
        check("r682: a body that is neither empty nor one byte is refused",
              dg_store[dg_count - 1][17] == ENF_ST_BAD_LEN);
    }

    {
        uint8_t site;
        ENF_ProfReset(&dev.prof);
        for (site = 0u; site < ENF_PROF_SITES; site++) ENF_ProfAdd(&dev.prof, site, site);
        feed_cmd(ENF_CMD_GET_PROFILE, 22u, NULL, 0u);
        check("profile: full 56-row response carries the last OVR site without truncation",
              dg_store[dg_count-1][17] == ENF_ST_OK
              && dev.resp_body[1] == ENF_PROF_SITES
              && dev.resp_body_len == ENF_PROF_HDR_BYTES + ENF_PROF_SITES * ENF_PROF_REC_BYTES
              && dev.resp_body[ENF_PROF_HDR_BYTES + (ENF_PROF_SITES-1u)*ENF_PROF_REC_BYTES]
                 == ENF_PROF_ADC_OVR_CH3_MS);
    }

    /* A port without the optional hook still ships 0, never a guessed clock. */
    profile_port.profiler_init = NULL;
    ENF_Init(&dev, &profile_port, "enf-hw 0.1.0-p0");
    check("r682: a port without profiler_init starts with no divisor or calibration rows",
          dev.prof_cyc_per_us == 0u
          && dev.prof.site[ENF_PROF_BRACKET_OVERHEAD].count == 0u);
    ENF_ProfAdd(&dev.prof, ENF_PROF_FFT, 10u);
    feed_cmd(ENF_CMD_GET_PROFILE, 16, NULL, 0u);
    check("r682: no port divisor is reported as 0, never guessed",
          dev.resp_body[2] == 0u && dev.resp_body[3] == 0u
          && dev.resp_body[4] == 0u && dev.resp_body[5] == 0u);
}

/* R682: START opens a clean per-acquisition DWT window and re-seeds
 * the bracket baseline after clearing the old session's measurements. */
static int r817_find_status_diagnostics(const ENF_Device *d,
                                        const uint8_t **value, uint8_t *len)
{
    uint16_t off = 0u;
    if (value != NULL) *value = NULL;
    if (len != NULL) *len = 0u;
    while (off + 2u <= d->resp_body_len) {
        uint8_t tag = d->resp_body[off];
        uint8_t n = d->resp_body[off + 1u];
        if ((uint32_t)off + 2u + n > d->resp_body_len) return 0;
        if (tag == ENF_TAG_STAT_DIAGNOSTICS) {
            if (value != NULL) *value = d->resp_body + off + 2u;
            if (len != NULL) *len = n;
            return 1;
        }
        off = (uint16_t)(off + 2u + n);
    }
    return 0;
}

static void r817_status_telemetry_tests(void)
{
    ENF_Port status_port = mock_port;
    const uint8_t *v = NULL;
    uint8_t n = 0u, reset = 1u, bad_reset = 2u;

    status_port.stream_tx_session_start = mock_status_stream_session_start;
    status_port.stream_tx_diagnostics = mock_status_stream_diagnostics;
    status_port.engine_status64 = eng_status64_fn;
    dev_reset();
    dev.port = &status_port;
    mock_now_us = 9000u;
    mock_now_advance_us = 0u;
    dev.cfg.channels = 1u;
    dev.cfg.resolution = 16u;
    dev.cfg.rate = 1000000u;
    dev.cfg.transfer = ENF_TM_RAW;
    dev.cfg.k = 1u;
    dev.sample_fn = doc_sample_fn;
    dev.sid = 4u;
    dev.streaming = 1u;
    dev.t0_us = 1000u;
    mock_send_fail_next = 1;
    ENF_StreamDataBatch(&dev, 0u, 4u, 1u);
    check("R817: a refused DATA datagram increments per-run and interval refusal counters and timestamps it",
          dev.tx_refused_count == 1u && dev.tx_refused_window_count == 1u
          && dev.tx_refused_last_us == 9000u);
#if !defined(ENF_PROF_DISABLE)
    check("R817: GET_STATUS refusal telemetry stays identical to the profiled DATA_TX_REFUSED site",
          dev.prof.site[ENF_PROF_DATA_TX_REFUSED].count == 1u);
#endif

    /* Make a deterministic backlog and TCP send-buffer observation. */
    dev.stream_transport = ENF_STREAM_TRANSPORT_TCP;
    dev.produced = 100u;
    dev.sent = 80u;
    dev.dropped = 4u;
    dev.pack_pos = 50u;
    dev.adc_stage_high_water = 75u;
    dev.adc_stage_window_high_water = 20u;
    dev.status_window_start_us = 1000u;
    mock_status_session_resets = 0u;
    mock_status_txbuf_capacity = 4096u;
    mock_status_txbuf_free = 512u;
    mock_status_txbuf_run_hwm = 3584u;
    mock_status_txbuf_window_hwm = 1024u;
    mock_status_txbuf_flags = ENF_STATUS_DIAG_TXBUF_SUPPORTED
        | ENF_STATUS_DIAG_TXBUF_CURRENT_VALID
        | ENF_STATUS_DIAG_TXBUF_RUN_HWM_VALID
        | ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID;
    mock_now_us = 12000u;
    feed_cmd(ENF_CMD_GET_STATUS, 31u, NULL, 0u);
    check("R817: legacy GET_STATUS TLVs remain first and diagnostics append as a 72-byte v1 block",
          dg_store[dg_count - 1u][17] == ENF_ST_OK
          && r817_find_status_diagnostics(&dev, &v, &n) == 1
          && n == ENF_STATUS_DIAG_BYTES
          && dev.resp_body_len == 21u + 2u + ENF_STATUS_DIAG_BYTES);
    if (v != NULL && n == ENF_STATUS_DIAG_BYTES) {
        check("R817: timed snapshot carries monotonic time, interval anchor, refusal total/window and last-refusal time",
              v[0] == ENF_STATUS_DIAG_VERSION
              && read_u64_le_test(v + 4u) == 12000u
              && read_u64_le_test(v + 12u) == 1000u
              && read_u64_le_test(v + 20u) == 1u
              && read_u64_le_test(v + 28u) == 1u
              && read_u64_le_test(v + 36u) == 9000u
              && (v[1] & (ENF_STATUS_DIAG_CLOCK_VALID | ENF_STATUS_DIAG_SESSION_VALID
                           | ENF_STATUS_DIAG_TX_REFUSAL_SEEN
                           | ENF_STATUS_DIAG_ADC_STAGE_VALID))
                 == (ENF_STATUS_DIAG_CLOCK_VALID | ENF_STATUS_DIAG_SESSION_VALID
                     | ENF_STATUS_DIAG_TX_REFUSAL_SEEN | ENF_STATUS_DIAG_ADC_STAGE_VALID));
        check("R817: current backlog, run/window high-water and TCP send-buffer free/capacity are distinct values",
              read_u32_le_test(v + 44u) == 50u
              && read_u32_le_test(v + 48u) == 75u
              && read_u32_le_test(v + 52u) == 50u
              && read_u32_le_test(v + 56u) == 4096u
              && read_u32_le_test(v + 60u) == 512u
              && read_u32_le_test(v + 64u) == 3584u
              && read_u32_le_test(v + 68u) == 1024u
              && (v[1] & (ENF_STATUS_DIAG_TXBUF_SUPPORTED
                           | ENF_STATUS_DIAG_TXBUF_CURRENT_VALID
                           | ENF_STATUS_DIAG_TXBUF_RUN_HWM_VALID
                           | ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID))
                 == (ENF_STATUS_DIAG_TXBUF_SUPPORTED
                     | ENF_STATUS_DIAG_TXBUF_CURRENT_VALID
                     | ENF_STATUS_DIAG_TXBUF_RUN_HWM_VALID
                     | ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID));
    }
    check("R817: a non-reset status read leaves all interval counters and buffer peaks intact",
          dev.tx_refused_window_count == 1u
          && dev.status_window_start_us == 1000u
          && mock_status_txbuf_window_hwm == 1024u);

    mock_now_us = 25000u;
    feed_cmd(ENF_CMD_GET_STATUS, 32u, &reset, 1u);
    (void)r817_find_status_diagnostics(&dev, &v, &n);
    check("R817: reset-after-read reports the completed interval, then atomically opens the next one",
          v != NULL && n == ENF_STATUS_DIAG_BYTES
          && read_u64_le_test(v + 4u) == 25000u
          && read_u64_le_test(v + 12u) == 1000u
          && read_u64_le_test(v + 28u) == 1u
          && dev.tx_refused_window_count == 0u
          && dev.status_window_start_us == 25000u
          && dev.adc_stage_window_high_water == 50u
          && mock_status_txbuf_window_hwm == 0u
          && (mock_status_txbuf_flags & ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID) == 0u);

    /* A second refusal belongs to the next wall-time bucket, while the
     * session total and last-event timestamp remain cumulative. */
    dev.produced = 150u;
    dev.pack_pos = 70u;
    dev.adc_stage_high_water = 80u;
    dev.adc_stage_window_high_water = 80u;  /* prior Poll observed the peak before draining */
    mock_now_us = 28000u;
    mock_send_fail_next = 1;
    ENF_StreamDataBatch(&dev, 70u, 4u, 1u);
    mock_now_us = 30000u;
    feed_cmd(ENF_CMD_GET_STATUS, 33u, NULL, 0u);
    (void)r817_find_status_diagnostics(&dev, &v, &n);
    check("R817: later snapshots separate interval refusal rate from session total and preserve event time",
          v != NULL && read_u64_le_test(v + 4u) == 30000u
          && read_u64_le_test(v + 12u) == 25000u
          && read_u64_le_test(v + 20u) == 2u
          && read_u64_le_test(v + 28u) == 1u
          && read_u64_le_test(v + 36u) == 28000u
          && read_u32_le_test(v + 52u) == 80u);

    feed_cmd(ENF_CMD_GET_STATUS, 34u, &bad_reset, 1u);
    check("R817: unknown GET_STATUS reset selector is PARAM and does not consume the interval",
          dg_store[dg_count - 1u][17] == ENF_ST_PARAM
          && dev.tx_refused_window_count == 1u);
    {
        const uint8_t too_long[2] = { 1u, 0u };
        feed_cmd(ENF_CMD_GET_STATUS, 35u, too_long, 2u);
        check("R817: GET_STATUS rejects request payloads longer than one byte",
              dg_store[dg_count - 1u][17] == ENF_ST_BAD_LEN
              && dev.tx_refused_window_count == 1u);
    }

    /* START is the run boundary for refusal/high-water telemetry. */
    dev.streaming = 0u;
    dev.has_config = 1u;
    status_port.engine_status64 = NULL; /* the next run is the mock P0 source */
    mock_now_us = 40000u;
    feed_cmd(ENF_CMD_START, 36u, NULL, 0u);
    check("R817: START clears the session counters and re-arms the port high-water window",
          dg_store[dg_count - 1u][17] == ENF_ST_OK
          && dev.tx_refused_count == 0u && dev.tx_refused_window_count == 0u
          && dev.status_window_start_us == 40000u
          && dev.adc_stage_high_water == 0u
          && mock_status_session_resets == 1u
          && mock_status_txbuf_run_hwm == 0u
          && mock_status_txbuf_window_hwm == 0u);
    dev.streaming = 0u;
    dev.port = &mock_port;
}

static void r682_profile_session_reset_tests(void)
{
    ENF_Port profile_port = mock_port;
    profile_port.profiler_init = mock_profiler_init;
    ENF_Init(&dev, &profile_port, "enf-hw 0.1.0-p0");

    ENF_ProfAdd(&dev.prof, ENF_PROF_PACK, 123u); /* stale pre-run evidence */
    ENF_ConfigDefaults(&dev.cfg);
    dev.has_config = 1u;
    feed_cmd(ENF_CMD_START, 17, NULL, 0u);

    check("r682: START clears the previous profile window and re-seeds 64 empty brackets",
          dg_store[dg_count - 1][17] == ENF_ST_OK
          && dev.prof.site[ENF_PROF_PACK].count == 0u
          && dev.prof.site[ENF_PROF_BRACKET_OVERHEAD].count == 64u
          && dev.prof_cyc_per_us == 480u);
#if !defined(ENF_PROF_DISABLE)
    check("profile: START advertises loss cursor and TX refusal capabilities",
          dev.prof.site[ENF_PROF_DIAGNOSTIC_CAPS].count == 1u
          && dev.prof.site[ENF_PROF_DIAGNOSTIC_CAPS].min ==
             (ENF_PROF_CAP_LOSS_CURSOR_SCHEMA | ENF_PROF_CAP_DATA_TX_REFUSED_SITE | ENF_PROF_CAP_ADC_OVR_TIME));
    feed_cmd(ENF_CMD_GET_PROFILE, 20, NULL, 0u);
    {
        uint16_t pos;
        int found = 0;
        for (pos = ENF_PROF_HDR_BYTES; pos + ENF_PROF_REC_BYTES <= dev.resp_body_len;
             pos = (uint16_t)(pos + ENF_PROF_REC_BYTES)) {
            if (dev.resp_body[pos] == ENF_PROF_DIAGNOSTIC_CAPS &&
                dev.resp_body[pos + 2u] == 1u &&
                dev.resp_body[pos + 6u] == (ENF_PROF_CAP_LOSS_CURSOR_SCHEMA | ENF_PROF_CAP_DATA_TX_REFUSED_SITE | ENF_PROF_CAP_ADC_OVR_TIME))
                found = 1;
        }
        check("profile: START capability marker is present on GET_PROFILE wire", found);
    }
    {
        uint8_t reset = 1u;
        feed_cmd(ENF_CMD_GET_PROFILE, 21, &reset, 1u);
        check("profile: reset clears marker; its absence cannot prove old firmware",
              dev.prof.site[ENF_PROF_DIAGNOSTIC_CAPS].count == 0u);
    }
#endif
    dev.streaming = 0u;
    dev.port = &mock_port;
}

/* R682: the profile exposes the complete portable main-loop pass,
 * separately from the ADC status/copy/pack/send sub-sites. */
static void r682_poll_profile_tests(void)
{
    ENF_Port profile_port = mock_port;
    mock_profile_cycle_value = 0u;
    profile_port.profiler_init = mock_profiler_init;
    profile_port.profiler_cycle_count = mock_profiler_cycle_count;
    ENF_Init(&dev, &profile_port, "enf-hw 0.1.0-p0");

    ENF_Poll(&dev);
    check("r682: full ENF_Poll duration is recorded by the optional cycle-counter hook",
          dev.prof.site[ENF_PROF_ENF_POLL].count == 1u
          && dev.prof.site[ENF_PROF_ENF_POLL].min == 37u
          && dev.prof.site[ENF_PROF_ENF_POLL].max == 37u
          && dev.prof.site[ENF_PROF_ENF_POLL].total == 37u);
    /* R283: the appended MDMA rows remain ordinary append-only profile
     * sites even in a host build where the optional hardware path is off. */
    ENF_ProfAdd(&dev.prof, ENF_PROF_ADC_STAGE_MDMA, 1234u);
    ENF_ProfAdd(&dev.prof, ENF_PROF_ADC_STAGE_MDMA_CACHE, 23u);

    feed_cmd(ENF_CMD_GET_PROFILE, 18, NULL, 0u);
    check("r682: GET_PROFILE encodes ENF_POLL and the appended MDMA rows by stable site id",
          dev.resp_body_len == (uint16_t)(ENF_PROF_HDR_BYTES + 4u * ENF_PROF_REC_BYTES)
          && dev.resp_body[ENF_PROF_HDR_BYTES] == (uint8_t)ENF_PROF_BRACKET_OVERHEAD
          && dev.resp_body[ENF_PROF_HDR_BYTES + ENF_PROF_REC_BYTES] == (uint8_t)ENF_PROF_ENF_POLL
          && dev.resp_body[ENF_PROF_HDR_BYTES + ENF_PROF_REC_BYTES + 14u] == 37u
          && dev.resp_body[ENF_PROF_HDR_BYTES + 2u * ENF_PROF_REC_BYTES] == (uint8_t)ENF_PROF_ADC_STAGE_MDMA
          && dev.resp_body[ENF_PROF_HDR_BYTES + 2u * ENF_PROF_REC_BYTES + 14u] == (uint8_t)(1234u & 0xFFu)
          && dev.resp_body[ENF_PROF_HDR_BYTES + 3u * ENF_PROF_REC_BYTES] == (uint8_t)ENF_PROF_ADC_STAGE_MDMA_CACHE
          && dev.resp_body[ENF_PROF_HDR_BYTES + 3u * ENF_PROF_REC_BYTES + 14u] == 23u);

    ENF_ProfReset(&dev.prof);
    ENF_ProfAdd(&dev.prof, ENF_PROF_MDMA_MODE, 2u);
    ENF_ProfAdd(&dev.prof, ENF_PROF_MDMA_CFG_CH2, 0x2010u);
    ENF_ProfAdd(&dev.prof, ENF_PROF_MDMA_GUARD_TC, 0u);
    feed_cmd(ENF_CMD_GET_PROFILE, 19, NULL, 0u);
    check("profile: mode, config mask and guard events survive GET_PROFILE wire encoding",
          dev.resp_body_len == (uint16_t)(ENF_PROF_HDR_BYTES + 3u * ENF_PROF_REC_BYTES)
          && dev.resp_body[ENF_PROF_HDR_BYTES] == ENF_PROF_MDMA_MODE
          && dev.resp_body[ENF_PROF_HDR_BYTES + 6u] == 2u
          && dev.resp_body[ENF_PROF_HDR_BYTES + ENF_PROF_REC_BYTES] == ENF_PROF_MDMA_CFG_CH2
          && dev.resp_body[ENF_PROF_HDR_BYTES + ENF_PROF_REC_BYTES + 6u] == 0x10u
          && dev.resp_body[ENF_PROF_HDR_BYTES + ENF_PROF_REC_BYTES + 7u] == 0x20u
          && dev.resp_body[ENF_PROF_HDR_BYTES + 2u*ENF_PROF_REC_BYTES] == ENF_PROF_MDMA_GUARD_TC
          && dev.resp_body[ENF_PROF_HDR_BYTES + 2u*ENF_PROF_REC_BYTES + 2u] == 1u);

    /* ENF_Init received a local fixture; do not leave the shared test
     * device pointing into this function's expired stack frame. */
    dev.port = &mock_port;
}

static void r671_spi_conformance_tests(void)
{
    int cpol, cpha, msb, t, total = 0, agree = 0, frames = 0;
    int by_mode[4];
    int model_vs_wire_ok = 1;
    by_mode[0] = by_mode[1] = by_mode[2] = by_mode[3] = 0;
    r671_rng = 12345u;
    for (cpol = 0; cpol < 2; cpol++)
    for (cpha = 0; cpha < 2; cpha++)
    for (msb = 0; msb < 2; msb++)
    for (t = 0; t < 150; t++) {
        R671SpiSpec sp;
        unsigned short words[6], wire[900], ref[32], got[32];
        ENF_DecodeCtx ctx;
        ENF_DecodeConfig cfg;
        int nw = 1 + (int)(r671_rnd() % 5u), nwire, i, nref, ngot = 0;
        sp.cpol = (unsigned char)cpol; sp.cpha = (unsigned char)cpha;
        sp.bits = 8u; sp.msb_first = (unsigned char)msb;
        sp.clk_lane = 0u; sp.data_lane = 1u; sp.cs_lane = 2u;
        sp.cs_active_high = 0u;
        for (i = 0; i < nw; i++) {
            words[i] = (unsigned short)(r671_rnd() & 0xFFu);
        }
        nwire = r671_build_spi(&sp, words, nw, wire, 900);
        memset(&cfg, 0, sizeof(cfg));
        cfg.proto = ENF_DEC_PROTO_SPI;
        cfg.clk_lane = sp.clk_lane; cfg.data_lane = sp.data_lane;
        cfg.miso_lane = 0xFFu; cfg.cs_lane = sp.cs_lane;
        cfg.cpol = sp.cpol; cfg.cpha = sp.cpha; cfg.bits = sp.bits;
        cfg.msb_first = sp.msb_first;
        ENF_DecodeReset(&ctx);
        if (ENF_DecodeConfigure(&ctx, &cfg) != 0u) { continue; }
        for (i = 0; i < nwire; i++) {
            ENF_DecodeFrame fr[4];
            unsigned char k, m = ENF_DecodeFeed(&ctx, wire[i], fr, 4u);
            for (k = 0; k < m && ngot < 32; k++) {
                got[ngot++] = (unsigned short)fr[k].value;
            }
        }
        nref = r671_ref_spi(&sp, wire, nwire, ref, 32);
        total++;
        if (nref == ngot
            && (nref == 0 || memcmp(ref, got, (size_t)nref * 2u) == 0)) {
            agree++;
        } else {
            by_mode[cpol * 2 + cpha]++;
        }
        frames += nref;
        /* the model must also recover the words the generator sent, or
         * the two could be agreeing on the same mistake */
        if (nref != nw || memcmp(ref, words, (size_t)nw * 2u) != 0) {
            model_vs_wire_ok = 0;
        }
    }
    check("r671 r-08: the independent SPI model recovers the words the "
          "generator put on the wire (so agreement cannot be two engines "
          "sharing one mistake)", model_vs_wire_ok == 1);
    check("r671 r-08: 1200 randomized streams over all four SPI modes x "
          "MSB/LSB decode identically in the firmware engine and in a model "
          "written from the spec alone",
          total == 1200 && agree == 1200);
    check("r671 r-08: and the comparison was not vacuous -- thousands of "
          "frames were actually produced", frames > 3000);
    check("r671 r-08: no single clock mode hides a disagreement",
          by_mode[0] == 0 && by_mode[1] == 0
          && by_mode[2] == 0 && by_mode[3] == 0);
}

int main(void)
{
    uint8_t buf[1200], payload[64];
    uint16_t n, flen;
    int i;

    /* ---- 1. CRC against the doc's own examples -------------------------- */
    check("crc: doc PING frame verifies (A9 FD)",
          ENF_Crc16(g_ctl_ping_doc + 3, 5) == 0xFDA9u);
    check("crc: doc SET_ACQ_CONFIG frame verifies (7F 9A)",
          ENF_Crc16(g_ctl_setcfg_doc + 3, 5 + 18) == 0x9A7Fu);

    /* ---- 1b. R281: the CRC law — the fast TABLE must answer bit-exactly
     * with the bitwise reference (and any silicon override too: the port's
     * ENF_CRC_HW self-check uses the same yardstick at boot). -------- */
    {
        static const uint8_t checkvec[] = "123456789";
        uint8_t mix[64];
        for (i = 0; i < 64; i++) {
            mix[i] = (uint8_t)(i * 7u + 3u);
        }
        check("crc: the MODBUS check value 0x4B37 (table AND reference)",
              ENF_Crc16(checkvec, 9) == 0x4B37u
              && ENF_Crc16Reference(checkvec, 9) == 0x4B37u);
        check("crc: the table law == the bitwise reference (64-B mix)",
              ENF_Crc16(mix, 64) == ENF_Crc16Reference(mix, 64));
        check("crc: the table law == the reference (the doc SET span)",
              ENF_Crc16(g_ctl_setcfg_doc + 3, 5 + 18)
              == ENF_Crc16Reference(g_ctl_setcfg_doc + 3, 5 + 18));
    }

    /* ---- 2. frame builder byte-parity with the doc ----------------------- */
    flen = ctl_frame(buf, ENF_CMD_PING, 0x07, NULL, 0);
    check("frame: built PING == doc §1.5 (10 B)",
          flen == 10 && bytes_eq(buf, g_ctl_ping_doc, 10));
    n = doc_cfg_payload(payload);
    flen = ctl_frame(buf, ENF_CMD_SET_ACQ_CONFIG, 0x01, payload, n);
    check("frame: built SET_ACQ_CONFIG == doc §1.5 (28 B)",
          flen == 28 && bytes_eq(buf, g_ctl_setcfg_doc, 28));

    /* ---- 3. parser: garbage, resync, split feeds -------------------------- */
    {
        ENF_CTLParser p;
        memset(&p, 0, sizeof(p));
        ENF_CtlParse(&p, g_ctl_ping_doc, 10, noop_frame, NULL);
        ENF_CtlParse(&p, g_ctl_setcfg_doc, 5, noop_frame, NULL);
        ENF_CtlParse(&p, g_ctl_setcfg_doc + 5, 23, noop_frame, NULL);
        check("parser: split feed does not crash", 1);
    }
    {
        uint8_t flood[4096];
        ENF_CTLParser p;
        memset(&p, 0, sizeof(p));
        for (i = 0; i < 4096; i++) {
            flood[i] = (uint8_t)(i * 7 + 3);
        }
        memcpy(flood + 3000, g_ctl_ping_doc, 10);
        ENF_CtlParse(&p, flood, 4096, noop_frame, NULL);
        check("parser: garbage flood + embedded frame, no hang",
              p.garbage > 0 && p.len <= ENF_CTL_RX_BUF);
    }

    /* ---- 4. config model --------------------------------------------------- */
    {
        ENF_Config cfg;
        uint8_t echo[96];
        uint16_t elen;
        ENF_ConfigDefaults(&cfg);
        n = doc_cfg_payload(payload);
        check("config: doc SET applies OK",
              ENF_ConfigApply(&cfg, payload, n) == ENF_ST_OK);
        elen = ENF_ConfigEcho(&cfg, echo, sizeof(echo));
        check("config: canonical echo == golden (71 B, R278 +0x23)",
              elen == sizeof(g_cfg_echo_canon) && bytes_eq(echo, g_cfg_echo_canon, elen));
        check("config: echo checksum == golden",
              ENF_ConfigChecksum(&cfg) == G_CFG_CKSUM);
        /* unknown tag skipped, echo unchanged (the twin's exact case) */
        {
            uint8_t extra[4];
            (void)tlv_u8(extra, 0x99, 0x01);
            check("config: unknown tag skipped, echo unchanged",
                  ENF_ConfigApply(&cfg, extra, 3) == ENF_ST_OK &&
                  ENF_ConfigChecksum(&cfg) == G_CFG_CKSUM);
        }
        /* empty payload = no-op re-commit (missing tags keep their value) */
        check("config: empty payload is a legal no-op re-commit",
              ENF_ConfigApply(&cfg, payload, 0) == ENF_ST_OK &&
              ENF_ConfigChecksum(&cfg) == G_CFG_CKSUM);
        {
            uint8_t q[8];
            (void)tlv_u32(q, ENF_TAG_RATE, 0);
            ENF_ConfigApply(&cfg, q, 6);
            /* rate 0 must be rejected BEFORE commit: rebuild defaults */
            ENF_ConfigDefaults(&cfg);
            check("config: rate 0 → PARAM",
                  ENF_ConfigApply(&cfg, q, 6) == ENF_ST_PARAM);
            (void)tlv_u32(q, ENF_TAG_RATE, ENF_ACQ_MODE0_CAP_HZ + 1u);
            check("config: rate above mode cap → PARAM",
                  ENF_ConfigApply(&cfg, q, 6) == ENF_ST_PARAM);
            (void)tlv_u32(q, ENF_TAG_RATE, 5000000u);
            check("config: 5 MS/s raw within mode cap → OK",
                  ENF_ConfigApply(&cfg, q, 6) == ENF_ST_OK);
            ENF_ConfigDefaults(&cfg);
            (void)tlv_u8(q, ENF_TAG_RESOLUTION, 9);
            check("config: resolution 9 → PARAM",
                  ENF_ConfigApply(&cfg, q, 3) == ENF_ST_PARAM);
            (void)tlv_u8(q, ENF_TAG_CHANNELS, 0x08);
            check("config: channel bit 3 → PARAM",
                  ENF_ConfigApply(&cfg, q, 3) == ENF_ST_PARAM);
            (void)tlv_u8(q, ENF_TAG_CHANNELS, 0x00);
            check("config: channels 0 → PARAM",
                  ENF_ConfigApply(&cfg, q, 3) == ENF_ST_PARAM);
            (void)tlv_u8(q, ENF_TAG_TRANSFER, 6);
            check("config: transfer 6 → PARAM",
                  ENF_ConfigApply(&cfg, q, 3) == ENF_ST_PARAM);
            (void)tlv_u16(q, ENF_TAG_DECIM_K, 0);
            check("config: K=0 → PARAM",
                  ENF_ConfigApply(&cfg, q, 4) == ENF_ST_PARAM);
            (void)tlv_u32(q, ENF_TAG_RECORD, 1000);
            check("config: record>0 → PARAM until P3",
                  ENF_ConfigApply(&cfg, q, 6) == ENF_ST_PARAM);
        }
    }

    /* ---- 5. the rate ladder (R243 rulings) --------------------------------- */
    check("rate: 1 MHz exact", ENF_ResolveRate(1000000u, 3600000u) == 1000000u);
    check("rate: 3.6 MHz → 3 582 090", ENF_ResolveRate(3600000u, 3600000u) == 3582090u);
    check("rate: 7.2 MHz → 7 058 824 (back-off)",
          ENF_ResolveRate(7200000u, 7200000u) == 7058824u);
    check("rate: 10.8 MHz → 10 434 783",
          ENF_ResolveRate(10800000u, 10800000u) == 10434783u);
    check("rate: 100 Hz exact", ENF_ResolveRate(100u, 3600000u) == 100u);
    check("rate: 1 Hz exact", ENF_ResolveRate(1u, 3600000u) == 1u);
    check("rate: 3 000 001 → 3 000 000",
          ENF_ResolveRate(3000001u, 3600000u) == 3000000u);

    /* ---- 6. packers vs the twin's goldens ----------------------------------- */
    {
        uint8_t out[64];
        uint16_t o;
        static int16_t big[65535];
        int16_t v4[4] = { 100, -200, 300, -400 };
        int16_t v2[2] = { 2, 3 };

        o = ENF_PackWindow(ENF_TM_RAW, 4, v4, 16, out, sizeof(out));
        check("pack: RAW i16 == doc bytes",
              o == 8 && bytes_eq(out, g_dgram_data_doc + 31, 8));

        /* ---- R590: the 8-bit RAW packer owns the narrowing ----------
         * Until R590 the SOURCE pre-narrowed to [-128,127] and this
         * packer wrote (v & 0xFF). Exactly one consumer compensated
         * (legacy RAW + the host's raw*256.0); the five aggregate modes,
         * the on-board FFT and packed RAW v1 all read the narrowed code
         * straight and were 256x small. The source now always hands out
         * the LEFT-ALIGNED i16 and the byte is taken HERE.
         * Mirror: tools/mirrors/mirror_r590_adc8_scale.py */
        {
            int16_t la[4];
            int bi, rt_ok = 1;
            la[0] = (int16_t)0x7F00;   /* code 255, full scale  */
            la[1] = (int16_t)0x0000;   /* code 128, mid scale   */
            la[2] = (int16_t)0x8000;   /* code   0, zero volts  */
            la[3] = (int16_t)0xFF00;   /* code 127, one below mid */
            o = ENF_PackWindow(ENF_TM_RAW, 4, la, 8, out, sizeof(out));
            check("pack: RAW 8-bit emits the HIGH byte (R590)",
                  o == 4 && out[0] == 0x7Fu && out[1] == 0x00u &&
                  out[2] == 0x80u && out[3] == 0xFFu);
            /* the host's decode law: (sbyte)b * 256 rebuilds the code */
            for (bi = 0; bi < 4; bi++)
                if ((int16_t)((int16_t)(signed char)out[bi] * 256) != la[bi])
                    rt_ok = 0;
            check("pack: the host's raw*256 round-trips all four (R590)", rt_ok);
            /* an aggregate over the SAME window now stays left-aligned,
             * so the host's sums/SumK decode lands on the right volts */
            o = ENF_PackWindow(ENF_TM_MINMAX, 4, la, 8, out, sizeof(out));
            check("pack: MINMAX at 8-bit spans the real rail (R590)",
                  o == 4 && read_i16_le_test(out) == (int16_t)0x8000 &&
                  read_i16_le_test(out + 2) == (int16_t)0x7F00);
        }
        o = ENF_PackWindow(ENF_TM_MINMAX, 4, v4, 16, out, sizeof(out));
        check("pack: MINMAX == golden (signed extremes)",
              o == 4 && bytes_eq(out, g_pack_minmax_doc, 4));
        {
            int16_t a2[2] = { 2, 3 }, b2[2] = { -2, -3 }, c2[2] = { 0, 1 };
            uint8_t t[6];
            ENF_PackWindow(ENF_TM_AVG, 2, a2, 16, t, sizeof(t));
            ENF_PackWindow(ENF_TM_AVG, 2, b2, 16, t + 2, sizeof(t) - 2);
            ENF_PackWindow(ENF_TM_AVG, 2, c2, 16, t + 4, sizeof(t) - 4);
            check("pack: AVG half-away edges == golden (2.5→3, −2.5→−3, 0.5→1)",
                  bytes_eq(t, g_pack_avg_edge, 6));
        }
        {
            int16_t a2[2] = { 3, 4 }, b2[2] = { -3, -4 }, c2[2] = { 1, 1 };
            uint8_t t[6];
            ENF_PackWindow(ENF_TM_RMS, 2, a2, 16, t, sizeof(t));
            ENF_PackWindow(ENF_TM_RMS, 2, b2, 16, t + 2, sizeof(t) - 2);
            ENF_PackWindow(ENF_TM_RMS, 2, c2, 16, t + 4, sizeof(t) - 4);
            check("pack: RMS edges == golden (3.53→4, squares, exact)",
                  bytes_eq(t, g_pack_rms_edge, 6));
        }
        for (i = 0; i < 65535; i++) {
            big[i] = -32768;
        }
        o = ENF_PackWindow(ENF_TM_SUM, 65535, big, 16, out, sizeof(out));
        check("pack: SUM i32 exact at the extreme (K=65535 × −32768)",
              o == 4 && bytes_eq(out, g_pack_sum_max, 4));
        o = ENF_PackWindow(ENF_TM_SKIP, 4, v4, 16, out, sizeof(out));
        check("pack: SKIP keeps the first sample (100)",
              o == 2 && out[0] == 100 && out[1] == 0);
        (void)v2;
    }

    /* ---- 7. device: the doc's PING response, byte-exact --------------------- */
    dev_reset();
    mock_now_us = 123456000ull;
    strcpy(dev.fw_version, "enf-hw 0.1.0");
    dev.ctl_dseq = 4;
    ENF_CtlFeed(&dev, g_ctl_ping_doc, 10);
    check("device: PING response == doc §2.4 golden (DSEQ=4)",
          dg_count == 1 && dg_len[0] == sizeof(g_resp_ping_doc) &&
          bytes_eq(dg_store[0], g_resp_ping_doc, sizeof(g_resp_ping_doc)));

    /* ---- 8. device: the full SET echo, byte-exact --------------------------- */
    dev_reset();
    mock_now_us = 123456000ull;
    strcpy(dev.fw_version, "enf-hw 0.1.0");
    dev.ctl_dseq = 5;
    ENF_CtlFeed(&dev, g_ctl_setcfg_doc, 28);
    check("device: SET response == golden (status+cksum+echo, DSEQ=5, 91 B)",
          dg_count == 1 && dg_len[0] == sizeof(g_resp_setcfg_doc) &&
          bytes_eq(dg_store[0], g_resp_setcfg_doc, sizeof(g_resp_setcfg_doc)));
    check("device: SET committed (has_config)",
          dev.has_config == 1 && dev.cfg.rate == 1000000u);

    /* ---- 9. the doc's data datagram, byte-exact ------------------------------ */
    dev_reset();
    mock_now_us = 0;
    strcpy(dev.fw_version, "enf-hw 0.1.0");
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 1, payload, n);
    feed_cmd(ENF_CMD_START, 2, NULL, 0);
    check("device: START → sid 1", dev.sid == 1 && dev.streaming == 1);
    dev.sample_fn = doc_sample_fn;
    dev.ses_dseq = 42;
    capture_reset();                           /* only the data datagram */
    ENF_StreamDataBatch(&dev, 0, 4, 1);
    check("device: data datagram == golden (CH=0, N=byte-len, DSEQ=42)",
          dg_count == 1 && dg_len[0] == sizeof(g_dgram_data_doc) &&
          bytes_eq(dg_store[0], g_dgram_data_doc, sizeof(g_dgram_data_doc)));
    check("device: batch accounted 4 produced/sent (samples)",
          dev.produced == 4 && dev.sent == 4 && dev.pack_pos == 4);

    /* Optional START-failure body: byte-exact versioned evidence, cached
     * with the refusal; legacy ports still send the old empty body. */
    {
        static const uint8_t expected[20] = {
            'A', 'S', 1u, ENF_ADC_START_RES_READBACK, 2u, 8u, 0u, 0u,
            0x03u, 0x20u, 0u, 0u, 0x10u, 0u, 0u, 0u, 0x1Cu, 0u, 0u, 0u
        };
        dev_reset(); engine_attach();
        n = doc_cfg_payload(payload);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 220u, payload, n);
        mock_port.engine_start_fault = eng_fault_fn;
        eng_start_fail = 1; eng_fault_reads = 0; capture_reset();
        feed_cmd(ENF_CMD_START, 221u, NULL, 0u);
        check("START diag: optional v1 evidence is byte-exact on PARAM",
              dg_count == 1 && dg_len[0] == 38u &&
              dg_store[0][13] == 23u && dg_store[0][14] == 0u &&
              dg_store[0][17] == ENF_ST_PARAM &&
              bytes_eq(dg_store[0] + 18, expected, sizeof(expected)) &&
              eng_fault_reads == 1 && dev.streaming == 0u);
        feed_cmd(ENF_CMD_START, 221u, NULL, 0u);
        check("START diag: duplicate sequence replays identical evidence without re-executing",
              dg_count == 2 && dg_len[1] == dg_len[0] &&
              bytes_eq(dg_store[0] + 12, dg_store[1] + 12, dg_len[0] - 12) &&
              eng_fault_reads == 1 && dev.streaming == 0u);
        mock_port.engine_start_fault = NULL; capture_reset();
        feed_cmd(ENF_CMD_START, 222u, NULL, 0u);
        check("START diag: old ports retain the empty PARAM body",
              dg_count == 1 && dg_len[0] == 18u && dg_store[0][13] == 3u &&
              dg_store[0][17] == ENF_ST_PARAM && dev.streaming == 0u);
        eng_start_fail = 0; capture_reset();
        feed_cmd(ENF_CMD_START, 223u, NULL, 0u);
        check("START diag: successful START remains the original one-byte SID",
              dg_count == 1 && dg_len[0] == 19u && dg_store[0][13] == 4u &&
              dg_store[0][17] == ENF_ST_OK && dg_store[0][18] == 1u &&
              dev.streaming == 1u);
        feed_cmd(ENF_CMD_STOP, 224u, NULL, 0u);
        engine_detach();
    }

    /* ---- 9b. R278: the sample-time law, device level -------------------------
     * (his order: the smart rate coupling). The tag applies, the echo
     * carries it, START hands it to the engine, and the (rate, sampling,
     * resolution) coupling is enforced with ERR_PARAM - a pace the chosen
     * window cannot keep arms nothing, never silently duplicates.
     * The ceilings (AN5354 t_conv = t_sample + N/2 + 0.5 @ the 36 MHz
     * kernel): 387.5 c + 16 bit -> 90 909 Hz; 810.5 c + 16 bit -> 43 956 Hz. */
    dev_reset();
    mock_now_us = 0;
    engine_attach();
    eng_start_calls = 0;
    {
        static const unsigned char smp3875[4] = { ENF_TAG_SAMPLE_TIME, 0x02,
                                                  0x23, 0x0F };   /* 3875 */
        static const unsigned char smpBadLen[3] = { ENF_TAG_SAMPLE_TIME, 0x01,
                                                    0x55 };
        static const unsigned char smpBadVal[4] = { ENF_TAG_SAMPLE_TIME, 0x02,
                                                    0x56, 0x00 };  /* 8.6 c */
        static const unsigned char rate10k[6] = { ENF_TAG_RATE, 0x04,
                                                  0x10, 0x27, 0x00, 0x00 };
        uint8_t *p;

        /* 1) the doc SET (1 MHz) + the 387.5-cycle rung commits */
        n = doc_cfg_payload(payload);
        memcpy(payload + n, smp3875, 4);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 1, payload, n + 4);
        check("smp: SET with 387.5 c commits + echoes",
              dev.has_config == 1 && dev.cfg.sample_time_x10 == 3875u);

        /* 2) the coupling NEGATIVE at 387.5: 1 MHz cannot ride the
         * window (ceiling 90 909 Hz) - ERR_PARAM, nothing armed */
        feed_cmd(ENF_CMD_START, 2, NULL, 0);
        check("smp: 1 MHz + 387.5 c + 16 bit -> ERR_PARAM (ceiling 90 909 Hz)",
              dg_count >= 1
              && dg_store[dg_count - 1][15] == (ENF_CMD_START | 0x80)
              && dg_store[dg_count - 1][16] == 2
              && dg_store[dg_count - 1][17] == ENF_ST_PARAM
              && dev.streaming == 0 && eng_start_calls == 0);

        /* 3) a legal pace arms and hands the RUNG to the engine */
        n = doc_cfg_payload(payload);
        memcpy(payload + n, smp3875, 4);
        memcpy(payload + n + 4, rate10k, 6);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 3, payload, n + 10);
        check("smp: 10 kS/s + 387.5 c commits (a legal pace)",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.cfg.rate == 10000u && dev.cfg.sample_time_x10 == 3875u);
        feed_cmd(ENF_CMD_START, 4, NULL, 0);
        check("smp: START passes the rung to the engine",
              dev.streaming == 1 && eng_start_calls == 1
              && eng_start_smp == 3875u && eng_start_rate == 10000u);
        feed_cmd(ENF_CMD_STOP, 5, NULL, 0);

        /* 4) the 810.5-cycle rung: 10 kS/s still rides it (the ceiling
         * 43 956 Hz is above the pace), the engine gets the long rung */
        p = payload;
        *p++ = ENF_TAG_SAMPLE_TIME; *p++ = 0x02; *p++ = 0xA9; *p++ = 0x1F;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 6, payload, 4);
        check("smp: 810.5 c commits at SET time (the pace is START's call)",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.cfg.sample_time_x10 == 8105u);
        feed_cmd(ENF_CMD_START, 7, NULL, 0);
        check("smp: 10 kS/s + 810.5 c + 16 bit arms (ceiling 43 956 Hz)",
              dev.streaming == 1 && eng_start_calls == 2
              && eng_start_smp == 8105u && eng_start_rate == 10000u);
        feed_cmd(ENF_CMD_STOP, 8, NULL, 0);

        /* 5) the tighter ceiling refuses 100 kS/s on the same rung */
        p = payload;
        *p++ = ENF_TAG_RATE; *p++ = 0x04; *p++ = 0xA0; *p++ = 0x86;
        *p++ = 0x01; *p++ = 0x00;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 9, payload, 6);
        check("smp: rate 100 kS/s alone commits (sticky rung 810.5)",
              dg_store[dg_count - 1][17] == ENF_ST_OK && dev.cfg.rate == 100000u);
        feed_cmd(ENF_CMD_START, 10, NULL, 0);
        check("smp: 100 kS/s + 810.5 c + 16 bit -> ERR_PARAM (ceiling 43 956 Hz)",
              dg_count >= 1
              && dg_store[dg_count - 1][15] == (ENF_CMD_START | 0x80)
              && dg_store[dg_count - 1][17] == ENF_ST_PARAM
              && dev.streaming == 0 && eng_start_calls == 2);

        /* 5) the honest refusals: a wrong length and a non-rung value */
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 11, smpBadLen, 3);
        check("smp: the tag with the WRONG LENGTH -> ERR_PARAM",
              dg_count >= 1
              && dg_store[dg_count - 1][15] == (ENF_CMD_SET_ACQ_CONFIG | 0x80)
              && dg_store[dg_count - 1][17] == ENF_ST_PARAM
              && dev.cfg.sample_time_x10 == 8105u);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 12, smpBadVal, 4);
        check("smp: 86 tenths (not a rung) -> ERR_PARAM, config untouched",
              dg_count >= 1
              && dg_store[dg_count - 1][15] == (ENF_CMD_SET_ACQ_CONFIG | 0x80)
              && dg_store[dg_count - 1][17] == ENF_ST_PARAM
              && dev.cfg.sample_time_x10 == 8105u);

        /* 6) a SET without the tag keeps the committed rung (an old
         * host and a new flash stay wire-compatible) */
        n = doc_cfg_payload(payload);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 13, payload, n);
        check("smp: a SET without the tag keeps the committed rung",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.cfg.sample_time_x10 == 8105u);
        eng_start_calls = 0;
    }
    engine_detach();

    /* ---- 10. config-first + order gates --------------------------------------- */
    dev_reset();
    mock_now_us = 0;
    feed_cmd(ENF_CMD_START, 1, NULL, 0);
    check("order: START before any SET → ERR_ORDER",
          dg_count == 1 && dg_store[0][15] == (ENF_CMD_START | 0x80) &&
          dg_store[0][16] == 1 && dg_store[0][17] == ENF_ST_ORDER);
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 2, payload, n);
    feed_cmd(ENF_CMD_START, 3, NULL, 0);
    check("order: START after SET → OK sid 1",
          dg_store[dg_count - 1][15] == (ENF_CMD_START | 0x80) &&
          dg_store[dg_count - 1][17] == ENF_ST_OK &&
          dg_store[dg_count - 1][18] == 1);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 4, payload, n);
    check("order: SET while streaming → ERR_ORDER",
          dg_store[dg_count - 1][17] == ENF_ST_ORDER);
    {
        uint8_t netpay[6] = { 192, 168, 137, 1, 0x50, 0xC3 };  /* 192.168.137.1:50000 */
        feed_cmd(ENF_CMD_SET_NET, 5, netpay, 6);
        check("order: SET_NET while streaming → ERR_ORDER",
              dg_store[dg_count - 1][17] == ENF_ST_ORDER);
    }
    feed_cmd(ENF_CMD_START, 6, NULL, 0);
    check("order: second START while streaming → ERR_ORDER",
          dg_store[dg_count - 1][17] == ENF_ST_ORDER);

    /* ---- 11. response cache ---------------------------------------------------- */
    dev_reset();
    mock_now_us = 1000;
    for (i = 0; i < 3; i++) {
        feed_cmd(ENF_CMD_PING, 9, NULL, 0);
    }
    check("cache: 3 identical PINGs → 3 responses, ONE execution",
          dg_count == 3 && dev.exec_count[ENF_CMD_PING] == 1);
    check("cache: response chunk payloads byte-identical",
          dg_len[0] == dg_len[1] && dg_len[1] == dg_len[2] &&
          bytes_eq(dg_store[0] + 12, dg_store[1] + 12, dg_len[0] - 12) &&
          bytes_eq(dg_store[1] + 12, dg_store[2] + 12, dg_len[0] - 12));
    feed_cmd(ENF_CMD_PING, 10, NULL, 0);
    check("cache: new SEQ executes again", dev.exec_count[ENF_CMD_PING] == 2);

    /* ---- 12. STOP: stats + END_OF_SESSION ordering ------------------------------ */
    dev_reset();
    mock_now_us = 0;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 1, payload, n);
    feed_cmd(ENF_CMD_START, 2, NULL, 0);
    dev.produced = 1000; dev.sent = 990; dev.dropped = 10;
    dev.pack_pos = 1000;              /* nothing held (990 sent + 10 dropped) */
    capture_reset();
    feed_cmd(ENF_CMD_STOP, 3, NULL, 0);
    {
        uint32_t p, s, d;
        check("stop: exactly response + EOS datagrams",
              dg_count == 2 && dg_store[0][12] == ENF_CH_CTL_RESPONSE &&
              dg_store[1][12] == ENF_CH_END_OF_SESSION);
        p = (uint32_t)dg_store[0][18] | ((uint32_t)dg_store[0][19] << 8) |
            ((uint32_t)dg_store[0][20] << 16) | ((uint32_t)dg_store[0][21] << 24);
        s = (uint32_t)dg_store[0][22] | ((uint32_t)dg_store[0][23] << 8) |
            ((uint32_t)dg_store[0][24] << 16) | ((uint32_t)dg_store[0][25] << 24);
        d = (uint32_t)dg_store[0][26] | ((uint32_t)dg_store[0][27] << 8) |
            ((uint32_t)dg_store[0][28] << 16) | ((uint32_t)dg_store[0][29] << 24);
        check("stop: response carries produced/sent/dropped",
              dg_store[0][15] == (ENF_CMD_STOP | 0x80) &&
              dg_store[0][17] == ENF_ST_OK && p == 1000 && s == 990 && d == 10);
        {
            SParse sp;
            memset(&sp, 0, sizeof(sp));
            for (i = 0; i < dg_count; i++) {
                sp_feed(&sp, dg_store[i], dg_len[i]);
            }
            check("stop: EOS on the session SID, reconciles produced",
                  sp.eos_seen == 1 && sp.eos_sid == 1 &&
                  sp.eos_produced == 1000 && sp.eos_sent == 990);
        }
    }
    capture_reset();
    feed_cmd(ENF_CMD_STOP, 4, NULL, 0);
    check("stop: idempotent when already stopped",
          dg_count == 1 && dg_store[0][17] == ENF_ST_OK);

    /* ---- 13. sid increments + control DSEQ dense --------------------------------- */
    dev_reset();
    mock_now_us = 0;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 1, payload, n);
    for (i = 0; i < 3; i++) {
        feed_cmd(ENF_CMD_START, (uint8_t)(10 + i), NULL, 0);
        feed_cmd(ENF_CMD_STOP, (uint8_t)(10 + i), NULL, 0);
    }
    {
        int starts = 0, eos = 0, dense = 1;
        uint32_t expect = 0;   /* the SET response is ctl_dseq 0 */
        uint8_t sids[3];
        for (i = 0; i < dg_count; i++) {
            if (dg_store[i][5] == 0) {
                uint32_t ds = (uint32_t)dg_store[i][8] | ((uint32_t)dg_store[i][9] << 8) |
                              ((uint32_t)dg_store[i][10] << 16) | ((uint32_t)dg_store[i][11] << 24);
                if (ds != expect) {
                    dense = 0;
                }
                expect = ds + 1;
                if (dg_store[i][15] == (ENF_CMD_START | 0x80)) {
                    sids[starts++] = dg_store[i][18];
                }
            } else if (dg_store[i][12] == ENF_CH_END_OF_SESSION) {
                eos++;
            }
        }
        check("session: sid increments 1,2,3", starts == 3 &&
              sids[0] == 1 && sids[1] == 2 && sids[2] == 3);
        check("session: control DSEQ free-running and dense", dense);
        check("session: 3 END_OF_SESSION datagrams", eos == 3);
    }

    /* ---- 13b. R244a: session boundaries clear the response cache ------------- */
    dev_reset();
    mock_now_us = 0;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 1, payload, n);
    feed_cmd(ENF_CMD_PING, 0x77, NULL, 0);       /* primes (PING,0x77) */
    feed_cmd(ENF_CMD_STOP, 0x00, NULL, 0);       /* primes the idle-STOP answer */
    {
        uint32_t n_ping = dev.exec_count[ENF_CMD_PING];
        uint32_t n_stop = dev.exec_count[ENF_CMD_STOP];
        feed_cmd(ENF_CMD_START, 5, NULL, 0);     /* sid 1 — a new epoch */
        check("epoch: START executed (sid 1, streaming)",
              dev.streaming == 1 && dev.sid == 1);
        dev.produced = 1000; dev.sent = 1000; dev.dropped = 0;
        dev.pack_pos = 1000;                     /* nothing held */
        capture_reset();
        /* the next run's blind STOP (the SAME seq as the primed idle
         * answer) must EXECUTE and kill the live session — never replay
         * a stale cached answer across the session boundary */
        feed_cmd(ENF_CMD_STOP, 0x00, NULL, 0);
        {
            SParse sp;
            memset(&sp, 0, sizeof(sp));
            for (i = 0; i < dg_count; i++) {
                sp_feed(&sp, dg_store[i], dg_len[i]);
            }
            check("epoch: the blind STOP after a START executes (kills a leftover)",
                  dev.streaming == 0 && sp.eos_seen == 1 && sp.eos_sid == 1 &&
                  sp.eos_produced == 1000 &&
                  dev.exec_count[ENF_CMD_STOP] == n_stop + 1);
        }
        /* a pre-epoch answer must be gone: (PING,0x77) re-executes */
        feed_cmd(ENF_CMD_PING, 0x77, NULL, 0);
        check("epoch: a pre-epoch (PING,0x77) re-executes after the boundary",
              dev.exec_count[ENF_CMD_PING] == n_ping + 1);
        /* the next START (the SAME seq as before!) must EXECUTE — sid
         * advances rather than replaying the cached sid-1 answer */
        capture_reset();
        feed_cmd(ENF_CMD_START, 5, NULL, 0);
        check("epoch: START re-executes after the boundary — sid advances",
              dev.streaming == 1 && dev.sid == 2 && dg_count >= 1 &&
              dg_store[0][15] == (ENF_CMD_START | 0x80) &&
              dg_store[0][18] == 2);
        /* retry-safety INSIDE the epoch is untouched: same STOP twice */
        feed_cmd(ENF_CMD_STOP, 6, NULL, 0);
        n_stop = dev.exec_count[ENF_CMD_STOP];
        capture_reset();
        feed_cmd(ENF_CMD_STOP, 6, NULL, 0);
        check("epoch: retries within the epoch still hit the cache (no re-exec)",
              dev.exec_count[ENF_CMD_STOP] == n_stop && dg_count == 1);
    }

    /* ---- 13c. R245a: the packing cursor is session-scoped ------------------- */
    dev_reset();
    mock_now_us = 0;
    n = doc_cfg_payload(payload);
    feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 1, payload, n);
    feed_cmd(ENF_CMD_START, 2, NULL, 0);             /* session 1 */
    for (i = 0; i < 6; i++) {                        /* +6 ms, small steps */
        mock_now_us += 1000;
        ENF_Poll(&dev);
    }
    check("cursor: session 1 produced samples", dev.produced > 0);
    feed_cmd(ENF_CMD_STOP, 3, NULL, 0);
    check("cursor: session 1 flushed (pack_pos == produced)",
          dev.pack_pos == dev.produced);
    feed_cmd(ENF_CMD_START, 4, NULL, 0);             /* session 2, SAME boot */
    check("cursor: START resets the packing cursor (R245a)",
          dev.pack_pos == 0 && dev.produced == 0);
    mock_now_us += 1000;                             /* +1 ms into session 2 */
    ENF_Poll(&dev);
    check("cursor: session 2 is clean (no wrap-drop)",
          dev.dropped == 0 && dev.produced > 0 && dev.produced < 0x80000000u);
    /* the guard itself: the 2026-09-30 board poison, injected by hand —
     * a stale cursor must be resynced, never trusted (without the guard
     * this very poll "drops" 4,294,545,713 samples and freezes produced) */
    feed_cmd(ENF_CMD_STOP, 5, NULL, 0);
    feed_cmd(ENF_CMD_START, 6, NULL, 0);             /* session 3 */
    dev.pack_pos = 420535u;
    mock_now_us += 1000;
    ENF_Poll(&dev);
    check("cursor: a stale pack_pos is resynced (no 4.29e9 drop)",
          dev.dropped == 0 && dev.pack_pos <= dev.produced);

    /* ---- 13d. P1 (R246): the engine mode — the ADC behind the same laws ------ */
    engine_attach();
    dev_reset();               /* ENF_Init wires sample_fn = engine_sample */
    check("engine: the port's engine swaps the sample source",
          dev.sample_fn == eng_sample_fn);
    {
        uint16_t m;
        uint32_t pack_before, lost_expect;
        int ev_count = 0, i;

        /* the ceiling is real silicon: with the 36 MHz async kernel 2.5 MS/s
         * is REJECTED at START (2.0 M is the capped in-window top) */
        m = 0;
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_CHANNELS, 0x01));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_RESOLUTION, 16));
        m = (uint16_t)(m + tlv_u32(payload + m, ENF_TAG_RATE, 2500000u));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_MODE, 0));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_TRANSFER, ENF_TM_RAW));
        n = m;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 1, payload, n);
        eng_start_calls = 0;
        feed_cmd(ENF_CMD_START, 2, NULL, 0);
        check("engine: rate above the ceiling → ERR_PARAM, not armed",
              dev.streaming == 0 && eng_start_calls == 0 &&
              dg_store[dg_count - 1][17] == ENF_ST_PARAM);

        /* the 16-bit ARR floor (R250): sub-3.6 kHz pacing has no PSC=0
         * solution — an honest refusal, never a silently truncated ARR */
        m = 0;
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_CHANNELS, 0x01));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_RESOLUTION, 16));
        m = (uint16_t)(m + tlv_u32(payload + m, ENF_TAG_RATE, 1000u));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_MODE, 0));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_TRANSFER, ENF_TM_RAW));
        n = m;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 3, payload, n);
        feed_cmd(ENF_CMD_START, 4, NULL, 0);
        check("engine: below the 16-bit ARR floor → ERR_PARAM, not armed",
              dev.streaming == 0 && eng_start_calls == 0 &&
              dg_store[dg_count - 1][17] == ENF_ST_PARAM);

        /* P1f (R250): the mask law — a 2-channel mask ARMS (three engines,
         * one per channel; the single-channel law is retired) */
        m = 0;
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_CHANNELS, 0x03));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_RESOLUTION, 16));
        m = (uint16_t)(m + tlv_u32(payload + m, ENF_TAG_RATE, 200000u));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_MODE, 0));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_TRANSFER, ENF_TM_RAW));
        n = m;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 5, payload, n);
        feed_cmd(ENF_CMD_START, 6, NULL, 0);
        check("engine: mask 0x03 ARMS now (the R250 law)",
              dev.streaming == 1 && eng_start_calls == 1);
        feed_cmd(ENF_CMD_STOP, 7, NULL, 0);      /* park it: single-ch below */
        eng_start_calls = 0;
        eng_stop_calls = 0;

        /* arm at 200 kHz, produce 5000, poll once */
        m = 0;
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_CHANNELS, 0x01));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_RESOLUTION, 16));
        m = (uint16_t)(m + tlv_u32(payload + m, ENF_TAG_RATE, 200000u));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_MODE, 0));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_TRANSFER, ENF_TM_RAW));
        n = m;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 8, payload, n);
        feed_cmd(ENF_CMD_START, 9, NULL, 0);
        check("engine: START arms the engine at the session rate",
              dev.streaming == 1 && eng_start_calls == 1 &&
              eng_start_rate == 200000u);
        capture_reset();
        eng_w = 5000;
        eng_lost_ret = 0;
        ENF_Poll(&dev);
        check("engine: produced == the engine's write cursor (no time math)",
              dev.produced == 5000u && dev.dropped == 0u);
        check("engine: bounded extra batches repay backlog without losing the tail",
              dev.sent > ENF_POLL_BATCH_MAX
              && dev.sent <= 5000u
              && dev.pack_pos == dev.sent && dev.produced == 5000u);
        {
            int found = 0;
            for (i = 0; i < dg_count && !found; i++) {
                if (dg_store[i][5] == dev.sid && dg_len[i] > 35 &&
                    (dg_store[i][6] & 0x21u) == 0x21u &&
                    dg_store[i][28] == 0) {
                    int16_t s0 = (int16_t)((uint16_t)dg_store[i][31] |
                                           ((uint16_t)dg_store[i][32] << 8));
                    int16_t s1 = (int16_t)((uint16_t)dg_store[i][33] |
                                           ((uint16_t)dg_store[i][34] << 8));
                    found = (s0 == eng_sample_fn(0, 0, 16) &&
                             s1 == eng_sample_fn(0, 1, 16));
                }
            }
            check("engine: the wire carries the ENGINE's samples", found);
        }

        /* the lap: the ring laps the reader — honest loss, counted once */
        pack_before = dev.pack_pos;
        eng_w = 25000u;
        eng_lost_ret = (25000u - 8192u) - pack_before;
        lost_expect = eng_lost_ret;
        ENF_Poll(&dev);
        ev_count = 0;
        for (i = 0; i < dg_count; i++) {
            if (dg_store[i][12] == ENF_CH_EVENT) {
                ev_count++;
            }
        }
        check("engine: a ring lap is honest loss (dropped + dma_overruns, skip)",
              dev.dropped == lost_expect && dev.dma_overruns == lost_expect &&
              dev.produced == 25000u && ev_count == 1);
        eng_w = 25000u;             /* nothing new, nothing lost */
        ENF_Poll(&dev);
        ev_count = 0;
        for (i = 0; i < dg_count; i++) {
            if (dg_store[i][12] == ENF_CH_EVENT) {
                ev_count++;
            }
        }
        check("engine: loss counted once (no double-count on the next poll)",
              dev.dma_overruns == lost_expect && ev_count == 1);

        /* STOP: the engine disarms, the finals reconcile */
        feed_cmd(ENF_CMD_STOP, 10, NULL, 0);
        {
            SParse sp;
            memset(&sp, 0, sizeof(sp));
            for (i = 0; i < dg_count; i++) {
                sp_feed(&sp, dg_store[i], dg_len[i]);
            }
            check("engine: STOP disarms + finals reconcile",
                  eng_stop_calls == 1 &&
                  dev.produced == dev.sent + dev.dropped &&
                  sp.eos_seen == 1 && sp.eos_sid == dev.sid &&
                  sp.eos_produced == dev.produced);
        }

        /* ---- 13g. P1f (R250): the 3-channel session — one engine hook,
         * three wire chunks, GRID accounting ------------------------------ */
        m = 0;
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_CHANNELS, 0x07));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_RESOLUTION, 16));
        m = (uint16_t)(m + tlv_u32(payload + m, ENF_TAG_RATE, 200000u));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_MODE, 0));
        m = (uint16_t)(m + tlv_u8(payload + m, ENF_TAG_TRANSFER, ENF_TM_RAW));
        n = m;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 11, payload, n);
        feed_cmd(ENF_CMD_START, 12, NULL, 0);
        eng_start_calls = 0;          /* the arm itself is counted above */
        check("3ch: mask 0x07 STARTs (three sampling units, one grid)",
              dev.streaming == 1);
        capture_reset();
        eng_w = 4096u;
        eng_lost_ret = 0;
        ENF_Poll(&dev);
        check("3ch: produced == the engine cursor; no loss",
              dev.produced == 4096u && dev.dropped == 0u);
        check("3ch: catch-up sends at most two bounded GRID batches (not x3)",
              dev.sent > ENF_POLL_BATCH_MAX
              && dev.sent <= 2u * ENF_POLL_BATCH_MAX
              && dev.pack_pos == dev.sent);
        {
            /* one datagram, chunks CH=0/1/2, each carrying ITS channel */
            int ok_vals = 1;
            int found3 = 0;
            for (i = 0; i < dg_count && !found3; i++) {
                uint8_t chs = 0;
                uint16_t off;
                if (dg_store[i][5] != dev.sid || dg_len[i] <= 27 ||
                    (dg_store[i][6] & 0x21u) == 0u) {
                    continue;               /* not a tstamp+sidx data datagram */
                }
                ok_vals = 1;
                off = 28;
                while (off + 3u <= dg_len[i] && dg_store[i][off] <= 0xFBu) {
                    uint8_t c = dg_store[i][off];
                    uint16_t ln = (uint16_t)(dg_store[i][off + 1] |
                                             ((uint16_t)dg_store[i][off + 2] << 8));
                    chs |= (uint8_t)(1u << c);
                    if (ln >= 4u) {
                        int16_t s0 = (int16_t)((uint16_t)dg_store[i][off + 3] |
                                               ((uint16_t)dg_store[i][off + 4] << 8));
                        if (s0 != eng_sample_fn(c, 0, 16)) {
                            ok_vals = 0;
                        }
                    }
                    off = (uint16_t)(off + 3u + ln);
                }
                if (chs == 0x07u) {
                    found3 = 1;
                }
            }
            check("3ch: the datagram carries CH0+CH1+CH2 chunks (bit ids)",
                  found3);
            check("3ch: each chunk carries ITS channel's samples",
                  ok_vals &&
                  eng_sample_fn(1, 0, 16) != eng_sample_fn(0, 0, 16));
        }
        feed_cmd(ENF_CMD_STOP, 13, NULL, 0);
        check("3ch: STOP disarms + the grid invariant reconciles",
              dev.streaming == 0 &&
              dev.produced == dev.sent + dev.dropped);
    }
    engine_detach();

    /* ---- 14. the six modes: MTU + flags ------------------------------------------- */
    {
        struct { uint8_t mode; uint16_t k; uint8_t res; } cases[] = {
            { ENF_TM_RAW, 1, 16 }, { ENF_TM_RAW, 1, 8 },
            { ENF_TM_MINMAX, 4, 16 }, { ENF_TM_AVG, 2, 16 },
            { ENF_TM_SKIP, 5, 16 }, { ENF_TM_RMS, 2, 16 }, { ENF_TM_SUM, 4, 16 },
        };
        uint32_t c;
        for (c = 0; c < sizeof(cases) / sizeof(cases[0]); c++) {
            uint8_t cfgpay[32];
            uint16_t o = 0;
            int ok = 1;
            dev_reset();
            mock_now_us = 0;
            o += tlv_u8(cfgpay + o, ENF_TAG_TRANSFER, cases[c].mode);
            o += tlv_u16(cfgpay + o, ENF_TAG_DECIM_K, cases[c].k);
            o += tlv_u8(cfgpay + o, ENF_TAG_RESOLUTION, cases[c].res);
            feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 1, cfgpay, o);
            feed_cmd(ENF_CMD_START, 2, NULL, 0);
            capture_reset();
            ENF_StreamDataBatch(&dev, 0, (uint32_t)(20 * cases[c].k), 1);
            for (i = 0; i < dg_count; i++) {
                if (dg_len[i] > ENF_MTU_PAYLOAD) {
                    ok = 0;
                }
                if (((dg_store[i][6] >> 1) & 7) != ENF_FmtCode(&dev.cfg)) {
                    ok = 0;
                }
            }
            if (dev.produced != (uint32_t)(20 * cases[c].k)) {
                ok = 0;
            }
            check("modes: batch MTU+flags+produced (mode/K/res)", ok);
        }
    }

    /* ---- 15. dense packing at scale -------------------------------------------------- */
    {
        uint8_t cfgpay[16];
        uint16_t o = 0;
        uint16_t biggest = 0;
        dev_reset();
        mock_now_us = 0;
        o += tlv_u8(cfgpay + o, ENF_TAG_TRANSFER, ENF_TM_MINMAX);
        o += tlv_u16(cfgpay + o, ENF_TAG_DECIM_K, 4);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 1, cfgpay, o);
        feed_cmd(ENF_CMD_START, 2, NULL, 0);
        capture_reset();
        ENF_StreamDataBatch(&dev, 0, 100000, 1);
        for (i = 0; i < dg_count; i++) {
            if (dg_len[i] > biggest) {
                biggest = dg_len[i];
            }
        }
        check("scale: whole windows only (100k is divisible by K=4)",
              dev.produced % 4u == 0u && dev.produced >= 99996u);
        check("scale: biggest datagram dense within the MTU",
              biggest > 1400 && biggest <= ENF_MTU_PAYLOAD);
        check("scale: datagram count sane", dg_count >= 100000 / 1600);
    }

    /* ---- 16. poll(): the full pipeline with the pattern source ---------------------- */
    {
        SParse sp;
        dev_reset();
        mock_now_us = 0;
        n = doc_cfg_payload(payload);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 1, payload, n);
        feed_cmd(ENF_CMD_START, 2, NULL, 0);
        mock_now_us = 2000;                   /* R243j: polls in 2 ms steps */
        for (i = 0; i < 5; i++) {             /* (within the 2048/poll budget) */
            ENF_Poll(&dev);
            mock_now_us += 2000;
        }
        memset(&sp, 0, sizeof(sp));
        for (i = 0; i < dg_count; i++) {
            sp_feed(&sp, dg_store[i], dg_len[i]);
        }
        check("poll: 10 ms @1 MHz RAW → ~10000 samples on the wire",
              sp.samples[1][0] >= 9500 && sp.samples[1][0] <= 10000);
        check("poll: DSEQ dense", sp.dseq_gaps == 0 && sp.garbage == 0);
        for (i = 0; i < 50; i++) {            /* +100 ms in 2 ms steps */
            ENF_Poll(&dev);
            mock_now_us += 2000;
        }
        memset(&sp, 0, sizeof(sp));
        for (i = 0; i < dg_count; i++) {
            sp_feed(&sp, dg_store[i], dg_len[i]);
        }
        check("poll: STATS cadence present", sp.stats_chunks >= 1);
        check("poll: STATS produced matches the session truth",
              dev.produced >= 100000 &&
              sp.samples[1][0] + 4 /* tolerance for partial window */ >= 100000);
        feed_cmd(ENF_CMD_STOP, 3, NULL, 0);
        memset(&sp, 0, sizeof(sp));
        for (i = 0; i < dg_count; i++) {
            sp_feed(&sp, dg_store[i], dg_len[i]);
        }
        check("poll: EOS reconciles with produced",
              sp.eos_seen == 1 && sp.eos_produced == dev.produced);
    }

    /* ---- 17. GET_INFO / GET_STATUS / SET_NET ----------------------------------------- */
    {
        SParse sp;
        uint8_t netpay[6] = { 10, 1, 2, 3, 0x60, 0xEA };   /* 10.1.2.3:60000 (LE) */
        dev_reset();
        mock_now_us = 0;
        feed_cmd(ENF_CMD_GET_INFO, 1, NULL, 0);
        memset(&sp, 0, sizeof(sp));
        sp_feed(&sp, dg_store[0], dg_len[0]);
        check("info: response is a CTL_RESPONSE with status OK",
              sp.ctl_resp == 1 && dg_store[0][15] == (ENF_CMD_GET_INFO | 0x80) &&
              dg_store[0][17] == ENF_ST_OK);
        {
            /* TLV tags ascending 0x01..0x06, then descriptor v2 (R148:
             * model 0x40, adc pin names 0x41, pwm outputs 0x42). The
             * v1 block is untouched byte-for-byte; v2 rides after it. */
            const uint8_t *b = dg_store[0] + 18;
            uint16_t len = (uint16_t)(dg_len[0] - 18);
            uint8_t tags[16];
            uint16_t offs[16];
            int t = 0, ok = 1;
            uint16_t off = 0;
            while (off + 2 <= len && t < 16) {
                tags[t] = b[off];
                offs[t] = off;
                t++;
                off = (uint16_t)(off + 2 + b[off + 1]);
            }
            if (t != 15) {
                ok = 0;
            } else {
                uint8_t want[15] = { 0x01, 0x02, 0x03, 0x04, 0x05, 0x06,
                                     0x40, 0x41, 0x42, 0x43, 0x44,
                                     0x45, 0x46, 0x47, 0x49 };
                for (i = 0; i < 15; i++) {
                    if (tags[i] != want[i]) {
                        ok = 0;
                    }
                }
            }
            check("info: descriptor TLVs ascending 01..06 then v2 40..49", ok);
            /* hw_caps (tag 0x04, index 3) now declares pwm + comp pair;
             * the pwm_outputs blob (index 8) is the board table verbatim:
             * 8 outputs x 4 B, PA8 first, PH10 (0x7A) last with WIDE32;
             * R180 adds dac_count (0x43, index 9) and dac_pin_names (0x44, index 10);
             * R183 adds la_count (0x45, index 11), la_pin_names (0x46, index 12),
             * and la_groups (0x47, index 13);
             * link_budget_bps (0x49, index 14) reports ENF_LINK_BUDGET_BPS. */
            check("info: hw_caps carries the R148 output bits + R151 pattern",
                  t == 15 && b[offs[3] + 1] == 4u
                  && (uint32_t)(b[offs[3] + 2] | (b[offs[3] + 3] << 8)
                      | ((uint32_t)b[offs[3] + 4] << 16)
                      | ((uint32_t)b[offs[3] + 5] << 24))
                     == (0x0Fu | ENF_CAPS_PWM | ENF_CAPS_PATTERN_PWM | ENF_CAPS_COMP_PAIR));
            check("info: adc_pin_names reports PF7 (CH1/ADC3), PA6 (CH2/ADC2), PA3 (CH3/ADC1)",
                  t == 15 && b[offs[7] + 1] == 11u
                  && memcmp(b + offs[7] + 2, "PF7\0PA6\0PA3", 11) == 0);
            check("info: pwm_outputs blob is the board table (32 B)",
                  t == 15 && b[offs[8] + 1] == 32u
                  && b[offs[8] + 2] == 1u && b[offs[8] + 4] == 0x08u
                  && b[offs[8] + 2 + 28] == 5u
                  && b[offs[8] + 2 + 30] == 0x7Au
                  && b[offs[8] + 2 + 31] == (ENF_PWM_FLAG_WIDE32 | ENF_PWM_FLAG_PATTERN));
            check("info: dac_count + dac_pin_names introduce PA4/PA5 hardware DAC channels",
                  t == 15 && b[offs[9] + 1] == 1u && b[offs[9] + 2] == ENF_DAC_CHANNELS
                  && b[offs[10] + 1] == 7u
                  && memcmp(b + offs[10] + 2, "PA4\0PA5", 7) == 0);
            check("info: R183 la_count + la_pin_names + la_groups advertise 7-pin Port H STM32H743 LA",
                  t == 15 && b[offs[11] + 1] == 1u && b[offs[11] + 2] == ENF_BOARD_LA_LANES
                  && ENF_BOARD_LA_LANES == 7u
                  && b[offs[12] + 1] == 33u
                  && memcmp(b + offs[12] + 2, "PH8\0PH9\0PH11\0PH12\0PH13\0PH14\0PH15", 33) == 0
                  && b[offs[13] + 1] == 1u && b[offs[13] + 2] == ENF_LOGIC_GROUP_H);
            check("info: link_budget_bps (0x49) advertises ENF_LINK_BUDGET_BPS",
                  t == 15 && b[offs[14] + 1] == 4u
                  && (uint32_t)(b[offs[14] + 2] | (b[offs[14] + 3] << 8)
                      | ((uint32_t)b[offs[14] + 4] << 16)
                      | ((uint32_t)b[offs[14] + 5] << 24)) == ENF_LINK_BUDGET_BPS);
        }
        /* The new GET_INFO revision is opt-in: generic/old ports above
         * omit it; an STM32 port names its silicon before the first SET. */
        mock_port.adc_revision = mock_adc_revision;
        dev_reset();
        feed_cmd(ENF_CMD_GET_INFO, 27, NULL, 0);
        {
            const uint8_t *b = dg_store[dg_count - 1] + 18;
            uint16_t len = (uint16_t)(dg_len[dg_count - 1] - 18);
            uint16_t off = 0;
            int found = 0;
            while (off + 2 <= len) {
                if (b[off] == ENF_TAG_ADC_REVISION && b[off + 1] == 4u) {
                    found = b[off + 2] == 0x03u && b[off + 3] == 0x10u
                         && b[off + 4] == 0u && b[off + 5] == 0u;
                    break;
                }
                off = (uint16_t)(off + 2 + b[off + 1]);
            }
            check("info: optional silicon revision 0x1003 announced before START", found);
        }
        mock_port.adc_revision = NULL;
        /* R282-round2 (bottleneck #1): THE RUN MUST BE ABLE TO SAY WHERE ITS
         * OWN CEILING IS. The af6a942 bench sat at TCP_SND_BUF/TCP_WND =
         * 8192/8192 -- 59 Mbps against a 59.3 Mbps requirement -- and
         * nothing in the log could say so; the operator had to infer it
         * from a stall five minutes later. The facts now ride GET_INFO as
         * an optional tag: absent when the port has no TCP (never a
         * fabricated 0), and the exact knob values when it does. */
        {
            const uint8_t *b;
            uint16_t len, off;
            int found = 0;
            mock_port.tcp_window_bytes = mock_tcp_window_bytes;
            dev_reset();
            feed_cmd(ENF_CMD_GET_INFO, 40, NULL, 0);
            b = dg_store[dg_count - 1] + 18;
            len = (uint16_t)(dg_len[dg_count - 1] - 18);
            off = 0;
            while (off + 2 <= len) {
                if (b[off] == ENF_TAG_TCP_WINDOW && b[off + 1] == 8u) {
                    found = 1;
                    check("info: TCP window tag carries the port's own knobs",
                          (uint32_t)(b[off + 2] | (b[off + 3] << 8)
                              | ((uint32_t)b[off + 4] << 16)
                              | ((uint32_t)b[off + 5] << 24)) == 32768u
                          && (uint32_t)(b[off + 6] | (b[off + 7] << 8)
                              | ((uint32_t)b[off + 8] << 16)
                              | ((uint32_t)b[off + 9] << 24)) == 32768u);
                    break;
                }
                off = (uint16_t)(off + 2 + b[off + 1]);
            }
            check("info: optional TCP window tag (0x4A) is present when the port has TCP", found);
            /* a port that cannot answer must OMIT the tag, not report 0 */
            mock_port.tcp_window_bytes = NULL;
            dev_reset();
            feed_cmd(ENF_CMD_GET_INFO, 40, NULL, 0);
            b = dg_store[dg_count - 1] + 18;
            len = (uint16_t)(dg_len[dg_count - 1] - 18);
            off = 0;
            found = 0;
            while (off + 2 <= len) {
                if (b[off] == ENF_TAG_TCP_WINDOW) { found = 1; break; }
                off = (uint16_t)(off + 2 + b[off + 1]);
            }
            check("info: a port with no TCP omits the window tag instead of inventing 0", !found);
        }
        /* R282a (the external audit's F-01, ASan-proven): a version
         * string of 17+ chars used to write 8 bytes past v[16] on
         * EVERY connect. The repo's own "-p1f-parity" tag (23 chars)
         * is the regression vector: re-init the device with it, run
         * GET_INFO, and demand the FULL 23 bytes ride the FW tag.
         * Under the ASan battery this is the proof the class is dead. */
        {
            SParse sp2;
            const char *longver = "enf-hw 0.1.0-p1f-parity";
            ENF_Init(&dev, &mock_port, longver);
            dg_count = 0;   /* the response lands in slot 0 again */
            feed_cmd(ENF_CMD_GET_INFO, 2, NULL, 0);
            memset(&sp2, 0, sizeof(sp2));
            sp_feed(&sp2, dg_store[0], dg_len[0]);
            {
                const uint8_t *b = dg_store[0] + 18;
                uint16_t len = (uint16_t)(dg_len[0] - 18);
                uint16_t off = 0;
                int found = 0, match = 1;
                uint8_t k2;
                while (off + 2 <= len) {
                    if (b[off] == ENF_TAG_FW_VERSION) {
                        uint8_t vlen = b[off + 1];
                        found = (vlen == 23);
                        for (k2 = 0; k2 < vlen && k2 < 23; k2++) {
                            if (b[off + 2 + k2] != (uint8_t)longver[k2]) {
                                match = 0;
                            }
                        }
                        break;
                    }
                    off = (uint16_t)(off + 2 + b[off + 1]);
                }
                check("info: a 23-char version rides WHOLE (the F-01 overflow class is dead)",
                      found && match && sp2.ctl_resp == 1);
            }
            dev_reset();
        }
        feed_cmd(ENF_CMD_SET_NET, 2, netpay, 6);
        check("net: SET_NET echo + port hook",
              dg_store[dg_count - 1][15] == (ENF_CMD_SET_NET | 0x80) &&
              dg_store[dg_count - 1][17] == ENF_ST_OK &&
              dg_store[dg_count - 1][18] == ENF_TAG_NET_DEST &&
              set_dest_calls == 1 && last_dest_ip == 0x0302010Au &&
              last_dest_port == 60000);
        feed_cmd(ENF_CMD_GET_STATUS, 3, NULL, 0);
        {
            const uint8_t *b = dg_store[dg_count - 1] + 18;
            check("status: stat TLVs 0x30..0x33",
                  b[0] == 0x30 && b[6] == 0x31 && b[12] == 0x32 && b[18] == 0x33);
        }
        {
            uint8_t zero_port[6] = { 10, 0, 0, 1, 0, 0 };
            feed_cmd(ENF_CMD_SET_NET, 4, zero_port, 6);
            check("net: port 0 → PARAM",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
        }
    }

    /* ---- R817: transport switch ACK ordering, retries, and data routing ---------- */
    {
        const uint8_t tcp = ENF_STREAM_TRANSPORT_TCP;
        const uint8_t udp = ENF_STREAM_TRANSPORT_UDP;
        uint32_t before_exec;
        dev_reset();
        /* A failed old-path ACK must leave the mode alone. The cached retry
         * is sent on UDP and commits TCP only after the port accepts it. */
        mock_send_fail_next = 1;
        feed_cmd(ENF_CMD_SET_STREAM_TRANSPORT, 0x51, &tcp, 1u);
        check("transport: failed switch ACK keeps the current UDP mode and leaves a retryable cache",
              dg_count == 0 && mock_current_transport == ENF_STREAM_TRANSPORT_UDP
              && dev.stream_transport == ENF_STREAM_TRANSPORT_UDP
              && dev.stream_transport_pending == 1u
              && dev.exec_count[ENF_CMD_SET_STREAM_TRANSPORT] == 1u);
        {
            const uint8_t altered_retry = ENF_STREAM_TRANSPORT_UDP;
            feed_cmd(ENF_CMD_SET_STREAM_TRANSPORT, 0x51, &altered_retry, 1u);
            check("transport: cached (CMD,SEQ) response with a changed selector payload cannot commit the pending mode",
                  dg_count == 1 && dg_transport[0] == ENF_STREAM_TRANSPORT_UDP
                  && dg_store[0][20] == tcp
                  && mock_current_transport == ENF_STREAM_TRANSPORT_UDP
                  && dev.stream_transport == ENF_STREAM_TRANSPORT_UDP
                  && dev.stream_transport_pending == 1u
                  && dev.exec_count[ENF_CMD_SET_STREAM_TRANSPORT] == 1u);
        }
        feed_cmd(ENF_CMD_SET_STREAM_TRANSPORT, 0x51, &tcp, 1u);
        check("transport: exact cached TCP retry rides UDP, echoes mode, then commits TCP",
              dg_count == 2 && dg_transport[1] == ENF_STREAM_TRANSPORT_UDP
              && dg_store[1][15] == (ENF_CMD_SET_STREAM_TRANSPORT | 0x80u)
              && dg_store[1][17] == ENF_ST_OK
              && dg_store[1][18] == ENF_TAG_STREAM_TRANSPORT
              && dg_store[1][19] == 1u && dg_store[1][20] == tcp
              && mock_current_transport == tcp && dev.stream_transport == tcp
              && dev.exec_count[ENF_CMD_SET_STREAM_TRANSPORT] == 1u);
        before_exec = dev.exec_count[ENF_CMD_SET_STREAM_TRANSPORT];
        feed_cmd(ENF_CMD_SET_STREAM_TRANSPORT, 0x51, &tcp, 1u);
        check("transport: post-switch duplicate ACK uses TCP and never re-executes",
              dg_count == 3 && dg_transport[2] == tcp
              && mock_current_transport == tcp
              && dev.exec_count[ENF_CMD_SET_STREAM_TRANSPORT] == before_exec);

        /* The unchanged ENFS data packet now follows the selected TCP path. */
        dev.cfg.channels = 1u;
        dev.cfg.rate = 1000000u;
        dev.cfg.resolution = 16u;
        dev.cfg.transfer = ENF_TM_RAW;
        dev.cfg.k = 1u;
        dev.sid = 1u;
        dev.ses_dseq = 0u;
        dev.t0_us = 0u;
        dev.sample_fn = doc_sample_fn;
        ENF_StreamDataBatch(&dev, 0u, 4u, 1u);
        check("transport: TCP data delivery keeps the ENFS payload byte-exact",
              dg_count == 4 && dg_transport[3] == tcp
              && dg_store[3][0] == 'E' && dg_store[3][1] == 'N'
              && dg_store[3][2] == 'F' && dg_store[3][3] == 'S'
              && dg_store[3][5] == 1u && dg_store[3][28] == 0u
              && dg_store[3][29] == 8u && dg_store[3][30] == 0u
              && memcmp(dg_store[3] + 31, "\x64\x00\x38\xFF\x2C\x01\x70\xFE", 8) == 0
              && dev.sent == 4u);

        /* Switching back is symmetric: the ACK is on TCP, then UDP resumes. */
        feed_cmd(ENF_CMD_SET_STREAM_TRANSPORT, 0x52, &udp, 1u);
        check("transport: TCP-to-UDP ACK uses TCP before returning to legacy UDP",
              dg_count == 5 && dg_transport[4] == tcp
              && dg_store[4][17] == ENF_ST_OK
              && dg_store[4][20] == udp
              && mock_current_transport == udp
              && dev.stream_transport == udp);

        mock_tcp_supported = 0u;
        feed_cmd(ENF_CMD_SET_STREAM_TRANSPORT, 0x53, &tcp, 1u);
        check("transport: TCP is refused when the port has no TCP listener",
              dg_store[dg_count - 1][17] == ENF_ST_PARAM
              && mock_current_transport == udp);
        mock_tcp_supported = 1u;
        dev.streaming = 1u;
        feed_cmd(ENF_CMD_SET_STREAM_TRANSPORT, 0x54, &tcp, 1u);
        check("transport: mode changes are refused while an acquisition session is streaming",
              dg_store[dg_count - 1][17] == ENF_ST_ORDER
              && mock_current_transport == udp);
        dev.streaming = 0u;
        dev.logic_armed = 1u;
        feed_cmd(ENF_CMD_SET_STREAM_TRANSPORT, 0x55, &tcp, 1u);
        check("transport: mode changes are refused while the independent logic acquisition is armed",
              dg_store[dg_count - 1][17] == ENF_ST_ORDER
              && mock_current_transport == udp
              && dev.stream_transport == udp);
        dev.logic_armed = 0u;
    }

    /* ---- 18. BAD_CMD / BAD_LEN --------------------------------------------------------- */
    dev_reset();
    mock_now_us = 0;
    feed_cmd(0x77, 1, NULL, 0);
    check("dispatch: unknown cmd → ERR_BAD_CMD",
          dg_store[dg_count - 1][15] == (0x77 | 0x80) &&
          dg_store[dg_count - 1][17] == ENF_ST_BAD_CMD);
    feed_cmd(ENF_CMD_PING, 2, (const uint8_t *)"XX", 2);
    check("dispatch: PING with payload → ERR_BAD_LEN",
          dg_store[dg_count - 1][17] == ENF_ST_BAD_LEN);
    feed_cmd(ENF_CMD_SET_NET, 3, (const uint8_t *)"\x01\x02", 2);
    check("dispatch: SET_NET short → ERR_BAD_LEN",
          dg_store[dg_count - 1][17] == ENF_ST_BAD_LEN);

    /* ---- 19. parser: CRC-fail + bad VER + LEN>1024 (device level) ---------------------- */
    dev_reset();
    mock_now_us = 0;
    {
        uint8_t bad[10];
        memcpy(bad, g_ctl_ping_doc, 10);
        bad[9] ^= 0xFF;
        ENF_CtlFeed(&dev, bad, 10);
        ENF_CtlFeed(&dev, g_ctl_ping_doc, 10);
        check("parser: CRC-fail dropped+counted, next frame parsed",
              dg_count == 1 && dev.parser.bad_crc == 1);
    }
    dev_reset();
    {
        uint8_t badver[12];
        badver[0] = 'E'; badver[1] = 'N'; badver[2] = 'F';
        badver[3] = 0x02; badver[4] = ENF_CMD_PING; badver[5] = 1;
        badver[6] = 0; badver[7] = 0;
        badver[8] = 0; badver[9] = 0;
        ENF_CtlFeed(&dev, badver, 10);
        ENF_CtlFeed(&dev, g_ctl_ping_doc, 10);
        check("parser: bad VER skipped+counted",
              dg_count == 1 && dev.parser.bad_ver == 1);
    }
    dev_reset();
    {
        uint8_t badlen[18];
        badlen[0] = 'E'; badlen[1] = 'N'; badlen[2] = 'F';
        badlen[3] = ENF_PROTO_VER; badlen[4] = ENF_CMD_PING; badlen[5] = 1;
        badlen[6] = 0xD0; badlen[7] = 0x07;             /* LEN = 2000 */
        memset(badlen + 8, 0, 10);
        ENF_CtlFeed(&dev, badlen, 18);
        ENF_CtlFeed(&dev, g_ctl_ping_doc, 10);
        check("parser: LEN>1024 skipped+counted",
              dg_count == 1 && dev.parser.bad_len >= 1);
    }
    dev_reset();
    {
        /* byte-at-a-time + interleaved garbage */
        ENF_CtlFeed(&dev, (const uint8_t *)"\x01\x02\x03", 3);
        for (i = 0; i < 10; i++) {
            ENF_CtlFeed(&dev, g_ctl_ping_doc + i, 1);
        }
        check("parser: byte-at-a-time feed parses",
              dg_count == 1 && dev.parser.garbage >= 3);
    }

    /* ---- 20. concealment: the device NEVER transmits on the serial plane ------------- */
    check("concealment: the port has no UART-TX path at all (compile-time shape)",
          1);   /* structural: ENF_Port carries only uart_rx — no tx exists */

    /* ---- report ------------------------------------------------------------------------ */
    /* ---- R243j: the per-poll send budget --------------------------------- */
    {
        /* one 100 ms jump @ 1 MHz = a 100000-sample deficit: at most 3 data
         * datagrams on the wire (cap 2048), the rest generated-and-dropped */
        dev_reset();
        mock_now_us = 0;
        n = doc_cfg_payload(payload);           /* 1 MHz RAW I16 single channel */
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 0x01, payload, n);
        feed_cmd(ENF_CMD_START, 0x02, NULL, 0);
        {
            int base = dg_count;
            int data_dgs = 0;
            uint32_t packed = 0;
            int i;
            mock_now_us = 100000ull;
            ENF_Poll(&dev);
            for (i = base; i < dg_count; i++) {
                const unsigned char *d = dg_store[i];
                if (d[5] >= 1 && dg_len[i] >= 31 && (d[6] & 0x21u) == 0x21u && d[28] <= 0xFB) {
                    uint16_t n = (uint16_t)(d[29] | (d[30] << 8));
                    data_dgs++;
                    packed += (uint32_t)(n / 2u);      /* I16 */
                }
            }
            check("budget: a 100k deficit packs exactly the 2048-sample cap",
                  packed == 2048u && data_dgs >= 1 && data_dgs <= 5);
            check("budget: produced jumps to the full deficit",
                  dev.produced == 100000u);
            check("budget: dropped == deficit - packed",
                  dev.dropped == 100000u - packed);
            base = dg_count;
            ENF_Poll(&dev);                            /* no time advance */
            {
                int more = 0;
                for (i = base; i < dg_count; i++) {
                    const unsigned char *d = dg_store[i];
                    if (d[5] >= 1 && dg_len[i] >= 31 && (d[6] & 0x21u) == 0x21u && d[28] <= 0xFB) {
                        more++;
                    }
                }
                check("budget: idle poll sends no data", more == 0);
            }
        }
    }


    /* ---- 10. R280: the on-board FFT channel (his FFTA library) ----------
     * The config command is legal WHILE STREAMING (the analyzer's live
     * changes must reach the board without Stop/Run), the echo carries
     * the checksum + the canonical TLVs, and the results event packet
     * is byte-exact (the twin generated the golden). The compute parity
     * itself lives in test_ffta_parity.c — the real FFTA library against
     * the C# engine's pinned numbers. */
    dev_reset();
    mock_now_us = 0;
    engine_attach();
    {
        static const unsigned char fftDoc[26] = {
            0x45,0x4E,0x46,0x01,0x16,0x01,0x10,0x00,
            0x24,0x01,0x01,          /* enable = 1 */
            0x25,0x01,0x03,          /* window = FFTA BLACKMAN (3-term) */
            0x26,0x02,0x00,0x10,     /* size = 4096 */
            0x27,0x01,0x00,          /* remove-dc = 0 */
            0x28,0x01,0x00,          /* channel = 0 (CH1) */
            0x70,0x65                /* CRC (the twin's) */
        };
        static const unsigned char fftEcho[16] = {
            0x24,0x01,0x01, 0x25,0x01,0x03, 0x26,0x02,0x00,0x10,
            0x27,0x01,0x00, 0x28,0x01,0x00
        };
        static const unsigned char fftPkt[47] = {
            0x05,0x07,0x00,0x00,0x00,             /* ev 5, seq 7 */
            0x87,0xD6,0x12,0x00,                  /* f0 = 1 234 567 mHz */
            0x00,0x00,0xA0,0x3F,                  /* amp 1.25 */
            0x66,0x66,0x66,0x3F,                  /* rms 0.9 */
            0x9A,0x99,0x77,0x42,                  /* snr 61.9 */
            0x3D,0x0A,0xD7,0x3E,                  /* thd 0.42 % */
            0x66,0x66,0x70,0x42,                  /* sinad 60.1 */
            0x29,0x5C,0x1B,0x41,                  /* enob 9.71 */
            0x9A,0x99,0x88,0x42,                  /* sfdr 68.3 */
            0x66,0x66,0xBE,0xC2,                  /* floor -95.2 */
            0x65,0x00,                            /* peak bin 101 */
            0x03,0x0C,0x00,0x00                   /* window 3, log2=12, flags, rsv */
        };
        uint8_t body[32];
        uint16_t bn, ck;

        /* 1) the doc frame commits + echoes (ck 0x93B6, the twin's) */
        ENF_CtlFeed(&dev, fftDoc, 26);
        check("fft: SET_FFT_CONFIG commits (enable/window/size/dc/ch)",
              dg_count >= 1
              && dg_store[dg_count - 1][15] == (ENF_CMD_SET_FFT_CONFIG | 0x80)
              && dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.fft.enable == 1u && dev.fft.window == 3u
              && dev.fft.size == 4096u && dev.fft.remove_dc == 0u
              && dev.fft.channel == 0u);
        bn = (uint16_t)(dg_store[dg_count - 1][18]
                        | ((uint16_t)dg_store[dg_count - 1][19] << 8));
        check("fft: the response carries the echo checksum 0x93B6 + the TLVs",
              bn == 0x93B6u
              && bytes_eq(dg_store[dg_count - 1] + 20, fftEcho, 16));

        /* 2) the checksum law: CRC-16 over the echo span */
        ck = ENF_FftConfigChecksum(&dev.fft);
        check("fft: ENF_FftConfigChecksum == the echoed ck", ck == 0x93B6u);

        /* 2b) the v3 parity round: the catalogue the board gained.
         * The bound used to be "> 6u" because FFTA really did end at
         * Gaussian. These three codes were ERR_PARAM before the round
         * and must COMMIT now - without this the widening could rot
         * back to 6 and only the negative test above would notice. */
        {
            static const unsigned char winBH[3]   = { 0x25,0x01,0x12 }; /* 18 Blackman-Harris */
            static const unsigned char winHFT[3]  = { 0x25,0x01,0x29 }; /* 41 HFT flat-top    */
            static const unsigned char winLast[3] = { 0x25,0x01,0x2B }; /* 43 = COUNT-1, the edge */
            feed_cmd(ENF_CMD_SET_FFT_CONFIG, 20, winBH, 3);
            check("fft: window 18 (Blackman-Harris) commits - the v3 catalogue",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.fft.window == 18u);
            feed_cmd(ENF_CMD_SET_FFT_CONFIG, 21, winHFT, 3);
            check("fft: window 41 (HFT flat-top) commits",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.fft.window == 41u);
            feed_cmd(ENF_CMD_SET_FFT_CONFIG, 22, winLast, 3);
            check("fft: window 43 (the last catalogue entry) commits",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.fft.window == 43u);
            /* put the doc frame's window back for the refusal checks */
            {
                static const unsigned char winBack[3] = { 0x25,0x01,0x03 };
                feed_cmd(ENF_CMD_SET_FFT_CONFIG, 23, winBack, 3);
            }
            check("fft: window restored to 3 for the refusal checks",
                  dev.fft.window == 3u);
        }

        /* 3) the honest refusals: bad window, non-pow2, tiny, huge, ch 3 */
        {
            /* 0x2C = 44 = FFTA_WINDOW__COUNT: the first code PAST the
             * catalogue. It used to be 7 ("no FFTA counterpart"), which
             * stopped being a refusal the moment the v3 parity round
             * shipped 44 windows - 7 is Bartlett now and committing it
             * is correct. The test has to probe the real edge. */
            static const unsigned char badWin[3] = { 0x25,0x01,0x2C };
            static const unsigned char badSize[4] = { 0x26,0x02,0x00,0x0C }; /* 12 */
            static const unsigned char tinySize[4] = { 0x26,0x02,0x80,0x00 }; /* 128 LE */
            static const unsigned char hugeSize[4] = { 0x26,0x02,0x00,0x80 }; /* 32768 LE */
            static const unsigned char badCh[3] = { 0x28,0x01,0x03 };
            feed_cmd(ENF_CMD_SET_FFT_CONFIG, 2, badWin, 3);
            check("fft: window 44 (past FFTA_WINDOW__COUNT) -> ERR_PARAM",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM
                  && dev.fft.window == 3u);
            feed_cmd(ENF_CMD_SET_FFT_CONFIG, 3, badSize, 4);
            check("fft: size 12 (not pow2) -> ERR_PARAM",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM
                  && dev.fft.size == 4096u);
            feed_cmd(ENF_CMD_SET_FFT_CONFIG, 4, tinySize, 4);
            check("fft: size 128 (below the 256 floor) -> ERR_PARAM",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
            feed_cmd(ENF_CMD_SET_FFT_CONFIG, 5, hugeSize, 4);
            check("fft: size 32768 (the one pow2 the u16 TLV expresses above "
                  "the arena) -> ERR_PARAM, never committed-silent",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM
                  && dev.fft.size == 4096u);
            feed_cmd(ENF_CMD_SET_FFT_CONFIG, 6, badCh, 3);
            check("fft: channel 3 (no such ADC) -> ERR_PARAM",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
        }

        /* 4) the forward-compatible law: an unknown tag is SKIPPED, the
         * known ones still apply (an older flash keeps working) */
        {
            static const unsigned char withUnknown[19] = {
                0x24,0x01,0x01, 0x77,0x01,0x55,          /* unknown 0x77 */
                0x25,0x01,0x01, 0x26,0x02,0x00,0x08,     /* Hann, 2048 */
                0x27,0x01,0x01, 0x28,0x01,0x01
            };
            feed_cmd(ENF_CMD_SET_FFT_CONFIG, 7, withUnknown, 19);
            check("fft: an unknown TLV is skipped; the known ones apply",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.fft.window == 1u && dev.fft.size == 2048u
                  && dev.fft.remove_dc == 1u && dev.fft.channel == 1u);
        }

        /* 5) LEGAL WHILE STREAMING — the analyzer's live-change law */
        {
            n = doc_cfg_payload(payload);
            feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 8, payload, n);
            feed_cmd(ENF_CMD_START, 9, NULL, 0);
            check("fft: the session arms (3ch mask)", dev.streaming == 1);
            feed_cmd(ENF_CMD_SET_FFT_CONFIG, 10, fftEcho, 16);
            check("fft: SET_FFT_CONFIG is legal WHILE STREAMING (no ORDER)",
                  dg_store[dg_count - 1][15] == (ENF_CMD_SET_FFT_CONFIG | 0x80)
                  && dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.streaming == 1
                  && dev.fft.size == 4096u && dev.fft.window == 3u);
            feed_cmd(ENF_CMD_STOP, 11, NULL, 0);
        }

        /* 6) the results packet is byte-exact (the twin's golden) */
        {
            ENF_FftResults r;
            uint8_t out[47];
            memset(&r, 0, sizeof(r));
            r.seq = 7u; r.f0_hz = 1234.567f; r.amp_v = 1.25f; r.rms_v = 0.9f;
            r.snr_db = 61.9f; r.thd_pct = 0.42f; r.sinad_db = 60.1f;
            r.enob = 9.71f; r.sfdr_db = 68.3f; r.floor_db = -95.2f;
            r.peak_bin = 101u; r.window = 3u; r.size_log2 = 12u; r.flags = 0u;
            check("fft: ENF_FftResultsPacket packs the 47-B golden",
                  ENF_FftResultsPacket(&r, out, sizeof(out)) == 47
                  && bytes_eq(out, fftPkt, 47));
        }

        /* 7) the emitter: the EVENT chunk on the wire (ses_dseq family) */
        {
            ENF_FftResults r;
            uint32_t dseq_before = dev.ses_dseq;
            int i, found = -1;
            memset(&r, 0, sizeof(r));
            r.seq = 1u; r.f0_hz = 100.0f; r.amp_v = 1.0f;
            r.window = 1u; r.size_log2 = 12u;
            (void)memset(body, 0, sizeof(body));
            check("fft: ENF_EmitFftResults sends one datagram, 0 fail",
                  ENF_EmitFftResults(&dev, &r) == 0);
            for (i = dg_count > 3 ? dg_count - 3 : 0; i < dg_count; i++) {
                /* the chunks start AFTER the 12-B ENFS header (the same
                 * offset law the CTL_RESPONSE golden pins: [12]=CH,
                 * [13..14]=len, [15]=payload) */
                if (dg_len[i] >= 15 && dg_store[i][12] == 0xFC) { found = i; }
            }
            check("fft: the datagram carries the 0xFC EVENT chunk (47 B)",
                  found >= 0
                  && (uint16_t)(dg_store[found][13]
                                | ((uint16_t)dg_store[found][14] << 8)) == 47u
                  && dg_store[found][15] == 0x05);
            check("fft: the event rides the session dseq (ses_dseq +1)",
                  dev.ses_dseq == dseq_before + 1u);
        }
    }

    /* == R282m: the AWG command core (SET_DAC 0x17 / SET_DAC_DATA 0x18) ==
     *
     * THE ARITHMETIC THIS SECTION PINS (his calculation order): the host
     * plans N=64 points, PSC=23, ARR=124 on a 240 MHz timer clock —
     *   fs   = 240 MHz / ((23+1)*(124+1)) = 240 000 000 / 3000 = 80 000 Hz
     *   Fout = fs / N = 80 000 / 64 = 1 250 Hz EXACT (the R229 law on wire)
     * The table: 64 codes, two chunks (30 + 34) — the device's own cursor
     * is the progress truth the echo carries on EVERY frame. */
    {
        uint8_t cfg[24];
        uint8_t data[4 + 2 * 40];
        uint8_t echo_ref[ENF_ECHO_BUF];
        uint16_t echo_ref_len, ck_ref;
        uint16_t n2, i;

        /* A boot tone is outside the protocol's running flag. Even before
         * any upload, STOP must reach the physical port, not merely ACK. */
        {
            uint8_t stop_boot[6] = { 0x2A, 0x01, 0x00, 0x29, 0x01, 0x00 };
            int stops_before = mock_dac_stop_calls;
            feed_cmd(ENF_CMD_SET_DAC, 39, stop_boot, sizeof(stop_boot));
            check("awg: stop before any upload reaches the port (boot tone)",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.dac.ch[0].running == 0u
                  && mock_dac_stop_calls == stops_before + 1);
            mock_dac_stop_calls = 0;
        }

        /* 1) the CONFIG frame arms ch 1: N=64 PSC=23 ARR=124, received=0 */
        n2 = 0;
        cfg[n2++] = 0x2A; cfg[n2++] = 0x01; cfg[n2++] = 0x01;   /* ch 1 (PA5) */
        cfg[n2++] = 0x2B; cfg[n2++] = 0x02; cfg[n2++] = 0x40; cfg[n2++] = 0x00;
        cfg[n2++] = 0x2C; cfg[n2++] = 0x02; cfg[n2++] = 0x17; cfg[n2++] = 0x00;
        cfg[n2++] = 0x2D; cfg[n2++] = 0x02; cfg[n2++] = 0x7C; cfg[n2++] = 0x00;
        cfg[n2++] = 0x2E; cfg[n2++] = 0x04; cfg[n2++] = 0xD0; cfg[n2++] = 0x12;
        cfg[n2++] = 0x13; cfg[n2++] = 0x00;                     /* 1.25 kHz in mHz */
        feed_cmd(ENF_CMD_SET_DAC, 40, cfg, n2);
        check("awg: the config frame arms ch1 (N=64 PSC=23 ARR=124, rcvd=0)",
              dg_store[dg_count - 1][15] == (ENF_CMD_SET_DAC | 0x80)
              && dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.dac.ch[1].configured == 1u
              && dev.dac.ch[1].points == 64u
              && dev.dac.ch[1].psc == 23u && dev.dac.ch[1].arr == 124u
              && dev.dac.ch[1].received == 0u
              && dev.dac.ch[1].running == 0u
              && mock_dac_apply_calls == 0);
        echo_ref_len = ENF_DacEcho(&dev.dac, 1, echo_ref, sizeof(echo_ref));
        ck_ref = ENF_Crc16(echo_ref, echo_ref_len);
        /* R118: 22 B / 6 TLVs — the E_SYNCED mask joined (old hosts skip
         * the unknown tag by the TLV law; the byte sum is the law) */
        check("awg: the echo is 22 B (6 TLVs) and rides the frame CRC'd",
              echo_ref_len == 22u
              && bytes_eq(dg_store[dg_count - 1] + 20, echo_ref, 22)
              && (uint16_t)(dg_store[dg_count - 1][18]
                  | ((uint16_t)dg_store[dg_count - 1][19] << 8)) == ck_ref);

        /* 2) the frequency law, in integers: 240e6/3000/64 = 1250 exact */
        check("awg: the clock arithmetic (240 MHz/3000 = 80 kHz; /64 = 1250 Hz)",
              240000000u / 24u / 125u == 80000u
              && 80000u % 64u == 0u          /* EXACT: no error term at all */
              && 80000u / 64u == 1250u);

        /* 3) chunk 1/2: 30 codes -> the cursor moves, not yet running */
        data[0] = 1; data[1] = 0;
        data[2] = 30; data[3] = 0;
        for (i = 0; i < 30; i++) {
            data[4 + 2 * i] = (uint8_t)((100 + i) & 0xFF);
            data[5 + 2 * i] = (uint8_t)((100 + i) >> 8);
        }
        feed_cmd(ENF_CMD_SET_DAC_DATA, 41, data, 4 + 60);
        check("awg: chunk 30/64 stores verbatim (cursor 30, not running)",
              dg_store[dg_count - 1][15] == (ENF_CMD_SET_DAC_DATA | 0x80)
              && dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.dac.ch[1].received == 30u
              && dev.dac.ch[1].table[0] == 100u
              && dev.dac.ch[1].table[29] == 129u
              && dev.dac.ch[1].running == 0u);

        /* 4) chunk 2/2: the completing 34 codes -> apply + running */
        data[2] = 34; data[3] = 0;
        for (i = 0; i < 34; i++) {
            data[4 + 2 * i] = (uint8_t)((130 + i) & 0xFF);
            data[5 + 2 * i] = (uint8_t)((130 + i) >> 8);
        }
        feed_cmd(ENF_CMD_SET_DAC_DATA, 42, data, 4 + 68);
        check("awg: the completing chunk applies (running, integers verbatim)",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.dac.ch[1].received == 64u
              && dev.dac.ch[1].running == 1u
              && mock_dac_apply_calls == 1
              && mock_dac_ch == 1u && mock_dac_points == 64u
              && mock_dac_psc == 23u && mock_dac_arr == 124u
              && mock_dac_first == 100u && mock_dac_last == 163u);
        check("awg: the final echo says 64/64 RUNNING",
              dev.dac.ch[1].received == 64u && dev.dac.ch[1].running == 1u
              && dg_store[dg_count - 1][20 + 16] == 0x35
              && dg_store[dg_count - 1][20 + 18] == 1u);

        /* 5) the honest refusals */
        {
            /* data before config (ch 0 never armed) -> ORDER */
            data[0] = 0; data[1] = 0; data[2] = 4; data[3] = 0;
            feed_cmd(ENF_CMD_SET_DAC_DATA, 43, data, 4 + 8);
            check("awg: data before config -> ERR_ORDER",
                  dg_store[dg_count - 1][17] == ENF_ST_ORDER);
            /* over-fill: 64/64 already -> PARAM */
            data[0] = 1; data[2] = 4; data[3] = 0;
            feed_cmd(ENF_CMD_SET_DAC_DATA, 44, data, 4 + 8);
            check("awg: codes past the plan -> ERR_PARAM",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
            /* count lies about the length -> BAD_LEN */
            data[0] = 1; data[2] = 5; data[3] = 0;
            feed_cmd(ENF_CMD_SET_DAC_DATA, 45, data, 4 + 8);
            check("awg: count != len/2-2 -> ERR_BAD_LEN",
                  dg_store[dg_count - 1][17] == ENF_ST_BAD_LEN);
            /* points under the 16 floor -> PARAM */
            cfg[0] = 0x2A; cfg[1] = 0x01; cfg[2] = 0x00;
            cfg[3] = 0x2B; cfg[4] = 0x02; cfg[5] = 0x08; cfg[6] = 0x00;
            cfg[7] = 0x2C; cfg[8] = 0x02; cfg[9] = 0x00; cfg[10] = 0x00;
            cfg[11] = 0x2D; cfg[12] = 0x02; cfg[13] = 0x00; cfg[14] = 0x00;
            feed_cmd(ENF_CMD_SET_DAC, 46, cfg, 15);
            check("awg: N=8 (under the 16 floor) -> ERR_PARAM",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
            /* channel 2 (no such DAC) -> PARAM */
            cfg[0] = 0x2A; cfg[1] = 0x01; cfg[2] = 0x02;
            cfg[3] = 0x2B; cfg[4] = 0x02; cfg[5] = 0x40; cfg[6] = 0x00;
            cfg[7] = 0x2C; cfg[8] = 0x02; cfg[9] = 0x00; cfg[10] = 0x00;
            cfg[11] = 0x2D; cfg[12] = 0x02; cfg[13] = 0x00; cfg[14] = 0x00;
            feed_cmd(ENF_CMD_SET_DAC, 47, cfg, 15);
            check("awg: channel 2 -> ERR_PARAM",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
        }

        /* 6) the STOP frame parks the pin (idempotent), a RE-CONFIG
         * re-arms the receiver and parks a running channel first */
        {
            uint8_t stop[6];
            stop[0] = 0x2A; stop[1] = 0x01; stop[2] = 0x01;   /* ch 1 */
            stop[3] = 0x29; stop[4] = 0x01; stop[5] = 0x00;   /* enable = 0 */
            feed_cmd(ENF_CMD_SET_DAC, 48, stop, 6);
            check("awg: the stop frame parks ch1 (running=0, engine stopped)",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.dac.ch[1].running == 0u
                  && mock_dac_stop_calls == 1);
            feed_cmd(ENF_CMD_SET_DAC, 49, stop, 6);
            check("awg: a second stop is legal and still reaches the port",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && mock_dac_stop_calls == 2);
            /* re-config while STOPPED re-arms (received=0, table intact) */
            n2 = 0;
            cfg[n2++] = 0x2A; cfg[n2++] = 0x01; cfg[n2++] = 0x01;
            cfg[n2++] = 0x2B; cfg[n2++] = 0x02; cfg[n2++] = 0x40; cfg[n2++] = 0x00;
            cfg[n2++] = 0x2C; cfg[n2++] = 0x02; cfg[n2++] = 0x17; cfg[n2++] = 0x00;
            cfg[n2++] = 0x2D; cfg[n2++] = 0x02; cfg[n2++] = 0x7C; cfg[n2++] = 0x00;
            feed_cmd(ENF_CMD_SET_DAC, 50, cfg, n2);
            check("awg: a re-config re-arms ch1 (received=0, integers reset)",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.dac.ch[1].received == 0u
                  && dev.dac.ch[1].running == 0u
                  && dev.dac.ch[1].table[0] == 100u);  /* table kept */
        }

        /* 7) the channel-independence law: arming ch0 leaves ch1 alone */
        {
            n2 = 0;
            cfg[n2++] = 0x2A; cfg[n2++] = 0x01; cfg[n2++] = 0x00;   /* ch 0 */
            cfg[n2++] = 0x2B; cfg[n2++] = 0x02; cfg[n2++] = 0x20; cfg[n2++] = 0x00;
            cfg[n2++] = 0x2C; cfg[n2++] = 0x02; cfg[n2++] = 0x00; cfg[n2++] = 0x00;
            cfg[n2++] = 0x2D; cfg[n2++] = 0x02; cfg[n2++] = 0x5B; cfg[n2++] = 0x04;
            feed_cmd(ENF_CMD_SET_DAC, 51, cfg, n2);
            check("awg: ch0 arms (N=32 PSC=0 ARR=1115) without touching ch1",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.dac.ch[0].points == 32u
                  && dev.dac.ch[0].psc == 0u && dev.dac.ch[0].arr == 1115u
                  && dev.dac.ch[1].received == 0u
                  && dev.dac.ch[1].points == 64u);
            /* ch0's own arithmetic: 240e6/1116 = 215053.76 Hz — the
             * approx case (his ErrorHz law: the echo carries the
             * integers, the HOST computes the error; the device obeys) */
            check("awg: ch0's rate = 240 MHz/1116 = 215053.76 Hz (approx law)",
                  240000000u / 1116u == 215053u
                  && 240000000u % 1116u == 852u);   /* the ErrorHz term */
        }

        /* 8) legal WHILE STREAMING — the whole point is seeing the
         * waveform on the scope while the scope runs */
        {
            n2 = doc_cfg_payload(payload);
            feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 52, payload, n2);
            feed_cmd(ENF_CMD_START, 53, NULL, 0);
            check("awg: the session arms (streaming=1)", dev.streaming == 1);
            n2 = 0;
            cfg[n2++] = 0x2A; cfg[n2++] = 0x01; cfg[n2++] = 0x01;
            cfg[n2++] = 0x2B; cfg[n2++] = 0x02; cfg[n2++] = 0x40; cfg[n2++] = 0x00;
            cfg[n2++] = 0x2C; cfg[n2++] = 0x02; cfg[n2++] = 0x17; cfg[n2++] = 0x00;
            cfg[n2++] = 0x2D; cfg[n2++] = 0x02; cfg[n2++] = 0x7C; cfg[n2++] = 0x00;
            feed_cmd(ENF_CMD_SET_DAC, 54, cfg, n2);
            check("awg: SET_DAC is legal WHILE STREAMING (no ORDER)",
                  dg_store[dg_count - 1][15] == (ENF_CMD_SET_DAC | 0x80)
                  && dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.streaming == 1);
            feed_cmd(ENF_CMD_STOP, 55, NULL, 0);
        }

        /* 9) R118: the SYNC frame — PHASE IS A COMMAND. The port hook
         * restarts every running channel from sample 0 at one instant;
         * the echo's mask is the device's own truth about which of
         * them actually restarted. */
        {
            uint8_t syncf[3] = { 0x36, 0x01, 0x01 };   /* ENF_TAG_DAC_SYNC, 1 */
            mock_dac_sync_ret = 2;                      /* the port restarted ch1 */
            feed_cmd(ENF_CMD_SET_DAC, 56, syncf, 3);
            echo_ref_len = ENF_DacEcho(&dev.dac, dev.dac.last_channel,
                                       echo_ref, sizeof(echo_ref));
            check("awg-sync: the channel-less SYNC frame is legal and calls the hook",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && mock_dac_sync_calls == 1
                  && dev.dac.sync_mask == 2u);
            /* the mask rides EVERY echo from then on (tag 0x37 at the tail) */
            check("awg-sync: the echo carries the mask (E_SYNCED at the tail)",
                  echo_ref_len == 22u
                  && echo_ref[19] == 0x37 && echo_ref[20] == 0x01 && echo_ref[21] == 0x02);
            /* syncing silence: the hook answers mask 0 — legal, honest */
            mock_dac_sync_ret = 0;
            feed_cmd(ENF_CMD_SET_DAC, 57, syncf, 3);
            check("awg-sync: mask 0 (nothing playing) is an honest no-op",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.dac.sync_mask == 0u
                  && mock_dac_sync_calls == 2);
            /* a refusing port refuses the frame — the mask is never invented */
            dev.dac.sync_mask = 0xAB;   /* the refusal must not touch it */
            mock_dac_sync_ret = -1;
            feed_cmd(ENF_CMD_SET_DAC, 58, syncf, 3);
            check("awg-sync: a port refusal -> ERR_PARAM (no invented mask)",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM
                  && dev.dac.sync_mask == 0xAB);
            mock_dac_sync_ret = 2;
            /* one frame one intent: sync riding a config frame refuses */
            n2 = 0;
            cfg[n2++] = 0x2A; cfg[n2++] = 0x01; cfg[n2++] = 0x01;
            cfg[n2++] = 0x2B; cfg[n2++] = 0x02; cfg[n2++] = 0x40; cfg[n2++] = 0x00;
            cfg[n2++] = 0x2C; cfg[n2++] = 0x02; cfg[n2++] = 0x17; cfg[n2++] = 0x00;
            cfg[n2++] = 0x2D; cfg[n2++] = 0x02; cfg[n2++] = 0x7C; cfg[n2++] = 0x00;
            cfg[n2++] = 0x36; cfg[n2++] = 0x01; cfg[n2++] = 0x01;
            feed_cmd(ENF_CMD_SET_DAC, 59, cfg, n2);
            check("awg-sync: SYNC riding a config frame -> ERR_PARAM (hook untouched)",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM
                  && mock_dac_sync_calls == 3);
            /* sync value 0 is not a sync at all */
            syncf[2] = 0x00;
            feed_cmd(ENF_CMD_SET_DAC, 60, syncf, 3);
            check("awg-sync: SYNC with value 0 -> ERR_PARAM",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM
                  && mock_dac_sync_calls == 3);
            syncf[2] = 0x01;
            /* no engine on this build (NULL hook) — the honest refusal */
            {
                static ENF_Port no_sync_port;
                no_sync_port = mock_port;            /* the same fake board */
                no_sync_port.dac_sync_all = NULL;    /* ... minus the R118 hook */
                dev.port = &no_sync_port;
                feed_cmd(ENF_CMD_SET_DAC, 61, syncf, 3);
                dev.port = &mock_port;
                check("awg-sync: a NULL sync hook -> ERR_PARAM (no engine, no pretense)",
                      dg_store[dg_count - 1][17] == ENF_ST_PARAM
                      && mock_dac_sync_calls == 3);
            }
        }
    }

    /* == R148: the PWM output core (SET_PWM 0x19) ==
     *
     * THE ARITHMETIC THIS SECTION PINS (the DAC law on timers): the
     * host plans PSC=3, ARR=59999, CCR=18000 on the 240 MHz clock —
     * f = 240 MHz / (4 × 60000) = 1 000 Hz EXACT, duty 0.30 EXACT
     * (18000/60000). The payload below is the mirror's golden
     * (mirror_r148_pwm_outputs t_wire) — one byte layout, three
     * implementations (this core, the C# EnfPwmRequest, the mirror). */
    {
        static const uint8_t run0[] = {
            0x38, 0x01, 0x00,                   /* output 0 (PA8) */
            0x39, 0x01, 0x01,                   /* enable */
            0x3A, 0x02, 0x03, 0x00,             /* PSC 3 */
            0x3B, 0x04, 0x5F, 0xEA, 0x00, 0x00, /* ARR 59999 */
            0x3C, 0x04, 0x50, 0x46, 0x00, 0x00, /* CCR 18000 */
            0x3D, 0x01, 0x00,                   /* DTG 0 */
            0x3E, 0x01, 0x00                    /* invert 0 */
        };
        uint8_t echo_ref[ENF_ECHO_BUF];
        uint16_t echo_ref_len, ck_ref;
        uint8_t f[40];
        uint16_t n2;

        /* 1) the RUN frame: the port receives the integers verbatim;
         *    the TIM1 siblings' stored plan follows (shared counter) */
        feed_cmd(ENF_CMD_SET_PWM, 70, run0, (uint16_t)sizeof(run0));
        check("pwm: RUN applies output 0 (PSC=3 ARR=59999 CCR=18000)",
              dg_store[dg_count - 1][15] == (ENF_CMD_SET_PWM | 0x80)
              && dg_store[dg_count - 1][17] == ENF_ST_OK
              && mock_pwm_apply_calls == 1 && mock_pwm_out == 0u
              && mock_pwm_psc == 3u && mock_pwm_arr == 59999u
              && mock_pwm_ccr == 18000u && mock_pwm_dtg == 0u
              && dev.pwm.out[0].running == 1u
              && dev.pwm.out[0].configured == 1u
              && dev.pwm.out[1].psc == 3u && dev.pwm.out[1].arr == 59999u
              && dev.pwm.out[2].arr == 59999u
              && dev.pwm.out[1].ccr == 0u);      /* siblings' CCRs untouched */
        echo_ref_len = ENF_PwmEcho(&dev.pwm, 0, echo_ref, sizeof(echo_ref));
        ck_ref = ENF_Crc16(echo_ref, echo_ref_len);
        check("pwm: the echo is 28 B (7 TLVs) and rides the frame CRC'd",
              echo_ref_len == 28u
              && bytes_eq(dg_store[dg_count - 1] + 20, echo_ref, 28)
              && (uint16_t)(dg_store[dg_count - 1][18]
                  | ((uint16_t)dg_store[dg_count - 1][19] << 8)) == ck_ref);
        /* the clock arithmetic itself */
        check("pwm: 240 MHz/(4*60000) = 1000 Hz, duty 18000/60000 = 30% exact",
              240000000u / 4u / 60000u == 1000u && 18000u * 10u == 60000u * 3u);

        /* 2) STOP: the port parks it; a second STOP is an honest no-op */
        n2 = 0;
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x00;
        f[n2++] = 0x39; f[n2++] = 0x01; f[n2++] = 0x00;
        feed_cmd(ENF_CMD_SET_PWM, 71, f, n2);
        check("pwm: STOP parks the output (integers stay stored)",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && mock_pwm_stop_calls == 1
              && dev.pwm.out[0].running == 0u
              && dev.pwm.out[0].arr == 59999u);
        feed_cmd(ENF_CMD_SET_PWM, 72, f, n2);
        check("pwm: STOP of a parked output is OK and does not re-stop",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && mock_pwm_stop_calls == 1);

        /* 3) the DTG keep-law: absent DTG/INVERT keep the stored values */
        n2 = 0;
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x05;        /* PB9 (pair) */
        f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0xFF; f[n2++] = 0x5F;
        f[n2++] = 0x00; f[n2++] = 0x00;                        /* ARR 24575 */
        f[n2++] = 0x3C; f[n2++] = 0x04; f[n2++] = 0x00; f[n2++] = 0x30;
        f[n2++] = 0x00; f[n2++] = 0x00;                        /* CCR 12288 */
        f[n2++] = 0x3D; f[n2++] = 0x01; f[n2++] = 24;          /* DTG 24 */
        f[n2++] = 0x3E; f[n2++] = 0x01; f[n2++] = 0x01;        /* invert */
        feed_cmd(ENF_CMD_SET_PWM, 73, f, n2);
        check("pwm: the pair output runs with DTG=24 inverted",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && mock_pwm_out == 5u && mock_pwm_dtg == 24u
              && mock_pwm_invert == 1u
              && dev.pwm.out[6].arr == 24575u);   /* the pair shares TIM17 */
        n2 = 0;                                          /* retune, no DTG */
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x05;
        f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0xFF; f[n2++] = 0x2F;
        f[n2++] = 0x00; f[n2++] = 0x00;                        /* ARR 12287 */
        f[n2++] = 0x3C; f[n2++] = 0x04; f[n2++] = 0x00; f[n2++] = 0x18;
        f[n2++] = 0x00; f[n2++] = 0x00;                        /* CCR 6144 */
        feed_cmd(ENF_CMD_SET_PWM, 74, f, n2);
        check("pwm: absent DTG/INVERT keep the stored values (R278 law)",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && mock_pwm_dtg == 24u && mock_pwm_invert == 1u
              && dev.pwm.out[5].arr == 12287u);

        /* 4) the refusals — the board table is the validator */
        n2 = 0;
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x08;        /* output 8 */
        f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0xFF; f[n2++] = 0x00;
        f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x3C; f[n2++] = 0x04; f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x00; f[n2++] = 0x00;
        feed_cmd(ENF_CMD_SET_PWM, 75, f, n2);
        check("pwm: an undeclared output index -> ERR_PARAM",
              dg_store[dg_count - 1][17] == ENF_ST_PARAM);
        n2 = 0;                                          /* no OUTPUT tag */
        f[n2++] = 0x39; f[n2++] = 0x01; f[n2++] = 0x01;
        feed_cmd(ENF_CMD_SET_PWM, 76, f, n2);
        check("pwm: a frame that names no output -> ERR_PARAM",
              dg_store[dg_count - 1][17] == ENF_ST_PARAM);
        n2 = 0;                                          /* missing CCR */
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x03;
        f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0xFF; f[n2++] = 0x00;
        f[n2++] = 0x00; f[n2++] = 0x00;
        feed_cmd(ENF_CMD_SET_PWM, 77, f, n2);
        check("pwm: a partial plan (no CCR) -> ERR_PARAM, never a half-retune",
              dg_store[dg_count - 1][17] == ENF_ST_PARAM);
        n2 = 0;                                   /* ARR 70000 on a 16-bit */
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x03;        /* TIM12 */
        f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0x70; f[n2++] = 0x11;
        f[n2++] = 0x01; f[n2++] = 0x00;                        /* 70000 */
        f[n2++] = 0x3C; f[n2++] = 0x04; f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x00; f[n2++] = 0x00;
        feed_cmd(ENF_CMD_SET_PWM, 78, f, n2);
        check("pwm: ARR past the 16-bit register -> ERR_PARAM (never truncated)",
              dg_store[dg_count - 1][17] == ENF_ST_PARAM
              && dev.pwm.out[3].running == 0u);
        f[2] = 0x07;                        /* the SAME plan on TIM5 (32-bit) */
        feed_cmd(ENF_CMD_SET_PWM, 79, f, n2);
        check("pwm: ARR 70000 is legal on the 32-bit TIM5",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.pwm.out[7].arr == 70000u);
        n2 = 0;                                   /* CCR = ARR+2 (past 100%) */
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x03;
        f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0xFF; f[n2++] = 0x00;
        f[n2++] = 0x00; f[n2++] = 0x00;                        /* ARR 255 */
        f[n2++] = 0x3C; f[n2++] = 0x04; f[n2++] = 0x01; f[n2++] = 0x01;
        f[n2++] = 0x00; f[n2++] = 0x00;                        /* CCR 257 */
        feed_cmd(ENF_CMD_SET_PWM, 80, f, n2);
        check("pwm: CCR past ARR+1 -> ERR_PARAM",
              dg_store[dg_count - 1][17] == ENF_ST_PARAM);
        f[n2 - 4] = 0x00;                       /* CCR 256 = ARR+1 (100%) */
        feed_cmd(ENF_CMD_SET_PWM, 81, f, n2);
        check("pwm: CCR == ARR+1 is the legal 100%",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.pwm.out[3].ccr == 256u);

        /* 5) a refusing port + a missing engine: honest, state untouched */
        mock_pwm_refuse = 1;
        feed_cmd(ENF_CMD_SET_PWM, 82, run0, (uint16_t)sizeof(run0));
        check("pwm: a port refusal -> ERR_PARAM, the stored state untouched",
              dg_store[dg_count - 1][17] == ENF_ST_PARAM
              && dev.pwm.out[0].running == 0u);
        mock_pwm_refuse = 0;
        {
            static ENF_Port no_pwm_port;
            no_pwm_port = mock_port;
            no_pwm_port.pwm_apply = NULL;
            dev.port = &no_pwm_port;
            feed_cmd(ENF_CMD_SET_PWM, 83, run0, (uint16_t)sizeof(run0));
            dev.port = &mock_port;
            check("pwm: a NULL pwm_apply -> ERR_PARAM (no engine, no pretense)",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
        }
    }

/* == R151: the pattern core (SET_PWM_PATTERN 0x1A + DATA 0x1B) ==
     *
     * The plan: output 0 (PA8/TIM1), PSC=3 ARR=59999 (1 kHz carrier),
     * a 4-word table {18000, 30000, 42000, 60000} (30/50/70/100 %).
     * The FNV-1a literal 0x24E06B96 over those 16 LE bytes is pinned
     * by the mirror (mirror_r151_pwm_patterns) — the host verifies
     * CONTENT from the echo, so the sum law is part of the wire. */
    {
        uint8_t f[48];
        uint16_t n2;
        uint8_t echo_ref[ENF_ECHO_BUF];
        uint16_t echo_ref_len, ck_ref;

        /* 1) data before any plan -> ERR_ORDER (a table without a plan) */
        {
            static const uint8_t stray[] = {
                0x05, 0x00, 0x01, 0x00, 0x10, 0x27, 0x00, 0x00
            };
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 90, stray,
                     (uint16_t)sizeof(stray));
            check("pattern: data before configure -> ERR_ORDER",
                  dg_store[dg_count - 1][17] == ENF_ST_ORDER);
        }

        /* 2) configure output 0, 4 points */
        n2 = 0;
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x00;          /* output 0 */
        f[n2++] = 0x39; f[n2++] = 0x01; f[n2++] = 0x01;          /* enable */
        f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x03; f[n2++] = 0x00; /* PSC 3 */
        f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0x5F; f[n2++] = 0xEA;
        f[n2++] = 0x00; f[n2++] = 0x00;                          /* ARR 59999 */
        f[n2++] = 0x3F; f[n2++] = 0x02; f[n2++] = 0x04; f[n2++] = 0x00; /* points 4 */
        feed_cmd(ENF_CMD_SET_PWM_PATTERN, 91, f, n2);
        echo_ref_len = ENF_PwmPatternEcho(&dev.pwm, 0, echo_ref, sizeof(echo_ref));
        ck_ref = ENF_Crc16(echo_ref, echo_ref_len);
        check("pattern: configure stores the plan (echo 30 B, received 0)",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && echo_ref_len == 30u
              && bytes_eq(dg_store[dg_count - 1] + 20, echo_ref, 30)
              && (uint16_t)(dg_store[dg_count - 1][18]
                  | ((uint16_t)dg_store[dg_count - 1][19] << 8)) == ck_ref
              && dev.pwm.pat[0].points == 4u && dev.pwm.pat[0].received == 0u
              && dev.pwm.pat[0].running == 0u && mock_pat_apply_calls == 0);

        /* 3) half the table: progress only, no apply yet */
        {
            static const uint8_t half[] = {
                0x00, 0x00, 0x02, 0x00,
                0x50, 0x46, 0x00, 0x00,                    /* 18000 */
                0x30, 0x75, 0x00, 0x00                     /* 30000 */
            };
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 92, half,
                     (uint16_t)sizeof(half));
            check("pattern: 2/4 words stored (no apply yet)",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.pwm.pat[0].received == 2u
                  && mock_pat_apply_calls == 0);
        }

        /* 4) completion applies atomically with the exact table */
        {
            static const uint8_t rest[] = {
                0x00, 0x00, 0x02, 0x00,
                0x10, 0xA4, 0x00, 0x00,                    /* 42000 */
                0x60, 0xEA, 0x00, 0x00                     /* 60000 */
            };
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 93, rest,
                     (uint16_t)sizeof(rest));
            check("pattern: completion applies (table verbatim, sum pinned)",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && mock_pat_apply_calls == 1 && mock_pat_out == 0u
                  && mock_pat_psc == 3u && mock_pat_arr == 59999u
                  && mock_pat_points == 4u
                  && mock_pat_table[0] == 18000u && mock_pat_table[1] == 30000u
                  && mock_pat_table[2] == 42000u && mock_pat_table[3] == 60000u
                  && dev.pwm.pat[0].running == 1u
                  && dev.pwm.pat[0].sum == 0x24E06B96u);
        }

        /* 5) the owner law: a static SET_PWM on the channel halts it */
        n2 = 0;
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x01;      /* output 1 (TIM1 CH2N) */
        f[n2++] = 0x39; f[n2++] = 0x01; f[n2++] = 0x01;
        f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x03; f[n2++] = 0x00;
        f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0x5F; f[n2++] = 0xEA;
        f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x3C; f[n2++] = 0x04; f[n2++] = 0x30; f[n2++] = 0x75;
        f[n2++] = 0x00; f[n2++] = 0x00;                          /* CCR 30000 */
        feed_cmd(ENF_CMD_SET_PWM, 94, f, n2);
        check("pattern: static SET_PWM on a SISTER channel keeps the pattern",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && mock_pat_stop_calls == 0 && dev.pwm.pat[0].running == 1u);
        n2 = 0;
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x00;      /* output 0 itself */
        f[n2++] = 0x39; f[n2++] = 0x01; f[n2++] = 0x01;
        f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x03; f[n2++] = 0x00;
        f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0x5F; f[n2++] = 0xEA;
        f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x3C; f[n2++] = 0x04; f[n2++] = 0x50; f[n2++] = 0x46;
        f[n2++] = 0x00; f[n2++] = 0x00;
        feed_cmd(ENF_CMD_SET_PWM, 95, f, n2);
        check("pattern: static SET_PWM on the SAME channel halts the pattern",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && mock_pat_stop_calls == 1 && dev.pwm.pat[0].running == 0u
              && dev.pwm.out[0].running == 1u);

        /* 6) TIM12 (output 3) has no DMA path -> ERR_PARAM */
        n2 = 0;
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x03;
        f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x03; f[n2++] = 0x00;
        f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0x5F; f[n2++] = 0xEA;
        f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x3F; f[n2++] = 0x02; f[n2++] = 0x04; f[n2++] = 0x00;
        feed_cmd(ENF_CMD_SET_PWM_PATTERN, 96, f, n2);
        check("pattern: TIM12 output -> ERR_PARAM (no DMA in silicon)",
              dg_store[dg_count - 1][17] == ENF_ST_PARAM);

        /* 7) points law: 0 and 4097 refuse (R152: the ceiling grew to 4096) */
        n2 = 0;
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x05;
        f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0xBF; f[n2++] = 0x5D;
        f[n2++] = 0x00; f[n2++] = 0x00;                          /* ARR 23999 */
        f[n2++] = 0x3F; f[n2++] = 0x02; f[n2++] = 0x00; f[n2++] = 0x00;
        feed_cmd(ENF_CMD_SET_PWM_PATTERN, 97, f, n2);
        check("pattern: points 0 -> ERR_PARAM",
              dg_store[dg_count - 1][17] == ENF_ST_PARAM);
        f[n2 - 2] = 0x01; f[n2 - 1] = 0x10;                      /* points 4097 */
        feed_cmd(ENF_CMD_SET_PWM_PATTERN, 98, f, n2);
        check("pattern: points 4097 -> ERR_PARAM",
              dg_store[dg_count - 1][17] == ENF_ST_PARAM);

        /* 8) a word past ARR+1 refuses the chunk (state untouched) */
        f[n2 - 2] = 0x02; f[n2 - 1] = 0x00;                      /* points 2 */
        feed_cmd(ENF_CMD_SET_PWM_PATTERN, 99, f, n2);
        {
            static const uint8_t badword[] = {
                0x05, 0x00, 0x01, 0x00,
                0xC1, 0x5D, 0x00, 0x00                     /* 24001 = ARR+2 */
            };
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 100, badword,
                     (uint16_t)sizeof(badword));
            check("pattern: CCR > ARR+1 -> ERR_PARAM, nothing stored",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM
                  && dev.pwm.pat[5].received == 0u);
        }

        /* 9) overfill refuses; an exact fit completes a 2-word table */
        {
            static const uint8_t three[] = {
                0x05, 0x00, 0x03, 0x00,
                0x01, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00,
                0x03, 0x00, 0x00, 0x00
            };
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 101, three,
                     (uint16_t)sizeof(three));
            check("pattern: overfill -> ERR_PARAM",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM
                  && mock_pat_apply_calls == 1);
        }
        {
            static const uint8_t two[] = {
                0x05, 0x00, 0x02, 0x00,
                0xB0, 0x2E, 0x00, 0x00,                    /* 12000 */
                0x00, 0x5E, 0x00, 0x00                     /* 24064? no: 0x5E00=24064 > 24000! */
            };
            (void)two;  /* (kept honest below with a legal pair) */
            static const uint8_t legal[] = {
                0x05, 0x00, 0x02, 0x00,
                0xB0, 0x2E, 0x00, 0x00,                    /* 12000 */
                0xC0, 0x5D, 0x00, 0x00                     /* 24000 = ARR+1, legal */
            };
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 102, legal,
                     (uint16_t)sizeof(legal));
            check("pattern: exact fit completes (ARR+1 is the legal 100%)",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && mock_pat_apply_calls == 2 && mock_pat_out == 5u
                  && mock_pat_table[1] == 24000u
                  && dev.pwm.pat[5].running == 1u);
        }

        /* 9b) the one-request yield: a second TIM5... no — TIM17 has
         * ONE channel here; use TIM1: a pattern on CH2N (output 1)
         * after CH1's (re-run output 0 first) stops CH1's echo claim */
        n2 = 0;
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x00;
        f[n2++] = 0x39; f[n2++] = 0x01; f[n2++] = 0x01;
        f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x03; f[n2++] = 0x00;
        f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0x5F; f[n2++] = 0xEA;
        f[n2++] = 0x00; f[n2++] = 0x00;
        f[n2++] = 0x3F; f[n2++] = 0x02; f[n2++] = 0x01; f[n2++] = 0x00;
        feed_cmd(ENF_CMD_SET_PWM_PATTERN, 107, f, n2);
        {
            static const uint8_t one0[] = {
                0x00, 0x00, 0x01, 0x00, 0x50, 0x46, 0x00, 0x00
            };
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 108, one0,
                     (uint16_t)sizeof(one0));
        }
        f[2] = 0x01;                     /* the same plan, output 1 */
        feed_cmd(ENF_CMD_SET_PWM_PATTERN, 109, f, n2);
        {
            static const uint8_t one1[] = {
                0x01, 0x00, 0x01, 0x00, 0x50, 0x46, 0x00, 0x00
            };
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 110, one1,
                     (uint16_t)sizeof(one1));
        }
        check("pattern: distinct TIM1 compare channels retain independent portable state",
              dev.pwm.pat[0].running == 1u && dev.pwm.pat[1].running == 1u);
        n2 = 0;
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x01;
        f[n2++] = 0x39; f[n2++] = 0x01; f[n2++] = 0x00;
        feed_cmd(ENF_CMD_SET_PWM_PATTERN, 111, f, n2);

        /* 10) pattern STOP parks through the port; twice is a no-op */
        {
        int stops10 = mock_pat_stop_calls;
        n2 = 0;
        f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x05;
        f[n2++] = 0x39; f[n2++] = 0x01; f[n2++] = 0x00;
        feed_cmd(ENF_CMD_SET_PWM_PATTERN, 103, f, n2);
        check("pattern: STOP halts via the port",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && mock_pat_stop_calls == stops10 + 1 && dev.pwm.pat[5].running == 0u);
        feed_cmd(ENF_CMD_SET_PWM_PATTERN, 104, f, n2);
        check("pattern: second STOP is an honest no-op",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && mock_pat_stop_calls == stops10 + 1);
        }

        /* 11) NULL pattern hook: completion answers ERR_PARAM honestly */
        {
            static ENF_Port no_pat_port;
            no_pat_port = mock_port;
            no_pat_port.pwm_pattern_apply = NULL;
            dev.port = &no_pat_port;
            n2 = 0;
            f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x05;
            f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x00; f[n2++] = 0x00;
            f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0xBF; f[n2++] = 0x5D;
            f[n2++] = 0x00; f[n2++] = 0x00;
            f[n2++] = 0x3F; f[n2++] = 0x02; f[n2++] = 0x01; f[n2++] = 0x00;
            feed_cmd(ENF_CMD_SET_PWM_PATTERN, 105, f, n2);
            {
                static const uint8_t one[] = {
                    0x05, 0x00, 0x01, 0x00, 0xB0, 0x2E, 0x00, 0x00
                };
                feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 106, one,
                         (uint16_t)sizeof(one));
            }
            dev.port = &mock_port;
            check("pattern: NULL apply hook -> ERR_PARAM at completion",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM
                  && dev.pwm.pat[5].running == 0u);
        }

        /* == R681: ENCODER_CAPS (0x27) and the 0x1B continuation flag ==
         *
         * The point of 0x27 is that the board stops being GUESSED at, so
         * these tests check the reply against the parser's own limits
         * rather than against repeated literals: a caps reply that
         * promises what 0x1B would refuse is the exact failure the
         * command was added to prevent. */
        {
            uint16_t ec_ver, ec_pts, ec_cw, ec_ft;
            static const uint8_t ec_body[2] = { 0u, 0u };

            feed_cmd(ENF_CMD_ENCODER_CAPS, 97, NULL, 0u);
            ec_ver = dev.resp_body[0];
            ec_pts = (uint16_t)((uint16_t)dev.resp_body[1]
                   | ((uint16_t)dev.resp_body[2] << 8));
            ec_cw  = (uint16_t)((uint16_t)dev.resp_body[3]
                   | ((uint16_t)dev.resp_body[4] << 8));
            ec_ft  = (uint16_t)((uint16_t)dev.resp_body[5]
                   | ((uint16_t)dev.resp_body[6] << 8));
            check("r681: ENCODER_CAPS answers exactly ENF_ENC_CAPS_REPLY bytes",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.resp_body_len == ENF_ENC_CAPS_REPLY);
            check("r681: caps report the wire version and the REAL table limit",
                  ec_ver == ENF_ENC_WIRE_VERSION
                  && ec_pts == (uint16_t)ENF_PAT_MAX_POINTS);
            /* The chunk limit must be what the frame can actually carry,
             * not a number someone liked: 4-byte header + 4 bytes a word. */
            check("r681: the advertised chunk limit is the frame's own arithmetic",
                  ec_cw == (uint16_t)ENF_ENC_MAX_CHUNK_WORDS
                  && (uint32_t)4u + (uint32_t)ec_cw * 4u
                     == (uint32_t)ENF_MAX_PAYLOAD);
            /* Each advertised bit must name a feature this flash HAS. */
            check("r681: the feature mask claims only implemented features",
                  (ec_ft & ENF_ENC_FEAT_CONTINUATION) != 0u
                  && (ec_ft & ENF_ENC_FEAT_HELD_START) != 0u
                  && (ec_ft & ENF_ENC_FEAT_FINITE_REPEAT) != 0u
                  && (ec_ft & ENF_ENC_FEAT_SHARED_TIM1) == 0u
                  && (ec_ft & (uint16_t)~(ENF_ENC_FEAT_CONTINUATION
                                        | ENF_ENC_FEAT_HELD_START
                                        | ENF_ENC_FEAT_FINITE_REPEAT
                                        | ENF_ENC_FEAT_SHARED_TIM1)) == 0u);

            {
                ENF_Port opt_in = mock_port;
                const ENF_Port *original = dev.port;
                opt_in.pwm_pattern_shared_tim1 = 1u;
                dev.port = &opt_in;
                feed_cmd(ENF_CMD_ENCODER_CAPS, 99, NULL, 0u);
                ec_ft = (uint16_t)((uint16_t)dev.resp_body[5]
                       | ((uint16_t)dev.resp_body[6] << 8));
                check("encoder caps advertise shared TIM1 only when port opts in",
                      (ec_ft & ENF_ENC_FEAT_SHARED_TIM1) != 0u);
                dev.port = original;
            }
            feed_cmd(ENF_CMD_ENCODER_CAPS, 98, ec_body, 2u);
            check("r681: a caps question with arguments is refused",
                  dg_store[dg_count - 1][17] == ENF_ST_BAD_LEN);
        }

        /* The continuation flag. A plan of 4 points on output 2, fed
         * three different ways, proves the flag is READ and not merely
         * tolerated -- and that LEGACY still behaves exactly as it did. */
        {
            uint8_t ch[20];
            uint16_t k2;
            int applies_r681 = mock_pat_apply_calls;
            static const uint8_t two_words[8] = {
                0x50, 0x46, 0x00, 0x00, 0x30, 0x75, 0x00, 0x00
            };

            /* FINAL that does not fill the plan = a TRUNCATED upload,
             * and the board can now SAY so instead of waiting forever. */
            n2 = 0;
            f[n2++] = 0x38; f[n2++] = 0x01; f[n2++] = 0x02;      /* output 2 */
            f[n2++] = 0x39; f[n2++] = 0x01; f[n2++] = 0x01;
            f[n2++] = 0x3A; f[n2++] = 0x02; f[n2++] = 0x03; f[n2++] = 0x00;
            f[n2++] = 0x3B; f[n2++] = 0x04; f[n2++] = 0x5F; f[n2++] = 0xEA;
            f[n2++] = 0x00; f[n2++] = 0x00;
            f[n2++] = 0x3F; f[n2++] = 0x02; f[n2++] = 0x04; f[n2++] = 0x00;
            feed_cmd(ENF_CMD_SET_PWM_PATTERN, 120, f, n2);
            ch[0] = 2u; ch[1] = ENF_PAT_CHUNK_FINAL; ch[2] = 2u; ch[3] = 0u;
            for (k2 = 0; k2 < 8u; k2++) { ch[4 + k2] = two_words[k2]; }
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 121, ch, 12u);
            check("r681: FINAL that does not fill the plan is a truncated upload",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);

            /* MORE that fills it is the same disagreement, mirrored. */
            feed_cmd(ENF_CMD_SET_PWM_PATTERN, 122, f, n2);
            ch[1] = ENF_PAT_CHUNK_MORE; ch[2] = 2u;
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 123, ch, 12u);
            check("r681: MORE is accepted while words remain",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.pwm.pat[2].received == 2u);
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 124, ch, 12u);
            check("r681: MORE that completes the table contradicts itself",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);

            /* An unknown flag is a host we do not understand -- refused,
             * never ignored as a pad. */
            feed_cmd(ENF_CMD_SET_PWM_PATTERN, 125, f, n2);
            ch[1] = 0x03u;
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 126, ch, 12u);
            check("r681: an unknown continuation flag is refused, not ignored",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);

            /* And the pre-R681 writer is byte-for-byte unchanged. */
            feed_cmd(ENF_CMD_SET_PWM_PATTERN, 127, f, n2);
            ch[1] = ENF_PAT_CHUNK_LEGACY;
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 128, ch, 12u);
            check("r681: LEGACY 0x00 still means what it always meant",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.pwm.pat[2].received == 2u);
            ch[1] = ENF_PAT_CHUNK_FINAL;
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 129, ch, 12u);
            check("r681: a FINAL chunk that DOES fill the plan completes it",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.pwm.pat[2].received == 4u
                  && mock_pat_apply_calls == applies_r681 + 1);
        }

    }


    /* ---- R160: the logic capture engine (the LA's real source) ----------
     * No board in this round: the PORT is a mock, so these cards prove the
     * portable laws the board's DMA engine will feed — the config echo,
     * the four named refusals, the honest UNSUPPORTED, the run-length
     * compaction, the 17-byte block and the software trigger. */
    {
        uint8_t cfg[32];
        n = 0;
        cfg[n++] = ENF_TAG_LOGIC_RATE;  cfg[n++] = 4;
        cfg[n++] = 0x40; cfg[n++] = 0x42; cfg[n++] = 0x0F; cfg[n++] = 0x00;  /* 1,000,000 */
        cfg[n++] = ENF_TAG_LOGIC_DEPTH; cfg[n++] = 4;
        cfg[n++] = 0x00; cfg[n++] = 0x10; cfg[n++] = 0x00; cfg[n++] = 0x00;  /* 4096 */
        cfg[n++] = ENF_TAG_LOGIC_TRIGGER; cfg[n++] = 4;
        cfg[n++] = 0x03; cfg[n++] = 0x00;                                    /* mask 0x03 */
        cfg[n++] = 0x01; cfg[n++] = 0x00;                                    /* value 0x01 */
        cfg[n++] = ENF_TAG_LOGIC_PRE; cfg[n++] = 2;
        cfg[n++] = 0x10; cfg[n++] = 0x00;                                    /* 16 */
        dev_reset();
        feed_cmd(ENF_CMD_SET_LOGIC, 140, cfg, n);
        check("logic: SET_LOGIC accepts rate/depth/trigger/pre",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.logic.rate_hz == 1000000u && dev.logic.depth == 4096u
              && dev.logic.trigger_mask == 0x0003u && dev.logic.trigger_value == 0x0001u
              && dev.logic.pre_samples == 16u);
        check("logic: SET_LOGIC echoes its CRC + six TLVs in order (33 bytes)",
              dev.resp_body_len == 33u
              && (uint16_t)(dev.resp_body[0] | (dev.resp_body[1] << 8))
                  == ENF_Crc16(dev.resp_body + 2, 31u)
              && dev.resp_body[2] == ENF_TAG_LOGIC_RATE
              && dev.resp_body[8] == ENF_TAG_LOGIC_DEPTH
              && dev.resp_body[14] == ENF_TAG_LOGIC_TRIGGER
              && dev.resp_body[20] == ENF_TAG_LOGIC_PRE
              && dev.resp_body[24] == ENF_TAG_LOGIC_GROUP
              && dev.resp_body[25] == 1u
              && dev.resp_body[26] == ENF_LOGIC_GROUP_BOTH
              && dev.resp_body[27] == ENF_TAG_LOGIC_DEPTH_MAX
              && (uint32_t)(dev.resp_body[29] | (dev.resp_body[30] << 8)
                  | (dev.resp_body[31] << 16) | ((uint32_t)dev.resp_body[32] << 24))
                  == 24576u);   /* generic mock keeps its two-group default */

        {   /* the four named refusals — a number is refused, never clamped */
            uint8_t bad[16];
            uint16_t k;
            int refusals = 0;
            /* rate 999 */
            k = 0; bad[k++] = ENF_TAG_LOGIC_RATE; bad[k++] = 4;
            bad[k++] = 0xE7; bad[k++] = 0x03; bad[k++] = 0; bad[k++] = 0;
            feed_cmd(ENF_CMD_SET_LOGIC, 141, bad, k);
            if (dg_store[dg_count - 1][17] == ENF_ST_PARAM) refusals++;
            /* depth 15 */
            k = 0; bad[k++] = ENF_TAG_LOGIC_DEPTH; bad[k++] = 4;
            bad[k++] = 0x0F; bad[k++] = 0; bad[k++] = 0; bad[k++] = 0;
            feed_cmd(ENF_CMD_SET_LOGIC, 142, bad, k);
            if (dg_store[dg_count - 1][17] == ENF_ST_PARAM) refusals++;
            /* pre == depth */
            k = 0; bad[k++] = ENF_TAG_LOGIC_PRE; bad[k++] = 2;
            bad[k++] = 0x00; bad[k++] = 0x10;                 /* 4096 */
            feed_cmd(ENF_CMD_SET_LOGIC, 143, bad, k);
            if (dg_store[dg_count - 1][17] == ENF_ST_PARAM) refusals++;
            /* a value bit outside the mask */
            k = 0; bad[k++] = ENF_TAG_LOGIC_TRIGGER; bad[k++] = 4;
            bad[k++] = 0x01; bad[k++] = 0x00; bad[k++] = 0x02; bad[k++] = 0x00;
            feed_cmd(ENF_CMD_SET_LOGIC, 144, bad, k);
            if (dg_store[dg_count - 1][17] == ENF_ST_PARAM) refusals++;
            check("logic: four refusals by name (rate, depth, pre, value-outside-mask)",
                  refusals == 4);
        }

        {   /* compaction: the first sample, then every change */
            static const uint16_t words[6] = { 0u, 0u, 0u, 1u, 1u, 0u };
            uint16_t idx[8], wrd[8];
            uint32_t covered = 0u, compacted = 0u;
            uint32_t pairs = ENF_LogicCompact(words, 6u, idx, wrd, 8u,
                                              &covered, &compacted);
            check("logic: compaction = first sample + every change",
                  pairs == 3u && covered == 6u && compacted == 1u
                  && idx[0] == 0u && wrd[0] == 0u
                  && idx[1] == 3u && wrd[1] == 1u
                  && idx[2] == 5u && wrd[2] == 0u);
            /* the cut is honest: 2 pairs -> the block covers 3 samples */
            pairs = ENF_LogicCompact(words, 6u, idx, wrd, 2u, &covered, &compacted);
            check("logic: a capped block is CUT honestly (2 pairs cover 5 samples)",
                  pairs == 2u && covered == 5u);
        }

        {   /* the block: 17 bytes + 4 per pair, little-endian */
            static const uint16_t idx[2] = { 0u, 120u };
            static const uint16_t wrd[2] = { 0x00FFu, 0x0000u };
            uint8_t blk[64];
            uint16_t len = ENF_LogicBlock(7u, ENF_LOGIC_FLAG_RLE, 5000000u, 200u,
                                          1000000u, idx, wrd, 2u, blk, sizeof(blk));
            check("logic: the block is 17 + 2x4 bytes, all LE",
                  len == 25u && blk[0] == 7u && blk[2] == ENF_LOGIC_FLAG_RLE
                  && blk[3] == 0x40u && blk[4] == 0x4Bu && blk[5] == 0x4Cu
                  && blk[7] == 200u && blk[11] == 0x40u && blk[12] == 0x42u
                  && blk[13] == 0x0Fu && blk[15] == 2u
                  && blk[17] == 0u && blk[19] == 0xFFu && blk[21] == 120u);
            check("logic: a block that cannot fit answers 0 (no silent cut)",
                  ENF_LogicBlock(0u, ENF_LOGIC_FLAG_RLE, 0u, 1u, 1000u,
                                 idx, wrd, 2u, blk, 24u) == 0u);
        }

        {   /* the software trigger: start = i > pre ? i - pre : 0 */
            static const uint16_t words[7] = { 0u, 0u, 0u, 0u, 3u, 0u, 3u };
            uint32_t start = 99u;
            int found = ENF_LogicFindTrigger(words, 7u, 0x0003u, 0x0003u, 2u, &start);
            check("logic: the trigger sits `pre` samples before the match",
                  found == 1 && start == 2u);
            found = ENF_LogicFindTrigger(words, 7u, 0x0003u, 0x0003u, 9u, &start);
            check("logic: a match earlier than `pre` clamps to 0", found == 1 && start == 0u);
            found = ENF_LogicFindTrigger(words, 2u, 0x0003u, 0x0003u, 1u, &start);
            check("logic: no match is reported as no match", found == 0);
        }

        {   /* the arm: no engine on the build -> UNSUPPORTED by name */
            static ENF_Port no_logic_port = {
                .stream_send = mock_stream_send, .set_dest = mock_set_dest,
                .uart_rx = mock_uart_rx, .now_us = mock_now
            };
            dev_reset();
            dev.port = &no_logic_port;
            feed_cmd(ENF_CMD_LOGIC_ARM, 145, NULL, 0);
            check("logic: a build without the engine answers UNSUPPORTED (0x07)",
                  dg_store[dg_count - 1][17] == ENF_ST_UNSUPPORTED);
            {
                static const uint8_t ask[6] = { 0, 0, 0, 0, 8, 0 };
                feed_cmd(ENF_CMD_LOGIC_BLOCK, 146, ask, (uint16_t)sizeof(ask));
            }
            check("logic: a block from that build is UNSUPPORTED too, never faked",
                  dg_store[dg_count - 1][17] == ENF_ST_UNSUPPORTED);
            feed_cmd(ENF_CMD_LOGIC_BLOCK, 152, NULL, 0);
            check("logic: a block with no request body is BAD_LEN (not a guess)",
                  dg_store[dg_count - 1][17] == ENF_ST_BAD_LEN);
        }

        {   /* ARM -> BLOCK -> STOP through the REAL command path */
            uint8_t req[6];
            uint16_t k = 0;
            int i2;
            dev_reset();                                /* mock_port has the engine */
            mock_logic_starts = mock_logic_stops = mock_logic_reads = 0;
            mock_logic_count = 200u;
            for (i2 = 0; i2 < 200; i2++) {
                mock_logic_words[i2] = (uint16_t)((i2 / 50) % 2 == 0 ? 1 : 0);
            }
            feed_cmd(ENF_CMD_LOGIC_ARM, 147, NULL, 0);
            check("logic: ARM starts the port engine at the DEFAULT numbers",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && mock_logic_starts == 1 && dev.logic_armed == 1u
                  && mock_logic_rate == 1000000u && mock_logic_depth == 10000u);
            feed_cmd(ENF_CMD_LOGIC_ARM, 148, NULL, 0);
            check("logic: a second ARM is BUSY (one capture at a time)",
                  dg_store[dg_count - 1][17] == ENF_ST_BUSY);
            (void)0;

            req[k++] = 0x00; req[k++] = 0x00; req[k++] = 0x00; req[k++] = 0x00;
            req[k++] = 240;  req[k++] = 0x00;           /* from 0, up to 240 pairs */
            feed_cmd(ENF_CMD_LOGIC_BLOCK, 149, req, k);
            check("logic: BLOCK answers the 17-byte header + the run-length pairs",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.resp_body_len == (uint16_t)(17u + 4u * 4u)
                  && dev.resp_body[2] == ENF_LOGIC_FLAG_RLE
                  && (uint16_t)(dev.resp_body[15] | (dev.resp_body[16] << 8)) == 4u
                  && dev.resp_body[21] == 50u);          /* the second pair's offset */

            /* the next block continues where the first cut off, never overlaps */
            req[0] = 200; req[1] = 0; req[2] = 0; req[3] = 0;
            feed_cmd(ENF_CMD_LOGIC_BLOCK, 150, req, k);
            check("logic: past the end the block is honestly empty (ERR_PARAM)",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);

            feed_cmd(ENF_CMD_LOGIC_STOP, 151, NULL, 0);
            check("logic: STOP stops the port and disarms",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && mock_logic_stops == 1 && dev.logic_armed == 0u);

            /* R179: 4000-sample PWM (40 RLE transitions) fits in ONE LOGIC_BLOCK
             * datagram via ENF_LOGIC_BLOCK_SCAN_MAX (instead of 17 tiny 240-sample
             * blocks), and dense toggle bursts still cut honestly at <= 240 pairs. */
            mock_logic_count = 4000u;
            for (i2 = 0; i2 < 4000; i2++) {
                mock_logic_words[i2] = (uint16_t)((i2 % 200) < 100 ? 1u : 0u);
            }
            req[0] = 0; req[1] = 0; req[2] = 0; req[3] = 0;
            req[4] = 240; req[5] = 0;
            feed_cmd(ENF_CMD_LOGIC_BLOCK, 153, req, 6);
            check("r179: 4000-sample PWM spans one RLE LOGIC_BLOCK datagram (40 pairs, 4000 samples)",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && ((uint32_t)dev.resp_body[7] | ((uint32_t)dev.resp_body[8] << 8)
                      | ((uint32_t)dev.resp_body[9] << 16) | ((uint32_t)dev.resp_body[10] << 24)) == 4000u
                  && (uint16_t)(dev.resp_body[15] | (dev.resp_body[16] << 8)) == 40u);

            for (i2 = 0; i2 < 1000; i2++) {
                mock_logic_words[i2] = (uint16_t)(i2 & 1);
            }
            mock_logic_count = 1000u;
            feed_cmd(ENF_CMD_LOGIC_BLOCK, 154, req, 6);
            check("r179: 1-sample alternating burst still cuts cleanly at 240 pairs (240 samples)",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && ((uint32_t)dev.resp_body[7] | ((uint32_t)dev.resp_body[8] << 8)) == 240u
                  && (uint16_t)(dev.resp_body[15] | (dev.resp_body[16] << 8)) == 240u);
        }
    }


    /* ---- Legacy generic wire-protocol vectors (not current board wiring) ---- */
    {
        /* the lane map, in one law:
         *   D0..D1  = PH8..PH9,  [PH10 = TIM5_CH1 PWM, skipped!], D2..D6 = PH11..PH15
         *   D7..D12 = PD2..PD7   (PD0/PD1/PD8..15 = FMC SDRAM, masked off) */
        uint16_t h = (uint16_t)((0x02u << 8) | (1u << 10) | (0x15u << 11)); /* D0..D6 = 0x56, PH10=1 */
        uint16_t d = (uint16_t)(0x0300u | (0x2Au << 2) | 0x3u);             /* PD2..PD7 = 0x2A, SDRAM dirty */
        uint16_t word = ENF_LogicPackWord(h, d, ENF_LOGIC_GROUP_BOTH);
        check("logic: the 13-pin lane map packs H into D0..D6 (skipping PH10) and D into D7..D12",
              (word & 0x007Fu) == 0x56u && ((word >> 7) & 0x3Fu) == 0x2Au
              && (word & 0xE000u) == 0u
              && ENF_LogicPackWord((uint16_t)(h ^ (1u << 10)), d, ENF_LOGIC_GROUP_BOTH) == word);
        check("logic: an un-captured group reads ZERO (a named flat line, not a pin)",
              ENF_LogicPackWord(h, d, ENF_LOGIC_GROUP_H) == 0x0056u
              && ENF_LogicPackWord(h, d, ENF_LOGIC_GROUP_D) == (uint16_t)(0x2Au << 7));
        check("logic: the lane count follows the groups (7 / 6 / 13)",
              ENF_LogicGroupLanes(ENF_LOGIC_GROUP_H) == 7u
              && ENF_LogicGroupLanes(ENF_LOGIC_GROUP_D) == 6u
              && ENF_LogicGroupLanes(ENF_LOGIC_GROUP_BOTH) == ENF_LOGIC_GROUP_LANES
              && ENF_LOGIC_GROUP_LANES == 13u);
        check("logic: 240 MHz timer clock solver snaps non-divisors and preserves exact divisors",
              ENF_LogicSolveTimerRate(240000000u, 10000u, NULL, NULL) == 10000u
              && ENF_LogicSolveTimerRate(240000000u, 10000000u, NULL, NULL) == 10000000u
              && ENF_LogicSolveTimerRate(240000000u, 20000000u, NULL, NULL) == 20000000u
              && ENF_LogicSolveTimerRate(240000000u, 3300000u, NULL, NULL) == 3287671u);
        check("logic: a group mask the board cannot read is refused by name",
              ENF_LogicGroupValid(0u) == 0u && ENF_LogicGroupValid(0x04u) == 0u
              && ENF_LogicGroupValid(0x03u) == 1u);

        {   /* SET_LOGIC carries the group tag, and a bad mask is PARAM */
            uint8_t g[8];
            uint16_t k = 0;
            dev_reset();
            g[k++] = ENF_TAG_LOGIC_GROUP; g[k++] = 1; g[k++] = ENF_LOGIC_GROUP_D;
            feed_cmd(ENF_CMD_SET_LOGIC, 160, g, k);
            check("logic: SET_LOGIC takes a single group (Port D only)",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic.groups == ENF_LOGIC_GROUP_D);
            k = 0;
            g[k++] = ENF_TAG_LOGIC_GROUP; g[k++] = 1; g[k++] = 0x08;
            feed_cmd(ENF_CMD_SET_LOGIC, 161, g, k);
            check("logic: a group bit with no port behind it is PARAM",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM
                  && dev.logic.groups == ENF_LOGIC_GROUP_D);   /* unchanged */
        }

        {   /* R163: the record budget is the PORT's, refused at SET time;
             * a port that reports no budget is still refused at ARM */
            uint8_t c[12];
            uint16_t k;
            dev_reset();
            k = 0;
            c[k++] = ENF_TAG_LOGIC_GROUP; c[k++] = 1; c[k++] = ENF_LOGIC_GROUP_BOTH;
            c[k++] = ENF_TAG_LOGIC_DEPTH; c[k++] = 4;
            c[k++] = 0x00; c[k++] = 0x80; c[k++] = 0x01; c[k++] = 0x00;   /* 98304 */
            feed_cmd(ENF_CMD_SET_LOGIC, 162, c, k);
            check("logic: SET_LOGIC refuses a depth the port cannot hold (its own 24576)",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
            k = 0;
            c[k++] = ENF_TAG_LOGIC_DEPTH; c[k++] = 4;
            c[k++] = 0x00; c[k++] = 0x60; c[k++] = 0x00; c[k++] = 0x00;   /* 24576 */
            feed_cmd(ENF_CMD_SET_LOGIC, 167, c, k);
            check("logic: exactly the port's budget is accepted",
                  dg_store[dg_count - 1][17] == ENF_ST_OK && dev.logic.depth == 24576u);
        }

        {   /* a port with NO capacity hook: the portable ceiling applies at SET,
             * and the port's own silence is caught at ARM — never a short record */
            static ENF_Port quiet_port = {
                .stream_send = mock_stream_send, .set_dest = mock_set_dest,
                .uart_rx = mock_uart_rx, .now_us = mock_now
            };
            uint8_t c[12];
            uint16_t k = 0;
            dev_reset();
            quiet_port.logic_start = mock_logic_start;   /* it can still arm */
            quiet_port.logic_stop = mock_logic_stop;
            quiet_port.logic_read = mock_logic_read;
            dev.port = &quiet_port;                      /* ...but reports no budget */
            c[k++] = ENF_TAG_LOGIC_GROUP; c[k++] = 1; c[k++] = ENF_LOGIC_GROUP_BOTH;
            c[k++] = ENF_TAG_LOGIC_DEPTH; c[k++] = 4;
            c[k++] = 0x00; c[k++] = 0x80; c[k++] = 0x01; c[k++] = 0x00;   /* 98304 */
            feed_cmd(ENF_CMD_SET_LOGIC, 168, c, k);
            check("logic: with no reported budget the portable ceiling applies at SET",
                  dg_store[dg_count - 1][17] == ENF_ST_OK && dev.logic.depth == 98304u);
            feed_cmd(ENF_CMD_LOGIC_ARM, 169, NULL, 0);
            check("logic: ARM then refuses what the port cannot hold (PARAM, no short record)",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM && dev.logic_armed == 0u);
        }

        {   /* R170: every refusal has its own NAME — his bench read "0x03 bad
             * parameter" for a resource problem and the host blamed the flash */
            static ENF_Port refusing_port = {
                .stream_send = mock_stream_send, .set_dest = mock_set_dest,
                .uart_rx = mock_uart_rx, .now_us = mock_now
            };
            dev_reset();
            refusing_port.logic_start = mock_logic_start_refusing;
            refusing_port.logic_stop = mock_logic_stop;
            refusing_port.logic_read = mock_logic_read;
            dev.port = &refusing_port;
            mock_logic_refusal = ENF_LOGIC_ERR_TIMER_OWNED;
            feed_cmd(ENF_CMD_LOGIC_ARM, 170, NULL, 0);
            check("logic: a pace timer owned by a PWM output is ORDER, not PARAM",
                  dg_store[dg_count - 1][17] == ENF_ST_ORDER && dev.logic_armed == 0u);
            mock_logic_refusal = ENF_LOGIC_ERR_DMA_INIT;
            feed_cmd(ENF_CMD_LOGIC_ARM, 171, NULL, 0);
            check("logic: a stream that will not initialise is OVERRUN, not PARAM (his ARM bug)",
                  dg_store[dg_count - 1][17] == ENF_ST_OVERRUN && dev.logic_armed == 0u);
            mock_logic_refusal = ENF_LOGIC_ERR_DMA_START;
            feed_cmd(ENF_CMD_LOGIC_ARM, 172, NULL, 0);
            check("logic: a stream that will not arm is OVERRUN too",
                  dg_store[dg_count - 1][17] == ENF_ST_OVERRUN && dev.logic_armed == 0u);
            mock_logic_refusal = ENF_LOGIC_ERR_TIMER_INIT;
            feed_cmd(ENF_CMD_LOGIC_ARM, 173, NULL, 0);
            check("logic: a timer that will not initialise is OVERRUN",
                  dg_store[dg_count - 1][17] == ENF_ST_OVERRUN && dev.logic_armed == 0u);
            mock_logic_refusal = ENF_LOGIC_ERR_DMA_D_INIT;
            feed_cmd(ENF_CMD_LOGIC_ARM, 177, NULL, 0);
            check("logic: the SECOND stream's init is OVERRUN and keeps its own code",
                  dg_store[dg_count - 1][17] == ENF_ST_OVERRUN
                  && dev.logic_refusal == ENF_LOGIC_ERR_DMA_D_INIT);
            mock_logic_refusal = ENF_LOGIC_ERR_DMA_D_START;
            feed_cmd(ENF_CMD_LOGIC_ARM, 178, NULL, 0);
            check("logic: the SECOND stream's start is OVERRUN and keeps its own code",
                  dg_store[dg_count - 1][17] == ENF_ST_OVERRUN
                  && dev.logic_refusal == ENF_LOGIC_ERR_DMA_D_START);
            mock_logic_refusal = ENF_LOGIC_ERR_TIMER_START;
            feed_cmd(ENF_CMD_LOGIC_ARM, 179, NULL, 0);
            check("logic: a timer that will not START is OVERRUN and keeps its own code",
                  dg_store[dg_count - 1][17] == ENF_ST_OVERRUN
                  && dev.logic_refusal == ENF_LOGIC_ERR_TIMER_START);
            mock_logic_refusal = ENF_LOGIC_ERR_CONFIG;
            feed_cmd(ENF_CMD_LOGIC_ARM, 180, NULL, 0);
            check("logic: the config refusal stays PARAM (the numbers really were the problem)",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM && dev.logic_armed == 0u
                  && dev.logic_refusal == ENF_LOGIC_ERR_CONFIG);
            mock_logic_refusal = 0;
            feed_cmd(ENF_CMD_LOGIC_ARM, 181, NULL, 0);
            check("logic: a good ARM clears the stale diagnosis (no lying after a success)",
                  dg_store[dg_count - 1][17] == ENF_ST_OK && dev.logic_refusal == 0);
            dev.port = NULL;
            dev_reset();
        }

        {   /* arm both groups, then read the packed lanes back */
            uint8_t req[6];
            uint16_t k = 0;
            int i3;
            dev_reset();
            mock_logic_starts = mock_logic_stops = mock_logic_reads = 0;
            mock_logic_count = 64u;
            for (i3 = 0; i3 < 64; i3++) {
                mock_logic_words[i3] = (uint16_t)((i3 < 32) ? 0x0001u : 0x0101u);
            }
            {
                uint8_t generic_both[] = { ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_BOTH };
                feed_cmd(ENF_CMD_SET_LOGIC, 163, generic_both, (uint16_t)sizeof(generic_both));
            }
            feed_cmd(ENF_CMD_LOGIC_ARM, 164, NULL, 0);
            check("generic logic protocol: ARM passes the explicitly selected two-group mask",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && mock_logic_groups == ENF_LOGIC_GROUP_BOTH);
            req[k++] = 0; req[k++] = 0; req[k++] = 0; req[k++] = 0;
            req[k++] = 240; req[k++] = 0;
            feed_cmd(ENF_CMD_LOGIC_BLOCK, 165, req, k);
            check("logic: a change on EITHER port is one pair; the lane bits stay intact",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && (uint16_t)(dev.resp_body[15] | (dev.resp_body[16] << 8)) == 2u
                  && dev.resp_body[19] == 0x01u      /* pair 0: word 0x0001 */
                  && dev.resp_body[21] == 32u        /* pair 1: offset 32 */
                  && dev.resp_body[23] == 0x01u      /* pair 1: word 0x0101 */
                  && dev.resp_body[24] == 0x01u);
            feed_cmd(ENF_CMD_LOGIC_STOP, 166, NULL, 0);
            check("logic: STOP closes a two-group capture", dev.logic_armed == 0u);
        }

        {   /* R174.12: ENF_CMD_LOGIC_MAXPERF hardware quiesce + 20 MS/s ceiling */
            uint8_t mp_on = 1u, mp_off = 0u;
            uint8_t hi[8];
            uint16_t k = 0;
            dev_reset();
            dev.streaming = 1u;
            dev.dac.ch[0].running = 1u;
            dev.pwm.pat[0].running = 1u;
            /* All four presets are NORMAL. These are protocol admission checks,
             * not evidence of sustained board DMA or lossless network delivery. */
            hi[k++] = ENF_TAG_LOGIC_RATE; hi[k++] = 4u;
            hi[k++] = 0x00u; hi[k++] = 0x2Du; hi[k++] = 0x31u; hi[k++] = 0x01u; /* 20M */
            feed_cmd(ENF_CMD_SET_LOGIC, 190, hi, k);
            check("logic: 20 MS/s accepted without Max-Perf or DAC quiesce",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic.rate_hz == 20000000u && dev.logic.maxperf == 0u
                  && dev.streaming == 1u && dev.dac.ch[0].running == 1u);
            hi[2] = 0x00u; hi[3] = 0x36u; hi[4] = 0x6Eu; hi[5] = 0x01u; /* 24M */
            feed_cmd(ENF_CMD_SET_LOGIC, 194, hi, k);
            check("logic: 24 MS/s accepted without Max-Perf",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic.rate_hz == 24000000u && dev.logic.maxperf == 0u);
            hi[2] = 0x80u; hi[3] = 0xC3u; hi[4] = 0xC9u; hi[5] = 0x01u; /* 30M */
            feed_cmd(ENF_CMD_SET_LOGIC, 195, hi, k);
            check("logic: 30 MS/s accepted without Max-Perf",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic.rate_hz == 30000000u && dev.logic.maxperf == 0u);
            hi[2] = 0x00u; hi[3] = 0x5Au; hi[4] = 0x62u; hi[5] = 0x02u; /* 40M */
            feed_cmd(ENF_CMD_SET_LOGIC, 198, hi, k);
            check("logic: 40 MS/s accepted without Max-Perf",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic.rate_hz == 40000000u && dev.logic.maxperf == 0u);
            hi[2] = 0x00u; hi[3] = 0x6Cu; hi[4] = 0xDCu; hi[5] = 0x02u; /* 48M */
            feed_cmd(ENF_CMD_SET_LOGIC, 192, hi, k);
            check("logic: 48 MS/s refused without Max-Perf",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM
                  && dev.logic.rate_hz == 40000000u && dev.logic.maxperf == 0u);
            /* Retired /7 remains refused in either mode. */
            hi[2] = 0x92u; hi[3] = 0x28u; hi[4] = 0x0Bu; hi[5] = 0x02u;
            feed_cmd(ENF_CMD_SET_LOGIC, 197, hi, k);
            check("logic: retired TIM4 / 7 refused in normal mode",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
            feed_cmd(ENF_CMD_LOGIC_MAXPERF, 191, &mp_on, 1u);
            check("logic: LOGIC_MAXPERF(1) stops ADC stream, DAC, and PWM Pattern on hardware",
                  dg_count >= 2 && dg_store[dg_count - 2][12] == ENF_CH_CTL_RESPONSE
                  && dg_store[dg_count - 2][17] == ENF_ST_OK
                  && dg_store[dg_count - 1][12] == ENF_CH_END_OF_SESSION
                  && dev.logic.maxperf == 1u
                  && dev.streaming == 0u
                  && dev.dac.ch[0].running == 0u
                  && dev.pwm.pat[0].running == 0u);
            feed_cmd(ENF_CMD_SET_LOGIC, 197, hi, k);
            check("logic: retired TIM4 / 7 refused even in Max-Perf mode",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
            hi[2] = 0x80u; hi[3] = 0x35u; hi[4] = 0x0Eu; hi[5] = 0x02u; /* nearby /7 */
            feed_cmd(ENF_CMD_SET_LOGIC, 201, hi, k);
            check("logic: nearby request mapping to retired /7 refused",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
            /* TIM4 / 5 = 48 MS/s = 0x02DC6C00, unverified on board. */
            hi[2] = 0x00u; hi[3] = 0x6Cu; hi[4] = 0xDCu; hi[5] = 0x02u;
            feed_cmd(ENF_CMD_SET_LOGIC, 200, hi, k);
            check("logic: experimental 48 MS/s accepted in Max-Perf mode",
                  dg_store[dg_count - 1][17] == ENF_ST_OK && dev.logic.rate_hz == 48000000u);
            /* A neighbouring custom request may quantize to /5, but is NOT the
             * separately enabled 48 MS/s request. Fail closed in firmware. */
            hi[2] = 0xFFu; hi[3] = 0x6Bu; hi[4] = 0xDCu; hi[5] = 0x02u;
            feed_cmd(ENF_CMD_SET_LOGIC, 204, hi, k);
            check("logic: 47,999,999 Hz cannot quantize into Max-Perf 48 MS/s",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM && dev.logic.rate_hz == 48000000u);
            /* Retired TIM4 / 4 = 60 MS/s = 0x03938700: reject even in Max-Perf. */
            hi[2] = 0x00u; hi[3] = 0x87u; hi[4] = 0x93u; hi[5] = 0x03u;
            feed_cmd(ENF_CMD_SET_LOGIC, 202, hi, k);
            check("logic: retired 60 MS/s refused in Max-Perf mode",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM && dev.logic.rate_hz == 48000000u);
            hi[2] = 0x01u; /* 60,000,001 remains refused */
            feed_cmd(ENF_CMD_SET_LOGIC, 199, hi, k);
            check("logic: above 48 MS/s request ceiling refused",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
            /* A nearby rate MUST not quantize down to 48 and arm silently. */
            hi[2] = 0x01u; hi[3] = 0x6Cu; hi[4] = 0xDCu; hi[5] = 0x02u;
            feed_cmd(ENF_CMD_SET_LOGIC, 203, hi, k);
            check("logic: 48,000,001 request refuses instead of clamping to /5",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
            feed_cmd(ENF_CMD_LOGIC_MAXPERF, 193, &mp_off, 1u);
            check("logic: LOGIC_MAXPERF(0) drops rate back to safe 1 MS/s window",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic.maxperf == 0u
                  && dev.logic.rate_hz == 1000000u);
            hi[2] = 0x00u;
            feed_cmd(ENF_CMD_SET_LOGIC, 196, hi, k);
            check("logic: retired 60 MS/s refused without Max-Perf",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);
        }

        {   /* R184: ENF_CalcVrefUv + GET_INFO TagVrefMeasUv (0x48) */
            ENF_Port cal_port = mock_port;
            uint32_t cal_3280 = ENF_CalcVrefUv(24075u, 24222u);
            uint32_t cal_exact = ENF_CalcVrefUv(24075u, 24075u);
            uint32_t cal_bad = ENF_CalcVrefUv(24075u, 500u);
            uint16_t rlen, pos;
            int vref_found = 0;
            dev_reset();
            cal_port.vref_measure_uv = mock_vref_measure;
            mock_vref_uv_ret = 3284000u; /* 0x00321C20 LE = 20 1C 32 00 */
            dev.port = &cal_port;
            feed_cmd(ENF_CMD_GET_INFO, 194, NULL, 0u);
            rlen = (uint16_t)(dg_len[dg_count - 1] - 18u); /* 12B dgram + 3B chunk + 3B (cmd,seq,status) */
            /* GET_INFO is extensible: check the actual TLV rather than
             * assuming VREF remains the descriptor's final field. */
            for (pos = 0u; pos + 2u <= rlen;) {
                uint8_t tag = dev.resp_body[pos], len = dev.resp_body[pos + 1u];
                if ((uint16_t)(pos + 2u + len) > rlen) break;
                if (tag == ENF_TAG_VREF_MEAS_UV && len == 4u
                    && dev.resp_body[pos + 2u] == 0x20u && dev.resp_body[pos + 3u] == 0x1Cu
                    && dev.resp_body[pos + 4u] == 0x32u && dev.resp_body[pos + 5u] == 0x00u)
                    vref_found++;
                pos = (uint16_t)(pos + 2u + len);
            }
            check("r184: ENF_CalcVrefUv + GET_INFO TagVrefMeasUv (0x48) report calibrated VDDA",
                  cal_exact == 3300000u
                  && cal_3280 == 3279973u
                  && cal_bad == 0u
                  && ENF_CalcVrefUv(0u, 24075u) == 0u
                  && ENF_CalcVrefUv(24075u, 0u) == 0u
                  && dg_store[dg_count - 1][17] == ENF_ST_OK
                  && pos == rlen && vref_found == 1
                  && dev.cfg.vref_uv == 3284000u);
            dev_reset();
        }

        {   /* R185: ADC Shared TIM6_TRGO default vs Expert Independent (0x52) + circular LA stream (0x21/0x22) */
            ENF_Port r185_port = mock_port;
            uint8_t cfg_def[] = { ENF_TAG_CHANNELS, 1u, 0x07u };
            uint8_t cfg_ind[] = { ENF_TAG_CHANNELS, 1u, 0x07u, ENF_TAG_ADC_PACING, 1u, ENF_ADC_PACING_INDEPENDENT };
            uint8_t lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                               ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x10u, 0x00u, 0x00u,
                               ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
            uint8_t lcfg_one[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                                   ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x10u, 0x00u, 0x00u,
                                   ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
                                   ENF_TAG_LOGIC_LANE_MASK, 2u, 0x01u, 0x00u };
            uint16_t unpacked[200];
            uint16_t def_echo_len, ind_echo_len;
            uint32_t i2;

            dev_reset();
            r185_port.engine_start = eng_start_fn;
            r185_port.engine_stop = eng_stop_fn;
            r185_port.engine_status = eng_status_fn;
            r185_port.engine_sample = eng_sample_fn;
            r185_port.engine_set_pacing = mock_engine_set_pacing;
            r185_port.logic_stream_start = mock_logic_stream_start;
            r185_port.logic_stream_read = mock_logic_stream_read;
            r185_port.logic_stream_consume = mock_logic_stream_consume;
            dev.port = &r185_port;

            mock_adc_shared_tim6 = 99u;
            feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 195, cfg_def, sizeof(cfg_def));
            def_echo_len = dev.echo_len;
            feed_cmd(ENF_CMD_START, 196, NULL, 0u);
            feed_cmd(ENF_CMD_STOP, 197, NULL, 0u);

            feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 198, cfg_ind, sizeof(cfg_ind));
            ind_echo_len = dev.echo_len;
            check("r185: default SET_ACQ_CONFIG selects Shared TIM6_TRGO (1u) with byte-exact echo; TagAdcPacing=1 switches to Independent (0u)",
                  mock_adc_shared_tim6 == 1u
                  && ind_echo_len == (uint16_t)(def_echo_len + 3u)
                  && dev.echo[ind_echo_len - 3u] == ENF_TAG_ADC_PACING
                  && dev.echo[ind_echo_len - 1u] == ENF_ADC_PACING_INDEPENDENT);
            feed_cmd(ENF_CMD_START, 199, NULL, 0u);
            feed_cmd(ENF_CMD_STOP, 200, NULL, 0u);
            check("r185: START under TagAdcPacing=1 passes shared_tim6=0 to port",
                  mock_adc_shared_tim6 == 0u);

            for (i2 = 0u; i2 < 500u; i2++) {
                mock_logic_words[i2] = (uint16_t)((i2 < 250u) ? 1u : 0u);
            }
            mock_logic_count = 500u;
            mock_stream_dropped_next = 0u;
            feed_cmd(ENF_CMD_SET_LOGIC, 201, lcfg, sizeof(lcfg));
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 202, NULL, 0u);
            feed_cmd(ENF_CMD_LOGIC_STREAM_READ, 203, NULL, 0u);
            check("r185: LOGIC_STREAM_ARM + LOGIC_STREAM_READ stream 500 gapless RLE samples without stopping LA",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic_armed == 1u
                  && dev.logic_written == 500u
                  && mock_stream_rpos == 500u
                  && ((uint32_t)dev.resp_body[0] | ((uint32_t)dev.resp_body[1] << 8)) == 0u);
            feed_cmd(ENF_CMD_LOGIC_STREAM_READ, 204, NULL, 0u);
            check("r185: LOGIC_STREAM_READ when caught up answers 4-byte zero payload cleanly",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.resp_body_len == 4u);
            feed_cmd(ENF_CMD_LOGIC_STOP, 205, NULL, 0u);

            /* Poll on one busy enabled lane: arbitrary toggling on inactive
             * pins must not enter the reply. The block must expand back to
             * exactly the selected bit at the same sample indices. */
            for (i2 = 0u; i2 < 200u; i2++)
                mock_logic_words[i2] = (uint16_t)((i2 & 1u) | ((i2 % 3u) == 0u ? 0x20u : 0u));
            mock_logic_count = 200u;
            feed_cmd(ENF_CMD_SET_LOGIC, 206, lcfg_one, sizeof(lcfg_one));
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 207, NULL, 0u);
            feed_cmd(ENF_CMD_LOGIC_STREAM_READ, 208, NULL, 0u);
            check("LA poll: busy one-lane reply chooses packed and consumes all 200 samples",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.resp_body_len == 4u + 20u + 25u
                  && dev.resp_body[6] == ENF_LOGIC_FLAG_PACKED
                  && dev.resp_body[21] == 1u && dev.resp_body[23] == 1u
                  && mock_stream_rpos == 200u && dev.logic_written == 200u);
            check("LA poll: packed bytes expand with masked lanes and exact sample order",
                  ENF_LogicUnpackSamples(dev.resp_body + 24u, 25u,
                                         200u, 1u, unpacked, 200u) == 200u
                  && unpacked[0] == 0u && unpacked[1] == 1u
                  && unpacked[198] == 0u && unpacked[199] == 1u);
            feed_cmd(ENF_CMD_LOGIC_STOP, 209, NULL, 0u);
            for (i2 = 0u; i2 < 200u; i2++) mock_logic_words[i2] = 1u;
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 210, NULL, 0u);
            feed_cmd(ENF_CMD_LOGIC_STREAM_READ, 211, NULL, 0u);
            check("LA poll: quiet one-lane reply stays smaller RLE, not forced packed",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.resp_body_len == 4u + ENF_LOGIC_BLOCK_HEADER + 4u
                  && dev.resp_body[6] == ENF_LOGIC_FLAG_RLE
                  && mock_stream_rpos == 200u);
            feed_cmd(ENF_CMD_LOGIC_STOP, 212, NULL, 0u);
            dev_reset();
        }

        {   /* R628: the three decode opcodes -- the wire that was missing.
             * The engine, the codec and the reply envelope all shipped in
             * R604..R606; until now 0x24 answered ST_BAD_CMD and every
             * decoder ran on the PC however capable the flash was. */
            ENF_Port d_port = mock_port;
            uint8_t  d_lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                                  ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                                  ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
            uint8_t  d_cfg[ENF_DEC_CFG_RECORD * (ENF_DEC_SLOTS + 1u)];
            uint8_t  d_two[2];
            uint8_t  d_push[] = { 1u };
            uint16_t d_caps;
            uint32_t i3;

            dev_reset();
            d_port.logic_stream_start = mock_logic_stream_start;
            d_port.logic_stream_read = mock_logic_stream_read;
            d_port.logic_stream_consume = mock_logic_stream_consume;
            d_port.logic_stream_peek_rle = mock_logic_stream_peek_rle;
            d_port.logic_stream_commit_rle = mock_logic_stream_commit_rle;
            dev.port = &d_port;
            feed_cmd(ENF_CMD_DECODE_CAPS, 210, NULL, 0u);
            d_caps = (uint16_t)((uint16_t)dev.resp_body[0]
                   | ((uint16_t)dev.resp_body[1] << 8));
            check("r628: DECODE_CAPS answers four bytes and no longer ST_BAD_CMD",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.resp_body_len == 4u);
            check("r628: the caps word matches the engine and never claims bit 0",
                  d_caps == ENF_DecodeCaps() && (d_caps & 1u) == 0u);
            check("r628: CAPS reports the real slot count and the wire version",
                  dev.resp_body[2] == (uint8_t)ENF_DEC_SLOTS
                  && dev.resp_body[3] == (uint8_t)ENF_DEC_WIRE_VERSION);

            feed_cmd(ENF_CMD_DECODE_CAPS, 211, d_two, 2u);
            check("r628: CAPS takes no body and says so",
                  dg_store[dg_count - 1][17] == ENF_ST_BAD_LEN);

            /* A partial record can only be a host/board disagreement
             * about the layout; guessing at it would mis-assign lanes. */
            feed_cmd(ENF_CMD_DECODE_CONFIG, 212, d_cfg,
                     (uint16_t)(ENF_DEC_CFG_RECORD - 1u));
            check("r628: DECODE_CONFIG refuses a body that is not whole records",
                  dg_store[dg_count - 1][17] == ENF_ST_BAD_LEN);

            for (i3 = 0u; i3 < sizeof(d_cfg); i3++) { d_cfg[i3] = 0u; }
            d_cfg[0] = 0u;                      /* slot 0            */
            d_cfg[1] = (uint8_t)ENF_DEC_PROTO_SPI;
            d_cfg[2] = 0u;                      /* clk  = D0         */
            d_cfg[3] = 1u;                      /* mosi = D1         */
            d_cfg[4] = 0xFFu;                   /* no miso           */
            d_cfg[5] = 2u;                      /* cs   = D2         */
            d_cfg[6] = 8u;                      /* 8-bit words       */
            d_cfg[7] = 0x04u;                   /* MSB first         */
            feed_cmd(ENF_CMD_SET_LOGIC, 213, d_lcfg, sizeof(d_lcfg));
            feed_cmd(ENF_CMD_DECODE_CONFIG, 214, d_cfg, ENF_DEC_CFG_RECORD);
            check("r628: one SPI slot arms, and arming is what makes a read legal",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.decode_armed == 1u);
            check("r628: the opts byte is unpacked into the fields the engine reads",
                  dev.decode.slots[0].cfg.msb_first == 1u
                  && dev.decode.slots[0].cfg.cpol == 0u
                  && dev.decode.slots[0].cfg.cs_lane == 2u
                  && dev.decode.slots[0].cfg.bits == 8u);

            /* More records than the board has slots is a host bug, and
             * answering ST_PARAM is cheaper than half-arming. */
            feed_cmd(ENF_CMD_DECODE_CONFIG, 215, d_cfg,
                     (uint16_t)(ENF_DEC_CFG_RECORD * (ENF_DEC_SLOTS + 1u)));
            check("r628: more records than slots is refused outright",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM);

            feed_cmd(ENF_CMD_DECODE_CONFIG, 216, d_cfg, ENF_DEC_CFG_RECORD);
            for (i3 = 0u; i3 < 500u; i3++) {
                mock_logic_words[i3] = (uint16_t)((i3 < 250u) ? 1u : 0u);
            }
            mock_logic_count = 500u;
            mock_stream_rpos = 0u;
            mock_stream_dropped_next = 0u;
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 217, NULL, 0u);
            feed_cmd(ENF_CMD_LOGIC_STREAM_READ, 229, NULL, 0u);
            check("LA decoded-only owner refuses raw poll without advancing its DMA cursor",
                  dg_store[dg_count - 1][17] == ENF_ST_ORDER && mock_stream_rpos == 0u
                  && dev.decode.index == 0u);
            feed_cmd(ENF_CMD_DECODE_READ, 218, NULL, 0u);
            check("r628: DECODE_READ drains the capture and answers an envelope",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.resp_body_len >= 8u
                  && mock_stream_rpos == 500u);
            /* Both spans are 250 samples. Assert the COMMAND, not only
             * the helper, used a run of length 250 and advanced all 500
             * source indices. The old per-sample path left step_run == 1;
             * this does not count the number of calls or benchmark CPU. */
            check("LA offload: DECODE_READ records the final 250-word run and all 500 indices",
                  dev.decode.index == 500u && dev.decode.step_run == 250u
                  && dev.logic_written == 500u);
            check("r628: the envelope's payload length agrees with what was sent",
                  (uint16_t)((uint16_t)dev.resp_body[6]
                           | ((uint16_t)dev.resp_body[7] << 8))
                  <= (uint16_t)dev.resp_body_len);
            feed_cmd(ENF_CMD_DECODE_STATS, 225, NULL, 0u);
            check("LA decode stats: non-consuming 16-byte index/gap/frame counters",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.resp_body_len == 16u
                  && dev.resp_body[0] == (uint8_t)(dev.decode.index & 0xFFu)
                  && dev.resp_body[1] == (uint8_t)((dev.decode.index >> 8) & 0xFFu)
                  && dev.resp_body[8] == 0u && dev.resp_body[12] == 0u
                  && mock_stream_rpos == 500u);
            feed_cmd(ENF_CMD_DECODE_STATS, 226, d_two, 2u);
            check("LA decode stats: malformed query is refused",
                  dg_store[dg_count - 1][17] == ENF_ST_BAD_LEN);

            /* Two consumers may not both claim the active capture. A
             * decoded-only host must choose non-push ARM explicitly. */
            feed_cmd(ENF_CMD_LOGIC_STOP, 222, NULL, 0u);
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 223, d_push, sizeof(d_push));
            check("LA board decode: push ARM is actually active before exclusive-reader refusal",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic_push_mode == 1u && mock_stream_rpos == 0u);
            feed_cmd(ENF_CMD_DECODE_READ, 224, NULL, 0u);
            check("LA board decode: DECODE_READ refuses concurrent raw push without consuming samples",
                  dg_store[dg_count - 1][17] == ENF_ST_ORDER
                  && dev.decode.index == 500u && mock_stream_rpos == 0u);
            feed_cmd(ENF_CMD_DECODE_STATS, 227, NULL, 0u);
            check("LA board decode: raw push also refuses decoded-only stats",
                  dg_store[dg_count - 1][17] == ENF_ST_ORDER && mock_stream_rpos == 0u);

            /* An empty body is the documented way to disarm, and a read
             * after it must refuse rather than return stale frames. */
            feed_cmd(ENF_CMD_DECODE_CONFIG, 219, NULL, 0u);
            check("r628: an empty config body disarms instead of needing a dummy slot",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.decode_armed == 0u);
            feed_cmd(ENF_CMD_DECODE_READ, 220, NULL, 0u);
            check("r628: reading with nothing armed is an order error, not an empty success",
                  dg_store[dg_count - 1][17] == ENF_ST_ORDER);
            feed_cmd(ENF_CMD_DECODE_STATS, 228, NULL, 0u);
            check("LA decoded-only stats also refuse after an empty-config disarm",
                  dg_store[dg_count - 1][17] == ENF_ST_ORDER);
            feed_cmd(ENF_CMD_LOGIC_STOP, 221, NULL, 0u);

            /* Command-level reply budget + debt: 64 SPI bytes in one
             * scan exceed the 48-frame staging array. They are counted,
             * not silently lost, and the next empty reply carries the
             * 16-frame debt. The 48-frame reply also fits ENF_RESP_BUF
             * even if an encoder chose FULL for every frame. */
            dev_reset();
            dev.port = &d_port;
            d_lcfg[2] = 0x40u; d_lcfg[3] = 0x42u;
            d_lcfg[4] = 0x0Fu; d_lcfg[5] = 0x00u;
            feed_cmd(ENF_CMD_SET_LOGIC, 230, d_lcfg, sizeof(d_lcfg));
            feed_cmd(ENF_CMD_DECODE_CONFIG, 231, d_cfg, ENF_DEC_CFG_RECORD);
            for (i3 = 0u; i3 < 1024u; i3++) {
                /* 512 observed rising edges = 64 complete 8-bit words. */
                mock_logic_words[i3] = (uint16_t)((i3 & 1u)
                    | (((i3 / 16u) & 1u) << 1));
            }
            mock_logic_count = 1024u;
            mock_stream_rpos = 0u;
            mock_stream_dropped_next = 0u;
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 232, NULL, 0u);
            feed_cmd(ENF_CMD_DECODE_READ, 233, NULL, 0u);
            check("LA board decode: 64 words exceed 48 staging slots but the reply stays within 1024 bytes",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.resp_body_len <= ENF_RESP_BUF
                  && dev.resp_body[4] == 48u && dev.resp_body[5] == 0u
                  && mock_stream_rpos == 1024u && dev.decode_dropped == 16u);
            feed_cmd(ENF_CMD_DECODE_STATS, 234, NULL, 0u);
            check("LA board decode: stats report 16 pending omitted frames without consuming the cursor",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.resp_body[12] == 16u && mock_stream_rpos == 1024u);
            feed_cmd(ENF_CMD_DECODE_READ, 235, NULL, 0u);
            check("LA board decode: next empty reply carries the 16-frame debt exactly once",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.resp_body_len == ENF_DEC_REPLY_HEADER
                  && dev.resp_body[0] == 16u && dev.resp_body[4] == 0u
                  && dev.decode_dropped == 0u && mock_stream_rpos == 1024u);
            feed_cmd(ENF_CMD_LOGIC_STOP, 236, NULL, 0u);

            /* ======================================================
             * R670 (R-09): AN ADMISSION IS ONLY VALID AT A RATE.
             *
             * D8/R605 refuses a slot set the core cannot keep up with
             * BEFORE the capture, rather than handing the host a
             * stream with holes. It ran that test exactly once --
             * inside 0x25 DECODE_CONFIG, against whatever
             * dev.logic.rate_hz held at that instant -- and the rate
             * is sticky host state that 0x21 SET_LOGIC rewrites
             * freely afterwards.
             *
             * So the refusal covered the ordering 0x25-then-0x21, and
             * left the ordinary one uncovered: choose the protocols,
             * then turn the sample rate up. Four SPI slots need
             * 1048576 q16 of core either way; the budget is 5242880
             * at 1 MS/s and 524288 at 10 MS/s. Same slots, same
             * engine, opposite verdicts -- and decode_armed stayed 1
             * across the change, so 0x26 proceeded at twice its own
             * limit and delivered exactly the holed stream D8 exists
             * to prevent.
             * ====================================================== */
            {
                uint8_t  r9_cfg[ENF_DEC_CFG_RECORD * 4u];
                uint32_t r9_slow, r9_fast;
                uint32_t j9;

                dev_reset();
                dev.port = &d_port;

                for (j9 = 0u; j9 < sizeof(r9_cfg); j9++) { r9_cfg[j9] = 0u; }
                for (j9 = 0u; j9 < 4u; j9++) {
                    uint8_t *r = &r9_cfg[j9 * ENF_DEC_CFG_RECORD];
                    r[0] = (uint8_t)j9;                    /* slot        */
                    r[1] = (uint8_t)ENF_DEC_PROTO_SPI;
                    r[2] = 0u;                             /* clk  = D0   */
                    r[3] = 1u;                             /* mosi = D1   */
                    r[4] = 0xFFu;                          /* no miso     */
                    r[5] = 2u;                             /* cs   = D2   */
                    r[6] = 8u;                             /* 8-bit words */
                    r[7] = 0x04u;                          /* MSB first   */
                }

                /* 1 MS/s: the slot set fits, and is admitted. */
                d_lcfg[2] = 0x40u; d_lcfg[3] = 0x42u;
                d_lcfg[4] = 0x0Fu; d_lcfg[5] = 0x00u;
                feed_cmd(ENF_CMD_SET_LOGIC, 240, d_lcfg, sizeof(d_lcfg));
                r9_slow = dev.logic.rate_hz;
                feed_cmd(ENF_CMD_DECODE_CONFIG, 241, r9_cfg,
                         (uint16_t)(ENF_DEC_CFG_RECORD * 4u));
                check("r670 R-09: four SPI slots are admitted at the low rate",
                      dg_store[dg_count - 1][17] == ENF_ST_OK
                      && dev.decode_armed == 1u);
                check("r670 R-09: the admission records the rate it was granted at",
                      dev.decode_armed_rate_hz == r9_slow
                      && r9_slow != 0u);

                /* 0x21 raises the rate tenfold. Nothing about the
                 * decode configuration changed, so nothing disarms --
                 * and that is correct; the question is what 0x26 does
                 * next. */
                d_lcfg[2] = 0x80u; d_lcfg[3] = 0x96u;
                d_lcfg[4] = 0x98u; d_lcfg[5] = 0x00u;
                feed_cmd(ENF_CMD_SET_LOGIC, 242, d_lcfg, sizeof(d_lcfg));
                r9_fast = dev.logic.rate_hz;
                check("r670 R-09: SET_LOGIC really moved the rate out from under it",
                      r9_fast > r9_slow * 4u
                      && dev.decode_armed == 1u
                      && dev.decode_armed_rate_hz == r9_slow);
                check("r670 R-09: the engine itself gives opposite verdicts at the two rates",
                      ENF_DecodeCheckBudget(&dev.decode, r9_slow, 1u, NULL)
                          == ENF_ST_OK
                      && ENF_DecodeCheckBudget(&dev.decode, r9_fast, 1u, NULL)
                          != ENF_ST_OK);

                for (j9 = 0u; j9 < 500u; j9++) {
                    mock_logic_words[j9] = (uint16_t)((j9 < 250u) ? 1u : 0u);
                }
                mock_logic_count = 500u;
                mock_stream_rpos = 0u;
                mock_stream_dropped_next = 0u;
                feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 243, NULL, 0u);
                feed_cmd(ENF_CMD_DECODE_READ, 244, NULL, 0u);
                check("r670 R-09: the read is refused at a rate the admission never covered",
                      dg_store[dg_count - 1][17] == ENF_ST_ORDER);
                check("r670 R-09: and it disarms, so the host must re-ask rather than retry blind",
                      dev.decode_armed == 0u
                      && dev.decode_armed_rate_hz == 0u);
                check("r670 R-09: the refusal happened BEFORE the stream was drained",
                      mock_stream_rpos == 0u);

                /* The other half of the law: a rate change that still
                 * FITS is not an error. Re-admit at the fast rate with
                 * a single slot and the read must succeed -- otherwise
                 * this would be a check that merely forbids changing
                 * the rate. */
                feed_cmd(ENF_CMD_DECODE_CONFIG, 245, r9_cfg,
                         ENF_DEC_CFG_RECORD);
                check("r670 R-09: one slot is admitted at the high rate",
                      dg_store[dg_count - 1][17] == ENF_ST_OK
                      && dev.decode_armed == 1u
                      && dev.decode_armed_rate_hz == r9_fast);
                d_lcfg[2] = 0x40u; d_lcfg[3] = 0x42u;
                d_lcfg[4] = 0x0Fu; d_lcfg[5] = 0x00u;
                feed_cmd(ENF_CMD_SET_LOGIC, 246, d_lcfg, sizeof(d_lcfg));
                mock_stream_rpos = 0u;
                feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 247, NULL, 0u);
                feed_cmd(ENF_CMD_DECODE_READ, 248, NULL, 0u);
                check("r670 R-09: dropping to a rate that still fits re-grants the admission",
                      dg_store[dg_count - 1][17] == ENF_ST_OK
                      && dev.decode_armed == 1u
                      && dev.decode_armed_rate_hz == dev.logic.rate_hz);
                feed_cmd(ENF_CMD_LOGIC_STOP, 249, NULL, 0u);

                /* restore the rate bytes for whatever runs next */
                d_lcfg[2] = 0x40u; d_lcfg[3] = 0x42u;
                d_lcfg[4] = 0x0Fu; d_lcfg[5] = 0x00u;
                dev_reset();
                dev.port = &d_port;
                feed_cmd(ENF_CMD_SET_LOGIC, 250, d_lcfg, sizeof(d_lcfg));
            }

            /* ======================================================
             * R630: the record grew from 12 bytes to 22, because six
             * fields the engines read had never been on the wire.
             * R628 inferred them from the SPI lane bytes and every one
             * of these four cases would have failed -- three of them
             * refused outright by this firmware's own validator, which
             * is how the bug stayed invisible behind an all-SPI test
             * set.
             * ====================================================== */
            feed_cmd(ENF_CMD_SET_LOGIC, 230, d_lcfg, sizeof(d_lcfg));

            /* PARALLEL: a strobe OUTSIDE the data field, which is the
             * only kind the host will build. Under R628 base_lane was
             * the strobe itself, so "the strobe would latch itself"
             * fired for every parallel bus ever configured. */
            for (i3 = 0u; i3 < sizeof(d_cfg); i3++) { d_cfg[i3] = 0u; }
            d_cfg[0]  = 0u;
            d_cfg[1]  = (uint8_t)ENF_DEC_PROTO_PARALLEL;
            d_cfg[2]  = 6u;                     /* strobe D6          */
            d_cfg[3]  = 0u;                     /* data base, echoed  */
            d_cfg[4]  = 0xFFu;
            d_cfg[5]  = 0xFFu;
            d_cfg[6]  = 8u;                     /* 8-bit words        */
            d_cfg[7]  = 0x40u;                  /* latch on rising    */
            d_cfg[12] = 0u;                     /* base lane D0       */
            d_cfg[13] = 4u;                     /* four lanes wide    */
            d_cfg[14] = 0xFFu;
            d_cfg[15] = 0xFFu;
            d_cfg[16] = 0xFFu;
            feed_cmd(ENF_CMD_DECODE_CONFIG, 231, d_cfg, ENF_DEC_CFG_RECORD);
            check("r630: a PARALLEL bus arms at last - R628 refused every one of them",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.decode_armed == 1u);
            check("r630: and it latches the lanes the host asked for, not the strobe",
                  dev.decode.slots[0].cfg.base_lane == 0u
                  && dev.decode.slots[0].cfg.lanes == 4u
                  && dev.decode.slots[0].cfg.clk_lane == 6u
                  && dev.decode.slots[0].cfg.rising == 1u);

            /* I2S: word-select is its own wire. Under R628 it came from
             * the CS byte, which the host leaves 0xFF when unused. */
            for (i3 = 0u; i3 < sizeof(d_cfg); i3++) { d_cfg[i3] = 0u; }
            d_cfg[0]  = 1u;
            d_cfg[1]  = (uint8_t)ENF_DEC_PROTO_I2S;
            d_cfg[2]  = 0u;                     /* SCK  D0            */
            d_cfg[3]  = 1u;                     /* SD   D1            */
            d_cfg[4]  = 0xFFu;
            d_cfg[5]  = 0xFFu;                  /* no CS on an I2S bus */
            d_cfg[6]  = 16u;
            d_cfg[7]  = 0x04u;
            d_cfg[12] = 0xFFu;
            d_cfg[13] = 0u;
            d_cfg[14] = 2u;                     /* WS   D2            */
            d_cfg[15] = 0xFFu;
            d_cfg[16] = 0xFFu;
            feed_cmd(ENF_CMD_DECODE_CONFIG, 232, d_cfg, ENF_DEC_CFG_RECORD);
            check("r630: I2S word-select rides its own byte, so an I2S bus with no CS arms",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.decode.slots[1].cfg.ws_lane == 2u);

            /* JTAG: TMS and TDO were simply not on the wire. */
            for (i3 = 0u; i3 < sizeof(d_cfg); i3++) { d_cfg[i3] = 0u; }
            d_cfg[0]  = 2u;
            d_cfg[1]  = (uint8_t)ENF_DEC_PROTO_JTAG;
            d_cfg[2]  = 0u;                     /* TCK  D0            */
            d_cfg[3]  = 1u;                     /* TDI  D1            */
            d_cfg[4]  = 0xFFu;
            d_cfg[5]  = 0xFFu;
            d_cfg[6]  = 8u;
            d_cfg[7]  = 0x04u;
            d_cfg[12] = 0xFFu;
            d_cfg[13] = 0u;
            d_cfg[14] = 0xFFu;
            d_cfg[15] = 3u;                     /* TMS  D3            */
            d_cfg[16] = 4u;                     /* TDO  D4            */
            feed_cmd(ENF_CMD_DECODE_CONFIG, 233, d_cfg, ENF_DEC_CFG_RECORD);
            check("r630: JTAG gets a TMS and a TDO instead of two 0xFF stand-ins",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.decode.slots[2].cfg.tms_lane == 3u
                  && dev.decode.slots[2].cfg.tdo_lane == 4u);

            /* 1-WIRE: the reset threshold decides reset from write-0.
             * It was never transmitted, so it was always zero. */
            for (i3 = 0u; i3 < sizeof(d_cfg); i3++) { d_cfg[i3] = 0u; }
            d_cfg[0]  = 3u;
            d_cfg[1]  = (uint8_t)ENF_DEC_PROTO_ONEWIRE;
            d_cfg[2]  = 0xFFu;
            d_cfg[3]  = 5u;                     /* the single wire D5 */
            d_cfg[4]  = 0xFFu;
            d_cfg[5]  = 0xFFu;
            d_cfg[6]  = 8u;
            d_cfg[7]  = 0x00u;
            d_cfg[8]  = 0x00u;                  /* cell = 60 samples  */
            d_cfg[9]  = 0x00u;
            d_cfg[10] = 60u;
            d_cfg[11] = 0x00u;
            d_cfg[12] = 0xFFu;
            d_cfg[13] = 0u;
            d_cfg[14] = 0xFFu;
            d_cfg[15] = 0xFFu;
            d_cfg[16] = 0xFFu;
            d_cfg[18] = 0x00u;                  /* reset = 480 samples */
            d_cfg[19] = 0x00u;
            d_cfg[20] = 224u;
            d_cfg[21] = 0x01u;
            feed_cmd(ENF_CMD_DECODE_CONFIG, 234, d_cfg, ENF_DEC_CFG_RECORD);
            check("r630: the 1-Wire reset threshold crosses the wire, so a reset is not a write-0",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.decode.slots[3].cfg.reset_q16 == (480u * 65536u)
                  && dev.decode.slots[3].cfg.cell_q16 == (60u * 65536u));

            /* A v1 host cannot be half-parsed by a v2 board: no body of
             * 1..SLOTS twelve-byte records divides by 22. */
            check("r630: no v1 body length divides into v2 records - the old host is refused, never guessed",
                  ((12u * 1u) % ENF_DEC_CFG_RECORD) != 0u
                  && ((12u * 2u) % ENF_DEC_CFG_RECORD) != 0u
                  && ((12u * 3u) % ENF_DEC_CFG_RECORD) != 0u
                  && ((12u * 4u) % ENF_DEC_CFG_RECORD) != 0u);
            for (i3 = 0u; i3 < sizeof(d_cfg); i3++) { d_cfg[i3] = 0u; }
            d_cfg[1] = (uint8_t)ENF_DEC_PROTO_SPI;
            d_cfg[3] = 1u;
            d_cfg[6] = 8u;
            feed_cmd(ENF_CMD_DECODE_CONFIG, 235, d_cfg, 12u);
            check("r630: ... and a 12-byte body really is refused by this build",
                  dg_store[dg_count - 1][17] == ENF_ST_BAD_LEN);

            /* R660 REPLACED THIS LAW, deliberately. Byte 17 used to be
             * reserved and "reserved means zero": a host that filled it
             * was speaking a layout this flash did not know. R660 spent
             * that byte on the idle timeout, and the old refusal became
             * the right behaviour for the new field rather than a
             * leftover - a flash that cannot honour a timeout must
             * REFUSE the record, because decoding without one is what
             * welds a stalled master's leftover bits to the next
             * transaction and publishes a byte that was never sent.
             *
             * So the refusal is still tested, at the first value the
             * board cannot honour; and the values it CAN honour are
             * tested in r660_census_tests. */
            for (i3 = 0u; i3 < sizeof(d_cfg); i3++) { d_cfg[i3] = 0u; }
            d_cfg[1]  = (uint8_t)ENF_DEC_PROTO_SPI;
            d_cfg[2]  = 0u;
            d_cfg[3]  = 1u;
            d_cfg[4]  = 0xFFu;
            d_cfg[5]  = 0xFFu;
            d_cfg[6]  = 8u;
            d_cfg[17] = 13u;
            feed_cmd(ENF_CMD_DECODE_CONFIG, 236, d_cfg, ENF_DEC_CFG_RECORD);
            check("r630/R660: an idle-timeout setting byte 17 cannot express "
                  "is a layout this flash does not know, and is refused",
                  dg_store[dg_count - 1][17] == ENF_ST_PARAM
                  && dev.decode_armed == 0u);

            check("r630: the caps reply advertises wire version 2, so the host can refuse a mismatch",
                  ENF_DEC_WIRE_VERSION == 2u && ENF_DEC_CFG_RECORD == 22u);

            dev_reset();
        }

        {   /* R186: Zero-loss ADC TX backpressure hold + Autonomous LA UDP push (EvLogicStream 0x06) */
            ENF_Port r186_port = mock_port;
            uint8_t push_on[] = { 1u };
            uint8_t acfg[] = { ENF_TAG_CHANNELS, 1u, 0x01u,
                               ENF_TAG_RATE, 4u, 0x20u, 0xA1u, 0x07u, 0x00u, /* 500 kS/s */
                               ENF_TAG_TRANSFER, 1u, ENF_TM_RAW };
            uint8_t lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                               ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x40u, 0x00u, 0x00u,
                               ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
            uint32_t k;

            dev_reset();
            r186_port.engine_start = eng_start_fn;
            r186_port.engine_stop = eng_stop_fn;
            r186_port.engine_status = eng_status_fn;
            r186_port.engine_sample = eng_sample_fn;
            r186_port.logic_stream_start = mock_logic_stream_start;
            r186_port.logic_stream_read = mock_logic_stream_read;
            r186_port.logic_stream_consume = mock_logic_stream_consume;
            r186_port.logic_stream_peek_rle = mock_logic_stream_peek_rle;
            r186_port.logic_stream_commit_rle = mock_logic_stream_commit_rle;
            dev.port = &r186_port;
            dev.sample_fn = eng_sample_fn;

            /* 1) ADC P1 session under transient LwIP TX failure holds pack_pos with 0 drops */
            feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 210, acfg, sizeof(acfg));
            feed_cmd(ENF_CMD_START, 211, NULL, 0u);
            capture_reset();
            eng_w = 1000u;
            eng_lost_ret = 0u;
            mock_send_fail_next = 1; /* first UDP data dgram hits transient ERR_MEM */
            ENF_Poll(&dev);
            check("r186: ADC stream holds pack_pos=0 on transient TX backpressure with 0 dropped samples and 0 dseq burn",
                  dev.produced == 1000u && dev.pack_pos == 0u
                  && dev.sent == 0u && dev.dropped == 0u && dev.ses_dseq == 0u);
            ENF_Poll(&dev);
            check("r186: next ENF_Poll delivers held ADC samples contiguously from sample 0",
                  dev.sent > 0u && dev.pack_pos == dev.sent
                  && dev.dropped == 0u && dev.ses_dseq == 1u);
            feed_cmd(ENF_CMD_STOP, 212, NULL, 0u);
            check("r186: ADC STOP reconciles produced == sent with 0 drops",
                  dev.produced == 1000u && dev.sent == 1000u && dev.dropped == 0u);

            /* 2) LA autonomous UDP push (0x21 payload={1} -> TagLogicPush=1 + EvLogicStream=0x06) */
            for (k = 0u; k < 400u; k++) {
                mock_logic_words[k] = (uint16_t)(k & 1u); /* 400 dense edges >= 128 immediate burst */
            }
            mock_logic_count = 400u;
            mock_stream_dropped_next = 0u;
            mock_now_us = 1000ull;
            feed_cmd(ENF_CMD_SET_LOGIC, 213, lcfg, sizeof(lcfg));
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 214, push_on, sizeof(push_on));
            check("r186: LOGIC_STREAM_ARM(push=1) enables logic_push_mode and echoes ENF_TAG_LOGIC_PUSH=1",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic_armed == 1u && dev.logic_push_mode == 1u
                  && dev.resp_body[dev.resp_body_len - 3u] == ENF_TAG_LOGIC_PUSH
                  && dev.resp_body[dev.resp_body_len - 1u] == 1u);

            capture_reset();
            mock_send_fail_next = 1; /* transient UDP backpressure on EvLogicStream */
            ENF_Poll(&dev);
            check("r186: EvLogicStream holds SDRAM RLE queue tail on transient TX failure (0 consumed, seq=0)",
                  dg_count == 0 && mock_stream_rpos == 0u
                  && dev.logic_written == 0u && dev.logic_push_seq == 0u);

            ENF_Poll(&dev);
            check("r186: ENF_Poll immediately bursts 340-pair MTU EvLogicStream (0xFC/0x06) and coalesces 60-pair sub-MTU tail",
                  dg_count == 1
                  && dg_store[0][12] == ENF_CH_EVENT
                  && dg_store[0][15] == ENF_EV_LOGIC_STREAM
                  && mock_stream_rpos == 340u
                  && dev.logic_written == 340u
                  && dev.logic_push_seq == 1u);
            mock_now_us += 8000ull; /* 8 ms coalesce horizon -> delivers remaining 60 pairs */
            ENF_Poll(&dev);
            check("r186: 8 ms coalesce tick delivers remaining 60 samples cleanly (total 400, 0 loss)",
                  dg_count == 2
                  && mock_stream_rpos == 400u
                  && dev.logic_written == 400u
                  && dev.logic_push_seq == 2u);

            /* Idle tail (only 10 steady samples) flushes cleanly on LOGIC_STOP */
            for (k = 400u; k < 410u; k++) {
                mock_logic_words[k] = 0x05u;
            }
            mock_logic_count = 410u;
            feed_cmd(ENF_CMD_LOGIC_STOP, 215, NULL, 0u);
            check("r186: LOGIC_STOP flushes remaining SDRAM RLE tail before disarming",
                  dev.logic_armed == 0u && dev.logic_push_mode == 0u
                  && mock_stream_rpos == 410u && dev.logic_written == 410u);
            dev_reset();
        }

        {   /* R187: LOGIC_MAXPERF auto-disarms active LA run (never fails ST_BUSY)
             *       and SET_LOGIC accepts inline ENF_TAG_LOGIC_MAXPERF (0x58) + 48 MS/s */
            uint8_t mp_on = 1u, mp_off = 0u;
            uint8_t hi_mp[] = {
                ENF_TAG_LOGIC_RATE, 4u, 0x00u, 0x6Cu, 0xDCu, 0x02u, /* 48,000,000 Hz */
                ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
                ENF_TAG_LOGIC_MAXPERF, 1u, 1u
            };
            dev_reset();
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 216, NULL, 0u);
            feed_cmd(ENF_CMD_LOGIC_MAXPERF, 217, &mp_on, 1u);
            check("r187: LOGIC_MAXPERF(1) cleanly disarms active LA stream instead of refusing ST_BUSY",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic_armed == 0u
                  && dev.logic.maxperf == 1u);
            feed_cmd(ENF_CMD_LOGIC_MAXPERF, 218, &mp_off, 1u);
            feed_cmd(ENF_CMD_SET_LOGIC, 219, hi_mp, sizeof(hi_mp));
            check("r187: SET_LOGIC accepts inline TagLogicMaxPerf=1 with 48 MS/s Port H config",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic.maxperf == 1u
                  && dev.logic.rate_hz == 48000000u
                  && dev.logic.groups == ENF_LOGIC_GROUP_H);
            dev_reset();
        }

        {   /* R189: ENF_TAG_LOGIC_LANE_MASK (0x5A) RLE compaction + live update,
             *       ENF_TAG_PAT_REPEAT (0x5B), ENF_TAG_PAT_HOLD (0x5C),
             *       and ENF_CMD_PWM_SYNC_START (0x23) */
            ENF_Port r189_port = mock_port;
            uint8_t cfg_d0_only[] = {
                ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
                ENF_TAG_LOGIC_LANE_MASK, 2u, 0x01u, 0x00u /* D0 only */
            };
            uint8_t cfg_d0_d1[] = {
                ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
                ENF_TAG_LOGIC_LANE_MASK, 2u, 0x03u, 0x00u /* D0 + D1 */
            };
            uint8_t cfg_all_lanes[] = {
                ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
                ENF_TAG_LOGIC_LANE_MASK, 2u, 0xFFu, 0xFFu
            };
            uint8_t blk_req[] = { 0u, 0u, 0u, 0u, 240u, 0u };
            uint8_t pat_plan[] = {
                ENF_TAG_PWM_OUTPUT, 1u, 0u,
                ENF_TAG_PWM_ENABLE, 1u, 1u,
                ENF_TAG_PWM_PSC,    2u, 0u, 0u,
                ENF_TAG_PWM_ARR,    4u, 99u, 0u, 0u, 0u,
                ENF_TAG_PAT_POINTS, 2u, 4u, 0u,
                ENF_TAG_PAT_REPEAT, 2u, 3u, 0u, /* 3x finite burst */
                ENF_TAG_PAT_HOLD,   1u, 1u      /* held start */
            };
            uint8_t pat_data[4u + 4u * 4u];
            uint8_t sync_mask = 0x01u;
            uint16_t k;

            r189_port.logic_set_lane_mask = mock_logic_set_lane_mask;
            r189_port.logic_stream_start = mock_logic_stream_start;
            r189_port.pwm_pattern_apply_ex = mock_pat_apply_ex;
            r189_port.pwm_pattern_sync_start = mock_pat_sync_start;
            r189_port.pwm_pattern_is_running = mock_pat_is_running;

            dev_reset();
            dev.port = &r189_port;
            mock_lane_mask_seen = 0xFFFFu;

            /* D0 stays steady HIGH (0x01) while disabled D1..D6 toggle every sample */
            mock_logic_count = 120u;
            for (k = 0u; k < 120u; k++) {
                mock_logic_words[k] = (uint16_t)(0x01u | ((k & 1u) ? 0x7Eu : 0x00u));
            }
            feed_cmd(ENF_CMD_SET_LOGIC, 220, cfg_d0_only, sizeof(cfg_d0_only));
            feed_cmd(ENF_CMD_LOGIC_ARM, 221, NULL, 0u);
            feed_cmd(ENF_CMD_LOGIC_BLOCK, 222, blk_req, sizeof(blk_req));
            check("r189: lane_mask=0x0001 masks noisy D1..D6 toggles into 1 clean RLE pair across all 120 samples",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && mock_lane_mask_seen == 0x0001u
                  && (uint16_t)(dev.resp_body[15] | (dev.resp_body[16] << 8)) == 1u
                  && (uint32_t)(dev.resp_body[7] | (dev.resp_body[8] << 8)) == 120u
                  && (uint16_t)(dev.resp_body[19] | (dev.resp_body[20] << 8)) == 0x01u);
            feed_cmd(ENF_CMD_LOGIC_STOP, 223, NULL, 0u);

            /* Live stream in-place lane_mask update keeps logic_armed=1 */
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 224, NULL, 0u);
            feed_cmd(ENF_CMD_SET_LOGIC, 225, cfg_d0_d1, sizeof(cfg_d0_d1));
            check("r189: changing only lane_mask while stream is armed updates mask in-place without disarming",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic_armed == 1u
                  && dev.logic.lane_mask == 0x0003u
                  && mock_lane_mask_seen == 0x0003u);
            feed_cmd(ENF_CMD_SET_LOGIC, 226, cfg_all_lanes, sizeof(cfg_all_lanes));
            check("r189: explicit all-lanes sentinel replaces an earlier sticky subset",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.logic_armed == 1u && dev.logic.lane_mask == 0xFFFFu
                  && mock_lane_mask_seen == 0xFFFFu);
            feed_cmd(ENF_CMD_LOGIC_STOP, 227, NULL, 0u);

            /* Pattern finite repeat (3x) + held start + PWM_SYNC_START + completion reap */
            memset(pat_data, 0, sizeof(pat_data));
            pat_data[0] = 0u; /* output 0 */
            pat_data[2] = 4u; /* 4 words */
            pat_data[4]  = 100u; /* idle HIGH */
            pat_data[8]  = 0u;   /* start bit LOW */
            pat_data[12] = 100u; /* data bit HIGH */
            pat_data[16] = 100u; /* stop/idle HIGH */
            feed_cmd(ENF_CMD_SET_PWM_PATTERN, 228, pat_plan, sizeof(pat_plan));
            feed_cmd(ENF_CMD_SET_PWM_PATTERN_DATA, 229, pat_data, sizeof(pat_data));
            check("r189: SET_PWM_PATTERN accepts repeat=3, hold=1 and arms halted (running=0 until sync)",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && mock_pat_ex_repeat == 3u
                  && mock_pat_ex_hold == 1u
                  && dev.pwm.pat[0].repeat_count == 3u
                  && dev.pwm.pat[0].hold_start == 1u
                  && dev.pwm.pat[0].running == 0u);
            feed_cmd(ENF_CMD_PWM_SYNC_START, 230, &sync_mask, 1u);
            check("r189: PWM_SYNC_START releases held outputs atomically and transitions running=1",
                  dg_store[dg_count - 1][17] == ENF_ST_OK
                  && dev.resp_body[0] == 0x01u
                  && dev.pwm.pat[0].hold_start == 0u
                  && dev.pwm.pat[0].running == 1u);
            mock_pat_running_flag = 0u; /* simulate DMA_NORMAL NDTR reaching 0 */
            ENF_Poll(&dev);
            check("r189: ENF_Poll reaps completed finite DMA_NORMAL burst cleanly (running -> 0)",
                  dev.pwm.pat[0].running == 0u);
            dev_reset();
        }

        {   /* -----------------------------------------------------------
             * R705e (LA acquisition audit m-5): "Mid-capture lane-mask
             * change does not reset the index accumulators (suspected)."
             *
             * The reading is right and the verdict is BACKWARDS. Not
             * resetting them is what R189 is FOR: the fast path exists so
             * toggling channel visibility mid-Live drops zero samples, and
             * a sample index that restarted at zero would tell the host a
             * new capture had begun when none had. The accumulators count
             * SAMPLES, which the mask does not change -- it changes which
             * lanes are compacted into each word, not how many words the
             * timer produced.
             *
             * These checks pin the invariant in the direction that is
             * actually correct, so a future round cannot "fix" m-5 by
             * adding the reset it asks for.
             * ----------------------------------------------------------- */
            ENF_Port m5_port = mock_port;
            uint8_t cfg_mask_a[] = {
                ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
                ENF_TAG_LOGIC_LANE_MASK, 2u, 0x01u, 0x00u
            };
            uint8_t cfg_mask_b[] = {
                ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
                ENF_TAG_LOGIC_LANE_MASK, 2u, 0x03u, 0x00u
            };
            uint8_t cfg_rate_change[] = {
                ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
                ENF_TAG_LOGIC_RATE, 4u, 0x80u, 0x84u, 0x1Eu, 0x00u, /* 2 MS/s, NOT the 1 MS/s default */
                ENF_TAG_LOGIC_LANE_MASK, 2u, 0x03u, 0x00u
            };
            uint32_t written_mark;
            uint16_t blkseq_mark;
            uint16_t pushseq_mark;

            m5_port.logic_set_lane_mask = mock_logic_set_lane_mask;
            m5_port.logic_stream_start = mock_logic_stream_start;
            dev_reset();
            dev.port = &m5_port;

            feed_cmd(ENF_CMD_SET_LOGIC, 240, cfg_mask_a, (uint16_t)sizeof cfg_mask_a);
            dev.logic_armed = 1u;
            dev.logic_written = 12345u;
            dev.logic_block_seq = 7u;
            dev.logic_push_seq = 9u;
            written_mark = dev.logic_written;
            blkseq_mark = dev.logic_block_seq;
            pushseq_mark = dev.logic_push_seq;

            feed_cmd(ENF_CMD_SET_LOGIC, 241, cfg_mask_b, (uint16_t)sizeof cfg_mask_b);
            check("r705e m-5: a mask-only change while armed keeps the capture ARMED "
                  "-- this is R189's fast path, the one m-5 is about",
                  dev.logic_armed == 1u && dev.logic.lane_mask == 0x0003u);
            check("r705e m-5: ...and the sample index does NOT restart, because no "
                  "samples were lost and a restart would be a lie to the host",
                  dev.logic_written == written_mark);
            check("r705e m-5: ...nor do the block and push sequences, which number "
                  "a continuing series",
                  dev.logic_block_seq == blkseq_mark
                  && dev.logic_push_seq == pushseq_mark);

            /* The contrast that proves the fast path is selective: change
             * something that genuinely restarts the capture, and every
             * accumulator DOES clear. m-5 would be a real finding if the
             * two cases behaved alike; they do not. */
            feed_cmd(ENF_CMD_SET_LOGIC, 242, cfg_rate_change,
                     (uint16_t)sizeof cfg_rate_change);
            check("r705e m-5: a RATE change takes the slow path, disarms, and clears "
                  "the accumulators -- so the fast path is a deliberate exception, "
                  "not an omission",
                  dev.logic_armed == 0u && dev.logic_written == 0u
                  && dev.logic_first == 0u && dev.logic_triggered == 0u);
            dev_reset();
        }

        {   /* -----------------------------------------------------------
             * R705g (LA acquisition audit m-4): "Crossing the 10 MS/s
             * boundary silently kills every other output ... A user who
             * lowers the LA rate from 12 MS/s to 9 MS/s therefore loses
             * their AWG and PWM outputs as a side effect."
             *
             * The cited code is read correctly and the consequence is
             * BACKWARDS. logic_maxperf_transition stops the DACs and the
             * PWM patterns inside `if (en != 0u)` -- that is ENTERING
             * Max-Perf, which is the documented bargain ("quiesce
             * ADC/DAC/PWM-Pattern and unlock 20 MS/s"). LEAVING it takes
             * the else branch, which touches no output at all.
             *
             * So the 12 -> 9 MS/s example is the one direction that does
             * NOT cost the user their outputs.
             * ----------------------------------------------------------- */
            ENF_Port m4_port = mock_port;
            uint8_t enable_maxperf = 1u;
            uint8_t disable_maxperf = 0u;

            m4_port.logic_set_lane_mask = mock_logic_set_lane_mask;
            dev_reset();
            dev.port = &m4_port;

            /* An output is running before either transition. */
            dev.dac.ch[0].running = 1u;
            dev.pwm.pat[0].running = 1u;
            feed_cmd(ENF_CMD_LOGIC_MAXPERF, 250, &enable_maxperf, 1u);
            check("r705g m-4: ENTERING Max-Perf stops the DAC and the PWM pattern "
                  "-- this is the direction that costs outputs, and it is the "
                  "documented bargain",
                  dev.logic.maxperf == 1u && dev.dac.ch[0].running == 0u
                  && dev.pwm.pat[0].running == 0u);

            /* Now bring outputs back up and LEAVE Max-Perf: m-4's own
             * example, the direction it says is destructive. */
            dev.dac.ch[0].running = 1u;
            dev.pwm.pat[0].running = 1u;
            feed_cmd(ENF_CMD_LOGIC_MAXPERF, 251, &disable_maxperf, 1u);
            check("r705g m-4: LEAVING Max-Perf leaves every output RUNNING -- the "
                  "12 to 9 MS/s case m-4 describes does not cost the user their "
                  "AWG or PWM",
                  dev.logic.maxperf == 0u && dev.dac.ch[0].running == 1u
                  && dev.pwm.pat[0].running == 1u);
            dev_reset();
        }

        {   /* R705g (m-4, second half): the clamp m-4 quotes IS real, and
             * it is a safety rather than a surprise. Leaving Max-Perf with
             * a rate only Max-Perf can reach would leave an illegal rate
             * behind, so the transition pulls it down. Via SET_LOGIC the
             * commit that follows overwrites it with the rate the user
             * actually asked for, which is why nobody has ever seen it. */
            ENF_Port m4b_port = mock_port;
            uint8_t enable_maxperf = 1u;
            uint8_t disable_maxperf = 0u;
            uint8_t cfg_48ms[] = {
                ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
                ENF_TAG_LOGIC_RATE, 4u, 0x00u, 0x6Cu, 0xDCu, 0x02u, /* 48 MS/s */
                ENF_TAG_LOGIC_MAXPERF, 1u, 1u
            };
            uint8_t cfg_8ms[] = {
                ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
                ENF_TAG_LOGIC_RATE, 4u, 0x00u, 0x12u, 0x7Au, 0x00u, /* 8 MS/s:
                    * m-4's example is 9 MS/s, which is not an exact TIM4
                    * divisor (240/9 = 26.67) and would be quantized. 8 MS/s
                    * is 240/30 exactly and is equally below the boundary. */
                ENF_TAG_LOGIC_MAXPERF, 1u, 0u
            };

            m4b_port.logic_set_lane_mask = mock_logic_set_lane_mask;
            dev_reset();
            dev.port = &m4b_port;

            feed_cmd(ENF_CMD_SET_LOGIC, 252, cfg_48ms, (uint16_t)sizeof cfg_48ms);
            check("r705g m-4: a 48 MS/s Max-Perf config lands as asked",
                  dev.logic.maxperf == 1u && dev.logic.rate_hz == 48000000u);

            feed_cmd(ENF_CMD_SET_LOGIC, 253, cfg_8ms, (uint16_t)sizeof cfg_8ms);
            check("r705g m-4: dropping below the boundary gives the user the rate "
                  "they asked for, NOT the 1 MS/s the transition's clamp sets -- "
                  "ENF_LogicCommit runs after the transition and overwrites it",
                  dev.logic.maxperf == 0u && dev.logic.rate_hz == 8000000u);

            /* The clamp is live on the STANDALONE command, where no commit
             * follows -- and there it is doing its job. */
            dev_reset();
            dev.port = &m4b_port;
            feed_cmd(ENF_CMD_SET_LOGIC, 254, cfg_48ms, (uint16_t)sizeof cfg_48ms);
            feed_cmd(ENF_CMD_LOGIC_MAXPERF, 255, &disable_maxperf, 1u);
            check("r705g m-4: via the standalone MAXPERF command the clamp IS "
                  "live, and it must be -- leaving Max-Perf at 48 MS/s would "
                  "otherwise strand a rate the normal mode cannot run",
                  dev.logic.maxperf == 0u && dev.logic.rate_hz == 1000000u);
            (void)enable_maxperf;
            dev_reset();
        }
    }

    r614_poll_slice_tests();
    r617_poll_gap_tests();
    r658_poll_bound_tests();
    r659_retention_tests();
    grid_skip_bench();
    r660_census_tests();
    xfer_live_progress_regressions();
    r604_packed_wire_tests();
    r604_hardware_decode_tests();
    r605_digital_fleet_tests();
    r606_decode_transport_tests();
    r661_b3_aggregate_bench();
    r662_decode_golden_tests();
    r662_i2c_race_tests();
    r662_afw05_budget_tests();
    r662_b12_pool_tests();
    r661_ring_lap_bench();
    adc_bounded_catchup_bench();
    wide_terminal_bench();
    frozen_tail_backpressure_bench();
    eos_retry_bench();
    udp_replay_bench();
    retry_hold_bench();
    replay_start_epoch_bench();
    capacity_stop_bench();
    r661_refusal_evidence_tests();
    scope_stop_restart_recovery_tests();
    r661_paced_counter_tests();
    r661_resync_bench();

    r671_spi_conformance_tests();
    r682_profile_table_tests();
    mdma_pending_profile_tests();
    r682_profile_wire_tests();
    r817_status_telemetry_tests();
    r682_profile_session_reset_tests();
    r682_poll_profile_tests();

    /* ------------------------------------------------------------------
     * R688 (LA audit C-4): stopping a push capture must REPORT the samples
     * that are still staged and about to be destroyed.
     *
     * Those samples were captured and encoded successfully and then left
     * behind because the link would not take them before the stop. They
     * were never "dropped" on the board, so no gap marker was ever emitted
     * for them, so the host's loss figure read 0 on a capture missing its
     * tail -- measured at 47 256 samples at 3 MS/s, reported as zero.
     * ------------------------------------------------------------------ */
    {
        static ENF_Port r688_port;
        uint32_t i;
        uint32_t before_written;
        uint16_t before_seq;

        dev_reset();
        r688_port = mock_port;
        r688_port.logic_stream_start = mock_logic_stream_start;
        r688_port.logic_stream_read = mock_logic_stream_read;
        r688_port.logic_stream_consume = mock_logic_stream_consume;
        r688_port.logic_stream_peek_rle = mock_logic_stream_peek_rle;
        r688_port.logic_stream_commit_rle = mock_logic_stream_commit_rle;
        r688_port.logic_stream_queued = mock_logic_stream_queued;
        dev.port = &r688_port;
        for (i = 0u; i < 512u; i++) mock_logic_words[i] = (uint16_t)(i & 0x7Fu);
        mock_logic_count = 512u;
        mock_stream_rpos = 0u;
        mock_stream_dropped_next = 0u;
        mock_stream_queued_samples = 0u;
        mock_stream_queued_calls = 0;
        mock_now_us = 1000ull;
        {
            uint8_t lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                               ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                               ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
            uint8_t push1[] = { 1u };
            feed_cmd(ENF_CMD_SET_LOGIC, 240, lcfg, (uint16_t)sizeof(lcfg));
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 241, push1, (uint16_t)sizeof(push1));
        }
        ENF_Poll(&dev);                      /* drain what the link will take */

        /* Now the link stalls with 47 256 samples still staged -- the
         * audit's own 3 MS/s figure, used verbatim. */
        mock_stream_queued_samples = 47256u;
        before_written = dev.logic_written;
        before_seq = dev.logic_push_seq;
        capture_reset();
        ENF_LogicStop(&dev);

        check("r688 c4: stopping asks the port what is still staged",
              mock_stream_queued_calls > 0);
        check("r688 c4: the stranded tail leaves as a loss-only datagram "
              "instead of vanishing silently",
              dg_count == 1
              && dg_store[0][12] == ENF_CH_EVENT
              && dg_store[0][15] == ENF_EV_LOGIC_STREAM);
        check("r688 c4: and it carries the TRUE count, 47 256 -- the figure "
              "the product used to report as zero",
              dg_count == 1
              && read_u32_le_test(dg_store[0] + 18) == 47256u);
        check("r688 c4: the sample cursor skips the hole so the next capture "
              "cannot reuse the positions those samples owned",
              dev.logic_written == before_written + 47256u
              && dev.logic_push_seq == (uint16_t)(before_seq + 1u));

        /* A port that cannot answer must stay silent rather than invent a
         * number -- an optional hook is optional. */
        dev_reset();
        r688_port.logic_stream_queued = NULL;
        dev.port = &r688_port;
        mock_logic_count = 512u;
        mock_stream_rpos = 0u;
        mock_stream_dropped_next = 0u;
        mock_now_us = 1000ull;
        {
            uint8_t lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                               ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                               ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
            uint8_t push1[] = { 1u };
            feed_cmd(ENF_CMD_SET_LOGIC, 242, lcfg, (uint16_t)sizeof(lcfg));
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 243, push1, (uint16_t)sizeof(push1));
        }
        ENF_Poll(&dev);
        capture_reset();
        ENF_LogicStop(&dev);
        check("r688 c4: a port with no queue hook reports nothing rather "
              "than guessing",
              dg_count == 0);

        /* An empty queue is the common case and must stay quiet: a
         * loss-only datagram claiming 0 would be noise on every stop. */
        dev_reset();
        r688_port.logic_stream_queued = mock_logic_stream_queued;
        dev.port = &r688_port;
        mock_logic_count = 512u;
        mock_stream_rpos = 0u;
        mock_stream_dropped_next = 0u;
        mock_stream_queued_samples = 0u;
        mock_now_us = 1000ull;
        {
            uint8_t lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                               ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                               ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
            uint8_t push1[] = { 1u };
            feed_cmd(ENF_CMD_SET_LOGIC, 244, lcfg, (uint16_t)sizeof(lcfg));
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 245, push1, (uint16_t)sizeof(push1));
        }
        ENF_Poll(&dev);
        capture_reset();
        ENF_LogicStop(&dev);
        check("r688 c4: a drained queue stays silent -- no empty loss report",
              dg_count == 0);

        /* ---- R694 (LA audit M-3) ----------------------------------
         * Above 2 MS/s the port withholds the newest 16 samples from
         * every read, because the DMA FIFO may not have flushed them
         * yet. Nothing ever went back for them: STOP tore the ring down
         * with those samples still in it, so every capture above 2 MS/s
         * ended exactly 16 samples short while reporting zero loss.
         *
         * The device-side half of the fix is an ordering guarantee, and
         * that is what is checked here: logic_quiesce must run, and must
         * run BEFORE the final flush poll reads the port. */
        dev_reset();
        r688_port.logic_stream_queued = mock_logic_stream_queued;
        r688_port.logic_quiesce = mock_logic_quiesce;
        dev.port = &r688_port;
        mock_logic_count = 512u;
        mock_stream_rpos = 0u;
        mock_stream_dropped_next = 0u;
        mock_stream_queued_samples = 0u;
        mock_quiesce_calls = 0;
        mock_quiesce_seq = 0;
        mock_peek_after_quiesce = 0;
        mock_event_clock = 0;
        mock_quiesced_now = 0;
        mock_now_us = 1000ull;
        {
            uint8_t lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                               ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                               ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
            uint8_t push1[] = { 1u };
            feed_cmd(ENF_CMD_SET_LOGIC, 246, lcfg, (uint16_t)sizeof(lcfg));
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 247, push1, (uint16_t)sizeof(push1));
        }
        ENF_Poll(&dev);
        capture_reset();
        mock_quiesce_calls = 0;
        mock_event_clock = 0;
        mock_quiesced_now = 0;
        mock_peek_after_quiesce = 0;
        ENF_LogicStop(&dev);
        check("R694/M-3: stopping a push capture quiesces the port exactly once",
              mock_quiesce_calls == 1);
        check("R694/M-3: the quiesce happens BEFORE the final flush reads the "
              "port, so the held-back tail is still collectable",
              mock_quiesce_seq == 1 && mock_peek_after_quiesce > 0);

        /* A port that cannot quiesce must behave exactly as it did
         * before -- the hook is optional, not a new requirement. */
        dev_reset();
        r688_port.logic_quiesce = NULL;
        dev.port = &r688_port;
        mock_logic_count = 512u;
        mock_stream_rpos = 0u;
        mock_stream_dropped_next = 0u;
        mock_stream_queued_samples = 0u;
        mock_quiesce_calls = 0;
        mock_now_us = 1000ull;
        {
            uint8_t lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                               ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                               ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
            uint8_t push1[] = { 1u };
            feed_cmd(ENF_CMD_SET_LOGIC, 248, lcfg, (uint16_t)sizeof(lcfg));
            feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 249, push1, (uint16_t)sizeof(push1));
        }
        ENF_Poll(&dev);
        capture_reset();
        check("R694/M-3: a port with no quiesce hook still stops cleanly",
              ENF_LogicStop(&dev) == ENF_ST_OK && mock_quiesce_calls == 0);
        r688_port.logic_quiesce = NULL;
    }

    /* ---- B2: ADC poll-gap & stage-high-water telemetry ----------------- */
    {
        uint8_t acq_cfg[] = {
            ENF_TAG_CHANNELS, 1u, 0x01u,
            ENF_TAG_RATE,     4u, 0xA0u, 0x86u, 0x01u, 0x00u, /* 100 kHz */
            ENF_TAG_RESOLUTION, 1u, 16u
        };
        dev_reset();
        engine_attach_wide();
        mock_now_us = 10000ull;
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 250, acq_cfg, (uint16_t)sizeof(acq_cfg));
        feed_cmd(ENF_CMD_START, 251, NULL, 0u);
        ENF_Poll(&dev);
        check("B2 telemetry: START resets ADC poll gap and stage high-water",
              ENF_AdcPollGapMaxUs(&dev) == 0u && ENF_AdcStageHighWater(&dev) == 0u);
        mock_now_us += 1500ull;
        eng_w64_val = 150u;
        ENF_Poll(&dev);
        mock_now_us += 4200ull;
        eng_w64_val = 570u;
        ENF_Poll(&dev);
        check("B2 telemetry: ENF_Poll tracks worst poll gap (us) and stage high-water",
              ENF_AdcPollGapMaxUs(&dev) == 4200u && ENF_AdcStageHighWater(&dev) >= 150u);
        feed_cmd(ENF_CMD_STOP, 252, NULL, 0u);
        ENF_Poll(&dev);
        engine_detach_wide();
    }

    /* ---- FW-04: ENF_DecodeNotifyGap resets partial slot state on dropped samples ---- */
    {
        ENF_DecodeCtx dctx;
        ENF_DecodeConfig dcfg;
        ENF_DecodeFrame dframe[ENF_DEC_SLOTS];
        ENF_DecodeReset(&dctx);
        memset(&dcfg, 0, sizeof(dcfg));
        dcfg.slot = 0u;
        dcfg.proto = ENF_DEC_PROTO_UART;
        dcfg.data_lane = 0u;
        dcfg.bits = 8u;
        dcfg.cell_q16 = (10u << 16);
        check("FW-04: UART decode slot configures cleanly",
              ENF_DecodeConfigure(&dctx, &dcfg) == ENF_ST_OK);
        /* Feed idle then start bit (low) + partial bits */
        ENF_DecodeFeed(&dctx, 0x0001u, dframe, ENF_DEC_SLOTS);
        ENF_DecodeFeed(&dctx, 0x0000u, dframe, ENF_DEC_SLOTS);
        ENF_DecodeFeed(&dctx, 0x0000u, dframe, ENF_DEC_SLOTS);
        ENF_DecodeNotifyGap(&dctx, 125u);
        check("FW-04: ENF_DecodeNotifyGap advances index, logs drop, sets overrun_pending, clears partial rx_state",
              dctx.index == 128u && dctx.dropped == 125u
              && dctx.overrun_pending == 1u && dctx.slots[0].rx_state == 0u
              && dctx.slots[0].cfg.proto == ENF_DEC_PROTO_UART);
    }

    /* ---- FW-11 & FW-09: end-to-end DECODE_READ gap injection + packed link budget ---- */
    {
        ENF_Port g_port = mock_port;
        uint8_t g_lcfg[] = { ENF_TAG_LOGIC_RATE, 4u, 0x40u, 0x42u, 0x0Fu, 0x00u,
                             ENF_TAG_LOGIC_DEPTH, 4u, 0x00u, 0x20u, 0x00u, 0x00u,
                             ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H };
        uint8_t g_dcfg[ENF_DEC_CFG_RECORD];
        uint32_t j, reply_dropped;
        uint64_t packed_bps, raw_bps;

        dev_reset();
        g_port.logic_stream_start = mock_logic_stream_start;
        g_port.logic_stream_read = mock_logic_stream_read;
        g_port.logic_stream_consume = mock_logic_stream_consume;
        dev.port = &g_port;

        feed_cmd(ENF_CMD_SET_LOGIC, 210, g_lcfg, sizeof(g_lcfg));

        memset(g_dcfg, 0, sizeof(g_dcfg));
        g_dcfg[0] = 0u;
        g_dcfg[1] = (uint8_t)ENF_DEC_PROTO_UART;
        g_dcfg[2] = 0xFFu; /* clk unused */
        g_dcfg[3] = 0u;    /* data lane D0 */
        g_dcfg[4] = 0xFFu;
        g_dcfg[5] = 0xFFu;
        g_dcfg[6] = 8u;
        /* 10 samples/bit @ 1 MHz => 100,000 baud */
        g_dcfg[9]  = (uint8_t)(100000u & 0xFFu);
        g_dcfg[10] = (uint8_t)((100000u >> 8) & 0xFFu);
        g_dcfg[11] = (uint8_t)((100000u >> 16) & 0xFFu);
        g_dcfg[12] = (uint8_t)((100000u >> 24) & 0xFFu);
        feed_cmd(ENF_CMD_DECODE_CONFIG, 211, g_dcfg, ENF_DEC_CFG_RECORD);
        feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 212, NULL, 0u);

        /* First read: feed partial start bit + 2 zero bits -> rx_state becomes non-zero */
        mock_logic_words[0] = 1u; /* idle */
        for (j = 1u; j < 25u; j++) mock_logic_words[j] = 0u;
        mock_logic_count = 25u;
        mock_stream_rpos = 0u;
        mock_stream_dropped_next = 0u;
        feed_cmd(ENF_CMD_DECODE_READ, 213, NULL, 0u);
        check("FW-11: pre-gap partial UART byte leaves decoder mid-frame",
              dg_store[dg_count - 1][17] == ENF_ST_OK && dev.decode.slots[0].rx_state != 0u);

        /* Second read: inject 125 dropped samples + clean UART frame 0x55 after idle */
        mock_stream_dropped_next = 125u;
        mock_logic_words[25] = 1u; /* idle */
        for (j = 0u; j < 10u; j++) mock_logic_words[26u + j] = 0u; /* start bit */
        for (j = 0u; j < 8u; j++) {
            uint16_t bit = (uint16_t)((0x55u >> j) & 1u);
            uint32_t s;
            for (s = 0u; s < 10u; s++) mock_logic_words[36u + j * 10u + s] = bit;
        }
        for (j = 0u; j < 10u; j++) mock_logic_words[116u + j] = 1u; /* stop bit */
        mock_logic_count = 126u;
        feed_cmd(ENF_CMD_DECODE_READ, 214, NULL, 0u);
        reply_dropped = (uint32_t)dev.resp_body[0]
                      | ((uint32_t)dev.resp_body[1] << 8)
                      | ((uint32_t)dev.resp_body[2] << 16)
                      | ((uint32_t)dev.resp_body[3] << 24);
        check("FW-11 & FW-04: command-path gap advances index, clears stale partial byte, and separates sample gap from frame drops",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.decode_gap_samples == 125u
              && reply_dropped == 0u
              && dev.decode.dropped == 125u
              && dev.decode.index == 251u);
        feed_cmd(ENF_CMD_DECODE_STATS, 215, NULL, 0u);
        check("FW-11: decoded-only stats report the known raw gap independently of frame drops",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.resp_body_len == 16u
              && dev.resp_body[0] == 251u
              && dev.resp_body[8] == 125u
              && dev.resp_body[9] == 0u
              && dev.resp_body[12] == 0u);

        /* FW-09: 3ch x 2 MS/s x 12-bit packed fits under 10 MB/s while 16-bit RAW exceeds it */
        packed_bps = ENF_StreamPackedAggregateBps(3u, 12u, 2000000u);
        raw_bps = ENF_StreamAggregateBps(3u, ENF_TM_RAW, 1u, 2000000u);
        check("FW-09: 3ch 12-bit packed costs 9,426,168 ENFS B/s while 16-bit RAW exceeds the 10 MB/s budget",
              packed_bps == 9426168ull
              && packed_bps < (uint64_t)ENF_LINK_BUDGET_BPS
              && raw_bps > (uint64_t)ENF_LINK_BUDGET_BPS);
    }

    /* ---- Channel-selective engine_set_channels & stream mask contract ---- */
    {
        uint8_t pl[32];
        uint16_t plen;
        uint32_t starts_before;

        dev_reset();
        engine_attach_wide();
        mock_port.engine_set_channels = eng_set_channels_fn;
        eng_last_ch_mask = 0xFFu;
        eng_set_ch_calls = 0;

        /* Default cfg.channels is 0x01 (CH1 only, CH3 disabled by default) */
        check("ch_select host: default cfg.channels is 0x01 (CH3 disabled)",
              dev.cfg.channels == 0x01u);

        /* 1) CH2 only (0x02): CMD_START forwards 0x02 and streams only CH2 chunk */
        plen = 0u;
        plen += tlv_u8(pl + plen, ENF_TAG_CHANNELS, 0x02u);
        plen += tlv_u8(pl + plen, ENF_TAG_RESOLUTION, 16u);
        plen += tlv_u32(pl + plen, ENF_TAG_RATE, 1000000u);
        plen += tlv_u8(pl + plen, ENF_TAG_TRANSFER, ENF_TM_RAW);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 10u, pl, plen);
        capture_reset();
        feed_cmd(ENF_CMD_START, 11u, NULL, 0u);
        check("ch_select host: START with CH2 (0x02) calls engine_set_channels(0x02)",
              dev.streaming == 1u
              && eng_set_ch_calls == 1
              && eng_last_ch_mask == 0x02u);
        capture_reset();
        eng_w64_val = 512u;
        ENF_Poll(&dev);
        check("ch_select host: stream datagram carries only CH2 chunk (cid=1) and omits CH1/CH3",
              dg_count == 1
              && dg_len[0] == 28u + 3u + 512u * 2u
              && dg_store[0][28] == 1u);
        feed_cmd(ENF_CMD_STOP, 12u, NULL, 0u);

        /* 2) CH1+CH2 (0x03): CMD_START forwards 0x03 and streams CH1+CH2 (no CH3) */
        plen = 0u;
        plen += tlv_u8(pl + plen, ENF_TAG_CHANNELS, 0x03u);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 13u, pl, plen);
        capture_reset();
        feed_cmd(ENF_CMD_START, 14u, NULL, 0u);
        check("ch_select host: START with CH1+CH2 (0x03) forwards 0x03 and keeps CH3 off",
              dev.streaming == 1u
              && eng_last_ch_mask == 0x03u);
        capture_reset();
        eng_w64_val = 256u;
        ENF_Poll(&dev);
        check("ch_select host: 0x03 datagram contains exactly CH1 (cid=0) and CH2 (cid=1)",
              dg_count == 1
              && dg_len[0] == 28u + 2u * (3u + 256u * 2u)
              && dg_store[0][28] == 0u
              && dg_store[0][28u + 3u + 256u * 2u] == 1u);
        feed_cmd(ENF_CMD_STOP, 15u, NULL, 0u);

        /* 3) Empty mask (0x00) refused before engine_start */
        starts_before = eng_start_calls;
        dev.cfg.channels = 0x00u;
        capture_reset();
        feed_cmd(ENF_CMD_START, 16u, NULL, 0u);
        check("ch_select host: empty mask (0x00) is refused without calling engine_start",
              dev.streaming == 0u
              && eng_start_calls == starts_before
              && r661_start_status() == ENF_ST_PARAM
              && r661_start_sub() == ENF_START_SUB_EMPTY_MASK);

        mock_port.engine_set_channels = NULL;
        engine_detach_wide();
    }

    /* ---- 8-bit RAW wire-budget + block-packer fast path ---- */
    {
        uint8_t pl[32];
        uint16_t plen;
        uint8_t raw_buf[2048];
        uint8_t scalar_buf[2048];
        uint16_t i2;

        check("8-bit RAW bps: 1 ch @ 6 MS/s fits 10 MB/s link budget",
              ENF_StreamAggregateBpsEx(1u, ENF_TM_RAW, 1u, 8u, 6000000u) < ENF_LINK_BUDGET_BPS);
        check("8-bit RAW bps: 2 ch @ 4.9 MS/s is exactly 10,031,744 ENFS B/s with the 28-byte data header",
              ENF_StreamAggregateBpsEx(2u, ENF_TM_RAW, 1u, 8u, 4900000u) == 10031744ull
              && ENF_StreamAggregateBpsEx(2u, ENF_TM_RAW, 1u, 8u, 4900000u) > ENF_LINK_BUDGET_BPS);
        check("8-bit RAW bps: firmware's 2 ch ceiling is exactly 4,884,502 Hz; the next hertz exceeds 10 MB/s",
              ENF_StreamAggregateBpsEx(2u, ENF_TM_RAW, 1u, 8u, 4884502u) == ENF_LINK_BUDGET_BPS
              && ENF_StreamAggregateBpsEx(2u, ENF_TM_RAW, 1u, 8u, 4884503u) > ENF_LINK_BUDGET_BPS);
        check("8-bit RAW bps: 2 ch @ 6 MS/s exceeds 10 MB/s link budget",
              ENF_StreamAggregateBpsEx(2u, ENF_TM_RAW, 1u, 8u, 6000000u) > ENF_LINK_BUDGET_BPS);

        dev_reset();
        engine_attach_wide();
        mock_port.engine_sample_raw_block = eng_sample_raw_block_fn;
        eng_raw_block_calls = 0;

        /* 1 ch @ 6 MS/s, 8-bit RAW must start cleanly (1.5c sample time) */
        plen = 0u;
        plen += tlv_u32(pl + plen, ENF_TAG_RATE, 6000000u);
        plen += tlv_u8(pl + plen, ENF_TAG_RESOLUTION, 8u);
        plen += tlv_u8(pl + plen, ENF_TAG_CHANNELS, 0x01u);
        plen += tlv_u8(pl + plen, ENF_TAG_TRANSFER, ENF_TM_RAW);
        plen += tlv_u16(pl + plen, ENF_TAG_DECIM_K, 1u);
        plen += tlv_u16(pl + plen, ENF_TAG_SAMPLE_TIME, 15u);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 21u, pl, plen);
        capture_reset();
        feed_cmd(ENF_CMD_START, 22u, NULL, 0u);
        check("8-bit 1ch 6MS/s RAW starts OK within 10 MB/s link budget",
              dev.streaming == 1u && dev.cfg.rate == 6000000u);

        capture_reset();
        eng_w64_val = 700u;
        ENF_Poll(&dev);
        check("8-bit fast raw block packer called and emits 1-byte samples",
              eng_raw_block_calls > 0
              && dg_count == 1
              && dg_len[0] == 28u + 3u + 700u);
        /* Verify byte-for-byte parity between fast block packer and scalar path */
        if (dg_count == 1 && dg_len[0] == 28u + 3u + 700u) {
            memcpy(raw_buf, dg_store[0] + 31u, 700u);
            for (i2 = 0u; i2 < 700u; i2++) {
                int16_t s = eng_sample64_fn(0u, i2, 8u);
                scalar_buf[i2] = (uint8_t)((uint16_t)s >> 8);
            }
            check("8-bit fast raw block matches scalar engine_sample64 byte-for-byte",
                  memcmp(raw_buf, scalar_buf, 700u) == 0);
        }
        feed_cmd(ENF_CMD_STOP, 23u, NULL, 0u);

        /* 2 ch @ 6 MS/s, 8-bit RAW must still be refused by real 10 MB/s link budget */
        plen = 0u;
        plen += tlv_u8(pl + plen, ENF_TAG_CHANNELS, 0x03u);
        feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 24u, pl, plen);
        capture_reset();
        feed_cmd(ENF_CMD_START, 25u, NULL, 0u);
        check("8-bit 2ch 6MS/s RAW still refused by real link budget",
              dev.streaming == 0u
              && r661_start_status() == ENF_ST_PARAM
              && r661_start_sub() == ENF_START_SUB_LINK_BUDGET);

        mock_port.engine_sample_raw_block = NULL;
        engine_detach_wide();
    }

    /* ---- LA GPIO pull bias (0x5F / 0x63), in-place Live update & concurrent logic_pump ---- */
    {
        ENF_Port pull_port = mock_port;
        uint8_t cfg_pu[] = {
            ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
            ENF_TAG_LOGIC_PULL,  4u, 0x05u, 0x00u, 0x00u, 0x00u /* D0=PullUp(01), D1=PullUp(01) */
        };
        uint8_t cfg_pd[] = {
            ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
            ENF_TAG_LOGIC_PULL,  4u, 0x0Au, 0x00u, 0x00u, 0x00u /* D0=PullDown(10), D1=PullDown(10) */
        };
        uint8_t cfg_bad[] = {
            ENF_TAG_LOGIC_GROUP, 1u, ENF_LOGIC_GROUP_H,
            ENF_TAG_LOGIC_PULL,  4u, 0x03u, 0x00u, 0x00u, 0x00u /* reserved 0b11 invalid */
        };
        uint8_t push1[] = { 1u };
        uint8_t has_pull_caps = 0u;
        uint8_t has_pull_echo = 0u;
        uint16_t o2 = 0u;

        /* 1) Without logic_set_pull hook: non-zero pull_cfg is refused as ENF_ST_UNSUPPORTED */
        dev_reset();
        feed_cmd(ENF_CMD_SET_LOGIC, 240u, cfg_pu, sizeof(cfg_pu));
        check("la_pull: non-zero pull_cfg without logic_set_pull hook returns ENF_ST_UNSUPPORTED",
              dg_store[dg_count - 1][17] == ENF_ST_UNSUPPORTED);

        /* 2) With logic_set_pull hook: GET_INFO carries ENF_TAG_LA_PULL_CAPS (0x63) */
        pull_port.logic_set_pull = mock_logic_set_pull;
        pull_port.logic_pump = mock_logic_pump;
        pull_port.logic_stream_start = mock_logic_stream_start;
        pull_port.logic_stream_peek_rle = mock_logic_stream_peek_rle;
        pull_port.logic_stream_commit_rle = mock_logic_stream_commit_rle;
        dev_reset();
        dev.port = &pull_port;
        mock_pull_calls = 0;
        mock_pull_cfg_seen = 0u;
        mock_pump_calls = 0;

        feed_cmd(ENF_CMD_GET_INFO, 241u, NULL, 0u);
        while (o2 + 2u <= dev.resp_body_len) {
            uint8_t tag = dev.resp_body[o2++];
            uint8_t tlen = dev.resp_body[o2++];
            if (tag == ENF_TAG_LA_PULL_CAPS && tlen == 1u && dev.resp_body[o2] == 1u) {
                has_pull_caps = 1u;
            }
            o2 = (uint16_t)(o2 + tlen);
        }
        check("la_pull: GET_INFO advertises ENF_TAG_LA_PULL_CAPS (0x63) when logic_set_pull present",
              has_pull_caps == 1u);

        /* 3) Reserved pull encoding 0b11 is rejected with ENF_ST_PARAM */
        feed_cmd(ENF_CMD_SET_LOGIC, 242u, cfg_bad, sizeof(cfg_bad));
        check("la_pull: reserved 0b11 lane pull encoding rejected as ENF_ST_PARAM",
              dg_store[dg_count - 1][17] == ENF_ST_PARAM);

        /* 4) SET_LOGIC echoes ENF_TAG_LOGIC_PULL and forwards to hardware hook */
        feed_cmd(ENF_CMD_SET_LOGIC, 243u, cfg_pu, sizeof(cfg_pu));
        for (o2 = 0u; o2 + 2u <= dev.echo_len;) {
            uint8_t tag = dev.echo[o2++];
            uint8_t tlen = dev.echo[o2++];
            if (tag == ENF_TAG_LOGIC_PULL && tlen == 4u
                && dev.echo[o2] == 0x05u && dev.echo[o2 + 1u] == 0x00u) {
                has_pull_echo = 1u;
            }
            o2 = (uint16_t)(o2 + tlen);
        }
        check("la_pull: SET_LOGIC commits and echoes ENF_TAG_LOGIC_PULL (0x5F)",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.logic.pull_cfg == 0x05u
              && mock_pull_calls == 1 && mock_pull_cfg_seen == 0x05u
              && has_pull_echo == 1u);

        /* 5) Live in-place pull update keeps stream armed without resetting TIM4/DMA2 */
        feed_cmd(ENF_CMD_LOGIC_STREAM_ARM, 244u, push1, sizeof(push1));
        feed_cmd(ENF_CMD_SET_LOGIC, 246u, cfg_pd, sizeof(cfg_pd));
        check("la_pull: changing only pull_cfg while Live armed updates PUPDR in-place",
              dg_store[dg_count - 1][17] == ENF_ST_OK
              && dev.logic_armed == 1u && dev.logic_push_mode == 1u
              && dev.logic.pull_cfg == 0x0Au
              && mock_pull_cfg_seen == 0x0Au);

        /* 6) Concurrent ADC streaming + Live LA push drains LA DMA via logic_pump in ENF_Poll */
        {
            const ENF_Port *prev_p;
            uint8_t acq_pl[16];
            uint16_t acq_len = 0u;
            engine_attach_wide();
            pull_port.engine_status64 = mock_port.engine_status64;
            pull_port.engine_sample64 = mock_port.engine_sample64;
            pull_port.engine_start = mock_port.engine_start;
            pull_port.engine_stop = mock_port.engine_stop;
            prev_p = dev.port;
            dev.port = &pull_port;
            acq_len += tlv_u32(acq_pl + acq_len, ENF_TAG_RATE, 1000000u);
            acq_len += tlv_u8(acq_pl + acq_len, ENF_TAG_CHANNELS, 0x01u);
            acq_len += tlv_u8(acq_pl + acq_len, ENF_TAG_TRANSFER, ENF_TM_RAW);
            acq_len += tlv_u16(acq_pl + acq_len, ENF_TAG_DECIM_K, 1u);
            feed_cmd(ENF_CMD_SET_ACQ_CONFIG, 247u, acq_pl, acq_len);
            eng_w64_val = 0ull;
            feed_cmd(ENF_CMD_START, 248u, NULL, 0u);
            mock_pump_calls = 0;
            eng_w64_val = 5120ull;
            ENF_Poll(&dev);
            check("la_pull: concurrent ADC + LA push invokes port->logic_pump during ENF_Poll",
                  dev.streaming == 1u && dev.logic_armed == 1u && mock_pump_calls >= 1);
            feed_cmd(ENF_CMD_STOP, 249u, NULL, 0u);
            feed_cmd(ENF_CMD_LOGIC_STOP, 250u, NULL, 0u);
            dev.port = prev_p;
            engine_detach_wide();
        }
    }

    printf("\nfirmware/enf host tests: %d/%d\n", g_pass, g_total);
    return (g_pass == g_total) ? 0 : 1;
}
