# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r229.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R229 — THE FIRST-RETURN CUT (ENF: «ما قانون
# پوینت ثابت نذاریم ... نقطه شروع سیگنال رو در نظر می‌گیریم، اولین
# جایی دوباره که به نقطه شروع سیگنال‌مون رسیدیم، با هم در نظر می‌گیریم،
# بعد همونو کپچر کنیم و تعداد پوینت‌های بای‌مونده رو ازش پاک کنیم ...
# مثلاً ممکنه ما 1024 نقطه داریم، روی نقطه 1000 سیگنالمون پیوسته می‌شه.
# اون 24 نقطه رو در آب می‌کنیم ... توی سخت‌افزار مقدار دیتایی که باید
# انتقال بشه (DMA) رو محدود می‌کنیم ... و برای فرکانس خروجی، مقدار
# تایمرها»).
#
# THE LAW: FREE THE LENGTH. The R226/R228 snaps bent the DATA to keep a
# pinned N (the resample folds the frequency to K*fs/N — 984.375 Hz for
# a 1 kHz table). THE CUT does the opposite: the SAMPLES ARE NEVER
# TOUCHED (a bit-exact prefix), the loop simply ends at the signal's own
# first return. The exactness then lives in the CLOCK, not the data:
#   f_loop = K * fs / S          (exact when the return was exact)
#   any target f*: fs' = f* * S / K   (the timer math — the data stays
#   bit-exact, the sample clock moves; the standard AWG/DDS architecture)
#
# THE ENGINE (cut_to_first_return): the return scan — every candidate
# cut length s is judged by the wrap it would create:
#   ey = |x[0] - x[s]|          (the wrap lands where the signal would
#                                have been at s)
#   ex = |(x1-x0) - (xs1-xs)|   (the slope after the wrap vs the
#                                natural slope at the return)
# BOTH axes <= 1 uV (below any DAC's LSB) = an EXACT return — a
# mathematical fact, no stationarity assumption needed. Tables up to
# 8192 points are SCANNED IN FULL (the literal first return, and the
# count of exact returns IS the cycle count K — no period estimate
# needed); bigger tables use the period estimate (the R225 twin) with
# the k*P +/- 2% windows. The FIRST exact return inside the window
# [min_len, max_len] wins (the ladder range: the standard 256..16384,
# ENF's "256 تا 8192، یا 96-16 هزار"). No exact return (a period that
# is not a whole number of samples — 997 Hz at 48 k): the BEST cut is
# reported honestly (path "approx", the residual in volts, gated by the
# stationarity strength) — the fix is the timer, not the data. A table
# whose own full length is the best loop is a certified NO-OP (the same
# array comes back — not one sample touched).
# =====================================================================

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from mirror_r225 import TWO_PI, estimate_period, is_seamless, seam_ratio  # noqa: E402
from mirror_r228 import seam_errors  # noqa: E402 (the R228 wrap law, reused)

EXACT_VOLTS = 1e-6      # below any DAC's LSB (16-bit at +/-5 V: 152.6 uV)
REFUSE_SHARE = 0.25     # the best wrap error exceeds a quarter of the range
FULL_SCAN_LIMIT = 8192  # up to here every candidate is judged (the ground truth)


