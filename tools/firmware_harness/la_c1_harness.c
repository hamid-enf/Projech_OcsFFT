/* la_c1_harness.c — R716 harness for audit V2-1 C-1 and m-1.
 *
 * HOW TO BUILD AND RUN (from firmware/enf/tests, which owns the stubs):
 *
 *   cd firmware/enf/tests
 *   F=../../../libs/FFT_lib/src
 *   gcc -std=c99 -O2 -I. -I.. -Istubs -I../../../libs/FFT_lib/include \
 *       -DSCB_InvalidateDCache_by_Addr=stub_scb_inv_orig \
 *       -c stubs/stub_impl.c -o build/stub_impl_h.o
 *   gcc -std=c99 -O2 -I. -I.. -Istubs -I../../../libs/FFT_lib/include \
 *       ../../../tools/firmware_harness/la_c1_harness.c \
 *       ../enf_fft.c ../enf_fft_engine.c ../enf_crc.c ../enf_config.c \
 *       ../enf_pack.c ../enf_stream.c ../enf_logic.c ../enf_prof.c \
 *       $F/*.c build/stub_impl_h.o -o build/la_c1 -lm
 *   ./build/la_c1
 *
 * The -D on the first command renames the stub's own cache-invalidate so
 * this file can wrap it: that wrapper is where the free-running DMA is
 * modelled. It lives under tools/ rather than firmware/enf/ because the
 * portability check (static battery) rightly refuses a board header
 * anywhere in firmware/enf except enf_stm32_port.c itself.
 *
 * It is NOT part of run.sh: it takes a few seconds per row and it models
 * a cost the board has not yet been measured at. The numbers it produced
 * for R716 are recorded in docs/AUDIT_V2_ADJUDICATION.md.
 *
 * ----------------------------------------------------------------------
 *
 * The REAL enf_stm32_port.c is #included verbatim, so every static is
 * reachable and no behaviour is re-implemented. What is modelled is the
 * part a PC does not have:
 *
 *   the DMA  — free-running. It advances with the model clock and WRITES
 *              the truth byte for each absolute sample index into the ring
 *              at index % depth, so a position the writer has lapped
 *              really does hold the newer sample.
 *   the cost — the pump's time per raw sample. Charged inside the cache
 *              invalidate, which la_copy_contig_span calls exactly once
 *              per copied span: that is where the reader spends its time
 *              and where the writer gets to overtake it.
 *
 * The measurement is the audit's own: WRONG_AT_OWN_INDEX — every sample
 * the host reconstructs at absolute index i, compared with truth(i).
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "stm32h7xx_hal.h"

/* ---- the model, declared before the port so the hook can see it ------- */
static int      m_on = 0;
static double   m_c_ns = 0.0;        /* pump cost per raw sample, ns */
static double   m_rate = 0.0;        /* samples per second */
static double   m_now_ns = 0.0;      /* model clock */
static uint64_t m_produced = 0;      /* absolute samples the DMA has written */
static uint32_t m_depth = 0;
static uint8_t *m_ring = NULL;
static uint32_t m_cyc_per_us = 480u; /* stub DWT basis */

extern DWT_Type stub_dwt;

static uint8_t truth_byte(uint64_t k)
{
    /* runs of 8 samples (so RLE behaves like a real bus), carrying a
     * 7-bit value with a 1024-sample period. 65472 % 1024 = 960, so a
     * whole-ring slip changes the value and cannot hide. */
    uint32_t v = (uint32_t)((k >> 3) & 0x7Fu);
    return (uint8_t)((v & 0x03u) | ((v >> 2) << 3));
}

static uint16_t truth_word(uint64_t k)
{
    uint8_t b = truth_byte(k);
    return (uint16_t)((b & 0x03u) | ((((uint16_t)b >> 3) & 0x1Fu) << 2));
}

/* advance the free-running DMA to the model clock, writing truth as it goes */
static void m_advance(void)
{
    uint64_t want;
    if (!m_on || m_depth == 0u || m_ring == NULL) return;
    want = (uint64_t)((m_now_ns * 1e-9) * m_rate);
    if (want > m_produced + (uint64_t)m_depth) {
        /* everything older than one ring is unreachable; jump to the last
         * full lap so the ring still holds exactly the right bytes */
        m_produced = want - (uint64_t)m_depth;
    }
    while (m_produced < want) {
        m_ring[m_produced % m_depth] = truth_byte(m_produced);
        m_produced++;
    }
    stub_dwt.CYCCNT = (uint32_t)((uint64_t)(m_now_ns * 1e-3) * m_cyc_per_us);
}

/* project the DMA cursor into the stub's NDTR/CT, DBM-style */
static void m_publish_cursor(void);

