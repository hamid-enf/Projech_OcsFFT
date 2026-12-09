/*
 * enf_prof.c — R682 (B28 / B30): the board's OWN cycle table.
 *
 * WHY THIS FILE EXISTS
 * --------------------
 * Two review rows asked the same question in two different wordings:
 *
 *   B28 (آزمون):  «جدول DWT و ظرفیت واقعی board، نه تخمین host.»
 *   B30 (بررسی):  «DMA/TIM/ADC/USART و timing FFT/DAC/PWM با اندازه‌گیری
 *                  فیزیکی.»
 *
 * Both want measured cycles from the silicon, and both have stayed
 * queued because the only numbers anyone could produce were host
 * estimates — a PC timing a different compiler's output on a different
 * core, which answers nothing about an H7 running from ITCM with its
 * own caches, its own bus contention and its own interrupt latency.
 *
 * A host estimate cannot be made into a board measurement by trying
 * harder. The only way to close these rows is for the BOARD to do the
 * measuring. This module is the accumulator side of that: the firmware
 * brackets each named site with the DWT cycle counter and hands the
 * deltas here; the host reads the finished table back over the wire
 * with ENF_CMD_GET_PROFILE (0x28).
 *
 * WHAT IS PROVABLE HERE AND WHAT IS NOT
 * -------------------------------------
 * This file is deliberately pure arithmetic — no HAL, no DWT, no
 * register anywhere. Everything in it is therefore exercised by the
 * host battery: the accumulation, the saturation, the min/max law, the
 * wire encoding, the overflow refusals. What CANNOT be proven off the
 * board is the only thing that matters to the rows themselves: whether
 * the numbers that arrive are TRUE. That needs the board, and this
 * module is written so that the day it runs there, nothing between the
 * cycle counter and the host's table is unverified.
 *
 * THE SATURATION LAW
 * ------------------
 * A profile counter that wraps is worse than no profile counter: it
 * reports a small number for a large cost and the reader believes it.
 * Every accumulator here SATURATES and sets a sticky flag, so a
 * saturated site says "at least this much, and I stopped being exact"
 * instead of lying.
 *
 * THE ZERO-SAMPLE LAW
 * -------------------
 * A site with count == 0 is reported with count 0 and all other fields
 * 0 — never with min == 0xFFFFFFFF, which is what the natural
 * "min starts at max" idiom would ship. A reader that sees min 0 and
 * count 0 learns "never ran". A reader that sees min 4294967295 learns
 * nothing and may well plot it.
 */

#include "enf_internal.h"

/* R282-round2 (bottleneck #4): the ADC status fast path's skipped polls.
 * Defined here (top) so RESET can clear them too; folded into site 13 at
 * READ time so a skipped poll costs one increment plus one branch. */
uint32_t adc_status_idle_count;
uint32_t adc_status_idle_cycles;

void ENF_ProfReset(ENF_Prof *p)
{
    /* the idle mirror belongs to the window being cleared */
    adc_status_idle_count = 0u;
    adc_status_idle_cycles = 0u;
    if (!p) {
        return;
    }
    memset(p, 0, sizeof(*p));
}

void ENF_ProfAdd(ENF_Prof *p, uint8_t site, uint32_t cycles)
{
    ENF_ProfSite *s;
    uint64_t t;

    if (!p || site >= ENF_PROF_SITES) {
        return;
    }
    s = &p->site[site];

    /* count: saturating. 2^32 samples at the fastest site this board can
     * reach is days of running, but "days" is exactly what a soak is. */
    if (s->count == 0xFFFFFFFFu) {
        p->saturated |= 1u;
    } else {
        s->count++;
    }

    /* total: 64-bit, saturating. At 480 MHz a u64 of cycles is ~1200
     * years, so this arm is unreachable in practice — it is here because
     * an unreachable arm that exists is cheaper than a wrap that does. */
    t = s->total + (uint64_t)cycles;
    if (t < s->total) {
        s->total = 0xFFFFFFFFFFFFFFFFull;
        p->saturated |= 1u;
    } else {
        s->total = t;
    }

    /* min/max. The first sample seeds BOTH — the zero-sample law above
     * is why min is not pre-loaded with 0xFFFFFFFF. */
    if (s->count == 1u) {
        s->min = cycles;
        s->max = cycles;
    } else {
        if (cycles < s->min) {
            s->min = cycles;
        }
        if (cycles > s->max) {
            s->max = cycles;
        }
    }
}

/* A poll-thread observation, not an MDMA timeout or proof of failure.
 * Called only while a submitted job is busy and has no callback. Once per
 * job, report how long it was pending when polling first noticed >= 1 ms.
 * Unsigned subtraction handles a single DWT wrap; continuous polling must
 * observe the threshold before a full 32-bit wrap. Resetting GET_PROFILE
 * during the same pending job does not re-arm this observation. */
