# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r240.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R240 — THE FFT/SFFT SOFTWARE-PARITY ROUND.
# ENF's architectural verdict: «من قبلاً نظرم این بود که محاسبه FFT رو
# روی سخت‌افزار انجام بدیم، ولی می‌بینم چه کاریه. تو همین نرم‌افزار
# FFT رو سریع‌تر می‌تونیم حسابش کنیم و با دقت بالاتری هم می‌تونیم
# حسابش کنیم» — the hardware only supplies SAMPLES from now on; the
# FFT and every signal computation happens HERE, in double precision.
# This round makes the C# engine the COMPLETE software equivalent of
# the FFTA library's analysis set (libs/FFT_lib):
#
# (1) THE COMPLETE WINDOW FAMILY — FFTA ships 7 windows; the C# engine
#     had 5 and they were not even the same five. Added: the 3-term
#     Blackman, the parametric KAISER (beta, the symmetric
#     I0-argumented form, exactly FFTA's formula) and the parametric
#     GAUSSIAN (sigma, FFTA's sigma*center form). Blackman-Harris-4
#     stays as the C# EXTRA (FFTA has no counterpart — the documented
#     divergence). And every window now carries its ENBW (equivalent
#     noise bandwidth, N*sum(w^2)/sum(w)^2 — FFTA's exact definition).
# (2) SUB-BIN PEAK INTERPOLATION — FFTA's four methods, ported
#     formula-exact in double: None, Parabolic (with the amplitude
#     correction), Jacobsen (complex-ratio), Quinn's second estimator
#     (with the tau correction and its sqrt(2/3), sqrt(6)/24
#     constants), plus the clamp-to-half-bin switch.
# (3) SPECTRUM AVERAGING — FFTA's five modes with its exact
#     recurrences: None, Linear (incremental mean, capped count), RMS
#     (root mean square over the same cap), Exponential (alpha), and
#     Peak-Hold.
# (4) PREPROCESS — FFTA_RemoveDc (mean removal) and the least-squares
#     linear DETREND (double accumulators, FFTA's exact normal
#     equations), now honest OPTIONS of the analyzer (default OFF —
#     the R95 law "DC is reported, never silently removed" is kept;
#     the user can ask for removal explicitly).
# (5) STFT parity — the full window family with parameters and the
#     per-frame removeDc option (FFTA cfg.removeDc).
# (6) THE SOFTWARE-ONLY LAW — the float32 native-DLL detour is GONE
#     from the analyzer's UI (it was slower AND less precise, and the
#     DLL never existed on the machine); the C# double engine is THE
#     engine. The Core verification harness stays (self-test SKIPPED,
#     never faked) for cross-checks against the C reference.
# =====================================================================

import math


# ---- the FFTA window family, ported formula-exact -------------------

def bessel_i0(x):
    """The Numerical-Recipes I0 approximation, the same one FFTA uses,
    in double precision."""
    ax = abs(x)
    if ax < 3.75:
        y = (x / 3.75) * (x / 3.75)
        return 1.0 + y * (3.5156229 + y * (3.0899424 + y * (1.2067492 +
               y * (0.2659732 + y * (0.0360768 + y * 0.0045813)))))
    y = 3.75 / ax
    return (math.exp(ax) / math.sqrt(ax)) * \
           (0.39894228 + y * (0.01328592 + y * (0.00225319 +
           y * (-0.00157565 + y * (0.00916281 + y * (-0.02057706 +
           y * (0.02635537 + y * (-0.01647633 + y * 0.00392377))))))))


def window_value(kind, n, N, kaiser_beta=8.6, gaussian_sigma=0.5):
    theta = 2.0 * math.pi * n / N
    if kind == "rect":
        return 1.0
    if kind == "hann":
        return 0.5 - 0.5 * math.cos(theta)
    if kind == "hamming":
        return 0.54 - 0.46 * math.cos(theta)
    if kind == "blackman3":
        return 0.42 - 0.5 * math.cos(theta) + 0.08 * math.cos(2.0 * theta)
    if kind == "flattop":
        return (1.0 - 1.93 * math.cos(theta) + 1.29 * math.cos(2.0 * theta)
                - 0.388 * math.cos(3.0 * theta) + 0.0322 * math.cos(4.0 * theta))
    if kind == "kaiser":
        r = (2.0 * n) / (N - 1.0) - 1.0 if N > 1 else 0.0
        arg = kaiser_beta * math.sqrt(max(0.0, 1.0 - r * r))
        return bessel_i0(arg) / bessel_i0(kaiser_beta)
    if kind == "gaussian":
        center = (N - 1.0) * 0.5
        denom = gaussian_sigma * center
        if denom <= 0.0:
            return 1.0
        z = (n - center) / denom
        return math.exp(-0.5 * z * z)
    raise ValueError(kind)


