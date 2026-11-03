/* Exercise the actual STM32 RLE queue and fake-HAL time/NDTR; no MCU. */
#include "../../firmware/enf/enf_stm32_port.c"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

int ENF_FftEngineTick(ENF_Device *dev) { (void)dev; abort(); }
#ifndef RLE_WIRE_INTEGRATION
uint8_t ENF_LogicGroupValid(uint16_t groups) { (void)groups; abort(); }
uint16_t ENF_LogicPackWord(uint16_t h, uint16_t d, uint16_t groups)
{ (void)h; (void)d; (void)groups; abort(); }
uint32_t ENF_LogicSolveTimerRate(uint32_t clk, uint32_t req, uint32_t *psc, uint32_t *arr)
{ (void)clk; (void)req; (void)psc; (void)arr; abort(); }
#endif

static unsigned checks, failures;
static void check(const char *name, int ok)
{
    checks++;
    printf("%s %s\n", ok ? "PASS" : "FAIL", name);
    if (!ok) failures++;
}
static void clear_q(uint32_t cursor)
{
    la_running = 0u; la_circular_mode = 0u; la_depth = 0u;
    la_q_head = la_q_tail = cursor; la_q_dropped = 0u;
    la_lane_mask = 0xffffu; la_q_rem_num = 0ull;
}
static void overrun(void)
{
    la_running = 1u; la_circular_mode = 1u; la_depth = 128u;
    la_dbm_bank = 64u; la_fifo_hold = 0u; la_q_rpos = 10u;
    la_actual_rate = 1000000u; la_q_last_us = 0u; la_q_rem_num = 0ull;
    la_dma_h.Instance = &stub_dma2_stream4;
    stub_dma2_stream4.CR = 0u; stub_dma2_stream4.NDTR = 54u;
    cyc_base = 0u; cyc_last = 0u; cyc_per_us = 480u;
    stub_dwt.CYCCNT = 200u * 480u;
    la_rle_pump_from_dbm();
    la_running = 0u;
}
static uint16_t peek(uint16_t *idx, uint16_t *words, uint16_t max,
                     uint32_t *samples, uint32_t *dropped)
{ return port_logic_stream_peek_rle(NULL, idx, words, max, samples, dropped); }

