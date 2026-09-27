# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r223.py
# ---------------------------------------------------------------------------
# THE MIRROR CONTRACT for R223 — THE ARB EDITOR GOES DUAL (ENF: "دو تا
# سیگنال رو ساپورت بکنه ... time division و volt division و سایر
# optionها"). Python twins written from the spec alone; every golden was
# simulated BEFORE the C# existed (the R220a law). The three-layer model:
# TABLE (geometry ops) / CHANNEL (±scale·v + dc) / VIEW (V/div, s/div,
# SUM at LCM, XY at the shortest table).
# =====================================================================

import math

TWO_PI = 2.0 * math.pi


# ── TABLE ops ─────────────────────────────────────────────────────────

def reverse(t):
    return list(reversed(t))


def rotate(t, samples):
    n = len(t)
    shift = samples % n
    return [t[(i - shift) % n] for i in range(n)]


def normalize_to_peak(t, peak):
    m = max(abs(v) for v in t)
    if m == 0:
        raise ValueError("all-zero table has no peak")
    return [v / m * peak for v in t]


def resample(t, new_length):
    n = len(t)
    if new_length == 1:
        return [t[0]]
    out = []
    for j in range(new_length):
        pos = j * (n - 1) / (new_length - 1)
        i = int(math.floor(pos))
        if i >= n - 1:
            out.append(t[n - 1])
        else:
            f = pos - i
            out.append(t[i] + (t[i + 1] - t[i]) * f)
    return out


# ── CHANNEL arithmetic (the Keysight law) ─────────────────────────────

def apply_channel(t, scale, offset, invert):
    sign = -1.0 if invert else 1.0
    return [sign * scale * v + offset for v in t]


# ── VIEW: the SUM (one clock, LCM beat) and the XY pairing ────────────

def sum_loop(a, b, cap):
    n, m = len(a), len(b)
    lcm = n // math.gcd(n, m) * m
    truncated = lcm > cap
    total = min(lcm, cap)
    return [a[i % n] + b[i % m] for i in range(total)], truncated, lcm


def xy_pairs(a, b):
    count = min(len(a), len(b))
    return a[:count], b[:count]


def dbm_into(peak, ohms=50.0):
    return 10.0 * math.log10(peak * peak / 2.0 / ohms / 0.001)


# ── VIEW: the scope rungs ─────────────────────────────────────────────

VDIV_LADDER = [0.001, 0.002, 0.005, 0.01, 0.02, 0.05,
               0.1, 0.2, 0.5, 1.0, 2.0, 5.0, 10.0, 20.0, 50.0]
SDIV_LADDER = [100e-9, 200e-9, 500e-9, 1e-6, 2e-6, 5e-6, 10e-6, 20e-6, 50e-6,
               100e-6, 200e-6, 500e-6, 1e-3, 2e-3, 5e-3, 10e-3, 20e-3, 50e-3,
               100e-3, 200e-3, 500e-3, 1.0, 2.0, 5.0, 10.0]


def y_range(vdiv):
    """The 8-division zero-centred pin (the R215 law)."""
    return -4.0 * vdiv, 4.0 * vdiv


def x_window(sdiv):
    """10 divisions of time."""
    return 10.0 * sdiv


# ── the pins ───────────────────────────────────────────────────────────

def pins():
    p = []

    def pin(name, ok, detail=""):
        p.append((name, bool(ok), detail))

    # TABLE
    pin("N1 reverse exact", reverse([1, 2, 3, 4]) == [4, 3, 2, 1])
    pin("N2 rotate delays and wraps",
        rotate([1, 2, 3, 4, 5], 2) == [4, 5, 1, 2, 3])
    pin("N2b negative rotate advances",
        rotate([1, 2, 3, 4, 5], -1) == [2, 3, 4, 5, 1])
    pin("N3 normalize lands the peak exactly",
        normalize_to_peak([1, 2], 0.5) == [0.25, 0.5])
    try:
        normalize_to_peak([0, 0], 1.0)
        pin("N3b all-zero refused", False)
    except ValueError:
        pin("N3b all-zero refused", True)
    pin("N4 resample endpoint-inclusive linear",
        all(abs(a - b) < 1e-12 for a, b in
            zip(resample([0, 10], 5), [0, 2.5, 5, 7.5, 10])))

    # CHANNEL
    ch = apply_channel([1, -0.5], 2, 0.1, True)
    pin("N5 the channel law: the OFFSET survives the invert",
        abs(ch[0] - -1.9) < 1e-12 and abs(ch[1] - 1.1) < 1e-12, str(ch))

    # VIEW: SUM
    s, tr, lcm = sum_loop([1, 0], [0, 0.5, 0], 100)
    pin("N6 the sum beats at LCM(2,3)=6",
        lcm == 6 and not tr and
        all(abs(a - b) < 1e-12 for a, b in zip(s, [1, 0.5, 1, 0, 1.5, 0])))
    s4, tr4, _ = sum_loop([1, 0], [0, 0.5, 0], 4)
    pin("N6b a capped beat is honestly truncated",
        tr4 and len(s4) == 4 and abs(s4[1] - 0.5) < 1e-12)
    _, tr9, lcm9 = sum_loop([0.0] * 1000, [0.0] * 999, 16 * 1024 * 1024)
    pin("N6c the coprime trap: LCM(1000,999)=999000 fits the 16M cap",
        lcm9 == 999000 and not tr9, "lcm=%d" % lcm9)

    # VIEW: XY
    xs, ys = xy_pairs([1, 2, 3, 4, 5], [9, 8, 7])
    pin("N7 the XY pairs ride the shortest table",
        len(xs) == 3 and xs[0] == 1 and ys[0] == 9)

    # VIEW: the rungs
    pin("N8 the dBm law: 1 V -> 10.00 dBm, 2 V -> 16.02 dBm (+6.02/doubling)",
        abs(dbm_into(1.0) - 10.0) < 0.01
        and abs(dbm_into(2.0) - 16.0206) < 0.001)
    pin("N8b V/div pins 8 zero-centred divisions",
        y_range(0.5) == (-2.0, 2.0) and y_range(1.0) == (-4.0, 4.0))
    pin("N8c s/div spans 100 ns..10 s at 1-2.5-5",
        len(SDIV_LADDER) == 25 and SDIV_LADDER[0] == 100e-9
        and SDIV_LADDER[-1] == 10.0)
    pin("N8d s/div = 10 divisions of window (1 ms/div -> 10 ms)",
        abs(x_window(1e-3) - 10e-3) < 1e-15)

    # the pair workflow (the editor's whole point)
    a = [math.sin(TWO_PI * 1000 * i / 48000) for i in range(1024)]
    b = apply_channel(a, 0.5, 0.0, False)
    pin("N9 copy A->B at half scale: B = 0.5xA exactly",
        all(abs(v - 0.5 * w) < 1e-12 for v, w in zip(b, a)))
    sumAb, trS, lcmS = sum_loop(a, b, 16 * 1024 * 1024)
    pin("N9b A + 0.5xA sums to 1.5xA (equal lengths, no beat)",
        lcmS == 1024 and not trS
        and all(abs(v - 1.5 * w) < 1e-12 for v, w in zip(sumAb, a)))

    return p


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r223: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
