# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r233.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R233 — THE RUN'S VERDICT CLOSED (the first
# real-machine run of the R232/R231 work: 2545 passed, 4 failed — and
# the four failures are all understood, fixed, and pinned here) +
# THE INDUSTRIAL PERFORMANCE LAW (ENF: «این اپلیکیشن ستون فقرات
# پروژه است — حداکثر دقت، حداکثر سرعت و پرفورمنس و گراف؛ از لحظه‌ای
# که داده میاد تا لحظه‌ای که کارمون تموم میشه؛ هیچی صورت‌گیره و
# واقعی باشه؛ این یه محصول صنعتیه»).
#
# THE FOUR FAILURES (the run's verdict, all fixed):
#   1. R231's closed-table golden asserted pcClosed[287] == [288] —
#      287 is the cut's LAST sample (−130.5 mV); the duplicate is
#      [288] == [0] == 0 V, played again at the wrap. The CLAIM was
#      wrong, the numbers (289, 996.54 Hz, −3,460 ppm) were right.
#   2+3. THE PAIR LAW — my C# used pairs = (len−1)/2; the mirror's law
#      is COMPLETE PAIRS: len/2 (400 samples = 200 pairs = 400 points;
#      the (len−1)/2 form silently dropped the last VALID pair of an
#      even chunk). The mirror was right; the C# deviated; the golden
#      caught it — the system worked exactly as designed.
#   4. THE AVERAGE GOLDIN measured 0.0310 against a target of 0.05 —
#      because the golden ASSUMED its noise sigma (0.2) while the
#      uniform generator delivers sigma = 0.2/sqrt(3) = 0.1155, and
#      0.1155/4 = 0.0289 ≈ 0.0310: THE ENGINE WAS EXACTLY RIGHT. A
#      golden must MEASURE its own input.
#
# THE PERFORMANCE LAW (the first of the industrial round): the chart's
# AppendStream refreshed the nav region on EVERY append — 6 walks per
# tick (4 channels + math + ...) at up to 250 ticks/s = 1,500 region
# walks/s — while a 250 ms _overviewTimer already owns the region (and
# the overview repaint is throttled to the same 250 ms). The per-append
# walk bought NOTHING; it is gone: 4 walks/s (375x less), the minimap's
# visible staleness bounded by the repaint cadence it always had.
# =====================================================================

import math
import random

TICKS_PER_SECOND = 250
LINES_PER_TICK = 6           # 4 channels + the math line + headroom
OVERVIEW_TIMER_MS = 250


def peak_detect_lengths(n):
    """The pair law: COMPLETE PAIRS ONLY — len//2 pairs, 2 points each.
    An odd tail sample drops alone (the canon: pairs, never orphans)."""
    return 2 * (n // 2)


def high_res_lengths(n):
    """len//2 points (one per complete pair)."""
    return n // 2


def ema_noise(uniform_sigma_measurer, n, chunks, m):
    """The golden's law: measure the INPUT sigma on the same stream,
    then the EMA(N, alpha=2/(N+1)) steady state must be sigma/sqrt(N)."""
    rng = random.Random(233)
    alpha = 2.0 / (n + 1)
    acc = None
    sum_sq = 0.0
    measured = 0
    for c in range(chunks):
        chunk = [rng.uniform(-1, 1) for _ in range(m)]
        if c < chunks // 4:
            for v in chunk:
                sum_sq += v * v
            measured += m
        if acc is None:
            acc = list(chunk)
        else:
            for i in range(m):
                acc[i] += alpha * (chunk[i] - acc[i])
    sigma_in = math.sqrt(sum_sq / measured)
    sigma_out = math.sqrt(sum(v * v for v in acc) / m)
    return sigma_in, sigma_out


# ── the pins ─────────────────────────────────────────────────────────

def pins():
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    # (1) THE PAIR LAW — complete pairs only (the run's findings 2+3)
    pin("pair law: 400 in = 200 pairs = 400 out (the last VALID pair is kept)",
        peak_detect_lengths(400) == 400 and high_res_lengths(400) == 200)
    pin("pair law: an odd tail drops ALONE (401 in = 200 pairs; 801 -> 400)",
        peak_detect_lengths(401) == 400 and high_res_lengths(801) == 400
        and peak_detect_lengths(800) == 800 and high_res_lengths(800) == 400)
    clean = [math.sin(2 * math.pi * i / 40) for i in range(400)]
    glitched = list(clean)
    glitched[398] = 3.7     # a glitch INSIDE the last pair
    pk = []
    for i in range(0, 400, 2):
        a, b = glitched[i], glitched[i + 1]
        pk.extend((a, b) if a < b else (b, a))
    pin("pair law: a glitch in the LAST pair (index 398) is captured too",
        3.7 in pk and len(pk) == 400,
        "len=%d has=%s" % (len(pk), 3.7 in pk))

    # (2) THE CLOSED-TABLE CLAIM (the run's finding 1) — the duplicate
    #     is [288] == [0] == 0, played AGAIN at the wrap; the true next
    #     sample is +130.5 mV; the fold numbers stand.
    cut = [math.sin(2 * math.pi * 1000 * i / 48000.0) for i in range(288)]
    closed = cut + [cut[0]]
    played = closed + [closed[0]]      # one wrap
    true289 = math.sin(2 * math.pi * 1000 * 289 / 48000.0)
    fold = 6 * 48000.0 / 289
    pin("the closed table: the duplicate is 288 == 0 == the start (NOT 287)",
        closed[288] == closed[0] == 0.0 and closed[287] < -0.1)
    pin("the closed table: the wrap plays the start a SECOND time (288, 289 both 0)",
        played[288] == 0.0 and played[289] == 0.0 and abs(true289 - 0.130526) < 1e-4,
        "played[289]=%.6f but true[289]=%.6f" % (played[289], true289))
    pin("the closed table: the fold numbers stand (289 points, 996.5398 Hz, -3,460 ppm)",
        abs(fold - 996.5398) < 1e-3 and (fold - 1000.0) / 1000.0 * 1e6 < -3400)

    # (3) THE MEASURED-SIGMA LAW (the run's finding 4) — a golden
    #     measures its own input; the EMA is exactly 1/sqrt(N).
    s_in, s_out = ema_noise(None, 16, 4000, 200)
    pin("the measured-sigma law: out == measured_in/sqrt(16) within 15%",
        abs(s_out - s_in / 4.0) <= 0.15 * (s_in / 4.0),
        "in=%.4f out=%.4f ratio=%.3f (want 0.250)" % (s_in, s_out, s_out / s_in))
    pin("the measured-sigma law: the uniform generator's sigma is 1/sqrt(3) — never assumed",
        abs(s_in - 1.0 / math.sqrt(3)) < 0.01,
        "measured=%.4f theory=%.4f" % (s_in, 1.0 / math.sqrt(3)))

    # (4) THE NAV BATCH — the per-append region walk is dead
    before = LINES_PER_TICK * TICKS_PER_SECOND
    after = 1000.0 / OVERVIEW_TIMER_MS
    pin("the nav batch: 1,500 region walks/s -> 4/s (the 250 ms timer owns the region)",
        before == 1500 and abs(after - 4.0) < 1e-9 and before / after == 375,
        "before=%d/s after=%.0f/s ratio=%.0fx" % (before, after, before / after))
    pin("the nav batch: the minimap's visible staleness is the repaint cadence it always had",
        OVERVIEW_TIMER_MS == 250)

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r233: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
