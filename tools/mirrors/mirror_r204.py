#!/usr/bin/env python3
"""mirror_r204.py — the Python twin of the R204 Rub & Buzz engine.

The B6 tail's last piece: the production-line FAULT detector (the
SoundCheck/Klippel face).  The stimulus is the stepped sine (the R201
machinery's convention); the metric is the HIGH-ORDER harmonic
distortion — the harmonics at and above the 7th, referenced to the
fundamental:

    high_ratio = sqrt(sum |Hk|^2, k = KMIN..measured) / |H1|
    high_dB    = 20*log10(high_ratio)        (NaN when not measurable)

with KMIN = 7 (the classical order floor) and `measured` the highest
harmonic strictly below Nyquist (an honest absence — NaN — when the
7th already sits above Nyquist: no number is invented).

The demo DUTs:
  clean  y = x + a3*x^3            (the R201 healthy driver - H3 only,
                                    NO high harmonics: an honest zero)
  buzz   y = x + a7*x^7            (the loose part: sin^7 carries
                                    exactly H1/H3/H5/H7 - closed form)
  rub    y = x + noise_amp*noise   ONLY when |x| > threshold
                                    (the coil scrape: deterministic
                                    LCG noise gated by excursion)

sin^7(t) = (35 sin t - 21 sin 3t + 7 sin 5t - sin 7t) / 64   <- the pins
"""
import math

KMIN = 7

M_FS = "The sample rate must be positive."
M_EMPTY = "The stream is empty."
M_COHERENT = ("The measurement needs an integer number of periods "
              "- coherent sampling.")
M_KMAX = "The maximum harmonic order must sit between 2 and 64."
M_THR = "The rub threshold must be positive."
M_AMP = "The rub noise amplitude must be positive."


def synth_sine(count, fs, freq_hz, amp):
    x = [0.0] * count
    w = 2.0 * math.pi * freq_hz / fs
    for i in range(count):
        x[i] = amp * math.sin(w * i)
    return x


def apply_buzz(x, a7):
    return [v + a7 * v ** 7 for v in x]


def apply_clean(x, a3):
    return [v + a3 * v ** 3 for v in x]


def apply_rub(x, threshold, noise_amp, seed):
    if not (threshold > 0.0):
        raise ValueError(M_THR)
    if not (noise_amp > 0.0):
        raise ValueError(M_AMP)
    mask = (1 << 64) - 1
    state = seed & mask
    y = [0.0] * len(x)
    for i, v in enumerate(x):
        if abs(v) > threshold:
            state = (state * 6364136223846793005
                     + 1442695040888963407) & mask
            y[i] = v + noise_amp * ((state >> 33) / float(1 << 30) - 1.0)
        else:
            y[i] = v
    return y


def measure_at(y, fs, freq_hz, kmax):
    if not (fs > 0.0):
        raise ValueError(M_FS)
    if y is None or len(y) == 0:
        raise ValueError(M_EMPTY)
    if not (2 <= kmax <= 64):
        raise ValueError(M_KMAX)
    n = len(y)
    if abs(n * freq_hz / fs - round(n * freq_hz / fs)) > 1e-9:
        raise ValueError(M_COHERENT)
    w = 2.0 * math.pi * freq_hz / fs
    nyquist = fs / 2.0
    h = [0.0] * (kmax + 1)
    measured = 0
    for k in range(1, kmax + 1):
        if k * freq_hz >= nyquist:
            break
        wk = w * k
        a = 0.0
        b = 0.0
        for i in range(n):
            ang = wk * i
            a += y[i] * math.sin(ang)
            b += y[i] * math.cos(ang)
        h[k] = math.sqrt((2.0 * a / n) ** 2 + (2.0 * b / n) ** 2)
        measured = k
    if measured < 2 or h[1] == 0.0:
        thd = float("nan")
    else:
        acc = 0.0
        for k in range(2, measured + 1):
            acc += h[k] * h[k]
        thd = 100.0 * math.sqrt(acc) / h[1]
    if measured < KMIN or h[1] == 0.0:
        high = float("nan")
    else:
        acc = 0.0
        for k in range(KMIN, measured + 1):
            acc += h[k] * h[k]
        high = math.sqrt(acc) / h[1]
    high_db = 20.0 * math.log10(high) if high == high and high > 0.0 \
        else float("nan")
    return {"h": h, "measured": measured, "thd": thd,
            "high": high, "high_db": high_db}


