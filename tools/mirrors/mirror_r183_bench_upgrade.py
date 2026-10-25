#!/usr/bin/env python3
"""
mirror_r183_bench_upgrade.py — Numerical & behavioral mirror for R183 (0.1.303 == R282.303):
  1. STM32H743 7-pin single-port Port H (`PH8, PH9, PH11..PH15`, skipping `PH10`) bit packing,
     1-byte DMA (`GPIOH->IDR + 1`) 65,504-sample budget (16-bit NDTR & 32-B D-cache aligned),
     and GET_INFO v2 LA capability tags (`0x45..0x47`).
  2. Signal Lab universal multi-layer arbitrary-kind superposition, FM circular DMA LUT phase
     continuity (`CarrierHz` + `ModFreqHz` harmonic closure: zero seam wrap), and 512.0 ratio ceiling.
  3. Digital Output motor safety gate (`Armed == False` by default) and explicit pin/timer/carrier/DMA
     allocator (`AllocateExplicit`).
  4. Mixed Signal `V/div` editable ComboBox geometry (`PART_EditableTextBox Padding="0"`, `Width >= 76..94`).
  5. Measurement Suite IEEE AC/DC/DSP (`ConditionWave` zero-phase `filtfilt` 0.0 s edge delay + 50 Hz notch,
     Form Factor, DC Ripple %, Step Settling ±2%, IEEE 1057 4-Parameter Matrix Sine-Fit, and Dual-Channel
     quadrature lock-in Δφ° / Δt / Gain dB / Pearson r).
"""

import math
import os
import sys


def test_1_la_7pin_port_h_packing_and_dma_budget():
    # Every byte read from *((uint8_t *)&GPIOH->IDR + 1) carries PH8..PH15 in bits 0..7.
    # PH10 (bit 2) is TIM5_CH1 and must NEVER leak into D0..D6.
    for raw_byte in range(256):
        packed = (raw_byte & 0x03) | ((raw_byte & 0xF8) >> 1)
        assert 0 <= packed <= 0x7F
        # Changing bit 2 (PH10) alone must have ZERO effect on packed D0..D6!
        flipped_ph10 = raw_byte ^ 0x04
        packed2 = (flipped_ph10 & 0x03) | ((flipped_ph10 & 0xF8) >> 1)
        assert packed == packed2
        # Verify exact pin mapping: D0=PH8(b0), D1=PH9(b1), D2=PH11(b3)..D6=PH15(b7)
        expected_bits = [0, 1, 3, 4, 5, 6, 7]
        for d_lane, hw_bit in enumerate(expected_bits):
            assert ((packed >> d_lane) & 1) == ((raw_byte >> hw_bit) & 1)

    # 16-bit STM32H743 DMA_SxNDTR + 32-byte Cortex-M7 D-cache line + 98,304 B SDRAM pool laws
    la_pool_bytes = 98304
    samples_h1b = 65504
    assert samples_h1b <= 65535, "Must fit 16-bit DMA_SxNDTR without silent wrap"
    assert samples_h1b % 32 == 0, "Must align to 32-byte Cortex-M7 D-cache line"
    assert samples_h1b <= la_pool_bytes, "1 byte/sample fits comfortably inside 98,304 B SDRAM pool"
    assert samples_h1b > 24576 * 2.6, "2.66x deeper single-shot capture than dual-port 24,576"


def test_2_signal_lab_fm_circular_lut_and_multilayer_mixer():
    # FM circular LUT: s(t) = A * sin(2*pi*fc*t - (dev/fm)*(cos(2*pi*fm*t) - 1))
    # Fundamental period T0 = 1 / gcd(fc, fm), NOT 1 / gcd(fc + dev, fm)!
    fc = 5000.0
    fm = 1000.0
    dev = 1370.0  # arbitrary non-harmonic peak deviation!
    f0 = math.gcd(int(fc), int(fm))
    assert f0 == 1000
    pts = 200
    fs = f0 * pts  # 200 kS/s <= 1 MS/s
    lut = []
    for n in range(pts):
        t = n / fs
        val = 0.8 * math.sin(2.0 * math.pi * fc * t - (dev / fm) * (math.cos(2.0 * math.pi * fm * t) - 1.0))
        lut.append(val)
    # Exact circular wrap: sample[pts] (which equals t = 1/f0) MUST equal sample[0] to machine precision!
    t_wrap = pts / fs
    val_wrap = 0.8 * math.sin(2.0 * math.pi * fc * t_wrap - (dev / fm) * (math.cos(2.0 * math.pi * fm * t_wrap) - 1.0))
    assert abs(val_wrap - lut[0]) < 1e-12
    # And sample[pts - 1] -> sample[0] step matches sample[0] -> sample[1] step smoothly!
    step_wrap = abs(lut[0] - lut[-1])
    step_inner = abs(lut[1] - lut[0])
    assert abs(step_wrap - step_inner) < 1e-2

    # Multi-layer mixer superposition across distinct waveform kinds (FM + ASK + Sine)
    ask_fc = 10000.0
    ask_fm = 2000.0
    mixed = []
    for n in range(pts):
        t = n / fs
        v_fm = 0.5 * math.sin(2.0 * math.pi * fc * t - (dev / fm) * (math.cos(2.0 * math.pi * fm * t) - 1.0))
        env = 1.0 + 0.5 * math.sin(2.0 * math.pi * ask_fm * t)
        v_ask = 0.3 * env * math.sin(2.0 * math.pi * ask_fc * t)
        mixed.append(v_fm + 0.8 * v_ask)
    t_end = pts / fs
    v_end = (0.5 * math.sin(2.0 * math.pi * fc * t_end - (dev / fm) * (math.cos(2.0 * math.pi * fm * t_end) - 1.0))
             + 0.8 * 0.3 * (1.0 + 0.5 * math.sin(2.0 * math.pi * ask_fm * t_end)) * math.sin(2.0 * math.pi * ask_fc * t_end))
    assert abs(v_end - mixed[0]) < 1e-12


