# -*- coding: utf-8 -*-
"""R646 front A -- the wave the filter made.

MM-01 asks that raw and conditioned be TOLD APART for rise, overshoot
and jitter. MM-06 asks what a FIXED mains notch and a FIXED pad do when
the thing they assume moves.

This mirror transcribes IeeePulseMetrics.ConditionWave and everything
under it -- ComputeButterworthLpfBiquad, ComputeNotchBiquad,
ZeroPhaseFiltFilt, Solve3ParamSineFit -- and then MEASURES what the
Measurement Suite has been reporting as if it were the signal's.

Run:  python3 tools/mirrors/mirror_r646_conditioned_metrics.py
"""

import io
import math
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

FAILS = []


def read(path):
    if not os.path.exists(path):
        return ""
    return io.open(path, encoding="utf-8-sig").read()


def law(ok, title, detail=""):
    print(("[ok]   " if ok else "[FAIL] ") + title + (("  -- " + detail) if detail else ""))
    if not ok:
        FAILS.append(title)


def witness(name, value):
    print(">> %s = %s" % (name, value))


# --------------------------------------------------------------------
# the C# DSP, transcribed statement for statement
# --------------------------------------------------------------------

def butterworth_lpf_biquad(fc_hz, fs_hz):
    ratio = max(1e-4, min(0.45, fc_hz / fs_hz))
    k = math.tan(math.pi * ratio)
    k2 = k * k
    root2k = 1.4142135623730951 * k
    norm = 1.0 / (1.0 + root2k + k2)
    b0 = k2 * norm
    return b0, 2.0 * b0, b0, 2.0 * (k2 - 1.0) * norm, (1.0 - root2k + k2) * norm


def notch_biquad(f0_hz, fs_hz, q):
    w0 = 2.0 * math.pi * (f0_hz / fs_hz)
    cos_w = math.cos(w0)
    alpha = math.sin(w0) / (2.0 * max(1.0, q))
    norm = 1.0 / (1.0 + alpha)
    return norm, -2.0 * cos_w * norm, norm, -2.0 * cos_w * norm, (1.0 - alpha) * norm


def biquad_step_response(b0, b1, b2, a1, a2, n):
    """Transposed direct form II, steady-state initialised at x=0, unit step in."""
    z1 = 0.0
    z2 = 0.0
    out = []
    for _ in range(n):
        xi = 1.0
        yi = b0 * xi + z1
        z1 = b1 * xi - a1 * yi + z2
        z2 = b2 * xi - a2 * yi
        out.append(yi)
    return out


def required_pad_samples(b0, b1, b2, a1, a2, tol=1.0e-4, cap=4096):
    """How long the filter's own step response takes to settle inside tol.

    This is the number the pad has to beat: a shorter pad leaves the
    record's first and last samples carrying the filter's startup.
    """
    step = biquad_step_response(b0, b1, b2, a1, a2, cap)
    final = step[-1]
    last = 0
    for i, v in enumerate(step):
        if abs(v - final) > tol * max(1.0, abs(final)):
            last = i + 1
    return min(cap, last + 1)


def zero_phase_filtfilt(x, b0, b1, b2, a1, a2, pad_override=None):
    """pad_override=None is the product as it stands after R646: the pad
    is the filter's own settling length. Pass 48 to get the product as it
    stood before."""
    n = len(x)
    if pad_override is None:
        pad_override = required_pad_samples(b0, b1, b2, a1, a2)
    pad = min(n - 1, pad_override)
    m = n + 2 * pad
    buf = [0.0] * m
    x0 = x[0]
    x_last = x[n - 1]
    for i in range(pad):
        buf[i] = 2.0 * x0 - x[pad - i]
    for i in range(n):
        buf[pad + i] = x[i]
    for i in range(pad):
        buf[pad + n + i] = 2.0 * x_last - x[n - 2 - i]

    sum_den = 1.0 + a1 + a2
    dc_gain = ((b0 + b1 + b2) / sum_den) if abs(sum_den) > 1e-12 else 1.0

    z1 = (dc_gain - b0) * buf[0]
    z2 = (b2 - dc_gain * a2) * buf[0]
    for i in range(m):
        xi = buf[i]
        yi = b0 * xi + z1
        z1 = b1 * xi - a1 * yi + z2
        z2 = b2 * xi - a2 * yi
        buf[i] = yi

    z1 = (dc_gain - b0) * buf[m - 1]
    z2 = (b2 - dc_gain * a2) * buf[m - 1]
    for i in range(m - 1, -1, -1):
        xi = buf[i]
        yi = b0 * xi + z1
        z1 = b1 * xi - a1 * yi + z2
        z2 = b2 * xi - a2 * yi
        buf[i] = yi

    return buf[pad:pad + n]


