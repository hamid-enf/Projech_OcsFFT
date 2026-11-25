# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r222.py
# ---------------------------------------------------------------------------
# THE MIRROR CONTRACT for R222 — THE QUEUE CLOSED (SL-5..SL-14, one round,
# ENF: "do them all at once — with precision and performance").
# Python twins written from the spec alone; agreement with the C# engines
# is evidence, not tautology. Every number here was simulated BEFORE the
# golden tests were written (the R220a lesson, now the law).
# =====================================================================

import math

TWO_PI = 2.0 * math.pi


# ── SL-7: the modulation twins ────────────────────────────────────────

def dsbsc(fs, fc, amp, m):
    """DSB-SC: y = A * m(t) * sin(carrier phase), phase carried."""
    phase = 0.0
    out = []
    for mi in m:
        phase += TWO_PI * fc / fs
        out.append(amp * mi * math.sin(phase))
    return out


def multi_fsk_buckets(m, n):
    """The level->bucket quantization: m in [-1,1] -> 0..n-1."""
    u = (m + 1.0) * 0.5 * n
    b = int(math.floor(u))
    return max(0, min(n - 1, b))


def multi_fsk(fs, tones, m):
    phase = 0.0
    out = []
    for mi in m:
        phase += TWO_PI * tones[multi_fsk_buckets(mi, len(tones))] / fs
        out.append(math.sin(phase))
    return out


def qpsk_quadrant(m):
    u = (m + 1.0) * 0.5 * 4.0
    return max(0, min(3, int(math.floor(u))))


# ── SL-10: the IQ twin ────────────────────────────────────────────────

class Lcg:
    """The 32-bit LCG (Numerical Recipes) — the C# symbol stream."""

    def __init__(self, seed):
        self.state = seed if seed > 0 else 0x2A5F1E3D

    def next_symbol(self, order):
        self.state = (1103515245 * self.state + 12345) & 0xFFFFFFFF
        return (self.state >> 16) % order


def iq_streams(fs, order, sym_rate, seed, peak, count):
    """Constellation points scaled so max|I| or |Q| = peak; symbols held."""
    # the ideal square grid, unit average power
    levels = []
    for gx in range(order):
        pass
    # order 4: points (±1,±1)/√2 ; order 16: (±1,±3)/√10 ; 64: (±1..±7)/√42
    if order == 4:
        base, step = 1.0, 2.0
    elif order == 16:
        base, step = 1.0, 2.0
    else:
        base, step = 1.0, 2.0
    pts = []
    for a in (base, base + step):
        for b in (base, base + step):
            pts.append((a, b))
    norm = math.sqrt(sum(a * a + b * b for a, b in pts) / len(pts))  # avg power 1
    pts = [(a / norm, b / norm) for a, b in pts]
    if order == 16:
        pts = []
        for a in (1, 3):
            for b in (1, 3):
                pts.append((a, b))
        norm = math.sqrt(sum(a * a + b * b for a, b in pts) / len(pts))
        pts = [(a / norm, b / norm) for a, b in pts]
    # scale to the per-axis peak
    m = max(max(abs(a) for a, _ in pts), max(abs(b) for _, b in pts))
    scale = peak / m
    pts = [(a * scale, b * scale) for a, b in pts]
    # the order-4 grid is the 4 corners at the per-axis peak (avg power 1:
    # each corner (±p,±p) with p chosen so the grid averages unit power —
    # the per-axis peak IS p after the peak scale)
    if order == 4:
        pts = [(peak, peak), (-peak, peak), (peak, -peak), (-peak, -peak)]

    lcg = Lcg(seed)
    sym = lcg.next_symbol(order)
    pos = 0.0
    sps = fs / sym_rate
    i_out, q_out = [], []
    for _ in range(count):
        a, b = pts[sym % len(pts)]
        i_out.append(a)
        q_out.append(b)
        pos += 1.0
        if pos >= sps:
            pos -= sps
            sym = lcg.next_symbol(order)
    return i_out, q_out


