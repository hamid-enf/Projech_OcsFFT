# R135 mirror -- independent verification of AUDIT V3 section B's
# "provisionally accepted" claims (window coefficients,
# NormalizeOneSidedAmplitude with/without Nyquist doubling, WindowGain
# facts). The adjudication took them on the auditor's word; skepticism
# is a standing order, so they are re-proven here: the C# formulas
# re-implemented from source, judged by numpy FFT physics, the Harris
# (1978) classical constants, and -- where available -- scipy's
# independent window implementations (a third-party referee).
# Needs: numpy (+ scipy for the referee laws; absent -> they SKIP
# loudly and the physics laws still gate). FftEngine/STFT/IFFT/
# SpectralDescriptors remain unexamined -- untouched by this round.
import math

import numpy as np

fails = []
skipped = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


try:
    from scipy.signal import windows as spw
    from scipy.special import i0 as sp_i0
    HAVE_SCIPY = True
except Exception:
    HAVE_SCIPY = False


def check_scipy(name, fn):
    if not HAVE_SCIPY:
        skipped.append(name)
        print("SKIP  " + name)
        return
    fn()


# ---- the C# window family, re-implemented from WindowFunctions.cs -----
COEFFS = {
    "Rect": [1.0],
    "Hann": [0.5, -0.5],
    "Hamming": [0.54, -0.46],
    "BlackmanHarris": [0.35875, -0.48829, 0.14128, -0.01168],
    "FlatTop": [0.21557895, -0.41663158, 0.277263158, -0.083578947, 0.006947368],
    "Blackman": [0.42, -0.5, 0.08],
}
COSINE_KINDS = list(COEFFS)


def bessel_i0(x):
    ax = abs(x)
    if ax < 3.75:
        y = (x / 3.75) ** 2
        return 1.0 + y * (3.5156229 + y * (3.0899424 + y * (1.2067492 +
                y * (0.2659732 + y * (0.0360768 + y * 0.0045813)))))
    t = 3.75 / ax
    return (math.exp(ax) / math.sqrt(ax)) * (
        0.39894228 + t * (0.01328592 + t * (0.00225319 +
        t * (-0.00157565 + t * (0.00916281 + t * (-0.02057706 +
        t * (0.02635537 + t * (-0.01647633 + t * 0.00392377))))))))


def window_periodic(kind, n, beta=8.6, sigma=0.5):
    idx = np.arange(n, dtype=float)
    if kind in COEFFS:
        w = np.full(n, COEFFS[kind][0])
        for k, c in enumerate(COEFFS[kind][1:], 1):
            w = w + c * np.cos(k * 2.0 * np.pi * idx / n)
        return w
    if kind == "Kaiser":
        r = 2.0 * idx / (n - 1.0) - 1.0
        den = bessel_i0(beta)
        return np.array([bessel_i0(beta * math.sqrt(max(0.0, 1.0 - ri * ri))) / den
                         for ri in r])
    if kind == "Gaussian":
        centre = (n - 1) * 0.5
        return np.exp(-0.5 * ((idx - centre) / (sigma * centre)) ** 2)
    raise KeyError(kind)


ALL_KINDS = COSINE_KINDS + ["Kaiser", "Gaussian"]


def coherent_gain(w):
    return float(np.mean(w))


def enbw(w):
    return len(w) * float(np.sum(w * w)) / (float(np.sum(w)) ** 2)


# ---- 1. coherent gain identity (the cosine family: mean == c0) --------
for kind in COSINE_KINDS:
    for n in (1024, 4096):
        cg = coherent_gain(window_periodic(kind, n))
        if abs(cg - COEFFS[kind][0]) > 1e-13:
            check("coherent gain = c0: %s" % kind, False,
                  "N=%d cg=%.17g c0=%g" % (n, cg, COEFFS[kind][0]))
            break
    else:
        check("coherent gain = c0 exactly (periodic cosine algebra): %s" % kind, True)