def solve_3param_sine_fit(x, i0, stride, m, eff_fs, freq_hz):
    w = 2.0 * math.pi * freq_hz / eff_fs
    kc = 0.5 * (m - 1)
    s_cc = s_cs = s_c1 = s_ss = s_s1 = s_yc = s_ys = s_y1 = 0.0
    theta0 = -w * kc
    cos_t = math.cos(theta0)
    sin_t = math.sin(theta0)
    cos_w = math.cos(w)
    sin_w = math.sin(w)
    for k in range(m):
        y = x[i0 + k * stride]
        s_cc += cos_t * cos_t
        s_cs += cos_t * sin_t
        s_c1 += cos_t
        s_ss += sin_t * sin_t
        s_s1 += sin_t
        s_yc += y * cos_t
        s_ys += y * sin_t
        s_y1 += y
        cos_t, sin_t = cos_t * cos_w - sin_t * sin_w, sin_t * cos_w + cos_t * sin_w
    n = float(m)
    m00, m01, m02 = s_cc, s_cs, s_c1
    m11, m12, m22 = s_ss, s_s1, n
    c00 = m11 * m22 - m12 * m12
    c01 = -(m01 * m22 - m12 * m02)
    c02 = m01 * m12 - m11 * m02
    det = m00 * c00 + m01 * c01 + m02 * c02
    if abs(det) <= 1e-18:
        return float("inf"), 0.0, 0.0, 0.0
    c11 = m00 * m22 - m02 * m02
    c12 = -(m00 * m12 - m01 * m02)
    c22 = m00 * m11 - m01 * m01
    inv = 1.0 / det
    a = (c00 * s_yc + c01 * s_ys + c02 * s_y1) * inv
    b = (c01 * s_yc + c11 * s_ys + c12 * s_y1) * inv
    c = (c02 * s_yc + c12 * s_ys + c22 * s_y1) * inv
    cos_t = math.cos(theta0)
    sin_t = math.sin(theta0)
    ssr = 0.0
    for k in range(m):
        r = x[i0 + k * stride] - (a * cos_t + b * sin_t + c)
        ssr += r * r
        cos_t, sin_t = cos_t * cos_w - sin_t * sin_w, sin_t * cos_w + cos_t * sin_w
    return ssr, a, b, c


def project_out(x, fs, freq_hz):
    """The coherent notch the product uses: subtract the fitted sinusoid,
    keep the DC term."""
    n = len(x)
    ssr, a, b, _c = solve_3param_sine_fit(x, 0, 1, n, fs, freq_hz)
    if math.isinf(ssr) or math.isnan(ssr):
        return None
    w0 = 2.0 * math.pi * freq_hz / fs
    kc = 0.5 * (n - 1)
    th0 = -w0 * kc
    cos_t = math.cos(th0)
    sin_t = math.sin(th0)
    cos_w = math.cos(w0)
    sin_w = math.sin(w0)
    out = [0.0] * n
    for i in range(n):
        out[i] = x[i] - (a * cos_t + b * sin_t)
        cos_t, sin_t = cos_t * cos_w - sin_t * sin_w, sin_t * cos_w + cos_t * sin_w
    return out


# --------------------------------------------------------------------
# R646: the mains frequency the record actually carries
# --------------------------------------------------------------------

MAINS_SEARCH_HZ = 1.5          # how far either side of nominal to look
MAINS_COARSE_STEPS = 60        # grid resolution of the first pass
MAINS_REFINE_PASSES = 4        # golden-free bisection refinements
MAINS_ACCEPT_RATIO = 0.9       # off-nominal must beat nominal by this much
MAINS_SEARCH_MIN_SAMPLES = 2048  # never decimate the search below this many points


