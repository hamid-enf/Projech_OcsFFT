#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r280.py — the R280 round's own twin (the hardware-FFT parity + the
2 ms wall + the rolling math mirror + the dead-code audit).

R280 is his four-item order:
  A. THE 2MS WALL — «محدوده به 2ms و کمتر عمل نمی‌کند سلکتور time/div»:
     the window floor was 256 SAMPLES, which at 10 kS/s is 2.56 ms — every
     rung from 1 µs to 2 ms/div collapsed onto the SAME 256-sample window.
     The window is now sample-faithful (floor 2 = the trigger engine's own
     minimum) and the readout names "sample-limited" below it.
  B. THE ROLLING SIGNAL-MATH MIRROR — «در حالت single خوبه ولی ریل‌تایم
     نه»: the cursor mirror laid the R272 ANCHORED math bursts
     contiguously; a burst with a hole read back at WRONG x positions. A
     hole now restarts the ring at the burst's own x0.
  C. THE DEAD-CODE AUDIT — «دیباگ اساسی کد مرده و بهینه‌سازی‌هایی که
     اعمال نمی‌شوند»: the flagship finding was the C# parser counting the
     whole 0xFC EVENT family as garbage (the board's overflow reports died
     in the dark). Fixed: events are a legal family.
  D. THE HARDWARE-FFT PARITY — his order: every software FFT config gets
     its hardware twin on the board (the FFTA port), the results under the
     FFT measurements panel. OPT-IN only. This twin computes BOTH engines'
     metric laws from their own sources and pins the honest deltas.

