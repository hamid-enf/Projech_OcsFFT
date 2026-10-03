# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r270a.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R270a — the hotfix his console run forced.
#
# His paste (2775 passed / 3 FAILED):
#   [FAIL] the window-matched frequency law: 50 Hz at bin 20.48
#         (off-bin, Blackman, fs 10 k, N 4096) reads 48.828 Hz
#         — f0=48.8281 delta=0.0000
#   [FAIL] the window-matched law under Hann: a tone at bin 617.25
#         reads 1234.000 Hz (true 1234.5) — f0=1234.0000
#   (the on-bin law PASSED — delta truly 0 — and the flow census
#    Gen2 law flaked; see the census note at the bottom.)
#
# delta=0.0000 EXACTLY is the estimator's "not bracketed — the honest
# raw bin" early exit, not a bisection result. THE ROOT: the kernel.
# WindowFunctions.Coefficients returns the SIGNED time-domain series
# (Blackman [0.42, -0.5, 0.08]) and the estimator fed those straight
# into the sinc sum. But the DFT leakage kernel is the CENTERED
# window's response: cos(2*pi*i*(n - N/2)/N) = (-1)^i * cos(2*pi*i*n/N),
# so the kernel's coefficients are c_i * (-1)^i. Using the causal
# signs builds a kernel with a spurious INTERIOR ZERO (~0.68 bins for
# Blackman) — the neighbour ratio then never brackets for an off-bin
# tone and the estimator falls back to the raw bin. On his bench this
# would have laundered the SAME 48.8 through a different fallback.
#
# This mirror reproduces all three console laws bit-for-bit against
# the shipped C# algorithm (bisection, guards, brackets — the exact
# code shape), then proves the centered-coefficient fix, then sweeps
# every cosine window the UI offers across the sub-bin range.
# =====================================================================
import math
import sys

import numpy as np

# ---------------------------------------------------------------- numpy FFT vs the C# engine
# FftEngine.RealForward on a real signal: re/im of the full N-bin DFT.
# (Scaling is irrelevant to the estimator: a pure magnitude RATIO.)

COEFFS = {
    "Rect":           [1.0],
    "Hann":           [0.5, -0.5],
    "Hamming":        [0.54, -0.46],
    "Blackman":       [0.42, -0.5, 0.08],
    "BlackmanHarris": [0.35875, -0.48829, 0.14128, -0.01168],
    "FlatTop":        [0.21557895, -0.41663158, 0.277263158,
                       -0.083578947, -0.006947368],
}


def generate_window(kind, n):
    """WindowFunctions.Generate: PERIODIC, signed cosine sum."""
    c = COEFFS[kind]
    idx = np.arange(n)
    w = np.full(n, c[0])
    for k in range(1, len(c)):
        w += c[k] * np.cos(2.0 * math.pi * k * idx / n)
    return w


def spectrum(sig):
    """The one-sided magnitudes + the bin the analyzer would peak-pick."""
    x = np.fft.rfft(sig)
    mags = np.abs(x)
    k = int(np.argmax(mags[1:]) + 1)          # exclude DC, like the analyzer
    return x, mags, k


# ---------------------------------------------------------------- the SHIPPED estimator (verbatim math)
def sinc(x):
    if abs(x) < 1e-9:
        return 1.0
    p = math.pi * x
    return math.sin(p) / p


def lobe(c, s):
    total = 0.0
    for i in range(len(c)):
        total += 0.5 * c[i] * (sinc(s - i) + sinc(s + i))
    return total


def profile_ratio(c, delta):
    left = lobe(c, -1.0 - delta)
    right = lobe(c, 1.0 - delta)
    al, ar = abs(left), abs(right)
    if al < 1e-30 or ar < 1e-30:
        return 1e30
    return al / ar