# ---- 2. ENBW vs the Harris constants ----------------------------------
ENBW_HARRIS = {"Rect": 1.000, "Hann": 1.500, "Hamming": 1.363,
               "Blackman": 1.727, "BlackmanHarris": 2.004, "FlatTop": 3.770}
for kind, ref in ENBW_HARRIS.items():
    got = enbw(window_periodic(kind, 16384))
    check("ENBW(%s) = %.3f bins vs Harris %.3f (+-0.3%%)" % (kind, got, ref),
          abs(got - ref) / ref <= 0.003, "got %.6f" % got)

# ---- 3. the one-sided amplitude law, by FFT physics --------------------
def normalize(mag, fft_size, cg, unit):
    bins = fft_size // 2 + 1
    inv = 1.0 / (fft_size * cg)
    out = np.zeros(bins)
    for k in range(bins):
        scale = inv
        is_dc = k == 0
        is_nyq = (fft_size % 2 == 0) and k == fft_size // 2
        if not is_dc and not is_nyq:
            scale *= 2.0
        v = mag[k] * scale
        if unit == "Rms" and not is_dc:
            v *= 0.7071067811865475
        out[k] = v
    return out


N = 4096
n_idx = np.arange(N, dtype=float)
for kind in ALL_KINDS:
    w = window_periodic(kind, N)
    cg = coherent_gain(w)
    A, kbin = 2.5, 37
    tone = A * np.cos(2 * np.pi * kbin * n_idx / N + 0.7)
    spec = np.abs(np.fft.rfft(tone * w))
    peak = normalize(spec, N, cg, "Peak")[kbin]
    rms = normalize(spec, N, cg, "Rms")[kbin]
    dc = normalize(np.abs(np.fft.rfft(np.full(N, 1.7) * w)), N, cg, "Peak")[0]
    nyq = normalize(np.abs(np.fft.rfft(1.3 * (-1.0) ** n_idx * w)), N, cg, "Peak")[N // 2]
    # Tolerance adjudication: for the PERIODic cosine windows the
    # bin-centered read is exact (their DFT is sparse -- no image
    # leakage). The parametric kinds are SYMMETRIC (FFTA's forms): the
    # negative-frequency image leaks ~1e-6..1e-5 relative into the
    # peak bin -- inherent physics of the form (the R240
    # equivalence-first law accepts it), NOT a normalization bug.
    tol = 1e-9 * A if kind in COSINE_KINDS else 3e-5 * A
    ok = (abs(peak - A) < tol and abs(rms - A / math.sqrt(2)) < tol
          and abs(dc - 1.7) < 1e-12 and abs(nyq - 1.3) < 1e-9)
    check("amplitude truth (%s): tone reads A, RMS A/sqrt(2), DC and "
          "Nyquist undoubled" % kind, ok,
          "peak=%.12g rms=%.12g dc=%.12g nyq=%.12g" % (peak, rms, dc, nyq))

# odd fft size: the top bin is a split bin (doubling applies)
No = 4095
w = window_periodic("Hann", No)
cg = coherent_gain(w)
idxo = np.arange(No, dtype=float)
tone_o = 2.0 * np.cos(2 * np.pi * 20 * idxo / No)
spec_o = np.abs(np.fft.rfft(tone_o * w))
check("odd N: interior bins double, no Nyquist special case (Hann tone reads 2.0)",
      abs(normalize(spec_o, No, cg, "Peak")[20] - 2.0) < 1e-9)

# ---- 4. scalloping vs the Harris worst cases ---------------------------
SCALLOP_HARRIS = {"Rect": 3.92, "Hann": 1.42, "Hamming": 1.75,
                  "Blackman": 1.10, "BlackmanHarris": 0.83, "FlatTop": 0.01}
for kind, bound in SCALLOP_HARRIS.items():
    w = window_periodic(kind, N)
    cg = coherent_gain(w)
    worst = 0.0
    for delta in (0.1, 0.2, 0.3, 0.4, 0.5):
        tone = np.cos(2 * np.pi * (100 + delta) * n_idx / N)
        spec = np.abs(np.fft.rfft(tone * w))
        got = float(np.max(normalize(spec, N, cg, "Peak")))
        worst = max(worst, -20 * math.log10(max(got, 1e-300)))
    check("scalloping(%s) worst %.3f dB <= Harris %.2f dB"
          % (kind, worst, bound), worst <= bound + 0.06)

# ---- 5. main-lobe half width == the DTFT's first null -------------------
CLAIMED_HALF = {"Rect": 1, "Hann": 2, "Hamming": 2, "Blackman": 3,
                "BlackmanHarris": 4, "FlatTop": 5}
NFFT = 1 << 18
for kind, claimed in CLAIMED_HALF.items():
    w = window_periodic(kind, 4096)
    dtft = np.abs(np.fft.rfft(w, NFFT))
    dtft /= dtft[0]
    bins_per = NFFT / 4096
    first_null = None
    for k in range(2, len(dtft) - 1):
        if dtft[k] < dtft[k - 1] and dtft[k] <= dtft[k + 1] and dtft[k] < 0.02:
            first_null = k / bins_per
            break
    check("main lobe(%s): first null at %.2f bins == claimed half-width %d"
          % (kind, first_null or -1, claimed),
          first_null is not None and abs(first_null - claimed) <= 0.1)

# ---- 6. the scipy referee ------------------------------------------------
def compare_scipy():
    for kind, sp_name in (("Hann", "hann"), ("Hamming", "hamming"),
                          ("Blackman", "blackman"),
                          ("BlackmanHarris", "blackmanharris"),
                          ("FlatTop", "flattop")):
        for n in (256, 1024):
            sp_p = getattr(spw, sp_name)(n, sym=False)   # periodic
            sp_s = getattr(spw, sp_name)(n, sym=True)    # symmetric
            ours_p = window_periodic(kind, n)
            # our SymmetricValue: the same series at 2*pi*i/(n-1)
            idx = np.arange(n, dtype=float)
            ours_s = np.full(n, COEFFS[kind][0])
            for k, c in enumerate(COEFFS[kind][1:], 1):
                ours_s = ours_s + c * np.cos(k * 2.0 * np.pi * idx / (n - 1))
            if (np.max(np.abs(ours_p - sp_p)) > 1e-12
                    or np.max(np.abs(ours_s - sp_s)) > 1e-12):
                check("scipy referee: %s == scipy.signal.windows.%s (both grids)"
                      % (kind, sp_name), False,
                      "N=%d dP=%.3g dS=%.3g" % (n, np.max(np.abs(ours_p - sp_p)),
                                                np.max(np.abs(ours_s - sp_s))))
                return
        check("scipy referee: %s == scipy.signal.windows.%s (both grids)"
              % (kind, sp_name), True)
    ours = window_periodic("Kaiser", 1024)
    ref = spw.kaiser(1024, 8.6, sym=True)
    d = float(np.max(np.abs(ours - ref)))
    check("scipy referee: Kaiser(8.6) symmetric == scipy to %.2g (NR Bessel bound)"
          % d, d < 2e-6)
    ours = window_periodic("Gaussian", 1024)
    ref = spw.gaussian(1024, 0.5 * (1024 - 1) / 2.0, sym=True)
    d = float(np.max(np.abs(ours - ref)))
    check("scipy referee: Gaussian(sigma*centre) == scipy(std=sigma*(N-1)/2) exactly", d < 1e-13, "d=%.3g" % d)
    xs = np.linspace(0.0, 20.0, 401)
    rel = max(abs(bessel_i0(float(x)) - float(sp_i0(x))) / float(sp_i0(x)) for x in xs[1:])
    check("BesselI0 (Numerical Recipes) vs scipy.special.i0: max rel err %.2g <= 3e-7" % rel,
          rel <= 3e-7)


check_scipy("scipy referee laws", compare_scipy)

print()
if fails:
    print("R135 MIRROR: FAILURES: %s" % fails)
elif skipped:
    print("R135 MIRROR: ALL PASS (scipy absent -- %d referee law-groups skipped)" % len(skipped))
else:
    print("R135 MIRROR: ALL PASS")
raise SystemExit(1 if fails else 0)