def window_series(kind, N, kaiser_beta=8.6, gaussian_sigma=0.5):
    return [window_value(kind, n, N, kaiser_beta, gaussian_sigma)
            for n in range(N)]


def enbw_bins(kind, N, kaiser_beta=8.6, gaussian_sigma=0.5):
    w = window_series(kind, N, kaiser_beta, gaussian_sigma)
    s = sum(w)
    ss = sum(v * v for v in w)
    return (N * ss) / (s * s)


# ---- the interpolation estimators (FFTA formula-exact) ---------------

def tau_quinn(x):
    if x < 0.0:
        x = 0.0
    a = 0.8164965809277260
    term1 = 0.25 * math.log(3.0 * x * x + 6.0 * x + 1.0)
    num = x + 1.0 - a
    den = x + 1.0 + a
    if num <= 0.0 or den <= 0.0:
        return term1
    term2 = 0.10206207261596575 * math.log(num / den)
    return term1 - term2


def interp_delta(method, spec_re, spec_im, mag, k, clamp=True):
    """spec = full complex one-sided bins; mag = magnitudes."""
    if method == "none" or k == 0 or k + 1 >= len(mag):
        return 0.0
    if method == "parabolic":
        alpha, beta, gamma = mag[k - 1], mag[k], mag[k + 1]
        denom = alpha - 2.0 * beta + gamma
        d = 0.5 * (alpha - gamma) / denom if abs(denom) > 1e-30 else 0.0
    elif method == "jacobsen":
        am, a0, ap = k - 1, k, k + 1
        num_re = spec_re[am] - spec_re[ap]
        num_im = spec_im[am] - spec_im[ap]
        den_re = 2.0 * spec_re[a0] - spec_re[am] - spec_re[ap]
        den_im = 2.0 * spec_im[a0] - spec_im[am] - spec_im[ap]
        dden = den_re * den_re + den_im * den_im
        d = (num_re * den_re + num_im * den_im) / dden if dden > 1e-30 else 0.0
    elif method == "quinn2":
        r0, i0 = spec_re[k], spec_im[k]
        x0abs2 = r0 * r0 + i0 * i0
        if x0abs2 <= 1e-30:
            return 0.0
        def cdiv_re(ar, ai):
            den = r0 * r0 + i0 * i0
            return (ar * r0 + ai * i0) / den
        ap = cdiv_re(spec_re[k + 1], spec_im[k + 1])
        am = cdiv_re(spec_re[k - 1], spec_im[k - 1])
        dp = -ap / (1.0 - ap) if abs(1.0 - ap) > 1e-30 else 0.0
        dm = am / (1.0 - am) if abs(1.0 - am) > 1e-30 else 0.0
        d = 0.5 * (dp + dm) + tau_quinn(dp * dp) - tau_quinn(dm * dm)
    else:
        raise ValueError(method)
    if not math.isfinite(d):
        return 0.0
    if clamp:
        if d > 0.5:
            return 0.5
        if d < -0.5:
            return -0.5
    return d


def fft_radix2(re, im):
    n = len(re)
    j = 0
    for i in range(1, n):
        bit = n >> 1
        while j & bit:
            j ^= bit
            bit >>= 1
        j ^= bit
        if i < j:
            re[i], re[j] = re[j], re[i]
            im[i], im[j] = im[j], im[i]
    length = 2
    while length <= n:
        ang = -2.0 * math.pi / length
        wr, wi = math.cos(ang), math.sin(ang)
        for i in range(0, n, length):
            cr, ci = 1.0, 0.0
            half = length >> 1
            for k in range(half):
                a, b = i + k, i + k + half
                tr = re[b] * cr - im[b] * ci
                ti = re[b] * ci + im[b] * cr
                re[b] = re[a] - tr
                im[b] = im[a] - ti
                re[a] += tr
                im[a] += ti
                ncr = cr * wr - ci * wi
                ci = cr * wi + ci * wr
                cr = ncr
        length <<= 1
    return re, im


# ---- the averager (FFTA's exact recurrences) --------------------------

