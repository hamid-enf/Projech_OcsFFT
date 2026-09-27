# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r225.py
# ---------------------------------------------------------------------------
# THE MIRROR CONTRACT for R225 — THE LOOP-SEAM LAW (ENF: «پیوستگی
# سیگنال در عمل از بین نره — خروجی ملاک عمله»). The standard is OURS:
# a table that loops on the DAC must continue NATURALLY at the wrap.
#   rho = |x[0] - x[N-1]| / max natural step;  SEAMLESS <=> rho <= 1.05
# Python twin written from the spec alone, BEFORE the C# was trusted
# (the R220a law). Covers: the law's verdicts (exact-cycle sine passes,
# 21.333-cycle sine fails 7x, an intended pulse passes, DC passes), the
# fs/N fold + the whole-cycle length search, the folded tone table
# (seamless by construction), the snap (autocorr period -> truncate/pad
# at K*P, refinement, the seamless-first no-op, the honest refusals),
# and the crossfade (a step becomes a ramp). The golden numbers below
# are the C# SelfTestCases R225 block, one for one.
# =====================================================================

import math

TWO_PI = 2.0 * math.pi
TOLERANCE = 0.05
WINDOW = 8192


# ── the law ──────────────────────────────────────────────────────────

def seam_ratio(table):
    if len(table) < 2:
        return 0.0
    max_step = max(abs(table[i + 1] - table[i]) for i in range(len(table) - 1))
    if max_step <= 0:
        return float("inf") if table[0] != table[-1] else 0.0
    return abs(table[0] - table[-1]) / max_step


def is_seamless(table):
    r = seam_ratio(table)
    return r != float("inf") and r <= 1.0 + TOLERANCE


# ── the fold (the fs/N grid) ─────────────────────────────────────────

def fold_frequency(f, fs, n):
    k = round(f * n / fs)
    return k * fs / n


def cycle_count(f, fs, n):
    return round(f * n / fs)


def _gcd(a, b):
    ia, ib = int(round(a * 1e6)), int(round(b * 1e6))
    if ia <= 0 or ib <= 0:
        return 1.0
    while ib:
        ia, ib = ib, ia % ib
    return ia / 1e6


def best_whole_cycle_length(f, fs, target, lo, hi):
    step = fs / _gcd(f, fs)
    m = int(math.ceil(lo / step))
    best, best_d = -1, float("inf")
    while m * step <= hi:
        n = int(round(m * step))
        if lo <= n <= hi:
            d = abs(n - target)
            if d < best_d:
                best, best_d = n, d
        m += 1
    return best


def build_tone_table(freqs, amps, phases_deg, fs, n):
    folded = [fold_frequency(f, fs, n) for f in freqs]
    table = [sum(amps[k] * math.sin(TWO_PI * folded[k] * i / fs
                                    + math.radians(phases_deg[k]))
                 for k in range(len(freqs)))
             for i in range(n)]
    return table, folded


# ── the period (autocorrelation, decimated + strength-gated) ─────────

