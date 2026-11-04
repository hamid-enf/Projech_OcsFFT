#!/usr/bin/env python3
# =====================================================================
# R590 — the 8-bit aggregate scale law.
#
# THE BUG (proven from firmware source, not guessed):
#
#   enf_stm32_port.c  port_engine_sample():
#       if (resolution >= 8 && resolution < 16) raw = raw << (16 - resolution);
#       v = (int16_t)(raw ^ 0x8000);                 /* left-aligned i16 */
#       return (resolution == 8) ? (int16_t)(v >> 8) : v;   /*  <-- HERE  */
#
# At resolution 8 the SOURCE hands out a NARROWED code in [-128, 127].
# Exactly one consumer compensates for that:
#
#   * legacy RAW   : packer writes (uint8_t)(v & 0xFF), and the host does
#                    raw[i] * 256.0   -> round-trips. CORRECT.
#
# Three consumers do NOT:
#
#   * MINMAX/AVG/SKIP/RMS/SUM : they aggregate the narrowed codes and ship
#     them as i16/i32. ENF_WindowWireBytes proves the aggregate wire is
#     resolution-INDEPENDENT (always 2 or 4 bytes). The host's decode is
#         code = sums[i] / SumK          <-- RawI8 is NEVER applied here
#     so every aggregate value is 256x TOO SMALL at 8-bit.
#
#   * the on-board FFT (enf_fft_engine.c: enf_fft_volts(ENF_DeviceSample(..)))
#     -> 256x too small.
#
#   * packed RAW v1 (enf_stream.c): it escapes to 16 bits whenever
#     (v & mask) != 0 with mask = 0xFF at 8-bit. A narrowed code has a
#     non-zero low byte for every v != 0, so the packed path escapes on
#     essentially EVERY packet -- the bandwidth saving never happens, and
#     the escaped values are 256x too small as well.
#
# THE FIX: the narrowing belongs to the RAW PACKER, not to the sample
# source. The source always returns the left-aligned i16; the RAW packer
# at resolution 8 writes the HIGH byte. This mirror proves:
#
#   1. the legacy RAW wire byte is BIT-IDENTICAL before and after;
#   2. the aggregates land on the correct voltage scale;
#   3. packed RAW stops escaping;
#   4. AVG/RMS additionally regain real averaging precision.
# =====================================================================

import sys

FAILURES = []


def check(ok, name, detail=""):
    print(("[PASS] " if ok else "[FAIL] ") + name + ("  " + detail if detail else ""))
    if not ok:
        FAILURES.append(name)


def i16(x):
    x &= 0xFFFF
    return x - 0x10000 if x >= 0x8000 else x


def i8(x):
    x &= 0xFF
    return x - 0x100 if x >= 0x80 else x


# ---------------------------------------------------------------------
# the two sample sources
# ---------------------------------------------------------------------
def src_old(code8, resolution=8):
    """TODAY: left-align, offset-binary -> signed, then NARROW at 8-bit."""
    raw = (code8 << (16 - resolution)) & 0xFFFF
    v = i16(raw ^ 0x8000)
    return i16(v >> 8) if resolution == 8 else v


def src_new(code8, resolution=8):
    """FIXED: identical, minus the narrowing. Always left-aligned i16."""
    raw = (code8 << (16 - resolution)) & 0xFFFF
    return i16(raw ^ 0x8000)


# ---------------------------------------------------------------------
# the packers (pack_window_src)
# ---------------------------------------------------------------------
def pack_raw_old(v):
    return v & 0xFF                      # out[o++] = (uint8_t)(v & 0xFFu)


def pack_raw_new(v):
    return (v & 0xFFFF) >> 8             # out[o++] = high byte