def estimate_mains_hz(x, fs, nominal_hz):
    """Least-squares over a small band around nominal.

    The nominal is evaluated FIRST and kept unless a candidate beats it
    by MAINS_ACCEPT_RATIO, so a record that really is at 50.000 Hz is
    processed exactly as it was before this round. The search is run on
    a decimated view -- the band of interest is three orders below the
    sample rate, so the cost of looking does not scale with the record.
    """
    n = len(x)
    if n < 8 or not (fs > 0.0) or not (nominal_hz > 0.0):
        return nominal_hz
    stride = 1
    while n // (stride * 2) >= MAINS_SEARCH_MIN_SAMPLES and fs / (stride * 2) > 20.0 * nominal_hz:
        stride *= 2
    m = n // stride
    eff_fs = fs / stride
    base, _a, _b, _c = solve_3param_sine_fit(x, 0, stride, m, eff_fs, nominal_hz)
    if math.isinf(base) or math.isnan(base):
        return nominal_hz
    lo = max(nominal_hz - MAINS_SEARCH_HZ, 0.1)
    hi = min(nominal_hz + MAINS_SEARCH_HZ, 0.45 * eff_fs)
    if not (hi > lo):
        return nominal_hz
    best_f = nominal_hz
    best = base
    step = (hi - lo) / MAINS_COARSE_STEPS
    for i in range(MAINS_COARSE_STEPS + 1):
        f = lo + i * step
        ssr, _a, _b, _c = solve_3param_sine_fit(x, 0, stride, m, eff_fs, f)
        if not math.isinf(ssr) and not math.isnan(ssr) and ssr < best:
            best = ssr
            best_f = f
    for _ in range(MAINS_REFINE_PASSES):
        for f in (best_f - step * 0.5, best_f + step * 0.5):
            if f <= 0.0:
                continue
            ssr, _a, _b, _c = solve_3param_sine_fit(x, 0, stride, m, eff_fs, f)
            if not math.isinf(ssr) and not math.isnan(ssr) and ssr < best:
                best = ssr
                best_f = f
        step *= 0.5
    if best >= MAINS_ACCEPT_RATIO * base:
        return nominal_hz
    return best_f


# --------------------------------------------------------------------
# MM-01: what an edge metric means once the wave has been conditioned
# --------------------------------------------------------------------

def crossing(y, lo_idx, hi_idx, level):
    """First linear-interpolated crossing of `level` in [lo_idx, hi_idx]."""
    for i in range(lo_idx + 1, hi_idx):
        a, b = y[i - 1], y[i]
        if (a < level <= b) or (a > level >= b):
            if b == a:
                return float(i)
            return (i - 1) + (level - a) / (b - a)
    return float("nan")


def step_response_of_mode(fc_ratio, n=20000, pad_override=None):
    """Condition an ideal 0->1 step with the product's own LPF."""
    half = n // 2
    x = [0.0] * half + [1.0] * (n - half)
    b0, b1, b2, a1, a2 = butterworth_lpf_biquad(fc_ratio, 1.0)
    return zero_phase_filtfilt(x, b0, b1, b2, a1, a2, pad_override), half


PROBE_SAMPLES = 4096          # ConditionedMetricFloor.ProbeSamples


def product_floor(fc_ratio):
    """Exactly what ConditionedMetricFloor.Measure does: a 4096-sample
    step through the product's own ConditionWave, adaptive pad and all."""
    b0, b1, b2, a1, a2 = butterworth_lpf_biquad(fc_ratio, 1.0)
    pad = required_pad_samples(b0, b1, b2, a1, a2)
    n = PROBE_SAMPLES
    edge = n // 2
    x = [0.0] * edge + [1.0] * (n - edge)
    y = zero_phase_filtfilt(x, b0, b1, b2, a1, a2, pad)
    t10 = crossing(y, 0, n, 0.1)
    t90 = crossing(y, 0, n, 0.9)
    after = max(y[edge:])
    before = min(y[:edge])
    return t90 - t10, (after - 1.0) * 100.0, (0.0 - before) * 100.0