void ENF_ProfMdmaPending(ENF_Prof *p, uint8_t *reported, int channel,
                         uint32_t start, uint32_t now, uint32_t cycles_per_us)
{
    uint32_t elapsed;
    if (p == NULL || reported == NULL || *reported != 0u
        || channel < 0 || channel >= 3 || cycles_per_us == 0u) return;
    elapsed = now - start;
    if ((uint64_t)elapsed < (uint64_t)cycles_per_us * 1000u) return;
    *reported = 1u;
    ENF_ProfAdd(p, (uint8_t)(ENF_PROF_MDMA_PENDING_CH1 + (uint8_t)channel), elapsed);
}

uint32_t ENF_ProfMeanCycles(const ENF_Prof *p, uint8_t site)
{
    const ENF_ProfSite *s;
    uint64_t mean;

    if (!p || site >= ENF_PROF_SITES) {
        return 0u;
    }
    s = &p->site[site];
    if (s->count == 0u) {
        return 0u;
    }
    mean = s->total / s->count;
    return (mean > 0xFFFFFFFFull) ? 0xFFFFFFFFu : (uint32_t)mean;
}

/* The wire record, per site (little-endian, matching every other ENF
 * payload in this firmware):
 *
 *   [site u8][flags u8][count u32][min u32][max u32][mean u32]
 *
 * = 18 bytes. `total` is NOT shipped: it is a u64 whose only consumer is
 * the mean, and shipping a derived value plus both its operands invites
 * the three to disagree on the host. The mean is computed here, once,
 * by the code that owns the arithmetic.
 *
 * flags bit0 = this site saturated (see the saturation law above).
 */
/* Fold the idle-poll mirror into site 13 (ADC_STATUS_POLL) before the
 * table is read. count = real + idle; total = real cycles only, so the
 * mean the host prints stays the cost of a REAL pass -- the number that
 * was 10.63 us in the af6a942 bench. Identity-preserving: nothing is
 * redefined, only added, and both fields saturate like ENF_ProfAdd. */
static void prof_fold_idle_mirror(ENF_Prof *p)
{
    ENF_ProfSite *s;
    uint64_t t;
    uint32_t c;
    if (adc_status_idle_count == 0u && adc_status_idle_cycles == 0u) return;
    if (p == NULL) {
        adc_status_idle_count = 0u;
        adc_status_idle_cycles = 0u;
        return;
    }
    s = &p->site[ENF_PROF_ADC_STATUS_POLL];
    t = (uint64_t)s->total + (uint64_t)adc_status_idle_cycles;
    c = s->count;
    s->total = (t < (uint64_t)s->total) ? 0xFFFFFFFFFFFFFFFFull : t;
    if (c > 0xFFFFFFFFu - adc_status_idle_count) {
        s->count = 0xFFFFFFFFu;
        p->saturated |= 1u;
    } else {
        s->count = c + adc_status_idle_count;
    }
    adc_status_idle_count = 0u;
    adc_status_idle_cycles = 0u;
}

uint16_t ENF_ProfEncode(const ENF_Prof *p, uint8_t *out, uint16_t cap,
                        uint8_t *sites_written)
{
    uint16_t o = 0u;
    prof_fold_idle_mirror((ENF_Prof *)(uintptr_t)p);
    uint8_t i;
    uint8_t n = 0u;

    if (sites_written) {
        *sites_written = 0u;
    }
    if (!p || !out) {
        return 0u;
    }
    for (i = 0u; i < ENF_PROF_SITES; i++) {
        const ENF_ProfSite *s = &p->site[i];
        uint32_t mean;
        if (s->count == 0u) {
            continue;                      /* the zero-sample law: a site that never ran is not a row */
        }
        if ((uint32_t)o + ENF_PROF_REC_BYTES > (uint32_t)cap) {
            break;                         /* the caller's buffer decides how many rows fit */
        }
        mean = ENF_ProfMeanCycles(p, i);
        out[o++] = i;
        out[o++] = (uint8_t)(p->saturated ? 1u : 0u);
        out[o++] = (uint8_t)(s->count & 0xFFu);
        out[o++] = (uint8_t)((s->count >> 8) & 0xFFu);
        out[o++] = (uint8_t)((s->count >> 16) & 0xFFu);
        out[o++] = (uint8_t)((s->count >> 24) & 0xFFu);
        out[o++] = (uint8_t)(s->min & 0xFFu);
        out[o++] = (uint8_t)((s->min >> 8) & 0xFFu);
        out[o++] = (uint8_t)((s->min >> 16) & 0xFFu);
        out[o++] = (uint8_t)((s->min >> 24) & 0xFFu);
        out[o++] = (uint8_t)(s->max & 0xFFu);
        out[o++] = (uint8_t)((s->max >> 8) & 0xFFu);
        out[o++] = (uint8_t)((s->max >> 16) & 0xFFu);
        out[o++] = (uint8_t)((s->max >> 24) & 0xFFu);
        out[o++] = (uint8_t)(mean & 0xFFu);
        out[o++] = (uint8_t)((mean >> 8) & 0xFFu);
        out[o++] = (uint8_t)((mean >> 16) & 0xFFu);
        out[o++] = (uint8_t)((mean >> 24) & 0xFFu);
        n++;
    }
    if (sites_written) {
        *sites_written = n;
    }
    return o;
}