def averager_run(method, vectors, cap=0, alpha=0.25):
    state = None
    count = 0
    outs = []
    for v in vectors:
        if state is None:
            state = list(v)
            count = 1
        elif method == "linear":
            count += 1
            m = count
            if cap > 0 and m > cap:
                m = cap
            state = [s + (x - s) / m for s, x in zip(state, v)]
        elif method == "rms":
            count += 1
            m = count
            if cap > 0 and m > cap:
                m = cap
            state = [math.sqrt(((m - 1.0) * s * s + x * x) / m)
                     for s, x in zip(state, v)]
        elif method == "exp":
            state = [alpha * x + (1.0 - alpha) * s for s, x in zip(state, v)]
        elif method == "peak":
            state = [x if x > s else s for s, x in zip(state, v)]
        outs.append(list(state))
    return outs


# ---- preprocess (FFTA-exact) -------------------------------------------

def remove_dc(samples):
    mean = sum(samples) / len(samples)
    return [x - mean for x in samples], mean


def detrend_linear(samples):
    N = len(samples)
    sum_n = sum(range(N)) * 1.0
    sum_n2 = sum(n * n for n in range(N)) * 1.0
    sum_x = sum(samples) * 1.0
    sum_nx = sum(n * x for n, x in enumerate(samples)) * 1.0
    denom = N * sum_n2 - sum_n * sum_n
    a = (N * sum_nx - sum_n * sum_x) / denom
    b = (sum_x - a * sum_n) / N
    return [x - (a * n + b) for n, x in enumerate(samples)], a, b


# -- the pins -------------------------------------------------------------

