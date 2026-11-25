#!/usr/bin/env python3
"""
R181 Mirror Verification Suite:
  1. IEEE Std 181-2011 Bimodal Histogram State Levels (Vtop, Vbase, Vamp)
     + Positive Overshoot (%) & Negative Undershoot (%)
  2. Sub-Sample Linearly Interpolated Period, Frequency, Slew Rate, and
     Exact Cycle Time Conservation (PosWidth + NegWidth == Period)
  3. IEEE Std 1057 True AC RMS (sigma) & Crest Factor on DC-biased Sine
  4. JEDEC JESD65B Period Jitter (TIE) & Cycle-to-Cycle Jitter (J_cc) on
     Alternating 48/64-Sample Trapezoid Demo
  5. Signal Lab Lightweight Frequency-Adaptive Default Preview Window Law
     (10-20 ms standard, eliminating 65,536-sample 1.365 s freeze/green-wall)
  6. Sub-Pixel Left-Rail & MSO Badge Plot-Area Coordinate Mapping Law
  7. DigitalLaneChart Live Advancing Viewport Non-Clobber Law
"""

import math
import sys


def ieee_analyze(samples, fs, i0=0, i1=None, low_pct=10.0, mid_pct=50.0, high_pct=90.0,
                 is_abs=False, use_ieee_top_base=True):
    if i1 is None:
        i1 = len(samples) - 1
    n = i1 - i0 + 1
    assert n >= 2 and fs > 0.0

    # Pass 1a: exact moments + min/max
    vmin = samples[i0]
    vmax = samples[i0]
    s1 = 0.0
    s2 = 0.0
    for i in range(i0, i1 + 1):
        v = samples[i]
        if v < vmin:
            vmin = v
        if v > vmax:
            vmax = v
        s1 += v
        s2 += v * v

    vpp = vmax - vmin
    mean = s1 / n
    rms = math.sqrt(s2 / n)
    ac_var = max(0.0, (s2 / n) - mean * mean)
    ac_rms = math.sqrt(ac_var)
    peak_abs = max(abs(vmin), abs(vmax))
    crest = (peak_abs / rms) if rms > 1e-15 else 0.0

    # Pass 1b: 256-bin IEEE 181 bimodal state histogram
    bins = 256
    vbase = vmin
    vtop = vmax
    is_bimodal = False
    overshoot_pos_pct = 0.0
    overshoot_neg_pct = 0.0

    if vpp > 1e-12:
        counts = [0] * bins
        inv_w = bins / vpp
        for i in range(i0, i1 + 1):
            b = int(math.floor((samples[i] - vmin) * inv_w))
            if b < 0:
                b = 0
            elif b >= bins:
                b = bins - 1
            counts[b] += 1

        half = bins // 2
        lo_idx = 0
        lo_cnt = -1
        for k in range(0, half):
            c3 = counts[k] + (counts[k - 1] if k > 0 else 0) + (counts[k + 1] if k + 1 < half else 0)
            if c3 > lo_cnt:
                lo_cnt = c3
                lo_idx = k

        hi_idx = half
        hi_cnt = -1
        for k in range(half, bins):
            c3 = counts[k] + (counts[k - 1] if k > half else 0) + (counts[k + 1] if k + 1 < bins else 0)
            if c3 > hi_cnt:
                hi_cnt = c3
                hi_idx = k

        valley_cnt = n
        for k in range(lo_idx, hi_idx + 1):
            if counts[k] < valley_cnt:
                valley_cnt = counts[k]

        bin_w = vpp / bins
        cand_base = vmin + (lo_idx + 0.5) * bin_w
        cand_top = vmin + (hi_idx + 0.5) * bin_w
        if (cand_top - cand_base) >= 0.20 * vpp and min(lo_cnt, hi_cnt) >= max(4, int(0.06 * n)) and valley_cnt <= 0.45 * min(lo_cnt, hi_cnt):
            is_bimodal = True
            # Weighted centroid within +/-2 bins around each mode for sub-bin accuracy
            w_lo = 0
            s_lo = 0.0
            for k in range(max(0, lo_idx - 2), min(half, lo_idx + 3)):
                w_lo += counts[k]
                s_lo += counts[k] * (vmin + (k + 0.5) * bin_w)
            w_hi = 0
            s_hi = 0.0
            for k in range(max(half, hi_idx - 2), min(bins, hi_idx + 3)):
                w_hi += counts[k]
                s_hi += counts[k] * (vmin + (k + 0.5) * bin_w)
            if w_lo > 0 and w_hi > 0 and (s_hi / w_hi) > (s_lo / w_lo):
                vbase = s_lo / w_lo
                vtop = s_hi / w_hi
                vamp = vtop - vbase
                if vamp > 1e-12:
                    overshoot_pos_pct = max(0.0, (vmax - vtop) / vamp * 100.0)
                    overshoot_neg_pct = max(0.0, (vbase - vmin) / vamp * 100.0)

    vamp = vtop - vbase
    ref_lo = vbase if (use_ieee_top_base and is_bimodal) else vmin
    ref_hi = vtop if (use_ieee_top_base and is_bimodal) else vmax
    if is_abs:
        low_v, mid_v, high_v = low_pct, mid_pct, high_pct
    else:
        span_ref = ref_hi - ref_lo
        low_v = ref_lo + (low_pct / 100.0) * span_ref
        mid_v = ref_lo + (mid_pct / 100.0) * span_ref
        high_v = ref_lo + (high_pct / 100.0) * span_ref

    # Sub-sample crossing extraction with Schmitt hysteresis arming
    span_half = min(mid_v - low_v, high_v - mid_v)
    band = max(0.0, min(0.05 * vpp, 0.25 * span_half))

    rising_stamps = []
    falling_stamps = []
    up_armed = samples[i0] < mid_v
    down_armed = samples[i0] > mid_v

    def interp_cross(idx, level):
        a = samples[idx - 1]
        b = samples[idx]
        if b == a:
            return float(idx)
        return (idx - 1) + (level - a) / (b - a)

    for i in range(i0 + 1, i1 + 1):
        s = samples[i]
        if not up_armed:
            if s < mid_v - band:
                up_armed = True
        elif s >= mid_v + band:
            # Scan back to exact mid_v crossing
            j = i
            while j > i0 + 1 and samples[j - 1] >= mid_v:
                j -= 1
            t_mid = interp_cross(j, mid_v)
            rising_stamps.append((j, t_mid))
            up_armed = False

        if not down_armed:
            if s > mid_v + band:
                down_armed = True
        elif s <= mid_v - band:
            j = i
            while j > i0 + 1 and samples[j - 1] < mid_v:
                j -= 1
            # Falling: x[j-1] >= mid_v > x[j]
            while j > i0 + 1 and samples[j - 1] < mid_v:
                j -= 1
            k = i
            while k > i0 + 1 and samples[k - 1] < mid_v:
                k -= 1
            # Walk back from i to find where samples[m-1] >= mid_v > samples[m]
            m = i
            while m > i0 + 1 and not (samples[m - 1] >= mid_v and samples[m] < mid_v):
                m -= 1
            t_mid = interp_cross(m, mid_v)
            falling_stamps.append((m, t_mid))
            down_armed = False

    cycles = []
    f_cur = 0
    prev_fall_idx = i0
    for k in range(len(rising_stamps) - 1):
        r_idx, r_t = rising_stamps[k]
        rn_idx, rn_t = rising_stamps[k + 1]
        if rn_t <= r_t:
            continue
        while f_cur < len(falling_stamps) and falling_stamps[f_cur][1] <= r_t:
            prev_fall_idx = falling_stamps[f_cur][0]
            f_cur += 1
        has_fall = f_cur < len(falling_stamps) and falling_stamps[f_cur][1] < rn_t
        f_idx, f_t = falling_stamps[f_cur] if has_fall else (-1, 0.0)

        period_s = (rn_t - r_t) / fs
        freq_hz = 1.0 / period_s
        pos_w = ((f_t - r_t) / fs) if has_fall else float("nan")
        neg_w = ((rn_t - f_t) / fs) if has_fall else float("nan")
        duty = (pos_w / period_s) if has_fall else float("nan")

        # Rise time on [prev_fall_idx .. f_idx or rn_idx]
        end_rise = f_idx if has_fall else rn_idx
        i_low = -1
        for m in range(r_idx, prev_fall_idx - 1, -1):
            if samples[m] <= low_v:
                i_low = m
                break
        i_high = -1
        for m in range(r_idx, end_rise + 1):
            if samples[m] >= high_v:
                i_high = m
                break
        rise_s = float("nan")
        slew_pos = float("nan")
        if i_low >= i0 and i_high >= i0 and i_high >= i_low:
            # Find rising crossings of low_v and high_v
            m_lo = max(i0 + 1, i_low + 1)
            while m_lo <= i_high and not (samples[m_lo - 1] < low_v <= samples[m_lo]):
                m_lo += 1
            m_hi = max(i0 + 1, r_idx)
            while m_hi > i0 + 1 and samples[m_hi - 1] >= high_v:
                m_hi -= 1
            while m_hi <= end_rise and not (samples[m_hi - 1] < high_v <= samples[m_hi]):
                m_hi += 1
            if m_lo <= end_rise and m_hi <= end_rise:
                dt_r = (interp_cross(m_hi, high_v) - interp_cross(m_lo, low_v)) / fs
                if dt_r >= 0.0:
                    rise_s = dt_r
                    if dt_r > 1e-15:
                        slew_pos = (high_v - low_v) / dt_r

        cycles.append({
            "period_s": period_s,
            "freq_hz": freq_hz,
            "pos_w": pos_w,
            "neg_w": neg_w,
            "duty": duty,
            "rise_s": rise_s,
            "slew_pos": slew_pos,
        })

    # JEDEC JESD65B Period Jitter (TIE) & Cycle-to-Cycle Jitter (J_cc)
    tie_rms = float("nan")
    tie_pp = float("nan")
    c2c_rms = float("nan")
    c2c_pp = float("nan")
    if len(cycles) >= 2:
        ps = [c["period_s"] for c in cycles]
        p_mean = sum(ps) / len(ps)
        tie_rms = math.sqrt(sum((p - p_mean) ** 2 for p in ps) / len(ps))
        tie_pp = max(ps) - min(ps)
        diffs = [abs(ps[k + 1] - ps[k]) for k in range(len(ps) - 1)]
        c2c_rms = math.sqrt(sum(d * d for d in diffs) / len(diffs))
        c2c_pp = max(diffs)

    return {
        "vmin": vmin, "vmax": vmax, "vpp": vpp,
        "mean": mean, "rms": rms, "ac_rms": ac_rms, "crest": crest,
        "is_bimodal": is_bimodal, "vbase": vbase, "vtop": vtop, "vamp": vamp,
        "overshoot_pos_pct": overshoot_pos_pct, "overshoot_neg_pct": overshoot_neg_pct,
        "cycles": cycles,
        "tie_rms": tie_rms, "tie_pp": tie_pp,
        "c2c_rms": c2c_rms, "c2c_pp": c2c_pp,
    }