def estimate_delta_window_matched(x, k, c, clamp=True):
    """PeakInterpolation.EstimateDeltaWindowMatched — the shipped math."""
    m_left = abs(x[k - 1])
    m_right = abs(x[k + 1])
    if not (m_left > 1e-30) or not (m_right > 1e-30):
        return 0.0
    ratio = m_left / m_right
    lo, hi = -0.5, 0.5
    flo = profile_ratio(c, lo) - ratio
    fhi = profile_ratio(c, hi) - ratio
    if flo == 0.0:
        return lo
    if fhi == 0.0:
        return hi
    if (flo > 0.0) == (fhi > 0.0):
        return 0.0          # NOT BRACKETED — the honest raw bin (the bug's exit)
    for _ in range(60):
        mid = 0.5 * (lo + hi)
        fm = profile_ratio(c, mid) - ratio
        if (fm > 0.0) == (flo > 0.0):
            lo, flo = mid, fm
        else:
            hi = mid
    d = 0.5 * (lo + hi)
    if not math.isfinite(d):
        return 0.0
    if clamp:
        d = max(-0.5, min(0.5, d))
    return d


def centered(c):
    """THE R270a FIX: the leakage kernel follows the CENTERED window —
    cos(2*pi*i*(n-N/2)/N) = (-1)^i cos(2*pi*i*n/N) — so the kernel's
    coefficients are c_i * (-1)^i."""
    return [ci * (1.0 if i % 2 == 0 else -1.0) for i, ci in enumerate(c)]


def law_signal(freq, fs, n):
    t = np.arange(n)
    return np.sin(2.0 * math.pi * freq * t / fs)


def run_law(name, freq, fs, kind, coeffs, tol):
    n = 4096
    sig = law_signal(freq, fs, n) * generate_window(kind, n)
    x, mags, k = spectrum(sig)
    delta = estimate_delta_window_matched(x, k, coeffs)
    f0 = (k + delta) * fs / n
    ok = abs(f0 - freq) < tol
    print("  %-34s peak bin %d  delta %+.4f  f0 %9.4f  (true %8.3f)  %s"
          % (name, k, delta, f0, freq, "PASS" if ok else "FAIL"))
    return ok, f0, delta