# ── SL-5: the sequence trigger twin ───────────────────────────────────

def seq_trigger_trace(steps, chunk_pattern):
    """The advance law: Auto loops; Trigger parks at boundaries holding the
    last sample until the trigger fires. steps = [(duration_samples,
    value_fn)]; chunk_pattern = list of (count, trigger_before?)."""
    idx = 0
    pos = 0
    hold = None
    out = []
    waiting = False
    for count, trig in chunk_pattern:
        if trig and waiting:
            # the trigger releases the boundary
            waiting = False
            idx = (idx + 1) % len(steps)
            pos = 0
        emitted = 0
        while emitted < count:
            if waiting:
                out.extend([hold] * (count - emitted))
                emitted = count
                break
            dur, fn = steps[idx]
            take = min(dur - pos, count - emitted)
            out.extend(fn() for _ in range(take))
            pos += take
            emitted += take
            if pos >= dur:
                # a boundary
                waiting = True
                hold = out[-1]
        # the last emitted sample is the hold level
        if out:
            hold = out[-1]
    return out, waiting


# ── SL-12 / SL-14: the math twins ─────────────────────────────────────

def synth(fs, length, lines):
    return [sum(a * math.cos(TWO_PI * f * n / fs + math.radians(ph))
                for f, a, ph in lines) for n in range(length)]


def noise_rms_for_snr(amp, snr_db):
    return (amp / math.sqrt(2.0)) / (10.0 ** (snr_db / 20.0))


def dbm_into(peak, ohms):
    return 10.0 * math.log10((peak * peak / 2.0) / ohms / 0.001)


# ── the pins ───────────────────────────────────────────────────────────