static void test_overrun(void)
{
    uint16_t before[] = {0,0,0,0,0,1,1,1,1,1}, after[] = {1,1,1,1};
    uint16_t idx[32], wrd[32], n;
    uint32_t samples, dropped;
    clear_q(0u); la_rle_push_words(before, 10u); overrun();
    la_rle_push_words(after, 4u);
    n = peek(idx, wrd, 32u, &samples, &dropped);
    check("raw overrun preserves pre-gap queued data", n == 2u && samples == 10u && dropped == 0u
          && idx[0] == 0u && wrd[0] == 0u && idx[1] == 5u && wrd[1] == 1u);
    n = peek(idx, wrd, 32u, &samples, &dropped);
    check("repeated peek under backpressure remains non-destructive", n == 2u && samples == 10u && dropped == 0u);
    port_logic_stream_commit_rle(NULL, 4u);
    n = peek(idx, wrd, 32u, &samples, &dropped);
    check("partial commit stops before gap", n == 2u && samples == 6u && dropped == 0u
          && idx[0] == 0u && wrd[0] == 0u && idx[1] == 1u && wrd[1] == 1u);
    port_logic_stream_commit_rle(NULL, 6u);
    n = peek(idx, wrd, 32u, &samples, &dropped);
    check("post-gap block reports estimated raw loss before fresh samples", n == 1u && samples == 4u && dropped == 200u
          && idx[0] == 0u && wrd[0] == 1u);
    port_logic_stream_commit_rle(NULL, samples);
    n = peek(idx, wrd, 32u, &samples, &dropped);
    check("successful commit clears that gap once", n == 0u && samples == 0u && dropped == 0u);
}
static uint16_t pressure_word(uint32_t i)
{ return (i & 1u) ? (uint16_t)(1u + 2u * ((i >> 1) & 3u)) : 0u; }
static void test_full(void)
{
    uint16_t input[512], idx[512], wrd[512], n;
    uint32_t samples, dropped, i, j, got = 0u; int prefix_ok = 1;
    clear_q(0u);
    for (i = 0u; i < 512u; i++) input[i] = pressure_word(i);
    for (i = 0u; i < 128u; i++) la_rle_push_words(input, 512u);
    la_rle_push_words(input, 4u);
    n = peek(idx, wrd, 512u, &samples, &dropped);
    check("full queue keeps its oldest queued sample and no premature gap", n == 512u && samples == 512u
          && dropped == 0u && wrd[0] == 0u && wrd[1] == 1u);
    while (got < 65536u) {
        n = peek(idx, wrd, 512u, &samples, &dropped);
        if (n == 0u || samples != n || dropped != 0u || got + samples > 65536u) { prefix_ok = 0; break; }
        for (j = 0u; j < n; j++) if (idx[j] != j || wrd[j] != pressure_word(got + j)) prefix_ok = 0;
        got += samples; port_logic_stream_commit_rle(NULL, samples);
        if (got == 512u) { uint16_t fresh[] = { 7u, 7u }; la_rle_push_words(fresh, 2u); }
    }
    check("all 65536 queued patterned samples survive pressure in order", prefix_ok && got == 65536u);
    n = peek(idx, wrd, 512u, &samples, &dropped);
    check("four unqueued samples form a gap between retained prefix and fresh data", n == 1u && samples == 2u
          && dropped == 4u && wrd[0] == 7u);
    port_logic_stream_commit_rle(NULL, samples);
    n = peek(idx, wrd, 512u, &samples, &dropped);
    check("successful commit acknowledges the gap exactly once", n == 0u && samples == 0u && dropped == 0u);
    clear_q(0u); overrun();
    n = peek(idx, wrd, 512u, &samples, &dropped);
    check("a gap with no subsequent data can be sent by itself", n == 0u && samples == 0u && dropped == 200u);
    port_logic_stream_commit_rle(NULL, 0u);
    n = peek(idx, wrd, 512u, &samples, &dropped);
    check("loss-only commit acknowledges the pending gap exactly once", n == 0u && samples == 0u && dropped == 0u);
}
static void test_cursor_wrap(void)
{
    uint16_t a[] = { 3u, 3u }, b[] = { 3u, 3u, 3u };
    uint16_t idx[8], wrd[8], n; uint32_t samples, dropped;
    clear_q(0xfffffffeu); la_rle_push_words(a, 2u); overrun(); la_rle_push_words(b, 3u);
    n = peek(idx, wrd, 8u, &samples, &dropped);
    check("queue cursor wrap does not merge identical values across a gap", n == 1u && samples == 2u && dropped == 0u && wrd[0] == 3u);
    port_logic_stream_commit_rle(NULL, 2u);
    n = peek(idx, wrd, 8u, &samples, &dropped);
    check("gap marker spanning physical/cursor wrap is decoded before the tail", n == 1u && samples == 3u && dropped == 200u && wrd[0] == 3u);
    port_logic_stream_commit_rle(NULL, samples);
}
/* Independent event-list oracle: one record per input sample or gap,
 * without using any RLE/marker implementation details. */