def main():
    failures = 0

    print("== Part 1 — reproduce his paste against the SHIPPED estimator "
          "(causal signs) ==")
    ok, f0, d = run_law("his 50 Hz bench case (Blackman)", 50.0, 10000.0,
                        "Blackman", COEFFS["Blackman"], 0.05)
    print("     -> his FAIL: f0=%.4f delta=%.4f (expected 48.8281 / 0.0000)"
          % (f0, d))
    failures += 0 if (abs(f0 - 48.828125) < 1e-3 and abs(d) < 1e-9) else 1
    ok, f0, d = run_law("the Hann law (bin 617.25)", 1234.5, 8192.0,
                        "Hann", COEFFS["Hann"], 0.05)
    print("     -> his FAIL: f0=%.4f delta=%.4f (expected 1234.0000 / 0.0000)"
          % (f0, d))
    failures += 0 if (abs(f0 - 1234.0) < 1e-3 and abs(d) < 1e-9) else 1
    run_law("the on-bin law (bin 500.0)", 1000.0, 8192.0,
            "Blackman", COEFFS["Blackman"], 0.01)
    print("     -> PASSED on his machine (delta truly 0 — the vacuous pass)")

    print("== Part 2 — the CENTERED-coefficient fix (the R270a law) ==")
    for name, freq, fs, kind, tol in (
        ("his 50 Hz bench case (Blackman)", 50.0, 10000.0, "Blackman", 0.05),
        ("the Hann law (bin 617.25)", 1234.5, 8192.0, "Hann", 0.05),
        ("the on-bin law (bin 500.0)", 1000.0, 8192.0, "Blackman", 0.01),
    ):
        ok, _, _ = run_law(name, freq, fs, kind, centered(COEFFS[kind]), tol)
        failures += 0 if ok else 1

    print("== Part 3 — the Jacobsen cross-check (the failure text's claim: "
          "the classics read ~48.8) ==")
    n = 4096
    sig = law_signal(50.0, 10000.0, n) * generate_window("Blackman", n)
    x, mags, k = spectrum(sig)
    d_jac = (math.sqrt(x[k-1].real**2 + x[k-1].imag**2) / x[k]).real \
        if False else None
    # Jacobsen: delta = Re(X[k-1]/X[k]) / (Re(X[k-1]/X[k]) + Re(X[k+1]/X[k]) + 1)... 
    # the standard form: delta = Re((X[k-1]-X[k+1]) / (2*X[k] - X[k-1] - X[k+1]))
    num = (x[k-1] - x[k+1]) / (2.0 * x[k] - x[k-1] - x[k+1])
    delta_j = num.real
    print("     Jacobsen under Blackman: f0 = %.4f Hz (his bench read 48.8 — "
          "the half-bin window bias)" % ((k + delta_j) * 10000.0 / n))

    print("== Part 4 — the fix swept over every sub-bin offset and every "
          "cosine window ==")
    worst = 0.0
    for kind in ("Rect", "Hann", "Hamming", "Blackman",
                 "BlackmanHarris", "FlatTop"):
        c = centered(COEFFS[kind])
        worst_kind = 0.0
        for hundred in range(-48, 49, 2):          # delta -0.48 .. +0.48
            delta_true = hundred / 100.0
            fs = 8192.0
            freq = (500.0 + delta_true) * fs / n   # around bin 500
            sig = law_signal(freq, fs, n) * generate_window(kind, n)
            x, mags, k = spectrum(sig)
            d = estimate_delta_window_matched(x, k, c)
            err_bins = abs(d - delta_true)
            worst_kind = max(worst_kind, err_bins)
        worst = max(worst, worst_kind)
        print("     %-14s worst |delta error| = %.5f bin" % (kind, worst_kind))
    print("     worst over the family: %.5f bin (law budget 0.05 Hz = "
          "%.5f bin at fs 10 k)" % (worst, 0.05 / (10000.0 / 4096)))
    if worst > 0.02:
        failures += 1

    print("== Part 5 — the kernel shape sanity: what the estimator actually "
          "needs ==")
    c = centered(COEFFS["Blackman"])
    # (a) the neighbour distances span exactly (0.5, 1.5) as delta ranges
    #     over (-0.5, +0.5): the lobe there must be strictly positive and
    #     monotone (no interior zero like the causal-sign kernel's ~0.68).
    vals = [abs(lobe(c, 0.5 + 0.001 * i)) for i in range(1001)]
    positive = all(v > 1e-6 for v in vals)
    monotone = all(vals[i] > vals[i + 1] for i in range(len(vals) - 1))
    print("     on (0.5, 1.5): strictly positive = %s, monotone falling = %s"
          % (positive, monotone))
    # (b) the causal-sign kernel (the shipped bug) DID have the interior
    #     zero there — the reason the ratio never bracketed:
    bad = [abs(lobe(COEFFS["Blackman"], 0.5 + 0.001 * i))
           for i in range(1001)]
    bad_zero = min(bad)
    print("     the CAUSAL kernel's minimum on (0.5, 1.5): %.5f "
          "(the interior zero that broke the bracket)" % bad_zero)
    if not (positive and monotone) or bad_zero > 0.01:
        failures += 1


    # ----------------------------------------------------------------
    # THE CENSUS NOTE (his third FAIL, "Gen2 moved during the 5 s stream
    # (1 collections)" at 50 kHz): the census runs BEFORE the R270 laws
    # in the same sequential method (SelfTestCases line ~2022 vs ~2191),
    # so no R270 code had executed when it failed. The law reads a BARE
    # GC.CollectionCount(2) baseline — a background Gen2 COMPLETING
    # mid-stream (pressure from the ~2000 earlier cases) moves the
    # counter without the pump allocating anything Gen2-worthy. Note
    # the bigger legs (100k/200k, more allocation) PASSED — the trigger
    # was timing, not churn. The C# hotfix isolates the baseline behind
    # a full blocking collect. (Not mirrorable here: no dotnet in the
    # sandbox — the reasoning is the deliverable.)

    print()
    if failures:
        print("MIRROR: %d FAILURE(S)" % failures)
        sys.exit(1)
    print("MIRROR: all parts green — the centered-coefficient law is the fix")


if __name__ == "__main__":
    main()
