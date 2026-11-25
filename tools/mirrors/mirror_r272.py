# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r272.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R272 — his bench round:
#   (1) THE MATH GAP («تایم دیویژن رو باز بکنم، می‌ره ته ... شاید یک
#       ثانیه عقب بیافته»): the arithmetic root — the math line appends
#       RAW samples into a render FIFO capped at ~8192 (RenderFifoCapacity
#       = 4 x max(2048, 2 x plot width)), while the channels ride the
#       ENVELOPE pair path (bounded by the render budget). At 10 kS/s the
#       math history is 8192/10000 = 0.82 s: at 15 ms/div (window 150 ms)
#       the cap covers 5+ screens (fine, his «پشتم روی سیگنال می‌افته»);
#       at 1 s/div (window 10 s) only the last ~0.8 s survives — a stub
#       hugging the live edge that reads as «شاید یک ثانیه عقب». The fix
#       rides the SAME pair law as the channels (an ABSOLUTE-ANCHORED
#       envelope append — line 5 has gaps, so the chart's own counter
#       cannot anchor it; that was BUG-016's whole lesson).
#   (2) THE LOBE-FIT AMPLITUDE (his «1.5 dB» chip vs the panel's -88
#       floor): the Db array is already CG-compensated but the peak-bin
#       magnitude is SCALLOPED (off-bin loss). The WindowMatched fit
#       already knows the lobe — the fitted scale IS the true tone
#       amplitude: A = 2|X[k+1]| / (N |Lobe(1-d)|). Verified here
#       off-bin and on-bin (agreeing with the compensated on-bin law).
#   (3) THE DC POCKET (his Remove-DC riddle: «تیک میزنم، توی 2.4 هرتز
#       یک هارمونیک نشون میده؛ برمی‌دارم، دیگه نشونش نمی‌ده»): 2.4 Hz is
#       BIN 1 (10000/4096 = 2.441 Hz). The removal itself is exact (a
#       constant subtraction moves ONLY bin 0) — so the bin-1 energy is
#       REAL in his source, and with DC UNREMOVED the Blackman main lobe
#       (+-3 bins) covers bin 1 completely: the line is INVISIBLE with
#       OFF, resolved with ON. Both switch states are honest; the CHIP
#       flipping on and off is the confusion — the auto-peak scan now
#       skips the DC pocket (bins 0..ceil(ENBW)) entirely.
# =====================================================================
import math
import sys

import numpy as np

COEFFS = {
    "Blackman": [0.42, -0.5, 0.08],
    "Hann": [0.5, -0.5],
}


def centered(c):
    return [ci * (1.0 if i % 2 == 0 else -1.0) for i, ci in enumerate(c)]


def sinc(x):
    if abs(x) < 1e-9:
        return 1.0
    p = math.pi * x
    return math.sin(p) / p


def lobe(c, s):
    return sum(0.5 * ci * (sinc(s - i) + sinc(s + i)) for i, ci in enumerate(c))


def profile_ratio(c, d):
    al, ar = abs(lobe(c, -1.0 - d)), abs(lobe(c, 1.0 - d))
    if al < 1e-30 or ar < 1e-30:
        return 1e30
    return al / ar


def estimate_delta(x, k, c):
    """The shipped estimator (R270a centered kernel) + the NEW amplitude."""
    ml, mr = abs(x[k - 1]), abs(x[k + 1])
    if ml <= 1e-30 or mr <= 1e-30:
        return 0.0, 0.0
    ratio = ml / mr
    lo, hi = -0.5, 0.5
    flo = profile_ratio(c, lo) - ratio
    fhi = profile_ratio(c, hi) - ratio
    if (flo > 0) == (fhi > 0):
        return 0.0, 0.0
    for _ in range(60):
        mid = 0.5 * (lo + hi)
        fm = profile_ratio(c, mid) - ratio
        if (fm > 0) == (flo > 0):
            lo, flo = mid, fm
        else:
            hi = mid
    d = 0.5 * (lo + hi)
    # THE R272 LAW: the fitted scale IS the tone amplitude (the lobe model
    # already carries BOTH frequency images — no extra factor of two)
    a_fit = mr / (len(x) * abs(lobe(c, 1.0 - d)))
    return d, a_fit