typedef struct { uint32_t value; uint8_t gap; } Event;
static Event oracle[100000];
static uint32_t first, end, seed = 0x495u;
static uint32_t random32(void)
{ seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return seed; }
static void oracle_gap(uint32_t count)
{
    if (end > first && oracle[end - 1u].gap) {
        uint32_t old = oracle[end - 1u].value;
        oracle[end - 1u].value = count > 0xffffffffu - old ? 0xffffffffu : old + count;
    } else { oracle[end].gap = 1u; oracle[end++].value = count; }
}
static int compare_peek(uint16_t capacity, uint32_t *sample_count, uint32_t *gap_count)
{
    uint16_t idx[16], wrd[16], wantidx[16], wantwrd[16], pairs = 0u, gotpairs;
    uint32_t pos = first, count = 0u, gap = 0u, observed = 0u, observed_gap = 0u;
    if (pos < end && oracle[pos].gap) gap = oracle[pos++].value;
    while (pos < end && !oracle[pos].gap && count < 65535u) {
        uint16_t v = (uint16_t)oracle[pos].value;
        if (pairs == 0u || wantwrd[pairs - 1u] != v) {
            if (pairs == capacity) break;
            wantidx[pairs] = (uint16_t)count; wantwrd[pairs++] = v;
        }
        pos++; count++;
    }
    gotpairs = peek(idx, wrd, capacity, &observed, &observed_gap);
    *sample_count = observed; *gap_count = observed_gap;
    if (gotpairs != pairs || observed != count || observed_gap != gap) return 0;
    for (pos = 0u; pos < pairs; pos++)
        if (idx[pos] != wantidx[pos] || wrd[pos] != wantwrd[pos]) return 0;
    return 1;
}
static void test_oracle(void)
{
    uint32_t iter, count, gap; int ok = 1, repeated = 1;
    first = end = 0u; seed = 0x495u; clear_q(0xfffffffcu);
    for (iter = 0u; iter < 20000u; iter++) {
        uint32_t action = random32() % 10u;
        if (action < 4u) {
            uint16_t buf[12]; uint32_t j, len = 1u + random32() % 12u;
            for (j = 0u; j < len; j++) {
                buf[j] = (uint16_t)(random32() % 4u);
                oracle[end].gap = 0u; oracle[end++].value = buf[j];
            }
            la_rle_push_words(buf, (uint16_t)len);
        } else if (action == 4u) {
            overrun(); oracle_gap(200u);
        } else {
            uint16_t cap = (uint16_t)(1u + random32() % 8u);
            if (!compare_peek(cap, &count, &gap)) { ok = 0; break; }
            if ((random32() & 3u) == 0u) {
                uint32_t count2, gap2;
                if (!compare_peek(cap, &count2, &gap2) || count2 != count || gap2 != gap) repeated = 0;
            }
            if (count != 0u || gap != 0u) {
                uint32_t consume = count ? 1u + random32() % count : 0u, j;
                port_logic_stream_commit_rle(NULL, consume);
                if (gap != 0u) first++;
                for (j = 0u; j < consume; j++) {
                    if (first >= end || oracle[first].gap) { ok = 0; break; }
                    first++;
                }
                if (!ok) break;
            }
        }
        if (end > 99980u) { ok = 0; break; }
    }
    check("20000 randomized pushes, gaps and partial commits match sample-event oracle", ok);
    check("randomized non-destructive peeks preserve queue and gap", repeated && ok);
}
static void test_boundaries(void)
{
    uint16_t zero[] = {0u, 0u}, idx[8], wrd[8], n;
    uint32_t samples, dropped;
    clear_q(0u); la_rle_push_words(zero, 2u); overrun(); la_rle_push_words(zero, 2u);
    n = peek(idx, wrd, 8u, &samples, &dropped);
    check("zero-valued data cannot merge into a marker word", n == 1u && samples == 2u && dropped == 0u && wrd[0] == 0u);
    port_logic_stream_commit_rle(NULL, 100u); /* intentionally too many */
    n = peek(idx, wrd, 8u, &samples, &dropped);
    check("oversize commit cannot consume across a later gap", n == 1u && samples == 2u && dropped == 200u && wrd[0] == 0u);
    n = peek(idx, wrd, 8u, &samples, NULL);
    check("a caller without a loss output cannot silently cross a gap", n == 0u && samples == 0u);
    port_logic_stream_commit_rle(NULL, 2u);
    clear_q(0u); overrun(); overrun();
    n = peek(idx, wrd, 8u, &samples, &dropped);
    check("consecutive gaps combine without introducing a fake sample", n == 0u && samples == 0u && dropped == 400u);
    port_logic_stream_commit_rle(NULL, 0u);
    clear_q(0u); la_q_dropped = 0xfffffff0u; overrun();
    n = peek(idx, wrd, 8u, &samples, &dropped);
    check("unrepresentable combined loss saturates rather than wrapping", n == 0u && samples == 0u && dropped == 0xffffffffu);
}
int main(void)
{
    test_overrun(); test_full(); test_cursor_wrap(); test_boundaries(); test_oracle();
    printf("LOGIC RLE RETENTION: %u passed / %u failed (fake HAL, not board)\n", checks - failures, failures);
    return failures ? 1 : 0;
}