def estimate_period(table):
    if len(table) < 16:
        raise ValueError(">= 16 samples")
    n = len(table)
    d = max(1, (n + WINDOW - 1) // WINDOW)
    m = n // d
    x = [table[i * d] for i in range(m)]
    mean = sum(x) / m
    x = [v - mean for v in x]
    ms = sum(v * v for v in x) / m
    if ms <= 0:
        return 0.0, 0.0
    max_lag = m // 2
    r = [0.0] * (max_lag + 2)
    best, best_lag = -float("inf"), -1
    for lag in range(2, max_lag + 1):
        s = sum(x[i] * x[i + lag] for i in range(m - lag))
        r[lag] = s / (m - lag)
        if r[lag] > best:
            best, best_lag = r[lag], lag
    if best_lag <= 4:
        return 0.0, 0.0            # < ~2.5 cycles: unmeasurable, refuse
    first = best_lag
    for lag in range(4, best_lag):
        if r[lag] >= r[lag - 1] and r[lag] >= r[lag + 1] and r[lag] >= 0.9 * best:
            first = lag
            break
    rm, r0, rp = r[first - 1], r[first], r[first + 1]
    den = rm - 2 * r0 + rp
    frac = 0.0 if den == 0 else 0.5 * (rm - rp) / den
    frac = max(-0.5, min(0.5, frac))
    return (first + frac) * d, best / ms


# ── the snap (truncate/pad at K*P) ───────────────────────────────────

def _interp_periodic(table, position):
    n = len(table)
    pos = position % n
    if pos < 0:
        pos += n
    i = int(pos)
    f = pos - i
    return table[i] + (table[(i + 1) % n] - table[i]) * f


def resample_loop(table, new_len):
    """The loop-preserving resample (R226: shared with mirror_r226): the
    closed curve maps onto itself, so the CYCLE COUNT survives any
    target length."""
    n = len(table)
    if n < 2 or new_len < 2:
        raise ValueError(">= 2")
    return [_interp_periodic(table, j * n / new_len) for j in range(new_len)]


def _build_snapped(table, period):
    n = len(table)
    k = max(1, round(n / period))
    new_len = max(4, round(k * period))
    periods_inside = int(math.floor(n / period))
    out = [0.0] * new_len
    for j in range(new_len):
        out[j] = table[j] if j < n else _interp_periodic(table, j - periods_inside * period)
    return out


def snap_to_whole_cycles(table):
    """Returns (out, period, strength, rho_after); out=None is the honest
    refusal (unmeasurable / nonstationary)."""
    if len(table) < 16:
        raise ValueError(">= 16 samples")
    if is_seamless(table):
        return list(table), 0.0, 1.0, seam_ratio(table)   # the law first
    period, strength = estimate_period(table)
    if strength < 0.75 or period <= 0:
        return None, period, strength, float("nan")
    out = _build_snapped(table, period)
    rho = seam_ratio(out)
    if rho > 1.0 + TOLERANCE:
        best_rho, best_p, best_out = rho, period, out
        for i in range(-20, 21):
            p = period * (1.0 + i * 0.0005)
            if p < 2:
                continue
            cand = _build_snapped(table, p)
            cr = seam_ratio(cand)
            if cr < best_rho:
                best_rho, best_p, best_out = cr, p, cand
        out, period, rho = best_out, best_p, best_rho
    return out, period, strength, rho


# ── the crossfade ────────────────────────────────────────────────────

def crossfade(table, w):
    if not 1 <= w < len(table):
        raise ValueError("window 1..%d" % (len(table) - 1))
    out = list(table)
    n = len(table)
    for j in range(w):
        a = (j + 1.0) / (w + 1.0)
        out[n - w + j] = (1 - a) * table[n - w + j] + a * table[j]
    return out


# ── the pins (the C# goldens, one for one) ───────────────────────────

def pins():
    p = []

    def pin(name, ok, detail=""):
        p.append((name, bool(ok), detail))

    law_exact = [math.sin(TWO_PI * 1000 * i / 48000) for i in range(1008)]
    law_frac = [math.sin(TWO_PI * 1000 * i / 48000) for i in range(1024)]
    pin("law: 21 EXACT cycles seamless, 21.333 cycles FAIL",
        is_seamless(law_exact) and not is_seamless(law_frac),
        "exact=%s frac=%s" % (is_seamless(law_exact), is_seamless(law_frac)))
    law_pulse = [0.0] * 20 + [5.0] * 20
    pin("law: intended pulse passes, DC passes",
        is_seamless(law_pulse) and is_seamless([2.5] * 3))
    rf = seam_ratio(law_frac)
    pin("law: the 21.333-cycle ratio is ~7.08", 6.9 < rf < 7.3, "rho=%.4f" % rf)

    pin("fold: the fs/N grid (984.375 / 1000@1008 / 2015.625 / 996.09375)",
        fold_frequency(1000, 48000, 1024) == 984.375
        and cycle_count(1000, 48000, 1024) == 21
        and fold_frequency(1000, 48000, 1008) == 1000
        and fold_frequency(2000, 48000, 1024) == 2015.625
        and fold_frequency(1000, 48000, 4096) == 996.09375)
    pin("length: nearest whole-cycle length to 1024 is 1008",
        best_whole_cycle_length(1000, 48000, 1024, 256, 4096) == 1008)

    hw, folded = build_tone_table([1000, 2000], [1, 0.5], [0, 90], 48000, 1024)
    pin("build: folded two-tone table seamless by construction",
        folded == [984.375, 2015.625] and abs(hw[0] - 0.5) < 1e-12
        and is_seamless(hw), "folded=%s rho=%.4f" % (folded, seam_ratio(hw)))

    out, period, strength, rho = snap_to_whole_cycles(law_frac)
    pin("snap: 21.333-cycle table snaps to 1008, seamless",
        out is not None and len(out) == 1008 and rho <= 1.05,
        "len=%s rho=%.4f P=%.3f" % (len(out) if out else None, rho, period))

    sine1000 = [math.sin(TWO_PI * 1000 * i / 48000) for i in range(1000)]
    out, period, strength, rho = snap_to_whole_cycles(sine1000)
    pin("snap: the 20.833-cycle table snaps seamless",
        out is not None and rho <= 1.05,
        "len=%s rho=%.4f P=%.3f" % (len(out) if out else None, rho, period))

    sine60 = [math.sin(TWO_PI * 60 * i / 48000) for i in range(1000)]
    out, period, strength, rho = snap_to_whole_cycles(sine60)
    pin("snap: fewer than ~2.5 cycles -> honest refusal",
        out is None, "out=%s" % ("None" if out is None else len(out)))

    dual = [0.5 * math.sin(TWO_PI * 3 * i / 1024) + 0.5 * math.sin(TWO_PI * 7 * i / 1024)
            for i in range(1024)]
    out, period, strength, rho = snap_to_whole_cycles(dual)
    pin("snap: already-seamless table is a certified no-op (the law first)",
        out is not None and len(out) == 1024 and period == 0 and rho <= 1.05,
        "len=%s P=%s rho=%.4f" % (len(out) if out else None, period, rho))

    default_expr = [math.sin(TWO_PI * 1000 * i / 48000) * math.exp(-3.0 * i / 48000)
                    for i in range(1024)]
    de_rho = seam_ratio(default_expr)
    out, period, strength, rho = snap_to_whole_cycles(default_expr)
    pin("snap: the editor's DEFAULT expression fails (%.3f) then snaps to 1008" % de_rho,
        de_rho > 6.5 and out is not None and len(out) == 1008 and rho <= 1.05,
        "rho_in=%.3f len=%s rho_out=%.4f" % (de_rho, len(out) if out else None, rho))

    crossed = crossfade(law_pulse, 8)
    pin("crossfade: the 5V pulse's wrap becomes a ramp (lands at 5/9 V)",
        abs(crossed[-1] - 5.0 / 9.0) < 1e-12
        and seam_ratio(crossed) < seam_ratio(law_pulse),
        "last=%.6f rho=%.4f" % (crossed[-1], seam_ratio(crossed)))
    refused = False
    try:
        crossfade(law_pulse, 40)
    except ValueError:
        refused = True
    pin("crossfade: refuses a window >= the table", refused)

    up = resample_loop(law_exact, 2016)
    down = resample_loop(law_exact, 1000)
    broken = resample_loop(law_frac, 512)
    pin("resample: the loop maps onto the loop — whole cycles survive ANY ladder length",
        len(up) == 2016 and is_seamless(up)
        and len(down) == 1000 and is_seamless(down)
        and not is_seamless(broken),
        "up=%.4f down=%.4f broken=%.4f" % (seam_ratio(up), seam_ratio(down), seam_ratio(broken)))

    chirp = [math.sin(TWO_PI * (t + 3 * t * t)) for t in (i / 1024.0 for i in range(1024))]
    pin("chirp preset: sin(2pi(t+3t^2)) loops continuously (4 whole cycles)",
        is_seamless(chirp), "rho=%.4f" % seam_ratio(chirp))

    return p


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r225: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