def compute_preview_samples(sample_rate_hz, loop_hz):
    """Lightweight Signal Lab preview window law (10-20 ms standard, adaptive to loop_hz)."""
    if loop_hz > 0.0:
        # Target ~12 cycles, bounded to [2 us .. 20 ms] (or up to 40 ms for very low <300 Hz tones)
        max_win = 0.040 if loop_hz < 300.0 else 0.020
        win_sec = max(2e-6, min(max_win, max(4.0 / loop_hz, min(0.020, 12.0 / loop_hz))))
    else:
        win_sec = 0.015  # 15 ms standard default when non-periodic
    pts = int(round(win_sec * sample_rate_hz))
    return max(256, min(8192, pts))


def make_alternating_trapezoid(fs, count):
    """Exact mirror of MeasurementDemo.Generate(fs, count) (48/64 alternating periods)."""
    out = []
    cycle = 0
    while len(out) < count:
        period = 48 if (cycle % 2 == 0) else 64
        high_hold = (period // 2) - 10
        low_hold = period - 10 - high_hold - 10
        # 10-sample ramp up 0.0 .. 0.9
        for k in range(10):
            out.append(0.1 * k)
        for _ in range(high_hold):
            out.append(1.0)
        for k in range(10):
            out.append(1.0 - 0.1 * k)
        for _ in range(low_hold):
            out.append(0.0)
        cycle += 1
    return out[:count]


def main():
    passed = 0
    total = 7

    # Law 1: IEEE 181 Bimodal Top/Base + Overshoot/Undershoot on ringing 3.3V clock
    ring_wave = []
    for _ in range(12):
        ring_wave.extend([3.63, 3.45] + [3.30] * 38 + [-0.165, -0.06] + [0.00] * 38)
    r1 = ieee_analyze(ring_wave, 1e6)
    assert r1["is_bimodal"], "Expected bimodal detection on ringing clock"
    assert abs(r1["vbase"] - 0.0) < 0.03, f"vbase={r1['vbase']}"
    assert abs(r1["vtop"] - 3.30) < 0.03, f"vtop={r1['vtop']}"
    assert abs(r1["overshoot_pos_pct"] - 10.0) < 0.8, f"os+={r1['overshoot_pos_pct']}"
    assert abs(r1["overshoot_neg_pct"] - 5.0) < 0.8, f"os-={r1['overshoot_neg_pct']}"
    passed += 1

    # Law 2: Sub-sample period & frequency on non-integer 1100 Hz @ 48 kS/s (43.63636 samples/period)
    fs = 48000.0
    f0 = 1100.0
    sine_1100 = [math.sin(2.0 * math.pi * f0 * i / fs) for i in range(2048)]
    r2 = ieee_analyze(sine_1100, fs, use_ieee_top_base=False)
    mean_f = sum(c["freq_hz"] for c in r2["cycles"]) / len(r2["cycles"])
    assert abs(mean_f - 1100.0) < 0.15, f"Sub-sample freq error too large: {mean_f}"
    for c in r2["cycles"]:
        assert abs((c["pos_w"] + c["neg_w"]) - c["period_s"]) < 1e-15
    assert r2["tie_rms"] < 5e-7, f"Sub-sample jitter should suppress 1-sample quantization: {r2['tie_rms']}"
    passed += 1

    # Law 3: IEEE 1057 AC RMS & Crest Factor on DC-biased sine (exact 20 cycles)
    dc_sine = [2.0 + 1.0 * math.sin(2.0 * math.pi * i / 100.0) for i in range(2000)]
    r3 = ieee_analyze(dc_sine, 100000.0, use_ieee_top_base=False)
    assert abs(r3["mean"] - 2.0) < 1e-12
    assert abs(r3["rms"] - math.sqrt(4.5)) < 1e-12
    assert abs(r3["ac_rms"] - math.sqrt(0.5)) < 1e-12
    assert abs(r3["crest"] - (3.0 / math.sqrt(4.5))) < 1e-6
    passed += 1

    # Law 4: JEDEC JESD65B Period & Cycle-to-Cycle Jitter on 48/64 alternating demo (exact 20 cycles = 10 pairs)
    trap = make_alternating_trapezoid(48000.0, 1130)
    r4 = ieee_analyze(trap, 48000.0)
    assert len(r4["cycles"]) == 20, f"Expected 20 cycles, got {len(r4['cycles'])}"
    expected_c2c = 16.0 / 48000.0
    expected_tie = 8.0 / 48000.0
    assert abs(r4["c2c_rms"] - expected_c2c) < 1e-9, f"c2c_rms={r4['c2c_rms']} vs {expected_c2c}"
    assert abs(r4["c2c_pp"] - expected_c2c) < 1e-9
    assert abs(r4["tie_rms"] - expected_tie) < 1e-9, f"tie_rms={r4['tie_rms']} vs {expected_tie}"
    passed += 1

    # Law 5: Signal Lab lightweight preview sample count (10-20 ms standard, << 65536)
    n_1khz_48k = compute_preview_samples(48000.0, 1000.0)
    n_500hz_48k = compute_preview_samples(48000.0, 500.0)
    n_100khz_10m = compute_preview_samples(10000000.0, 100000.0)
    n_noise_48k = compute_preview_samples(48000.0, 0.0)
    assert n_1khz_48k == 576, f"Expected 576 samples (12 ms @ 48 kS/s), got {n_1khz_48k}"
    assert n_500hz_48k == 960, f"Expected 960 samples (20 ms @ 48 kS/s), got {n_500hz_48k}"
    assert n_100khz_10m == 1200, f"Expected 1200 samples (120 us @ 10 MS/s), got {n_100khz_10m}"
    assert n_noise_48k == 720, f"Expected 720 samples (15 ms @ 48 kS/s), got {n_noise_48k}"
    passed += 1

    # Law 6: Sub-pixel Plot-Area Rail & MSO Badge coordinate mapping (excluding XAxis height)
    ctrl_h = 600.0
    top_inset = 4.0
    bottom_inset = 32.0
    plot_h = ctrl_h - top_inset - bottom_inset  # 564 px
    y_min, y_max = -4.4, 4.4

    def y_to_px(y_val):
        return top_inset + (1.0 - (y_val - y_min) / (y_max - y_min)) * plot_h

    # At y_max -> 4.0 px; at 0.0 -> 286.0 px; at y_min -> 568.0 px (never 600 px!)
    assert abs(y_to_px(y_max) - 4.0) < 1e-12
    assert abs(y_to_px(0.0) - 286.0) < 1e-12
    assert abs(y_to_px(y_min) - 568.0) < 1e-12
    passed += 1

    # Law 7: DigitalLaneChart Live viewport overlap guard
    def should_flush_retained_viewport(auto_never, ax_min, ax_max, t0, t_end):
        return auto_never and (ax_max > ax_min) and (ax_max > t0 + 1e-12) and (ax_min < t_end - 1e-12)

    # Stale initial session [0..0.01] while Live tail is at [0.05..0.08] -> MUST NOT clobber!
    assert not should_flush_retained_viewport(True, 0.0, 0.01, 0.05, 0.08)
    # StopLive full capture [0..5.0] while zoomed into [4.97..5.00] -> MUST flush!
    assert should_flush_retained_viewport(True, 4.97, 5.00, 0.0, 5.00)
    passed += 1

    print(f"mirror_r181_bench_fixes_and_ieee: {passed}/{total} laws passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