def step(fs, n, settle, freq_hz, amp, dut, kmax):
    x = synth_sine(n + settle, fs, freq_hz, amp)
    kind = dut[0]
    if kind == "clean":
        x = apply_clean(x, dut[1])
    elif kind == "buzz":
        x = apply_buzz(x, dut[1])
    elif kind == "rub":
        x = apply_rub(x, dut[1], dut[2], dut[3])
    else:
        raise AssertionError(kind)
    return measure_at(x[settle:], fs, freq_hz, kmax)


def sweep_frequency(fs, amp, fmin, fmax, steps, dut, kmax, n, settle):
    points = []
    span = math.log10(fmax / fmin)
    for i in range(steps):
        exact = fmin * math.pow(10.0, i * span / (steps - 1.0))
        points.append((round(exact),
                       step(fs, n, settle, round(exact), amp, dut, kmax)))
    return points


def throws(fn, message):
    try:
        fn()
    except ValueError as ex:
        return ex.args[0] == message
    return False


def main():
    fs = 48000.0
    n = 48000
    settle = 2400
    kmax = 24
    passed = 0
    failed = 0

    def check(ok, label):
        nonlocal passed, failed
        if ok:
            passed += 1
            print("PASS  " + label)
        else:
            failed += 1
            print("FAIL  " + label)

    # ---- the buzz DUT: the sin^7 closed form ----
    A = 0.8
    a7 = 10.0
    r = measure_at(apply_buzz(synth_sine(n, fs, 200.0, A), a7),
                   fs, 200.0, kmax)
    u = a7 * A ** 7 / 64.0
    h1c = A + 35.0 * u
    h3c = 21.0 * u
    h5c = 7.0 * u
    h7c = u
    print("      H1 %.12f (%.12f)  H3 %.9f (%.9f)" % (r["h"][1], h1c,
                                                      r["h"][3], h3c))
    print("      H5 %.9f (%.9f)  H7 %.9f (%.9f)" % (r["h"][5], h5c,
                                                    r["h"][7], h7c))
    check(abs(r["h"][1] - h1c) < 1e-9 * h1c and abs(r["h"][3] - h3c) < 1e-9
          and abs(r["h"][5] - h5c) < 1e-9 and abs(r["h"][7] - h7c) < 1e-9,
          "the buzz harmonics: H1/H3/H5/H7 = the sin^7 closed form")
    even = max(r["h"][2], r["h"][4], r["h"][6])
    above = max(r["h"][8:25]) if r["measured"] >= 8 else 0.0
    print("      even floor %.3e   above-7 floor %.3e" % (even, above))
    check(even < 1e-12 and above < 1e-12,
          "the buzz floor: even harmonics and everything above H7 = 0")
    highc = h7c / h1c
    print("      high %.12f (%.12f)  dB %.9f (%.9f)"
          % (r["high"], highc, r["high_db"], 20 * math.log10(highc)))
    check(abs(r["high"] - highc) < 1e-12 and r["measured"] == 24,
          "the high ratio = H7/H1 (the only order-7+ component) exactly")
    check(abs(r["high_db"] - 20.0 * math.log10(highc)) < 1e-9,
          "the high dB = 20log10(high)")
    thdc = 100.0 * math.sqrt(h3c ** 2 + h5c ** 2 + h7c ** 2) / h1c
    check(abs(r["thd"] - thdc) < 1e-9,
          "the buzz THD = sqrt(H3^2+H5^2+H7^2)/H1 (context readout)")

    # ---- the clean DUT: an honest zero ----
    a3 = 0.02
    rc = measure_at(apply_clean(synth_sine(n, fs, 200.0, 0.9), a3),
                    fs, 200.0, kmax)
    print("      clean high %.3e  (H3 %.9f vs %.9f)"
          % (rc["high"], rc["h"][3], 0.25 * a3 * 0.9 ** 3))
    check(rc["high"] < 1e-12 and rc["high_db"] < -240.0,
          "the clean driver: no high harmonics (the honest zero floor)")
    check(abs(rc["h"][3] - 0.25 * a3 * 0.9 ** 3) < 1e-9,
          "the clean H3 = a3*A^3/4 (the R201 cubic)")

    # ---- the rub DUT ----
    x = synth_sine(n, fs, 200.0, 0.3)
    y = apply_rub(x, 0.5, 0.2, 7)
    check(y == x,
          "the rub gate stays shut below the threshold (y == x exactly)")
    rr = measure_at(apply_rub(synth_sine(n, fs, 200.0, 0.9), 0.5, 0.2, 7),
                    fs, 200.0, kmax)
    print("      rub high %.6f  dB %.3f  measured %d"
          % (rr["high"], rr["high_db"], rr["measured"]))
    check(rr["high"] > 0.001 and rr["high_db"] > -60.0,
          "the rub fires above the threshold (broadband high harmonics)")
    xg = synth_sine(n, fs, 200.0, 0.9)
    y1 = apply_rub(xg, 0.5, 0.2, 7)
    y2 = apply_rub(xg, 0.5, 0.2, 7)
    y3 = apply_rub(xg, 0.5, 0.2, 8)
    check(y1 == y2 and y1 != y3,
          "the rub is deterministic per seed (same seed twice identical)")

    # ---- the honest absence (Nyquist cuts the high band) ----
    ra = measure_at(apply_buzz(synth_sine(n, fs, 4000.0, A), a7),
                    fs, 4000.0, kmax)
    rb = measure_at(apply_buzz(synth_sine(n, fs, 3000.0, A), a7),
                    fs, 3000.0, kmax)
    print("      f0=4000: measured %d high %r   f0=3000: measured %d"
          % (ra["measured"], ra["high"], rb["measured"]))
    check(ra["high"] != ra["high"] and ra["measured"] == 5,
          "the honest absence: 7*f0 above Nyquist -> NaN (never a number)")
    check(rb["measured"] == 7 and rb["high"] == rb["high"],
          "the boundary: 7*f0 just in band -> the high band is exactly {H7}")

    # ---- the campaign ----
    pts = sweep_frequency(fs, A, 100.0, 5000.0, 21,
                           ("buzz", a7), kmax, n, settle)
    freqs = [p[0] for p in pts]
    finite = [p for p in pts if p[1]["high"] == p[1]["high"]]
    absent = [p for p in pts if p[1]["high"] != p[1]["high"]]
    print("      steps %d  first %r last %r  finite %d absent %d"
          % (len(pts), freqs[0], freqs[-1], len(finite), len(absent)))
    check(len(pts) == 21 and freqs[0] == 100 and freqs[-1] == 5000
          and all(freqs[i] < freqs[i + 1] for i in range(20)),
          "the campaign: 21 ascending integer-Hz steps, 100 .. 5000")
    check(all(p[0] <= 3400 for p in finite)
          and all(p[0] >= 3429 for p in absent),
          "the honest-absence tail: every step past 7f0 > Nyquist is NaN")

    # ---- the refusals ----
    check(throws(lambda: measure_at([1.0], 0.0, 100.0, kmax), M_FS),
          "refusal: the sample rate must be positive")
    check(throws(lambda: measure_at([], fs, 100.0, kmax), M_EMPTY),
          "refusal: the stream is empty")
    check(throws(lambda: measure_at([1.0] * 100, fs, 100.0, kmax), M_COHERENT)
          and throws(lambda: measure_at([1.0] * 48000, fs, 200.5, kmax),
                     M_COHERENT),
          "refusal: coherent sampling (integer periods)")
    check(throws(lambda: measure_at([1.0] * 100, fs, 100.0, 1), M_KMAX)
          and throws(lambda: measure_at([1.0] * 100, fs, 100.0, 65), M_KMAX),
          "refusal: the maximum harmonic order 2..64")
    check(throws(lambda: apply_rub([1.0], 0.0, 0.2, 7), M_THR)
          and throws(lambda: apply_rub([1.0], -0.5, 0.2, 7), M_THR),
          "refusal: the rub threshold must be positive")
    check(throws(lambda: apply_rub([1.0], 0.5, 0.0, 7), M_AMP)
          and throws(lambda: apply_rub([1.0], 0.5, -0.2, 7), M_AMP),
          "refusal: the rub noise amplitude must be positive")

    print("\n%d/%d" % (passed, passed + failed))
    return failed


if __name__ == "__main__":
    raise SystemExit(main())