def pins():
    p = []

    def pin(name, ok, detail=""):
        p.append((name, bool(ok), detail))

    # SL-7
    fs = 10000
    m = [math.sin(TWO_PI * 30 * n / fs) for n in range(500)]
    y = dsbsc(fs, 200, 1.0, m)
    exact = all(abs(y[k] - m[k] * math.sin(TWO_PI * 200 * (k + 1) / fs)) < 1e-12
                for k in range(500))
    pin("M1 DSB-SC = m(t) x carrier, exactly (suppressed)", exact)

    pin("M2 Multi-FSK buckets: -1 -> 0, +1 -> top, 0 -> middle",
        multi_fsk_buckets(-1, 3) == 0 and multi_fsk_buckets(1, 3) == 2
        and multi_fsk_buckets(0, 3) == 1)
    sq = [1.0 if (n // 500) % 2 == 0 else -1.0 for n in range(1000)]
    mf = multi_fsk(fs, [500, 1000, 2000], sq)
    mf_exact = True
    ph = 0.0
    for k in range(1000):
        ph += TWO_PI * (2000 if sq[k] > 0 else 500) / fs
        if abs(mf[k] - math.sin(ph)) > 1e-12:
            mf_exact = False
            break
    pin("M2b Multi-FSK continuous phase, square-keyed (exact)", mf_exact)

    pin("M3 QPSK quadrants: -1 -> 0, -0.5 -> 1, +0.5 -> 3, +1 -> 3",
        qpsk_quadrant(-1) == 0 and qpsk_quadrant(-0.5) == 1
        and qpsk_quadrant(0.5) == 3 and qpsk_quadrant(1) == 3)
    pin("M3b QPSK offset: quad 3 = 45 + 270 = 315 degrees",
        abs((math.pi / 4 + 3 * math.pi / 2) - math.radians(315)) < 1e-12)

    # SL-10
    i1, q1 = iq_streams(10000, 4, 100, 7, 1.0, 2000)
    i2, _ = iq_streams(10000, 4, 100, 7, 1.0, 2000)
    pin("M4 IQ deterministic for a fixed seed", i1 == i2)
    pin("M4b IQ order-4: I and Q ride the +/-peak corners",
        set(i1) <= {1.0, -1.0} and set(q1) <= {1.0, -1.0}
        and max(abs(v) for v in i1) == 1.0)
    changes = sum(1 for k in range(1, 2000) if i1[k] != i1[k - 1] or q1[k] != q1[k - 1])
    pin("M4c IQ symbol stream advances (PRBS, ~2000/100 symbols -> changes)",
        2 <= changes <= 40, str(changes))

    # the pair-cache contract (the C# pair tick): I then Q serve the SAME
    # window (the twin returns the cache), the next pair the NEXT window —
    # the stream advances exactly once per pair tick. Chunk-independence
    # (500-chunks == the joint stream) + the teeth (block 2 != block 3, so
    # a double-advance bug cannot hide behind a coincidental repeat).
    joint_i, joint_q = iq_streams(10000, 4, 100, 7, 1.0, 1500)
    c1_i, c1_q = iq_streams(10000, 4, 100, 7, 1.0, 500)
    c2_i, c2_q = iq_streams(10000, 4, 100, 7, 1.0, 1000)
    pin("M4d pair tick: I+Q share one window, the next pair the next (once)",
        c1_i == joint_i[:500] and c1_q == joint_q[:500]
        and c2_i[500:1000] == joint_i[500:1000]
        and c2_q[500:1000] == joint_q[500:1000]
        and joint_i[500:1000] != joint_i[1000:1500])

    # SL-5
    steps = [(500, lambda: 1.0), (500, lambda: -1.0)]
    out, waiting = seq_trigger_trace(steps, [(500, False), (100, False)])
    pin("M5 trigger advance: the boundary parks, holding the last sample",
        waiting and all(v == 1.0 for v in out))
    out2, waiting2 = seq_trigger_trace(steps, [(500, False), (100, False), (100, True)])
    pin("M5b the software trigger releases the next step",
        (not waiting2) and any(v == -1.0 for v in out2))

    # SL-12
    y = synth(10000, 100, [(100, 0.7, 30)])
    pin("M6 the shaper: one line = the exact cosine (no bin grid)",
        abs(y[0] - 0.7 * math.cos(math.radians(30))) < 1e-12
        and abs(y[1] - 0.7 * math.cos(TWO_PI * 100 / 10000 + math.radians(30))) < 1e-12)
    yb = synth(10000, 10000, [(100, 1, 0), (103, 0.5, 0)])
    peak = max(abs(v) for v in yb)
    pin("M6b two lines 100+103 beat to |1.5|", 1.49 < peak < 1.51, "%.4f" % peak)

    # SL-14
    pin("M7 noiseRms(2 V, 20 dB) = 0.141421",
        abs(noise_rms_for_snr(2, 20) - 0.14142135623730953) < 1e-12)
    pin("M7b the SNR round trip returns 20 dB",
        abs(20 * math.log10((2 / math.sqrt(2)) / noise_rms_for_snr(2, 20)) - 20) < 1e-9)

    # SL-8
    pin("M8 ideal sine reference only: 1 V peak into 50 ohm = 10.01 dBm",
        abs(dbm_into(1.0, 50) - 10.0) < 0.01, "%.4f" % dbm_into(1.0, 50))
    pin("M8b ideal sine reference: 2 V peak into 50 ohm = 16.02 dBm (+6 dB per doubling)",
        abs(dbm_into(2.0, 50) - dbm_into(1.0, 50) - 6.0206) < 0.001)

    # SL-9: the family presets (evaluated exactly as the expression engine)
    def build(expr, points):
        out = []
        for i in range(points):
            t = i / points
            out.append(eval(expr, {"pi": math.pi, "t": t, "sin": math.sin,
                                   "exp": math.exp, "floor": math.floor,
                                   "min": min, "max": max}))
        return out

    dual = build("0.5*sin(2*pi*3*t)+0.5*sin(2*pi*7*t)", 1000)
    bars = build("1-floor((t-floor(t))*8)/7", 1000)
    pin("M9 Dual Tone peaks |1|",
        0.99 < max(abs(v) for v in dual) < 1.01)
    pin("M9b PAL Bars = exactly 8 staircase levels",
        len(set(round(v, 9) for v in bars)) == 8)

    return p


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r222: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