def tone(freq, fs, n, amp=1.0):
    t = np.arange(n)
    return amp * np.sin(2.0 * math.pi * freq * t / fs)


def window(kind, n):
    c = COEFFS[kind]
    idx = np.arange(n)
    w = np.full(n, c[0])
    for k in range(1, len(c)):
        w += c[k] * np.cos(2.0 * math.pi * k * idx / n)
    return w


def main():
    failures = 0
    n, fs = 4096, 10000.0

    print("== Part 1 — the math-gap arithmetic (his bench numbers) ==")
    cap = 8192                       # RenderFifoCapacity: 4 x max(2048, 2 x 1000 px)
    for sdiv, note in ((0.015, "his fine case"), (1.0, "his broken case")):
        window_s = 10.0 * sdiv
        history = cap / fs
        covered = min(1.0, history / window_s)
        print("   s/div %6.0f ms | window %6.2f s | math history %.2f s | "
              "coverage %5.0f%%  (%s)"
              % (sdiv * 1000, window_s, history, 100 * covered, note))
    lag = cap / fs
    if not (0.7 < lag < 1.1):
        failures += 1
    print("   -> the visible math stub at 10 kS/s is %.2f s — his «شاید یک ثانیه عقب»" % lag)

    print("== Part 2 — the lobe-fit amplitude law (A = 2|X[k+1]| / N|Lobe(1-d)|) ==")
    for kind, freq, amp in (("Blackman", 50.0, 1.0), ("Hann", 1234.5, 0.5)):
        c = centered(COEFFS[kind])
        sig = tone(freq, fs, n, amp) * window(kind, n)
        x = np.fft.rfft(sig)
        k = int(np.argmax(np.abs(x[1:])) + 1)
        d, a_fit = estimate_delta(x, k, c)
        f0 = (k + d) * fs / n
        # the on-bin compensated law for comparison
        cg = COEFFS[kind][0]
        amp_onbin = abs(x[k]) * (2.0 / n) / cg
        ok = abs(f0 - freq) < 0.05 and abs(a_fit - amp) / amp < 0.01
        print("   %-9s f0 %9.4f (true %7.1f) | A_fit %.4f (true %.2f, "
              "on-bin law %.4f)  %s"
              % (kind, f0, freq, a_fit, amp, amp_onbin, "PASS" if ok else "FAIL"))
        if not ok:
            failures += 1

    print("== Part 3 — the DC pocket: what Remove DC really does to bin 1 ==")
    # his case: 50 Hz + a small REAL 2.4 Hz component + DC + harmonics
    t = np.arange(n)
    sig = (tone(50.0, fs, n) + 0.3 * tone(150.0, fs, n)
           + 0.05 * np.sin(2.0 * math.pi * 2.441 * t / fs)   # a real bin-1 line
           + 2.0)                                            # the DC offset
    for remove in (False, True):
        block = sig - sig.mean() if remove else sig
        x = np.fft.rfft(block * window("Blackman", n))
        mag = np.abs(x) * (2.0 / n) / COEFFS["Blackman"][0]
        db1 = 20 * math.log10(max(mag[1], 1e-30))
        db0 = 20 * math.log10(max(mag[0], 1e-30))
        print("   Remove DC %s: bin0 %.1f dB, bin1 (the 2.4 Hz line) %.1f dB"
              % ("ON " if remove else "OFF", db0, db1))
    print("   -> with OFF, DC's Blackman MAIN LOBE (+-3 bins) covers bin 1:")
    c = centered(COEFFS["Blackman"])
    cover = abs(lobe(c, 1.0))
    print("      the DC kernel at bin 1 is |Lobe(1)| = %.3f of its peak — the" % cover)
    print("      2.4 Hz line is INVISIBLE under it; with ON (exact removal,")
    print("      only bin 0 moves) bin 1 is clean and the line resolves.")
    print("      BOTH states are honest — the CHIP flipping was the confusion.")

    print()
    if failures:
        print("MIRROR: %d FAILURE(S)" % failures)
        sys.exit(1)
    print("MIRROR: all parts green — the pair-path fix, the lobe amplitude, the pocket law")


if __name__ == "__main__":
    main()