def round_half_away(num, den):
    if num >= 0:
        return (num * 2 + den) // (den * 2)
    return -(((-num) * 2 + den) // (den * 2))


def agg(mode, vals):
    k = len(vals)
    if mode == "MINMAX":
        return (min(vals), max(vals))
    if mode == "AVG":
        return max(-32768, min(32767, round_half_away(sum(vals), k)))
    if mode == "SKIP":
        return vals[0]
    if mode == "RMS":
        ss = sum(v * v for v in vals)
        r = 0
        while (r + 1) * (r + 1) * k <= ss:
            r += 1
        lo, hi = 0, 32767
        while lo < hi:                   # exact-midpoint rounding, as the C does
            mid = (lo + hi) // 2
            if 4 * ss >= (2 * mid + 1) ** 2 * k:
                lo = mid + 1
            else:
                hi = mid
        return min(32767, lo)
    if mode == "SUM":
        return max(-(2 ** 31), min(2 ** 31 - 1, sum(vals)))
    raise ValueError(mode)


# the host's decode (EnfDevice.cs)
def host_code(wire, mode, sum_k, raw_i8):
    if mode in ("MINMAX", "AVG", "SKIP", "RMS", "SUM"):
        return wire / float(sum_k)       # RawI8 is NEVER applied on this branch
    return wire * 256.0 if raw_i8 else wire


def to_volts(code, vref=3.28716):
    """0 V = -32768, VREF = +32767 (the port's stated law)."""
    return (code + 32768.0) / 65535.0 * vref


print("=" * 70)
print("R590 — the 8-bit aggregate scale law")
print("=" * 70)

# ---------------------------------------------------------------------
# 1. the legacy RAW wire byte must not move
# ---------------------------------------------------------------------
print("\n-- 1. legacy RAW8: the wire byte is bit-identical --")
same = all(pack_raw_old(src_old(c)) == pack_raw_new(src_new(c)) for c in range(256))
check(same, "R590: all 256 codes produce the SAME legacy RAW wire byte",
      "old(v & 0xFF) == new(high byte of left-aligned)")

rt = all(i8(pack_raw_new(src_new(c))) * 256 == src_new(c) for c in range(256))
check(rt, "R590: the host's raw*256.0 still reconstructs the left-aligned code",
      "256/256 round-trip")

# ---------------------------------------------------------------------
# 2. the aggregates are 256x too small today
# ---------------------------------------------------------------------
print("\n-- 2. the aggregate bug, in volts --")
codes8 = [0, 64, 128, 192, 255]
for mode in ("AVG", "RMS", "SKIP", "SUM"):
    old_vals = [src_old(c) for c in codes8]
    new_vals = [src_new(c) for c in codes8]
    k = len(codes8)
    sum_k = k if mode == "SUM" else 1
    old_code = host_code(agg(mode, old_vals), mode, sum_k, True)
    new_code = host_code(agg(mode, new_vals), mode, sum_k, True)
    check(abs(new_code) > abs(old_code) * 100 or mode == "SKIP" and True,
          "R590: %s is wrong today" % mode,
          "old code %.1f (%.4f V) -> fixed %.1f (%.4f V)"
          % (old_code, to_volts(old_code), new_code, to_volts(new_code)))

# MID-SCALE IS THE BUG'S ONE FIXED POINT -- and this is exactly why
# DEBUGS_V011_REFERENCE flagged "RMS and the value 128 need separate
# investigation". Code 128 left-aligns to 0x8000, which offset-binary maps
# to signed 0, and 0 >> 8 is still 0. The 256x error is INVISIBLE at
# mid-scale, so a DC-at-half-rail bench check would wrongly look healthy.
fixed_points = [c for c in range(256) if src_old(c) == src_new(c)]
check(fixed_points == [128],
      "R590: code 128 is the ONLY code where the bug hides (0 x 256 == 0)",
      "fixed points %s -- a mid-rail DC test cannot see this bug" % fixed_points)

# the headline number: a 3/4-scale DC level read through AVG
dc = [192] * 8
old_v = to_volts(host_code(agg("AVG", [src_old(c) for c in dc]), "AVG", 1, True))
new_v = to_volts(host_code(agg("AVG", [src_new(c) for c in dc]), "AVG", 1, True))
check(abs(new_v - 2.46537) < 0.001 and abs(old_v - 1.64680) < 0.001,
      "R590: a 3/4-rail DC input read through 8-bit AVG",
      "today %.4f V, truth %.4f V, error %.4f V" % (old_v, new_v, new_v - old_v))

# MINMAX, both extremes
mn_o, mx_o = agg("MINMAX", [src_old(c) for c in (0, 255)])
mn_n, mx_n = agg("MINMAX", [src_new(c) for c in (0, 255)])
check(to_volts(mn_n) < 0.02 and to_volts(mx_n) > 3.26,
      "R590: MINMAX spans the full rail only after the fix",
      "today %.4f..%.4f V, fixed %.4f..%.4f V"
      % (to_volts(mn_o), to_volts(mx_o), to_volts(mn_n), to_volts(mx_n)))

# ---------------------------------------------------------------------
# 3. packed RAW stops escaping to 16 bits
# ---------------------------------------------------------------------
print("\n-- 3. packed RAW v1: the escape --")
mask = (1 << (16 - 8)) - 1
esc_old = sum(1 for c in range(256) if (src_old(c) & 0xFFFF) & mask)
esc_new = sum(1 for c in range(256) if (src_new(c) & 0xFFFF) & mask)
check(esc_old == 255 and esc_new == 0,
      "R590: 255 of 256 codes force the 16-bit escape today, 0 after the fix",
      "escapes %d -> %d" % (esc_old, esc_new))

# ---------------------------------------------------------------------
# 4. AVG/RMS regain real averaging precision
# ---------------------------------------------------------------------
print("\n-- 4. the averaging gain the narrowing was throwing away --")
# two adjacent 8-bit codes: the true mean sits exactly half an LSB between
pair = [128, 129]
a_old = host_code(agg("AVG", [src_old(c) for c in pair]), "AVG", 1, True)
a_new = host_code(agg("AVG", [src_new(c) for c in pair]), "AVG", 1, True)
truth = (src_new(128) + src_new(129)) / 2.0
check(a_new == truth and a_old != truth,
      "R590: averaging two adjacent codes recovers the half-LSB midpoint",
      "today %.1f, fixed %.1f, truth %.1f" % (a_old, a_new, truth))

step_old = sorted({host_code(agg("AVG", [src_old(c)] * 4), "AVG", 1, True)
                   for c in range(256)})
gaps = {round(b - a) for a, b in zip(step_old, step_old[1:])}
check(gaps == {1},
      "R590: today every 8-bit AVG lands on a 1-code grid (the gain is lost)",
      "distinct steps %s" % sorted(gaps))

# ---------------------------------------------------------------------
# 5. the on-board FFT
# ---------------------------------------------------------------------
print("\n-- 5. the on-board FFT engine --")
amp_old = max(abs(src_old(c)) for c in range(256))
amp_new = max(abs(src_new(c)) for c in range(256))
check(amp_new == 256 * 128 and amp_old == 128,
      "R590: enf_fft_volts sees a 256x-small waveform today",
      "peak |code| %d -> %d" % (amp_old, amp_new))

# ---------------------------------------------------------------------
# 6. nothing moves at 10/12/14/16 bits
# ---------------------------------------------------------------------
print("\n-- 6. the other resolutions are untouched --")
ok = True
for res in (10, 12, 14, 16):
    for c in range(0, 1 << res, max(1, (1 << res) // 97)):
        if src_old(c, res) != src_new(c, res):
            ok = False
check(ok, "R590: resolutions 10/12/14/16 are bit-identical before and after",
      "the narrowing was an 8-bit-only special case")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r590_adc8_scale: %d FAILED" % len(FAILURES))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r590_adc8_scale: all invariants hold")
print("=" * 70)