/* the hook: the port's cache invalidate, one call per copied span */
void stub_scb_inv_orig(uint32_t *addr, int32_t dsize);
void SCB_InvalidateDCache_by_Addr(uint32_t *addr, int32_t dsize)
{
    stub_scb_inv_orig(addr, dsize);
    if (m_on && dsize > 0) {
        /* byte mode: one byte per raw sample. The invalidate is rounded up
         * to cache lines; charge the span actually requested. */
        m_now_ns += (double)dsize * m_c_ns;
        m_advance();
        m_publish_cursor();
    }
}

/* ---- the real port, verbatim ------------------------------------------ */
#include "enf_stm32_port.c"

static void m_publish_cursor(void)
{
    uint32_t p, bank, ndtr;
    DMA_Stream_TypeDef *s;
    if (!m_on || la_dbm_bank == 0u || la_dma_h.Instance == NULL) return;
    s = la_dma_h.Instance;
    bank = la_dbm_bank;
    p = (uint32_t)(m_produced % (uint64_t)la_depth);
    ndtr = bank - (p % bank);
    if (((p / bank) % 2u) != 0u) s->CR |= DMA_SxCR_CT;
    else                          s->CR &= ~DMA_SxCR_CT;
    s->NDTR = ndtr;
}

/* ---------------------------------------------------------------------- */

static uint64_t g_written;        /* the host's logic_written */
static uint64_t g_reported_drop;
static uint64_t g_delivered;
static uint64_t g_wrong;
static uint64_t g_first_wrong;
static uint32_t g_seams;
static uint64_t g_last_abs;   /* one past the highest absolute index delivered */

static void run_case(const char *name, uint32_t rate, uint32_t depth,
                     double c_ns, double seconds, int quiet)
{
    const ENF_Port *port;
    uint16_t idx[512], wrd[512];
    uint32_t samples, dropped;
    uint16_t pairs;
    double poll_every_ns = 200000.0;   /* 200 us board poll, as the audit used */
    double t_end = seconds * 1e9;

    memset(&stub_dwt, 0, sizeof stub_dwt);
    m_on = 0;
    (void)ENF_STM32_Init();
    port = ENF_STM32_Port();
    if (port == NULL) { printf("%s: no port\n", name); return; }
    port->logic_set_lane_mask(NULL, 0xFFFFu);
    if (port->logic_stream_start(NULL, rate, depth, ENF_LOGIC_GROUP_H) != 0) {
        printf("%s: stream_start refused\n", name);
        return;
    }

    m_ring = (uint8_t *)la_buf_h_u8;
    m_depth = la_depth;
    m_rate = (double)rate;
    m_c_ns = c_ns;
    m_now_ns = 0.0;
    m_produced = 0;
    m_cyc_per_us = (uint32_t)cyc_per_us;
    g_written = g_reported_drop = g_delivered = g_wrong = g_seams = 0;
    g_last_abs = 0;
    g_first_wrong = (uint64_t)-1;
    m_on = 1;

    while (m_now_ns < t_end) {
        double deadline = m_now_ns + poll_every_ns;
        int did_work = 0;
        m_advance();
        m_publish_cursor();
        while (m_now_ns < deadline) {
            uint32_t j;
            uint64_t base;
            samples = 0u; dropped = 0u;
            pairs = port->logic_stream_peek_rle(NULL, idx, wrd, 512u,
                                                &samples, &dropped);
            if (pairs == 0u && dropped == 0u) break;
            did_work = 1;
            /* enf_logic.c's own index law: first = written + dropped */
            base = g_written + dropped;
            if (dropped > 0u) { g_reported_drop += dropped; g_seams++; }
            for (j = 0u; j < pairs; j++) {
                uint32_t run = (j + 1u < pairs) ? (uint32_t)(idx[j + 1] - idx[j])
                                                : (samples - idx[j]);
                uint32_t r;
                for (r = 0u; r < run; r++) {
                    uint64_t abs = base + idx[j] + r;
                    g_delivered++;
                    if (abs + 1u > g_last_abs) g_last_abs = abs + 1u;
                    if (wrd[j] != truth_word(abs)) {
                        if (g_wrong == 0u) g_first_wrong = abs;
                        g_wrong++;
                    }
                }
            }
            g_written = base + samples;
            port->logic_stream_commit_rle(NULL, (uint16_t)samples);
            if (samples == 0u && dropped == 0u) break;
        }
        if (!did_work && m_now_ns < deadline) m_now_ns = deadline;
    }
    m_on = 0;
    port->logic_stop(NULL);

    {
        unsigned long long missing = (unsigned long long)(g_last_abs - g_delivered);
        printf("R716ROW %-18s fs=%-9u c=%6.1f c*fs=%4.2f deliv=%-9llu "
               "truly_missing=%-9llu reported=%-9llu %s seams=%-5u WRONG=%llu",
               name, rate, c_ns, c_ns * 1e-9 * (double)rate,
               (unsigned long long)g_delivered, missing,
               (unsigned long long)g_reported_drop,
               (missing == g_reported_drop) ? "MATCH " : "MISMATCH",
               g_seams, (unsigned long long)g_wrong);
        if (g_wrong) printf("  first_wrong_at=%llu", (unsigned long long)g_first_wrong);
        printf("\n");
    }
    (void)quiet;
}