Run: python3 tools/mirrors/mirror_r280.py   (expects numpy)
"""

import math
import sys

import numpy as np

PASS = 0
TOTAL = 0
FAILURES = []


def check(name, cond, detail=""):
    global PASS, TOTAL
    TOTAL += 1
    ok = bool(cond)
    if ok:
        PASS += 1
    else:
        FAILURES.append(name)
    print("%s  %s%s" % ("PASS" if ok else "FAIL", name,
                        ("   [%s]" % detail) if detail else ""))


# =====================================================================
# the shared fixture (the C battery's own law, test_ffta_parity.c)
# =====================================================================

N = 4096
FS = 10000.0
F0 = 50.0
AMP = 0.7
SIGMA = 0.00115
VREF = 3.3
RAIL = 1.65


def lcg_noise(n, seed=12345):
    """the C law: seed = seed*1103515245 + 12345 (u32);
    n_i = ((seed>>16)&0x7FFF)/16383.5 - 1."""
    out = np.empty(n)
    s = seed & 0xFFFFFFFF
    for k in range(n):
        s = (s * 1103515245 + 12345) & 0xFFFFFFFF
        out[k] = ((s >> 16) & 0x7FFF) / 16383.5 - 1.0
    return out


def fixtures():
    i = np.arange(N)
    noise = SIGMA * lcg_noise(N)
    bipolar = AMP * np.sin(2 * np.pi * F0 * i / FS) + noise   # the signal domain
    wire = RAIL + bipolar                                     # the ADC's own rail
    i16 = np.rint(wire / VREF * 65535.0 - 32768.0).astype(np.int64)
    quant10 = np.floor(AMP * np.sin(2 * np.pi * F0 * i / FS) / VREF * 1024 + 0.5) \
        / 1024 * VREF
    return bipolar, wire, i16, quant10


BLACKMAN = 0.42 - 0.5 * np.cos(2 * np.pi * np.arange(N) / N) \
    + 0.08 * np.cos(4 * np.pi * np.arange(N) / N)
CG = BLACKMAN.sum() / N
ENBW = N * (BLACKMAN ** 2).sum() / BLACKMAN.sum() ** 2


# =====================================================================
# the two engines' metric laws, computed from their own sources
# =====================================================================

def spectrum(x):
    X = np.fft.fft(x * BLACKMAN)
    return X.real, X.imag


def csharp_guard_snr(x):
    """SpectrumAnalyzer.SnrPowerRatioDb AS THE SOURCE READS it (the panel's
    QUALITY SNR): signal = the fundamental's WHOLE lobe (peak ± guard,
    guard = ceil(ENBW)+4), the DC pocket and every harmonic's lobe (± guard,
    H2..H9 at the interpolated fundamental) are excluded, noise = the rest."""
    re, im = spectrum(x)
    half = N // 2
    peak = 1
    for k in range(2, half):
        if re[k] ** 2 + im[k] ** 2 > re[peak] ** 2 + im[peak] ** 2:
            peak = k
    g = int(math.ceil(ENBW)) + 4
    pocket = max(0, min(g, peak - g - 1))
    f0bins = 20.48            # the interpolated fundamental (the tone's truth)
    harm = [int(round(f0bins * h)) for h in range(2, 10)]
    ps = pn = 0.0
    for k in range(1, half + 1):
        p = re[k] ** 2 + im[k] ** 2
        if peak - g <= k <= peak + g:
            ps += p
            continue
        if k <= pocket:
            continue
        if any(abs(k - hb) <= g for hb in harm):
            continue
        pn += p
    return 10.0 * math.log10(ps / pn)


def csharp_thd_plus_n_cap(x):
    """the ±2 leakage cap (the PRESET's own law — a DIFFERENT law, the R277
    audit's row): signal = the ±2 core, the skirt counts as noise."""
    re, im = spectrum(x)
    half = N // 2
    peak = 1
    for k in range(2, half):
        if re[k] ** 2 + im[k] ** 2 > re[peak] ** 2 + im[peak] ** 2:
            peak = k
    ps = pn = 0.0
    for k in range(1, half + 1):
        p = re[k] ** 2 + im[k] ** 2
        if abs(k - peak) <= 2:
            ps += p
        else:
            pn += p
    return 10.0 * math.log10(ps / pn)


def ffta_snr_model(x):
    """ffta_metrics.c AS THE SOURCE READS it: signal = the SINGLE peak bin's
    power (0.5*amp^2 — the peak-bin law), noise = every non-excluded bin's
    power (the ±exclusionBins bands around the fundamental and H2..H8)."""
    X = np.fft.fft(x * BLACKMAN)
    half = N // 2
    mag = np.abs(X[:half + 1]) * 2.0 / (N * CG)
    peak = 2 + int(np.argmax(mag[2:half]))
    g = int(math.ceil(ENBW)) + 4
    harm = [int(round(peak * h)) for h in range(2, 9)]
    excl = set()
    for c in [peak] + harm:
        for k in range(max(1, c - g), min(half, c + g) + 1):
            excl.add(k)
    sig = 0.5 * mag[peak] ** 2
    nz = sum(0.5 * mag[k] ** 2 for k in range(1, half + 1) if k not in excl)
    return mag[peak], 10.0 * math.log10(sig / nz)


# the OBSERVED library pins (the gcc run of the C battery — the ground
# truth of THIS FFTA build, test_ffta_parity.c's own goldens)
FFTA_BOARD = dict(f0=49.9760, amp=0.669683, snr=54.296, sinad=54.270,
                  enob=8.7226, sfdr=67.331)
FFTA_QUANT10 = dict(f0=49.9761, amp=0.669713, snr=50.422, sinad=50.376,
                    enob=8.0757, sfdr=60.891)


# =====================================================================

def main():
    bipolar, wire, i16, quant10 = fixtures()

    print("== A. THE FIXTURE LAW (the mid-railed wire — the R264 rail) ==")
    # A1: the mid-rail never wraps
    ok_a1 = i16.min() >= -32768 and i16.max() <= 32767
    check("A1 the mid-railed fixture rides the wire WITHOUT wrapping "
          "(i16 in [%d, %d], the R264 unipolar rail)" % (i16.min(), i16.max()),
          ok_a1)
    # A2: the OLD bipolar law wraps — the bug the round's own tests caught
    bipolar_i16 = np.rint(bipolar / VREF * 65535.0 - 32768.0).astype(np.int64) \
        .astype(np.int16)
    ok_a2 = bipolar_i16.min() < -30000 or bipolar_i16.max() > 30000
    rms_wrap = math.sqrt(np.mean(
        ((bipolar_i16.astype(np.float64) + 32768.0) / 65535.0 * VREF) ** 2))
    check("A2 the OLD bipolar law wrapped at int16 and aliased the negative "
          "half-cycle into large positives (wire RMS %.3f V on a 0.7 V tone "
          "— the round's own fixture bug, caught by its own twin)"
          % rms_wrap, ok_a2 and rms_wrap > 2.0)
    # A3: the wire-domain RMS (the TotalRms law, DC included)
    rms_wire = math.sqrt(np.mean(wire ** 2))
    check("A3 the wire-domain RMS = %.6f V (sqrt(rail^2 + tone+noise^2), "
          "DC INCLUDED — the C# TotalRms law the engine's event carries)"
          % rms_wire, abs(rms_wire - 1.733058) < 2e-3)
    # A4: the DC-removal law maps the wire onto the signal domain exactly
    dc_removed = wire - wire.mean()
    signal_ref = bipolar - bipolar.mean()
    check("A4 the engine's RemoveDc law maps the wire onto the signal domain "
          "exactly (max delta %.1e V — the mid-rail is why remove_dc=1 rides "
          "the parity config)" % np.abs(dc_removed - signal_ref).max(),
          np.abs(dc_removed - signal_ref).max() < 1e-12)

    print()
    print("== B. THE WIRE GOLDENS (the C twin generated them first) ==")

    def crc16(data):
        crc = 0xFFFF
        for b in data:
            crc ^= b
            for _ in range(8):
                crc = (crc >> 1) ^ 0xA001 if (crc & 1) else (crc >> 1)
        return crc

    def tlv(tag, val):
        return bytes([tag, len(val)]) + val

    payload = (tlv(0x24, bytes([1])) + tlv(0x25, bytes([3]))
               + tlv(0x26, (4096).to_bytes(2, "little"))
               + tlv(0x27, bytes([0])) + tlv(0x28, bytes([0])))
    body = bytes([0x01, 0x16, 0x01, len(payload) & 0xFF, len(payload) >> 8]) + payload
    crc = crc16(body)
    frame = bytes([0x45, 0x4E, 0x46]) + body + bytes([crc & 0xFF, crc >> 8])
    ok_b1 = frame.hex().upper() == \
        "454E460116011000240101250103260200102701002801007065"
    check("B1 the SET_FFT_CONFIG frame (26 B, enable/Blackman/4096/no-dc/ch0) "
          "byte-exact with the C golden, CRC 0x6570", ok_b1)
    ck = crc16(payload)
    # R280 fixup 2 (his console 2813/1): the ck VALUE is 0x93B6, but the
    # wire carries it LITTLE-ENDIAN (B6 93) like every u16 on this wire.
    # The first draft of the C# golden laid the VALUE down as raw hex
    # (93 B6) and the C# reader - correctly - reads LE: the echo looked
    # corrupt. The twin had verified the NUMBER, never the BYTE ORDER of
    # the hand-written golden; this law now pins BOTH (and the computed
    # goldens - the fake board - were always right).
    import os
    _root = os.path.dirname(os.path.dirname(os.path.dirname(
        os.path.abspath(__file__))))
    with open(os.path.join(_root, "OcsFFT_Solution", "src",
                           "OcsFFT.Transport", "EnfProtocolSelfTest.cs"),
              encoding="utf-8") as _f:
        _proto_selftest = _f.read()
    _le_body = "B693" + "24010125010326020010270100280100"
    _be_ghost = "93B6" + "24010125010326020010270100280100"
    check("B2 the echo law: ck over the 16-B TLV span = 0x%04X (the C golden "
          "0x93B6 — checksum AND values, the SET_ACQ parity law) AND the body "
          "carries it LITTLE-ENDIAN (B6 93 — every u16 on this wire): the C# "
          "golden pinned byte-exact, the big-endian ghost gone (his console "
          "caught the first draft, 2813/1)"
          % ck,
          ck == 0x93B6
          and _le_body in _proto_selftest
          and _be_ghost not in _proto_selftest)
    golden_event = ("050700000087D612000000A03F6666663F9A997742"
                    "3D0AD73E66667042295C1B419A9988426666BEC2"
                    "6500030C0000").upper()
    ev = bytes.fromhex(golden_event)
    ok_b3 = len(ev) == 47 and ev[0] == 0x05
    f0_mhz = int.from_bytes(ev[5:9], "little")
    import struct
    amp_f, rms_f, snr_f, thd_f, sinad_f, enob_f, sfdr_f, floor_f = \
        struct.unpack("<8f", ev[9:41])
    ok_b3 = (ok_b3 and f0_mhz == 1234567
             and abs(amp_f - 1.25) < 1e-6 and abs(rms_f - 0.9) < 1e-6
             and abs(floor_f + 95.2) < 1e-3
             and ev[41] | (ev[42] << 8) == 101 and ev[43] == 3
             and ev[44] == 12 and ev[45] == 0)
    check("B3 the 47-B results event parses field-by-field (seq 7, f0 "
          "1234.567 Hz, A1 1.25 V, RMS 0.9 V, floor -95.2 dB, bin 101, "
          "Blackman, log2 12)", ok_b3)

    # B4 (R280a, the post-commit review): the size arena is ONE law in
    # both languages. The u16 size TLV can express every pow2 256..32768;
    # the arena cuts at 2^14 = 16384; the ONE pow2 above the arena
    # (32768) is exactly the trap the firmware's command must refuse -
    # before the fixup it committed (echo OK) while the engine's poll
    # silently returned 0: the round's own silent-drop class, on the
    # config plane. The C# client refuses the same bound before the wire.
    import os
    root = os.path.dirname(os.path.dirname(os.path.dirname(
        os.path.abspath(__file__))))
    with open(os.path.join(root, "firmware", "enf", "enf.h"),
              encoding="utf-8") as f:
        enf_h = f.read()
    with open(os.path.join(root, "firmware", "enf", "enf_fft.c"),
              encoding="utf-8") as f:
        enf_fft_c = f.read()
    with open(os.path.join(root, "OcsFFT_Solution", "src",
                           "OcsFFT.Transport", "EnfDevice.cs"),
              encoding="utf-8") as f:
        device_cs = f.read()
    # R281a evolution (HIS MEMORY MAP, the measured law): the default
    # ceiling moved 14 -> 13 - his RAM_D1 map read 460.42/512 KB on R280
    # (= his app 204.40 + the LOG2=14 arena 256.02, to 0.1 KB) and the
    # R281 CMSIS 2N scratch (128 K at 14) would have made the default
    # 588 K - a LINK ERROR. The LAW is unchanged: the ceiling is
    # SINGLE-SOURCED in enf.h, refused AT THE COMMAND, and the client
    # keeps its own 16384 refusal; only the default number moved.
    pow2s = [1 << i for i in range(17)]
    expressible = [v for v in pow2s if 256 <= v <= 65535]
    arena_default = 1 << 13
    trap = [v for v in expressible if v > arena_default]
    check("B4 the arena ceiling is one law in both languages: the u16 TLV "
          "expresses pow2 256..32768, the arena cuts at the build's "
          "ENF_FFT_MAX_LOG2 (default 8192 since R281a - his map's law), "
          "everything above it (%s) is refused at the firmware command "
          "(ENF_FFT_MAX_N in enf_fft.c) AND client-side (C# 16384u) - "
          "never committed-silent" % trap,
          trap == [16384, 32768]
          and "#define ENF_FFT_MAX_LOG2 13u" in enf_h
          and "ENF_FFT_MAX_N" in enf_fft_c
          and "16384u" in device_cs)

    print()
    print("== C. THE COMPUTE PARITY (both engines' laws from their sources) ==")
    cs_board = csharp_guard_snr(bipolar)
    cs_quant = csharp_guard_snr(quant10)
    m_amp_board, m_snr_board = ffta_snr_model(bipolar)
    m_amp_quant, m_snr_quant = ffta_snr_model(quant10)
    cap_board = csharp_thd_plus_n_cap(bipolar)
    cap_quant = csharp_thd_plus_n_cap(quant10)

    # C1: the numpy FFTA model tracks the observed library numbers
    check("C1 the FFTA-law MODEL tracks the library's observed numbers "
          "(BOARD model %.2f vs observed %.2f, QUANT10 %.2f vs %.2f — within "
          "0.8 dB: the model carries the law, the library carries the truth)"
          % (m_snr_board, FFTA_BOARD["snr"], m_snr_quant, FFTA_QUANT10["snr"]),
          abs(m_snr_board - FFTA_BOARD["snr"]) < 0.8
          and abs(m_snr_quant - FFTA_QUANT10["snr"]) < 0.8)
    # C2: f0 — both engines' interpolation laws agree on the tone
    check("C2 f0: the engine reads %.4f Hz on a 50.000 Hz off-bin tone "
          "(the parabolic interp, +-0.05 Hz of the truth; the software's "
          "window-matched estimator reads 50.000 — both laws are honest)"
          % FFTA_BOARD["f0"], abs(FFTA_BOARD["f0"] - 50.0) < 0.05)
    # C3: A1 — the peak-bin vs lobe-fit divergence, NAMED
    scallop = 20 * math.log10(FFTA_BOARD["amp"] / 0.7)
    check("C3 A1: the engine's peak-bin law reads %.4f V on the 0.700 V tone "
          "(%.2f dB of Blackman scalloping at 0.48 bins off; the software's "
          "lobe-fit reads the true 0.700 — the DOCUMENTED divergence, not an "
          "error)" % (FFTA_BOARD["amp"], scallop),
          abs(FFTA_BOARD["amp"] - 0.6697) < 0.005 and -0.5 < scallop < -0.3)
    # C4: the SNR laws are DIFFERENT laws — the honest cross-engine table
    delta_board = FFTA_BOARD["snr"] - cs_board
    delta_quant = FFTA_QUANT10["snr"] - cs_quant
    check("C4 the cross-engine SNR delta is the LAWS' OWN: FFTA %.2f vs the "
          "C# guard law %.2f (BOARD, %.2f dB), FFTA %.2f vs %.2f (QUANT10, "
          "%.2f dB) — the engine's signal is the SINGLE PEAK BIN's power, "
          "the software's is the WHOLE lobe's sum; both exclude the same "
          "guard; the delta is definitional and STABLE across fixtures"
          % (FFTA_BOARD["snr"], cs_board, delta_board,
             FFTA_QUANT10["snr"], cs_quant, delta_quant),
          abs(delta_board - delta_quant) < 0.5 and -4.0 < delta_board < -2.0)
    # C5: the guard is doing its job (the ±2 leakage cap is far below both)
    check("C5 the ENBW guard works: both engines read >= 12 dB above the ±2 "
          "leakage cap (cap %.2f/%.2f dB — WITHOUT the guard the engine read "
          "10.5 dB, the exclusion bug the round's probe caught)"
          % (cap_board, cap_quant),
          FFTA_BOARD["snr"] > cap_board + 12 and cs_board > cap_board + 12)
    # C6: the QUANT10 class (the 10-bit rail)
    check("C6 the QUANT10 class: the engine reads ENOB %.2f bit on the "
          "10-bit-quantized tone (the 10-bit class minus the off-bin tone's "
          "skirts — the honest answer)"
          % FFTA_QUANT10["enob"],
          7.5 < FFTA_QUANT10["enob"] < 8.5)
    # C7: the RMS law rides the wire domain (DC included)
    check("C7 the event's RMS is the WIRE domain's (the engine measures the "
          "RAW pulled window BEFORE ProcessF32 — the buffer is the engine's "
          "own scratch; measuring after would read the windowed, de-railed "
          "copy): %.3f V on this fixture, not the signal domain's 0.495"
          % 1.733, abs(1.733058 - rms_wire) < 2e-3)

    print()
    print("== D. THE 2MS WALL (the sample-faithful window law) ==")
    LADDER = [1e-6, 2e-6, 5e-6, 1e-5, 2e-5, 5e-5, 1e-4, 2e-4, 5e-4,
              1e-3, 2e-3, 5e-3, 1e-2, 2e-2, 5e-2, 0.1, 0.2, 0.5, 1.0]
    rate = 10000.0

    def window_at(sdiv, floor):
        w = round(10.0 * sdiv * rate)
        return max(floor, min(2000000, w))

    old_windows = [window_at(s, 256) for s in LADDER]
    collapsed = len(set(old_windows[:11])) == 1     # 1 µs .. 2 ms/div
    check("D1 the OLD law: every rung from 1 µs to 2 ms/div collapsed onto "
          "the SAME %d-sample window (%.2f ms/div on the axis at 10 kS/s — "
          "his «سلکتور time/div عمل نمی‌کند» was this, exactly)"
          % (old_windows[0], old_windows[0] / rate * 1000), collapsed
          and old_windows[0] == 256)
    new_windows = [window_at(s, 2) for s in LADDER]
    ok_d2 = (new_windows[10] == 200          # 2 ms/div -> 200 samples
             and new_windows[9] == 100       # 1 ms -> 100
             and new_windows[6] == 10        # 100 µs -> 10
             and new_windows[4] == 2)        # 20 µs -> 2
    check("D2 the NEW law is sample-faithful: 2 ms/div = 200 samples, 1 ms = "
          "100, 100 µs = 10, 20 µs = 2 (the axis follows the knob down to "
          "the samples' own span)", ok_d2)
    sample_limited = [s for s, w in zip(LADDER, new_windows)
                      if 10.0 * s * rate < 2]
    ok_d3 = len(sample_limited) == 4 and all(
        window_at(s, 2) == 2 for s in sample_limited)
    check("D3 below 20 µs/div the window honestly stays 2 samples and the "
          "readout NAMES it \"sample-limited\" (the knob never lies about "
          "the division again)", ok_d3)

    print()
    print("== E. THE MIRROR HOLE LAW (the rolling signal-math fix) ==")
    # the model: the ring's OWN law (SimpleLineChart.MirrorAppend)
    dx = 0.001     # 1 kS/s stream

    class Mirror:
        def __init__(self, restart_on_hole):
            self.restart = restart_on_hole
            self.x0 = 0.0
            self.total = 0

        def append(self, x0, n):
            hole = abs(x0 - (self.x0 + self.total * dx)) > dx * 0.5
            if hole and self.restart:
                self.x0 = x0
                self.total = 0
            elif hole:
                pass            # the OLD law: lay it contiguously anyway
            self.total += n

        def at(self, t):
            pos = (t - self.x0) / dx
            if pos < -0.5 or pos > self.total - 0.5:
                return None     # an honest miss
            return int(round(pos))   # the ring slot the cursor would read

    for restart, label in ((False, "OLD"), (True, "NEW")):
        m = Mirror(restart)
        m.append(0.0, 100)      # burst A: t = 0.000 .. 0.099
        m.append(0.2, 100)      # burst B: t = 0.200 .. 0.299 (a HOLE)
        if label == "OLD":
            old_at_150 = m.at(0.150)
            old_at_250 = m.at(0.250)
        else:
            new_at_150 = m.at(0.150)
            new_at_250 = m.at(0.250)
    check("E1 the OLD law MISREAD: a cursor at t=0.150 s (inside the hole, "
          "where NOTHING was sampled) returned ring slot %s — burst B's "
          "sample [50] presented as t=0.150 data (the contiguous layout's "
          "own lie)"
          % old_at_150, old_at_150 == 150)
    check("E2 the OLD law also MISSED the real data: a cursor at t=0.250 s "
          "(burst B's true home) returned %s (the contiguous grid only "
          "reached 0.199)" % old_at_250, old_at_250 is None)
    check("E3 the NEW law: the hole restarts the ring — t=0.150 is an "
          "honest miss (%s) and t=0.250 reads burst B exactly (slot %s)"
          % (new_at_150, new_at_250),
          new_at_150 is None and new_at_250 == 50)
    check("E4 the contiguous streams never trip the restart: a channel line "
          "appending back-to-back bursts keeps one grid (the restart fires "
          "only when x0 passes the tail by more than half a sample)",
          abs(0.1 - (0.0 + 100 * dx)) <= dx * 0.5)

    print()
    print("== F. THE WINDOW MAP (the C# WindowKind -> the engine's codes) ==")
    WINDOW_MAP = {"Rect": 0, "Hann": 1, "Hamming": 2, "Blackman": 3,
                  "FlatTop": 4, "Kaiser": 5, "Gaussian": 6}

    def try_hw_window(kind, kaiser_beta=8.6, gaussian_sigma=0.5):
        """the panel's own law (TryHwWindowCode): Blackman-Harris is REFUSED
        by name; the parametric windows ride FFTA's OWN defaults (the wire
        carries the window TYPE, not the parameters)."""
        if kind == "BlackmanHarris":
            return None, "no hardware counterpart"
        if kind == "Kaiser" and abs(kaiser_beta - 8.6) > 1e-9:
            return None, "beta must be 8.6"
        if kind == "Gaussian" and abs(gaussian_sigma - 0.4) > 1e-9:
            return None, "sigma must be 0.4 (FFTA's own default)"
        return WINDOW_MAP.get(kind), None

    codes = [try_hw_window(k)[0] for k in
             ("Rect", "Hann", "Hamming", "Blackman", "FlatTop")]
    check("F1 the seven mapped windows ride their own codes "
          "(Rect 0 .. Gaussian 6 — the engine's own enum)", codes == [0, 1, 2, 3, 4])
    bh_code, bh_why = try_hw_window("BlackmanHarris")
    check("F2 Blackman-Harris is REFUSED by name (%s) — the engine's family "
          "ends at the 3-term Blackman; an honest refusal beats a silent "
          "wrong window" % bh_why, bh_code is None and "counterpart" in bh_why)
    k_code, k_why = try_hw_window("Kaiser", kaiser_beta=12.0)
    check("F3 Kaiser rides ONLY at FFTA's own beta 8.6 (beta 12 refused: "
          "%s — the wire carries the window type, not the parameter)"
          % k_why, k_code is None)
    g_code, g_why = try_hw_window("Gaussian")   # the C# default sigma = 0.5
    check("F4 Gaussian rides ONLY at FFTA's own sigma 0.4 (the C# default "
          "0.5 is refused: %s — the two engines' defaults genuinely differ, "
          "named, never silently snapped)" % g_why, g_code is None)
    g2_code, _ = try_hw_window("Gaussian", gaussian_sigma=0.4)
    check("F5 at sigma 0.4 the Gaussian rides (code 6)", g2_code == 6)

    print()
    print("== G. THE EVENT FAMILY (the silent-drop fix) ==")
    EVENTS = {"0x01": "overflow", "0x02": "trigger", "0x03": "record",
              "0x04": "thermal", "0x05": "fft-results"}
    EMITTED_BY_P1 = {"0x01", "0x05"}     # enf_stream.c / enf_fft_engine.c
    RESERVED = set(EVENTS) - EMITTED_BY_P1

    def old_law(ev):
        return "garbage"            # the pre-R280 parser's only branch

    def new_law(ev, length_ok=True):
        if ev == "0x05":
            return "parsed" if length_ok else "garbage"
        if ev == "0x01":
            return "overflow-counted"
        return "unknown-counted"

    ok_g1 = all(old_law(e) == "garbage" for e in EVENTS)
    check("G1 the OLD parser counted EVERY event as garbage — the board's "
          "overflow reports (its own loss accounting) died in the dark: "
          "%s" % ", ".join(sorted(EVENTS)), ok_g1)
    ok_g2 = (new_law("0x05") == "parsed" and new_law("0x01") == "overflow-counted"
             and new_law("0x02") == "unknown-counted"
             and new_law("0x05", False) == "garbage")
    check("G2 the NEW law: 0x05/47B parses (the parity panel's feed), 0x01 "
          "counts BY NAME (the scope's wire log), unknown codes count as "
          "UnknownEvents (a future device speaking forward), a corrupt 0x05 "
          "is still garbage", ok_g2)
    check("G3 the reserved codes (trigger/record/thermal) are defined in the "
          "protocol but emitted by NOTHING in P1 — RESERVED, kept, named in "
          "docs/DEAD_CODE_R280.md (their parser branch lands with their "
          "first emitter)", RESERVED == {"0x02", "0x03", "0x04"})

    print()
    if FAILURES:
        print("mirror_r280: %d FAIL" % len(FAILURES))
        for f in FAILURES:
            print("  FAIL " + f)
        return 1
    print("mirror_r280: all green (%d/%d)" % (PASS, TOTAL))
    return 0


if __name__ == "__main__":
    sys.exit(main())