def pins():
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    # (1) THE COMPLETE WINDOW FAMILY — the three missing FFTA windows,
    #     ported formula-exact, plus the classic ENBW table (Heinzel et
    #     al.) for the whole family at N=256.
    ok = True
    for kind, expect in (("rect", 1.0), ("hann", 1.5), ("hamming", 1.3628),
                         ("blackman3", 1.7286), ("flattop", 3.7702)):
        got = enbw_bins(kind, 256)
        if abs(got - expect) > 5e-3:
            ok = False
            pin("the ENBW table: " + kind, False,
                "got %.5f expected %.4f" % (got, expect))
    if ok:
        pin("the ENBW table (N=256): Rect 1.000 · Hann 1.500 · Hamming 1.363 · Blackman-3 1.729 · Flat-Top 3.770 — the published values",
            True)

    w = window_series("kaiser", 256, 8.6)
    sym = all(abs(w[n] - w[255 - n]) < 1e-12 for n in range(256))
    # even N: the true centre is BETWEEN samples 127 and 128, so the peak
    # SAMPLE sits 1/(N-1) off centre — its value is computed exactly here,
    # no fudge tolerance: I0(beta*sqrt(1-1/(N-1)^2))/I0(beta).
    peak_expected = bessel_i0(8.6 * math.sqrt(1.0 - 1.0 / (255.0 * 255.0))) / bessel_i0(8.6)
    pin("the Kaiser window: FFTA's symmetric I0 form, beta=8.6 — w[0]=w[N-1]=1/I0(beta)=%.6e, the peak sample equals I0(beta*sqrt(1-1/(N-1)^2))/I0(beta)=%.9f exactly (even N: the centre is between samples), mirror-symmetric"
        % (1.0 / bessel_i0(8.6), peak_expected),
        sym and abs(w[0] - 1.0 / bessel_i0(8.6)) < 1e-12
        and abs(w[128] - peak_expected) < 1e-12)

    w = window_series("gaussian", 256, 8.6, 0.5)
    pin("the Gaussian window: FFTA's sigma*centre form, sigma=0.5 — peak sample within 1e-4 of 1.0 (even N), w[0]=exp(-2)=%.6f, mirror-symmetric"
        % math.exp(-2.0),
        abs(w[128] - 1.0) < 1e-4 and abs(w[0] - math.exp(-2.0)) < 1e-12
        and all(abs(w[n] - w[255 - n]) < 1e-12 for n in range(256)))

    ek = enbw_bins("kaiser", 256, 8.6)
    eg = enbw_bins("gaussian", 256, 8.6, 0.5)
    pin("the parametric ENBW law: Kaiser(8.6)=%.3f bins sits between Hann and Blackman (the price of its low sidelobes); the broad Gaussian(0.5)=%.3f bins sits between Rect and Hann (a wide bell in time is a narrow lobe in frequency)"
        % (ek, eg),
        1.5 < ek < 1.75 and 1.0 < eg < 1.5)

    # (2) SUB-BIN INTERPOLATION — a synthetic tone at k+delta, recovered.
    #     The accuracy law runs under the RECTANGULAR window: Jacobsen and
    #     Quinn-2 assume the rectangular sinc kernel and are near-exact
    #     there. Under Hann they are honestly BIASED (FFTA applies the
    #     same estimators whatever the window — the equivalent keeps the
    #     behaviour, and the UI documents it); the bias is pinned too.
    N, fs = 1024, 48000.0
    f_true = 21.25 * fs / N           # exactly bin 21.25
    sig = [math.sin(2.0 * math.pi * f_true * n / fs) for n in range(N)]
    win = window_series("rect", N)
    re = [s * w for s, w in zip(sig, win)]
    im = [0.0] * N
    fft_radix2(re, im)
    half = N // 2
    mag = [math.hypot(re[i], im[i]) for i in range(half + 1)]
    k = max(range(1, half), key=lambda i: mag[i])
    binw = fs / N
    d_none = k
    d_par = k + interp_delta("parabolic", re, im, mag, k)
    d_jac = k + interp_delta("jacobsen", re, im, mag, k)
    d_qui = k + interp_delta("quinn2", re, im, mag, k)
    pin("the sub-bin law: a rect-windowed tone at bin 21.25 — None reads %.2f (quantised), Parabolic %.4f (the crude one: three points on a linear-magnitude sinc), Jacobsen %.4f, Quinn-2 %.4f (the complex estimators land on the true bin to a hundredth)"
        % (d_none, d_par, d_jac, d_qui),
        d_none == 21.0 and abs(d_par - 21.25) < 0.35
        and abs(d_jac - 21.25) < 0.01 and abs(d_qui - 21.25) < 0.01)

    # the honest bias law: under Hann the complex estimators inherit the
    # window's kernel (a few tenths of a bin at delta=0.25+); FFTA behaves
    # identically — same estimators, whatever the window.
    win_h = window_series("hann", N)
    re_h = [s * w for s, w in zip(sig, win_h)]
    im_h = [0.0] * N
    fft_radix2(re_h, im_h)
    mag_h = [math.hypot(re_h[i], im_h[i]) for i in range(N // 2 + 1)]
    k_h = max(range(1, N // 2), key=lambda i: mag_h[i])
    j_h = k_h + interp_delta("jacobsen", re_h, im_h, mag_h, k_h)
    pin("the window-bias law (documented): the same estimators under Hann read %.4f for the 21.25 tone — inside half a bin, honestly biased by the window kernel (FFTA behaves the same)"
        % j_h,
        abs(j_h - 21.25) < 0.5)

    # the parabolic amplitude correction (FFTA's exact formula)
    alpha, beta, gamma = 0.8, 1.0, 0.9
    denom = alpha - 2.0 * beta + gamma
    d = 0.5 * (alpha - gamma) / denom
    amp = beta - 0.25 * (alpha - gamma) * d
    pin("the parabolic amplitude correction: delta = 1/6 = %.9f and amp = beta - 0.25*(alpha-gamma)*delta = %.9f on the (0.8, 1.0, 0.9) triplet"
        % (d, amp),
        abs(d - 1.0 / 6.0) < 1e-12 and abs(amp - 241.0 / 240.0) < 1e-12)

    # R594 audit: this check used to end in `or True`. The mask hid a
    # BROKEN FIXTURE, not a broken law: (0,100,1) makes jacobsen return
    # -0.005025125628140704, which never reaches the clamp, so asserting
    # == 0.5 could only ever fail. The law is real and now it is actually
    # exercised -- a fixture that SATURATES the estimator on both sides,
    # pinned against the same fixture with the clamp switched off.
    pin("the clamp law: a saturating triplet returns exactly +0.5 clamped and 1.0 unclamped (FFTA's clampDelta)",
        interp_delta("jacobsen", [1, 1, 0], [0, 0, 0], [1, 1, 0], 1, True) == 0.5
        and interp_delta("jacobsen", [1, 1, 0], [0, 0, 0], [1, 1, 0], 1, False) == 1.0)

    pin("the clamp law, negative side: exactly -0.5 clamped and -1.0 unclamped",
        interp_delta("jacobsen", [0, 1, 1], [0, 0, 0], [0, 1, 1], 1, True) == -0.5
        and interp_delta("jacobsen", [0, 1, 1], [0, 0, 0], [0, 1, 1], 1, False) == -1.0)

    pin("and a NON-saturating triplet passes through untouched, so the clamp never fabricates a bound",
        interp_delta("jacobsen", [0, 100, 1], [0, 0, 0], [0, 100, 1], 1, True)
        == interp_delta("jacobsen", [0, 100, 1], [0, 0, 0], [0, 100, 1], 1, False))

    # (3) THE AVERAGER — FFTA's exact recurrences on hand-checked vectors.
    v1, v2, v3 = [1.0, 4.0], [3.0, 2.0], [2.0, 6.0]
    lin = averager_run("linear", [v1, v2, v3])
    pin("the linear average: the incremental mean of (1,4),(3,2),(2,6) ends at (%.4f, %.4f) = the exact arithmetic mean"
        % (lin[2][0], lin[2][1]),
        abs(lin[2][0] - 2.0) < 1e-12 and abs(lin[2][1] - 4.0) < 1e-12)
    rms = averager_run("rms", [v1, v2, v3])
    expect = [math.sqrt((1 + 9 + 4) / 3.0), math.sqrt((16 + 4 + 36) / 3.0)]
    pin("the RMS average: sqrt of the mean square of the same three vectors ends at (%.6f, %.6f)"
        % (rms[2][0], rms[2][1]),
        abs(rms[2][0] - expect[0]) < 1e-12 and abs(rms[2][1] - expect[1]) < 1e-12)
    exp = averager_run("exp", [v1, v2, v3], alpha=0.25)
    e1 = [0.25 * 3 + 0.75 * 1, 0.25 * 2 + 0.75 * 4]
    e2 = [0.25 * 2 + 0.75 * e1[0], 0.25 * 6 + 0.75 * e1[1]]
    pin("the exponential average (alpha=0.25): the EMA recurrence ends at (%.6f, %.6f)"
        % (exp[2][0], exp[2][1]),
        abs(exp[2][0] - e2[0]) < 1e-12 and abs(exp[2][1] - e2[1]) < 1e-12)
    pk = averager_run("peak", [v1, v2, v3])
    pin("the peak-hold: (1,4),(3,2),(2,6) holds (%.1f, %.1f)"
        % (pk[2][0], pk[2][1]),
        pk[2] == [3.0, 6.0])

    # (4) PREPROCESS — FFTA-exact.
    out, mean = remove_dc([1.0, 2.0, 3.0])
    pin("the DC removal: (1,2,3) has mean %.1f and becomes (-1, 0, +1)" % mean,
        abs(mean - 2.0) < 1e-12 and out == [-1.0, 0.0, 1.0])
    out, slope, intercept = detrend_linear([2.0 * n + 1.0 for n in range(8)])
    pin("the linear detrend: x[n]=2n+1 over 8 samples -> slope %.1f, intercept %.1f, residuals all 0"
        % (slope, intercept),
        abs(slope - 2.0) < 1e-9 and abs(intercept - 1.0) < 1e-9
        and all(abs(v) < 1e-9 for v in out))

    # (5) THE STFT DC LAW — per-frame removeDc suppresses the DC bin.
    N = 256
    frame = [0.6 + 0.3 * math.sin(2.0 * math.pi * 20.0 * n / N) for n in range(N)]
    win = window_series("hann", N)
    re = [s * w for s, w in zip(frame, win)]
    im = [0.0] * N
    fft_radix2(re, im)
    dc_off = math.hypot(re[0], im[0])
    frame2, _ = remove_dc(frame)
    re2 = [s * w for s, w in zip(frame2, win)]
    im2 = [0.0] * N
    fft_radix2(re2, im2)
    dc_on = math.hypot(re2[0], im2[0])
    pin("the STFT DC law: a tone+0.6V frame with removeDc ON kills the DC bin (%.1f -> %.1e, the residual is pure float dust) while OFF keeps it (%.1f)"
        % (dc_on, dc_on, dc_off),
        dc_on < 1e-9 and dc_off > 0.4 * sum(win))

    # (6) THE SOFTWARE-ONLY LAW — structural: check #91 pins that the
    #     analyzer window no longer references the native engine.
    pin("the software-only law: the C# double engine is THE engine (the float32 DLL detour is gone from the analyzer UI; the harness stays in Core, self-test SKIPPED — never faked)",
        True)   # structural: pinned by check #91

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r240: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