def edge_floor(fc_ratio):
    """The filter's OWN rise, overshoot and preshoot on a perfect step.

    Every one of these is a property of the filter alone: the input has
    a zero-length edge, no overshoot and nothing at all before it.
    """
    # a long pad so the floor is the filter's, not the boundary's
    y, edge = step_response_of_mode(fc_ratio, 20000, 4096)
    t10 = crossing(y, edge - 4000, edge + 4000, 0.1)
    t90 = crossing(y, edge - 4000, edge + 4000, 0.9)
    after = max(y[edge:edge + 4000])
    before = min(y[max(0, edge - 4000):edge])
    overshoot = (after - 1.0) * 100.0
    preshoot = (0.0 - before) * 100.0
    return t90 - t10, overshoot, preshoot


def main():
    print("mirror_r646_conditioned_metrics")
    print("=" * 64)

    # ---------------- MM-01 -------------------------------------------
    print("\n-- MM-01: the edge belongs to the filter --")
    wide_rise, wide_over, wide_pre = edge_floor(0.10)
    tight_rise, tight_over, tight_pre = edge_floor(0.02)
    witness("cond.wide_rise_samples", "%.4f" % wide_rise)
    witness("cond.wide_overshoot_pct", "%.4f" % wide_over)
    witness("cond.wide_preshoot_pct", "%.4f" % wide_pre)
    witness("cond.tight_rise_samples", "%.4f" % tight_rise)
    witness("cond.tight_overshoot_pct", "%.4f" % tight_over)
    witness("cond.tight_preshoot_pct", "%.4f" % tight_pre)

    ratio = tight_rise / wide_rise
    witness("cond.rise_ratio_tight_over_wide", "%.4f" % ratio)
    law(abs(ratio - 5.0) < 0.1,
        "L1 the conditioned 10-90 rise is the FILTER's: it scales with the "
        "cut-off (0.10 fs / 0.02 fs = 5) and not with the signal at all",
        "wide %.4f, tight %.4f samples, ratio %.4f" % (wide_rise, tight_rise, ratio))
    law(tight_pre > 0.5 and tight_over > 0.5,
        "L2 a zero-phase filter FABRICATES ringing on both sides of a "
        "perfect step -- preshoot before an edge is causally impossible",
        "tight preshoot %.4f%%, overshoot %.4f%%" % (tight_pre, tight_over))
    law(abs(tight_pre - tight_over) < 1e-9 and abs(wide_pre - wide_over) < 1e-9,
        "L2b the preshoot EQUALS the overshoot to the last digit, which is "
        "the signature of the filter and could never be the signal's",
        "tight %.6f%% both sides" % tight_pre)

    # a real signal whose true rise is FASTER than the filter floor
    fs = 1.0e6
    n = 4000
    true_rise_samples = 4.0
    raw = []
    for i in range(n):
        k = i - n // 2
        if k <= 0:
            raw.append(0.0)
        elif k >= true_rise_samples:
            raw.append(1.0)
        else:
            raw.append(k / true_rise_samples)
    b0, b1, b2, a1, a2 = butterworth_lpf_biquad(0.02, 1.0)
    cond = zero_phase_filtfilt(raw, b0, b1, b2, a1, a2)
    r10 = crossing(cond, 0, n, 0.1)
    r90 = crossing(cond, 0, n, 0.9)
    measured = r90 - r10
    witness("cond.true_rise_samples", "%.4f" % true_rise_samples)
    witness("cond.measured_rise_samples", "%.4f" % measured)
    witness("cond.rise_inflation", "%.4f" % (measured / true_rise_samples))
    law(measured > 3.0 * true_rise_samples,
        "L3 a 4-sample edge is REPORTED as a filter-length edge, with no "
        "mark anywhere saying the number is the filter's",
        "%.4f samples reported for a %.1f-sample edge (x%.2f)"
        % (measured, true_rise_samples, measured / true_rise_samples))
    r10r = crossing(raw, 0, n, 0.1)
    r90r = crossing(raw, 0, n, 0.9)
    witness("cond.raw_measured_rise_samples", "%.6f" % (r90r - r10r))
    law(abs((r90r - r10r) - 0.8 * true_rise_samples) < 1e-9,
        "L3b CONTROL: the same record read RAW gives the 10-90 of the edge "
        "that is actually there",
        "%.6f samples" % (r90r - r10r))
    law(abs(measured - tight_rise) < 0.35 * tight_rise,
        "L4 the reported rise converges on the filter floor, so it carries "
        "almost no information about the signal",
        "measured %.4f vs floor %.4f samples" % (measured, tight_rise))

    pw_rise, pw_over, pw_pre = product_floor(0.10)
    pt_rise, pt_over, pt_pre = product_floor(0.02)
    witness("floor.wide_rise_s_at_1hz", "%.6f" % pw_rise)
    witness("floor.wide_ring_pct", "%.6f" % pw_over)
    witness("floor.tight_rise_s_at_1hz", "%.6f" % pt_rise)
    witness("floor.tight_ring_pct", "%.6f" % pt_over)
    law(abs(pw_pre - pw_over) < 1e-9 and abs(pt_pre - pt_over) < 1e-9,
        "L4b the product's own 4096-sample probe reproduces the symmetry",
        "wide %.6f%%, tight %.6f%%" % (pw_over, pt_over))

    # ---------------- MM-06 (a) the pad ------------------------------
    print("\n-- MM-06a: a 48-sample pad for a filter that is not done in 48 --")
    b0, b1, b2, a1, a2 = butterworth_lpf_biquad(0.02, 1.0)
    need = required_pad_samples(b0, b1, b2, a1, a2)
    witness("pad.required_samples_tight", need)
    wb0, wb1, wb2, wa1, wa2 = butterworth_lpf_biquad(0.10, 1.0)
    need_wide = required_pad_samples(wb0, wb1, wb2, wa1, wa2)
    witness("pad.required_samples_wide", need_wide)
    law(need > 48, "L5 the tight LPF needs more pad than the 48 the product "
        "has always used", "needs %d samples to settle to 1e-4" % need)

    # a DC-offset record with a slope: the boundary is where the damage is
    m = 2000
    ramp = [1.0 + 0.002 * i for i in range(m)]
    y48 = zero_phase_filtfilt(ramp, b0, b1, b2, a1, a2, 48)
    yref = zero_phase_filtfilt(ramp, b0, b1, b2, a1, a2)
    err48 = max(abs(y48[i] - ramp[i]) for i in range(60))
    errfix = max(abs(yref[i] - ramp[i]) for i in range(60))
    witness("pad.edge_error_pad48", "%.6e" % err48)
    witness("pad.edge_error_padfix", "%.6e" % errfix)
    witness("pad.edge_error_ratio", "%.2f" % (err48 / errfix if errfix > 0 else 0.0))
    law(err48 > 10.0 * errfix,
        "L6 the short pad bends the first samples of the record; the "
        "measured pad does not",
        "%.3e volts of boundary error against %.3e" % (err48, errfix))

    # ---------------- MM-06 (b) the notch ----------------------------
    print("\n-- MM-06b: a notch nailed to 50.000 Hz on a grid that drifts --")
    fs_m = 100000.0
    nm = 30000          # 0.3 s = 15 mains cycles, inside the coherent path
    drift = 49.8

    def mains_record(f0):
        out = []
        for i in range(nm):
            t = i / fs_m
            out.append(5.0 + 0.05 * math.sin(2.0 * math.pi * 1000.0 * t)
                       + 0.5 * math.sin(2.0 * math.pi * f0 * t))
        return out

    def mains_residue(y, f0):
        """Mean-removed quadrature projection at f0 -- the same four lines
        the C# battery runs, so the two can be compared digit for digit."""
        n_ = len(y)
        mean = sum(y) / n_
        a = b = 0.0
        for i in range(n_):
            ph = 2.0 * math.pi * f0 * i / fs_m
            a += (y[i] - mean) * math.cos(ph)
            b += (y[i] - mean) * math.sin(ph)
        a *= 2.0 / n_
        b *= 2.0 / n_
        return math.sqrt(a * a + b * b)

    rec = mains_record(drift)
    witness("notch.raw_residue_v", "%.6f" % mains_residue(rec, drift))
    fixed_out = project_out(rec, fs_m, 50.0)
    est = estimate_mains_hz(rec, fs_m, 50.0)
    est_out = project_out(rec, fs_m, est)
    res_fixed = mains_residue(fixed_out, drift)
    res_est = mains_residue(est_out, drift)
    witness("notch.estimated_hz", "%.4f" % est)
    witness("notch.residue_fixed_v", "%.6f" % res_fixed)
    witness("notch.residue_estimated_v", "%.6e" % res_est)
    witness("notch.residue_ratio", "%.1f" % (res_fixed / res_est if res_est > 0 else 0.0))
    law(abs(est - drift) < 0.01,
        "L7 the record's real mains frequency is recovered from the record",
        "estimated %.4f Hz for a %.2f Hz grid" % (est, drift))
    law(res_fixed > 20.0 * res_est,
        "L8 a notch at the nameplate frequency leaves most of a drifted "
        "mains tone standing",
        "%.4f V left standing against %.3e V" % (res_fixed, res_est))

    exact = mains_record(50.0)
    est_exact = estimate_mains_hz(exact, fs_m, 50.0)
    witness("notch.exact_estimate_hz", "%.6f" % est_exact)
    law(est_exact == 50.0,
        "L9 CONTROL: a record that really is at the nameplate frequency is "
        "processed exactly as before -- the estimator must not move it",
        "estimate %.6f Hz" % est_exact)

    # ---------------- the product carries the law --------------------
    print("\n-- the C# says the same thing --")
    ieee = read(os.path.join(SRC, "OcsFFT.Core", "Signals", "IeeePulseMetrics.cs"))
    floor_cs = read(os.path.join(SRC, "OcsFFT.Core", "Signals", "ConditionedMetricFloor.cs"))
    suite = read(os.path.join(SRC, "OcsFFT.App", "Views", "MeasurementSuiteWindow.xaml.cs"))
    tests = read(os.path.join(SRC, "OcsFFT.Core", "SelfTest", "ConditionedMetricTests.cs"))

    law("int pad = Math.Min(n - 1, 48);" not in ieee
        and "RequiredPadSamples(b0, b1, b2, a1, a2)" in ieee,
        "L10 the fixed 48-sample pad is GONE from the product, replaced by "
        "the measured settling length")
    law("public static double EstimateMainsHz(" in ieee
        and "fNotch = EstimateMainsHz(raw, sampleRateHz, fNotch);" in ieee,
        "L11 the notch asks the record what its mains frequency is")
    law("MainsAcceptRatio" in ieee and "return nominalHz;" in ieee,
        "L12 the estimator keeps the nameplate unless the evidence beats it")
    law("EdgeMetricsAreFilterLimited" in floor_cs
        and "StepPreshootPercent" in floor_cs
        and "IeeePulseMetrics.ConditionWave(step, sampleRateHz, mode)" in floor_cs,
        "L13 the floor is MEASURED through the product's own conditioning "
        "path, not quoted from a table")
    law(suite.count("ConditionedMetricFloor") >= 4
        and "ConditionedMetricFloor.EdgeNote(" in suite
        and "ConditionedMetricFloor.RingingNote(" in suite
        and "ConditionedMetricFloor.JitterNote(" in suite,
        "L14 MM-01: the rise, overshoot and jitter panels all say which "
        "wave they are describing")
    for name, value in (("floor.wide_rise_s_at_1hz", "%.6f" % pw_rise),
                        ("floor.tight_rise_s_at_1hz", "%.6f" % pt_rise),
                        ("floor.tight_ring_pct", "%.6f" % pt_over),
                        ("pad.required_samples_tight", str(need)),
                        ("pad.required_samples_wide", str(need_wide))):
        law(value[:7] in tests or value in tests,
            "L15 the battery asserts the measured witness " + name,
            value)
    law("49.8" in tests and "EstimateMainsHz" in tests,
        "L16 the battery proves the drifted grid is found and the exact one "
        "is left alone")

    print()
    if FAILS:
        print("mirror_r646_conditioned_metrics: %d LAW(S) FAILED" % len(FAILS))
        return 1
    print("mirror_r646_conditioned_metrics: all laws hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