def cut_to_first_return(table, min_len, max_len):
    """(out, report). out is None on refusal; on a no-op out IS table."""
    n = len(table)
    rng = max(table) - min(table)
    if rng <= 0:
        return None, dict(path="refused", period=0.0, strength=0.0, cut=0,
                          cycles=0, dropped=0, ey=float("nan"), ex=float("nan"))

    period, strength = estimate_period(table)
    rep = {"period": period, "strength": strength}

    def wrap_errors(s):
        ey = abs(table[0] - table[s])
        ex = abs((table[1] - table[0]) - (table[s + 1] - table[s]))
        return ey, ex

    best = None          # (score, s, ey, ex) — the best non-exact candidate
    def cycle_count(s, exact_hits):
        """K at the cut: the true cycle count s/P when the period is
        measurable (a non-integer period completes integrally — 1125 Hz
        is 3 cycles in 128 samples: the returns sit 128 apart but K at
        256 is SIX); the exact-return count only when nothing measurable
        exists (fewer than ~2.5 cycles — the first return IS one period)."""
        if period > 0:
            return int(round(s / period))
        return exact_hits

    if n <= FULL_SCAN_LIMIT:
        # THE GROUND TRUTH: every s, ascending — the literal first return.
        exact_hits = 0
        for s in range(8, n - 1):
            ey, ex = wrap_errors(s)
            if ey <= EXACT_VOLTS and ex <= EXACT_VOLTS:
                exact_hits += 1
                if min_len <= s <= max_len:
                    return (table[:s],
                            dict(rep, path="exact", cut=s,
                                 cycles=cycle_count(s, exact_hits),
                                 dropped=n - s, ey=ey, ex=ex))
            elif min_len <= s <= max_len:
                if best is None or ey + ex < best[0]:
                    best = (ey + ex, s, ey, ex)
    else:
        # the big-table path: the period estimate + the k*P windows
        if period <= 0:
            return None, dict(rep, path="refused", cut=0, cycles=0, dropped=0,
                              ey=float("nan"), ex=float("nan"))
        k_max = int((n - 2) // period)
        for k in range(1, k_max + 1):
            center = int(round(k * period))
            w = max(1, int(round(0.02 * k * period)))
            for s in range(max(8, center - w), min(n - 2, center + w) + 1):
                if s < min_len or s > max_len:
                    continue
                ey, ex = wrap_errors(s)
                if ey <= EXACT_VOLTS and ex <= EXACT_VOLTS:
                    return (table[:s],
                            dict(rep, path="exact", cut=s,
                                 cycles=int(round(s / period)),
                                 dropped=n - s, ey=ey, ex=ex))
                if best is None or ey + ex < best[0]:
                    best = (ey + ex, s, ey, ex)

    # the table's own full length is also a candidate (the no-op)
    if min_len <= n <= max_len:
        eyf, exf = seam_errors(table)
        if best is None or abs(eyf) + abs(exf) <= best[0]:
            return (table,
                    dict(rep, path="noop", cut=n,
                         cycles=int(round(n / period)) if period > 0 else 1,
                         dropped=0, ey=abs(eyf), ex=abs(exf)))

    # the approx path needs a trustworthy structure (the R226 gate)
    if period <= 0 or strength < 0.75 or best is None or best[0] > REFUSE_SHARE * rng:
        return None, dict(rep, path="refused", cut=0, cycles=0, dropped=0,
                          ey=float("nan"), ex=float("nan"))
    _, s, ey, ex = best
    return (table[:s],
            dict(rep, path="approx", cut=s, cycles=int(round(s / period)),
                 dropped=n - s, ey=ey, ex=ex))


def loop_frequency(cycles, fs, cut):
    """The exact loop frequency: K * fs / S (the timer law's numerator)."""
    return cycles * fs / float(cut)


def sample_clock_for(target_hz, cycles, cut):
    """The sample clock that hits target_hz EXACTLY with the bit-exact
    cut: fs' = f* * S / K (the timer value the hardware must load)."""
    return target_hz * cut / float(cycles)


# ── the pins ─────────────────────────────────────────────────────────

def pins():
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    fs = 48000.0

    # (1) THE FLAGSHIP: 1 kHz in a 1024 table — the period is a whole 48
    #     samples, so the first return inside the ladder window (>= 256)
    #     is 288 = 6 whole cycles. The samples are a BIT-EXACT prefix and
    #     the frequency is EXACTLY 1000 Hz — the 984.375 Hz fold is DEAD.
    frac = [math.sin(TWO_PI * 1000 * i / fs) for i in range(1024)]
    out, rep = cut_to_first_return(frac, 256, 1024)
    pin("1 kHz: the first return in the ladder window is an EXACT cut",
        out is not None and rep["path"] == "exact" and rep["cut"] == 288
        and rep["cycles"] == 6 and rep["dropped"] == 736,
        "path=%s cut=%s cycles=%s dropped=%s" % (rep["path"], rep.get("cut"),
                                                 rep.get("cycles"), rep.get("dropped")))
    pin("1 kHz: the cut is a BIT-EXACT prefix (not one sample touched)",
        out == frac[:288] and out[0] == frac[0])
    pin("1 kHz: the loop frequency is EXACTLY 1000 Hz (no fold)",
        abs(loop_frequency(rep["cycles"], fs, rep["cut"]) - 1000.0) < 1e-9)
    pin("1 kHz: the wrap at the cut is below one DAC LSB",
        rep["ey"] <= EXACT_VOLTS and rep["ex"] <= EXACT_VOLTS,
        "ey=%.3g ex=%.3g" % (rep["ey"], rep["ex"]))

    # (2) THE PAD CASE COLLAPSES: 2 kHz (the R228 period-continuation
    #     machinery) is just 11 whole cycles of 24 samples = 264.
    two_k = [math.sin(TWO_PI * 2000 * i / fs) for i in range(1024)]
    out2, rep2 = cut_to_first_return(two_k, 256, 1024)
    pin("2 kHz: 11 cycles x 24 = 264, exact",
        rep2["path"] == "exact" and rep2["cut"] == 264 and rep2["cycles"] == 11
        and out2 == two_k[:264]
        and abs(loop_frequency(11, fs, 264) - 2000.0) < 1e-9,
        "path=%s cut=%s cycles=%s" % (rep2["path"], rep2.get("cut"), rep2.get("cycles")))

    # (3) THE RATIONAL PERIOD: 1125 Hz = 3 cycles in 128 samples; the
    #     single 128-point cycle is below the ladder, the 6-cycle return
    #     lands exactly ON the 256 minimum.
    rat = [math.sin(TWO_PI * 1125 * i / fs) for i in range(1024)]
    out3, rep3 = cut_to_first_return(rat, 256, 1024)
    pin("1125 Hz: the rational period returns exactly at the ladder minimum 256",
        rep3["path"] == "exact" and rep3["cut"] == 256 and rep3["cycles"] == 6
        and abs(loop_frequency(6, fs, 256) - 1125.0) < 1e-9,
        "path=%s cut=%s cycles=%s" % (rep3["path"], rep3.get("cut"), rep3.get("cycles")))

    # (4) THE ALREADY-EXACT TABLE TIGHTENS: 1008 points of 1 kHz loop
    #     perfectly, but the loop only NEEDS 288 — the same output,
    #     720 fewer points for the DMA.
    exact = [math.sin(TWO_PI * 1000 * i / fs) for i in range(1008)]
    out4, rep4 = cut_to_first_return(exact, 256, 1008)
    pin("the exact 1008 table tightens to the same loop in 288 points",
        rep4["path"] == "exact" and rep4["cut"] == 288 and rep4["dropped"] == 720
        and out4 == exact[:288],
        "path=%s cut=%s dropped=%s" % (rep4["path"], rep4.get("cut"), rep4.get("dropped")))

    # (5) THE FULL-TABLE NO-OP: a 21-cycle grid at 1024 has NO shorter
    #     exact return (gcd(21, 1024) = 1) — the table's own length is
    #     the loop, the SAME array comes back.
    grid = [math.sin(TWO_PI * 21 * i / 1024) for i in range(1024)]
    out5, rep5 = cut_to_first_return(grid, 256, 1024)
    pin("the 21-cycle grid: no shorter return — a certified NO-OP (identity)",
        rep5["path"] == "noop" and rep5["dropped"] == 0 and out5 is grid,
        "path=%s dropped=%s" % (rep5["path"], rep5.get("dropped")))
    pin("the 21-cycle grid: the noop wrap errors are reported honestly (the grid's own 2.1 mV slope kink)",
        rep5["ey"] <= 1e-9 and 0.001 <= rep5["ex"] <= 0.01,
        "ey=%.3g ex=%.6f" % (rep5["ey"], rep5["ex"]))

    # (6) THE DUAL 3+7 TONE: the sum's return is the full 1024 — a no-op.
    dual = [0.5 * math.sin(TWO_PI * 3 * i / 1024) + 0.5 * math.sin(TWO_PI * 7 * i / 1024)
            for i in range(1024)]
    out6, rep6 = cut_to_first_return(dual, 256, 1024)
    pin("the 3+7 dual tone: the LCM return is the full table — a no-op",
        rep6["path"] == "noop" and rep6["dropped"] == 0 and out6 is dual,
        "path=%s" % rep6["path"])

    # (7) THE NON-INTEGER PERIOD — THE HONEST APPROX: 997 Hz at 48 k has
    #     period 48.144... samples: NO cut is exact. The BEST cut's
    #     residual is reported in volts, and the EXACT frequency is
    #     reached by the TIMER (fs' = f* * S / K), never by bending data.
    odd = [math.sin(TWO_PI * 997 * i / fs) for i in range(1024)]
    out7, rep7 = cut_to_first_return(odd, 256, 1024)
    best_f = loop_frequency(rep7["cycles"], fs, rep7["cut"]) if rep7["cut"] else 0
    fs_needed = sample_clock_for(997.0, rep7["cycles"], rep7["cut"]) if rep7["cut"] else 0
    pin("997 Hz: no exact cut exists — the best cut is reported honestly",
        rep7["path"] in ("approx", "noop") and rep7["cut"] >= 256
        and (out7 is odd or out7 == odd[:rep7["cut"]]),
        "path=%s cut=%s cycles=%s ey=%.6f ex=%.6f" % (
            rep7["path"], rep7.get("cut"), rep7.get("cycles"),
            rep7.get("ey", float("nan")), rep7.get("ex", float("nan"))))
    pin("997 Hz: the approx residual is the sub-sample phase (honest mV class)",
        1e-6 < rep7["ey"] < 0.2 and rep7["ex"] < 0.2,
        "ey=%.6f ex=%.6f" % (rep7["ey"], rep7["ex"]))
    pin("997 Hz: the timer law reaches the exact target (fs' = f*·S/K)",
        rep7["cycles"] > 0 and abs(
            loop_frequency(rep7["cycles"], fs_needed, rep7["cut"]) - 997.0) < 1e-9
        and 40000 < fs_needed < 60000,
        "fs'=%.4f (best direct f=%.4f)" % (fs_needed, best_f))

    # (8) WHERE THE OLD SNAP REFUSED, THE CUT SUCCEEDS: 100 Hz in 1024
    #     samples is only 2.13 cycles (below the estimator's ~2.5-cycle
    #     floor) — but the 480-sample return is a mathematical fact: the
    #     full scan finds it with no period estimate at all.
    hund = [math.sin(TWO_PI * 100 * i / fs) for i in range(1024)]
    out8, rep8 = cut_to_first_return(hund, 256, 1024)
    pin("100 Hz (2.13 cycles, unmeasurable period): the 480-sample return is still found",
        rep8["path"] == "exact" and rep8["cut"] == 480 and rep8["cycles"] == 1
        and out8 == hund[:480]
        and abs(loop_frequency(1, fs, 480) - 100.0) < 1e-9,
        "path=%s cut=%s cycles=%s" % (rep8["path"], rep8.get("cut"), rep8.get("cycles")))

    # (9) THE 60 Hz SHOWCASE: 1.25 cycles in 1000 samples — the R226 snap
    #     REFUSED this table; the cut loops it PERFECTLY at 800.
    sine60 = [math.sin(TWO_PI * 60 * i / fs) for i in range(1000)]
    out9, rep9 = cut_to_first_return(sine60, 256, 1000)
    pin("60 Hz in 1000 samples (the old snap's refusal): loops perfectly at 800",
        rep9["path"] == "exact" and rep9["cut"] == 800 and rep9["cycles"] == 1
        and out9 == sine60[:800]
        and abs(loop_frequency(1, fs, 800) - 60.0) < 1e-9,
        "path=%s cut=%s cycles=%s" % (rep9["path"], rep9.get("cut"), rep9.get("cycles")))

    # (10) THE FALSE-RETURN GUARD: a sine starting at 0 crosses its start
    #      value at every HALF cycle too (s = 24, 72, ...) — the value
    #      axis passes, the SLOPE axis rejects it.
    half = [math.sin(TWO_PI * 1000 * i / fs) for i in range(1024)]
    ey_half = abs(half[0] - half[24])
    ex_half = abs((half[1] - half[0]) - (half[25] - half[24]))
    pin("the half-cycle crossing is NOT a return (the slope rejects it)",
        ey_half <= EXACT_VOLTS and ex_half > 0.1,
        "ey=%.3g ex=%.3g" % (ey_half, ex_half))

    # (11) THE BIG-TABLE PATH: 16,384 samples of 1 kHz go through the
    #      period windows (no full scan) — the same 288-point loop.
    big = [math.sin(TWO_PI * 1000 * i / fs) for i in range(16384)]
    out11, rep11 = cut_to_first_return(big, 256, 16384)
    pin("16,384 samples: the windowed path finds the same 288-point loop",
        rep11["path"] == "exact" and rep11["cut"] == 288 and rep11["cycles"] == 6
        and out11 == big[:288],
        "path=%s cut=%s cycles=%s" % (rep11["path"], rep11.get("cut"), rep11.get("cycles")))

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r229: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