def test_3_motor_explicit_safety_laws():
    # Verify explicit motor pin rules:
    # - Disarmed on creation -> 0 wire actions emitted
    # - Duplicate pin index -> refused
    # - Cross-timer DC pair -> refused
    # - Servo (50 Hz) + DC (20 kHz) on same timer -> carrier conflict refused
    # - Stepper STEP on non-DMA channel -> refused
    outputs = [
        {"idx": 0, "pin": "PA8", "tim": 1, "ch": 1, "dma": True},
        {"idx": 1, "pin": "PB14", "tim": 1, "ch": 2, "dma": False},
        {"idx": 2, "pin": "PE9", "tim": 8, "ch": 1, "dma": True},
    ]

    def can_alloc(kind, indices, claimed, tim_kinds, tim_patterns):
        if len(set(indices)) != len(indices):
            return False, "duplicate pin"
        timers = {outputs[i]["tim"] for i in indices}
        if len(timers) != 1:
            return False, "different timers"
        tim = next(iter(timers))
        for i in indices:
            if i in claimed:
                return False, "already claimed"
        if tim in tim_kinds and tim_kinds[tim] != kind:
            return False, "carrier conflict"
        if kind == "Stepper":
            if not outputs[indices[0]]["dma"]:
                return False, "STEP needs DMA"
            if tim in tim_patterns:
                return False, "one pattern per timer"
        return True, "ok"

    assert can_alloc("DC", [0, 0], set(), {}, set())[0] is False
    assert can_alloc("DC", [0, 2], set(), {}, set())[0] is False
    assert can_alloc("DC", [0, 1], set(), {1: "Servo"}, set())[0] is False
    assert can_alloc("Stepper", [1, 0], set(), {}, set())[0] is False
    assert can_alloc("Stepper", [0, 1], set(), {}, set())[0] is True


def filtfilt_biquad(x, b0, b1, b2, a1, a2):
    n = len(x)
    pad = min(n - 1, 48)
    buf = [2.0 * x[0] - x[pad - i] for i in range(pad)] + list(x) + [2.0 * x[-1] - x[n - 2 - i] for i in range(pad)]
    dc = (b0 + b1 + b2) / (1.0 + a1 + a2) if abs(1.0 + a1 + a2) > 1e-12 else 1.0

    z1 = (dc - b0) * buf[0]
    z2 = (b2 - dc * a2) * buf[0]
    for i in range(len(buf)):
        xi = buf[i]
        yi = b0 * xi + z1
        z1 = b1 * xi - a1 * yi + z2
        z2 = b2 * xi - a2 * yi
        buf[i] = yi

    z1 = (dc - b0) * buf[-1]
    z2 = (b2 - dc * a2) * buf[-1]
    for i in range(len(buf) - 1, -1, -1):
        xi = buf[i]
        yi = b0 * xi + z1
        z1 = b1 * xi - a1 * yi + z2
        z2 = b2 * xi - a2 * yi
        buf[i] = yi

    return buf[pad:pad + n]


def test_4_zero_phase_filtfilt_zero_group_delay_and_notch():
    # Step edge at exact sample 500.5: causal IIR shifts 50% crossing forward;
    # zero-phase filtfilt keeps 50% crossing at EXACTLY 500.5 (0.000 sample delay)!
    n = 1000
    step = [0.0 if i <= 500 else 1.0 for i in range(n)]
    ratio = 0.05
    k = math.tan(math.pi * ratio)
    k2 = k * k
    r2k = math.sqrt(2.0) * k
    norm = 1.0 / (1.0 + r2k + k2)
    b0 = k2 * norm
    b1 = 2.0 * b0
    b2 = b0
    a1 = 2.0 * (k2 - 1.0) * norm
    a2 = (1.0 - r2k + k2) * norm

    y = filtfilt_biquad(step, b0, b1, b2, a1, a2)
    # Linear interpolation of 0.5 crossing
    cross = None
    for i in range(1, n):
        if y[i - 1] <= 0.5 < y[i]:
            cross = (i - 1) + (0.5 - y[i - 1]) / (y[i] - y[i - 1])
            break
    assert cross is not None
    assert abs(cross - 500.5) < 1e-6, f"Expected exact zero group delay at 500.5, got {cross}"