static int fixf_report(void);

int main(int argc, char **argv)
{
    int i;
    setvbuf(stdout, NULL, _IONBF, 0);
    printf("== R716 C-1 harness: the pump vs the free-running DMA ==\n");
    printf("   WRONG = samples whose value disagrees with truth at their own "
           "absolute index\n\n");
    (void)argc; (void)argv;

    /* the audit's sweep: below the cliff, and above it */
    run_case("2 MS/s  healthy",   2000000u, 65504u, 347.0, 1.5, 1);
    run_case("5 MS/s  healthy",   5000000u, 65504u, 176.0, 1.5, 1);
    run_case("5 MS/s  SATURATED", 5000000u, 65504u, 233.0, 1.5, 1);
    run_case("5 MS/s  SATURATED", 5000000u, 65504u, 290.0, 1.5, 1);
    run_case("5 MS/s  SATURATED", 5000000u, 65504u, 347.0, 1.5, 1);
    run_case("10 MS/s healthy",  10000000u, 65504u,  50.0, 1.5, 1);
    run_case("10 MS/s SATURATED",10000000u, 65504u, 119.0, 1.5, 1);
    run_case("10 MS/s SATURATED",10000000u, 65504u, 233.0, 1.5, 1);
    (void)fixf_report();
    return 0;
}

/* ---- R716 Fix F (v2-1 m-1): the cursor must never move backwards ------
 *
 * la_overrun_decide is a pure function, so the defect can be put to it
 * directly. The audit's shape: a shallow ring, an estimate that exceeds
 * what is unread but is still SHORTER than the ring, so no lap can have
 * happened and nothing was overwritten. `keep` must then never exceed
 * what is actually unread -- a larger keep rewinds the cursor past the
 * reader, delivers those samples twice and (with the always-report-one
 * clause) leaves Header.First permanently wrong.
 */
static int fixf_report(void)
{
    struct { uint32_t depth, raw, cap; uint64_t est; } v[] = {
        {  1024u,   10u,   960u,  600u },
        {  1024u,    4u,   960u,  900u },
        {   128u,    8u,   112u,  100u },
        {  4096u,   64u,  4000u, 2000u },
        { 65504u,  100u, 65216u, 5000u },
        /* a real lap: est >= depth. The floor still applies here. */
        {  1024u,   10u,   960u, 4000u },
    };
    int i, bad = 0;
    printf("\n== R716 Fix F: no lap, no rewind ==\n");
    for (i = 0; i < (int)(sizeof v / sizeof v[0]); i++) {
        la_overrun_plan p = la_overrun_decide(v[i].raw, v[i].est, v[i].cap,
                                              65535u, 16u, v[i].depth);
        /* judge on the SNAPPED estimate -- the number the decision itself
         * uses. 900 on a 1024 ring snaps to 1028: one real lap. */
        uint64_t se = la_snap_to_ring(v[i].est, v[i].raw, v[i].depth);
        int lap = (se >= (uint64_t)v[i].depth);
        int rewind = (p.keep > v[i].raw);
        int phantom = (!rewind && p.dropped != (v[i].raw - p.keep));
        printf("  depth=%-6u unread=%-5u est=%-6llu snapped=%-6llu %-9s -> "
               "keep=%-6u dropped=%-6u cursor%+d  %s\n",
               v[i].depth, v[i].raw, (unsigned long long)v[i].est,
               (unsigned long long)se, lap ? "LAPPED" : "no lap",
               p.keep, p.dropped, (int)v[i].raw - (int)p.keep,
               lap ? "salvage (unchanged by R716)"
                   : (rewind ? "<-- REWINDS PAST THE READER"
                             : (phantom ? "<-- INVENTS A LOSS" : "ok")));
        if (!lap && (rewind || p.dropped != v[i].raw - p.keep)) bad++;
    }
    printf("  verdict (no-lap rows only): %s\n",
           bad ? "DEFECT PRESENT" : "no rewind, no invented loss");
    return bad;
}