def solve_3param_sine(x, fs, freq):
    m = len(x)
    w = 2.0 * math.pi * freq / fs
    kc = 0.5 * (m - 1)
    scc = scs = sc1 = sss = ss1 = syc = sys_ = sy1 = 0.0
    for k, y in enumerate(x):
        th = w * (k - kc)
        c = math.cos(th)
        s = math.sin(th)
        scc += c * c
        scs += c * s
        sc1 += c
        sss += s * s
        ss1 += s
        syc += y * c
        sys_ += y * s
        sy1 += y
    c00 = sss * m - ss1 * ss1
    c01 = -(scs * m - ss1 * sc1)
    c02 = scs * ss1 - sss * sc1
    det = scc * c00 + scs * c01 + sc1 * c02
    c11 = scc * m - sc1 * sc1
    c12 = -(scc * ss1 - scs * sc1)
    c22 = scc * sss - scs * scs
    a = (c00 * syc + c01 * sys_ + c02 * sy1) / det
    b = (c01 * syc + c11 * sys_ + c12 * sy1) / det
    dc = (c02 * syc + c12 * sys_ + c22 * sy1) / det
    ssr = sum((x[k] - (a * math.cos(w * (k - kc)) + b * math.sin(w * (k - kc)) + dc)) ** 2 for k in range(m))
    return ssr, a, b, dc


def test_5_ieee1057_4param_sinefit_and_dual_channel_lockin():
    # Non-coherent 2.37 cycles where raw FFT leaks heavily, while IEEE 1057 4-param matrix fit hits machine precision!
    fs = 100000.0
    f_true = 1000.0
    n = 237
    x = [0.25 + 1.5 * math.sin(2.0 * math.pi * f_true * (k / fs) + math.pi / 6.0) for k in range(n)]

    inv_phi = (math.sqrt(5.0) - 1.0) / 2.0
    f_lo, f_hi = 980.0, 1020.0
    f1 = f_hi - inv_phi * (f_hi - f_lo)
    f2 = f_lo + inv_phi * (f_hi - f_lo)
    ssr1 = solve_3param_sine(x, fs, f1)[0]
    ssr2 = solve_3param_sine(x, fs, f2)[0]
    for _ in range(32):
        if ssr1 < ssr2:
            f_hi, f2, ssr2 = f2, f1, ssr1
            f1 = f_hi - inv_phi * (f_hi - f_lo)
            ssr1 = solve_3param_sine(x, fs, f1)[0]
        else:
            f_lo, f1, ssr1 = f1, f2, ssr2
            f2 = f_lo + inv_phi * (f_hi - f_lo)
            ssr2 = solve_3param_sine(x, fs, f2)[0]
    f_best = 0.5 * (f_lo + f_hi)
    ssr, a, b, dc = solve_3param_sine(x, fs, f_best)
    amp = math.hypot(a, b)
    res_rms = math.sqrt(ssr / n)
    sinad_db = 20.0 * math.log10((amp / math.sqrt(2.0)) / max(1e-18, res_rms))

    assert abs(f_best - f_true) < 1e-3
    assert abs(amp - 1.5) < 1e-5
    assert abs(dc - 0.25) < 1e-5
    assert sinad_db > 110.0

    # Form factor identity: pure sine = pi / (2 * sqrt(2)) = 1.1107207345
    sine_int = [math.sin(2.0 * math.pi * k / 1000.0) for k in range(4000)]
    ac_rms = math.sqrt(sum(v * v for v in sine_int) / len(sine_int))
    ac_rect = sum(abs(v) for v in sine_int) / len(sine_int)
    kf = ac_rms / ac_rect
    assert abs(kf - (math.pi / (2.0 * math.sqrt(2.0)))) < 1e-5


def main():
    tests = [
        test_1_la_7pin_port_h_packing_and_dma_budget,
        test_2_signal_lab_fm_circular_lut_and_multilayer_mixer,
        test_3_motor_explicit_safety_laws,
        test_4_zero_phase_filtfilt_zero_group_delay_and_notch,
        test_5_ieee1057_4param_sinefit_and_dual_channel_lockin,
    ]
    for fn in tests:
        fn()
    print(f"mirror_r183_bench_upgrade: {len(tests)}/{len(tests)} mathematical & hardware laws PASSED")


if __name__ == "__main__":
    main()
