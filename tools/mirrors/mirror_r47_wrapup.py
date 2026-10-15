#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R47 — the S18 wrap-up round, part 1: the small-law sweep of the
S14/S10b leftovers (S14-09, S14-10 items 1/5/6, S14-08's RBW label).

S14-09a (the export round-trip): "R" on net472 is NOT guaranteed to
round-trip (the known .NET Framework hole) while the twin build on
net10 emits the shortest round-trip — the two TFMs' exports parse to
DIFFERENT doubles. G17 round-trips on BOTH. THE LAW: R() -> G17.

S14-09b (the JSON validity): R(NaN) writes bare NaN / Infinity into
the JSON — json.loads REJECTS the whole file. THE LAW: a non-finite
number in a JSON slot writes null (the honest absent); finite numbers
stay round-trippable.

S14-10 item 1 (the peak detector): two peaks within MinDistanceBins —
the first-SCANNED (lower frequency) survived and the newcomer was
silently dropped EVEN WHEN TALLER. THE LAW: the taller wins — the
newcomer evicts the tallest close neighbour and takes its place in
the amplitude-sorted list.

S14-10 item 5 (the IM products): IP3/IMD read the EXACT integer bin
2f1-f2 — for non-coherent tones the product lands +/-1 bin off with
up to 3.9 dB (Rect) of scalloping, so IM was UNDER-reported. THE LAW:
the product's power is the MAX over the +/-2 bin neighbourhood.

Ends with RESULT: PASS only if ALL laws hold.
"""
import json
import math
import sys


# ---------------------------------------------------- S14-09: the export laws
def r_old(value):
    """The OLD law: 'R' — shortest round-trip on net10, NOT on net472."""
    return repr(value)


def jn(value):
    """The R47 law: null for non-finite, a round-trippable number else."""
    if math.isnan(value) or math.isinf(value):
        return "null"
    return repr(value)


def check_export(failures):
    # (1) the round-trip law: every finite double must parse back exact
    rng_vals = [0.1, 0.8455124082255700655, 1e-300, 1.7976931348623157e308,
                -1234.5678901234567, 3.141592653589793, 2.0 ** -1074]
    for v in rng_vals:
        s = jn(v)
        if float(s) != v:
            failures.append("export %r must round-trip exactly, got %r" % (v, s))
    # (2) the JSON validity law: NaN/Inf -> null; json.loads ACCEPTS
    text = ('{"maxDb": ' + jn(float("nan")) + ', "a": ' + jn(1.5)
            + ', "b": ' + jn(float("inf")) + ', "c": ' + jn(float("-inf"))
            + ', "d": ' + jn(-2.25e-8) + '}')
    parsed = json.loads(text)
    if parsed["a"] != 1.5 or parsed["d"] != -2.25e-8:
        failures.append("export the finite slots must parse to their values")
    if parsed["maxDb"] is not None or parsed["b"] is not None or parsed["c"] is not None:
        failures.append("export the non-finite slots must parse to null")
    # (3) the disease demonstrated: the OLD law's file is INVALID JSON
    bad = '{"maxDb": ' + r_old(float("nan")) + ', "a": ' + r_old(float("inf")) + '}'
    try:
        json.loads(bad)
        failures.append("export the fixture is not the disease (bare NaN/"
                        "Infinity must be REJECTED by a JSON parser)")
    except ValueError:
        pass   # the disease confirmed
    # (4) the array law: a JSON data array with a NaN member writes null
    arr = "[" + ", ".join(jn(v) for v in [1.0, float("nan"), 3.0]) + "]"
    if json.loads(arr) != [1.0, None, 3.0]:
        failures.append("export the JSON data arrays must seam non-finite "
                        "to null, got %r" % arr)


# ------------------------------------------------ S14-10(1): the peak detector
def detect_old(magnitude, min_distance, capacity=32):
    """The OLD law: first-scanned keeps the slot."""
    peaks = []   # list of (bin, amp)
    for k, m in enumerate(magnitude):
        if m <= 0:
            continue
        if any(abs(b - k) < min_distance for b, _ in peaks):
            continue
        if len(peaks) >= capacity:
            if m <= peaks[-1][1]:
                continue
            peaks.pop()
        pos = len(peaks)
        peaks.append(None)
        while pos > 0 and peaks[pos - 1][1] < m:
            peaks[pos] = peaks[pos - 1]
            pos -= 1
        peaks[pos] = (k, m)
    return peaks


def detect_new(magnitude, min_distance, capacity=32):
    """The R47 law: the taller wins the neighbourhood."""
    peaks = []
    for k, m in enumerate(magnitude):
        if m <= 0:
            continue
        # the eviction pass: the tallest close neighbour
        evict = -1
        evict_amp = -math.inf
        for i, (b, a) in enumerate(peaks):
            if abs(b - k) < min_distance and a > evict_amp:
                evict_amp = a
                evict = i
        if evict >= 0:
            if m <= evict_amp:
                continue   # the neighbour is taller — the newcomer waits
            peaks.pop(evict)
        if len(peaks) >= capacity:
            if m <= peaks[-1][1]:
                continue
            peaks.pop()
        pos = len(peaks)
        peaks.append(None)
        while pos > 0 and peaks[pos - 1][1] < m:
            peaks[pos] = peaks[pos - 1]
            pos -= 1
        peaks[pos] = (k, m)
    return peaks


def check_peaks(failures):
    # (1) THE DISEASE: two peaks within minDistance, the LATER is TALLER
    mag = [0.0] * 100
    mag[40] = 5.0
    mag[42] = 9.0     # within minDistance=5 of bin 40, and TALLER
    old = detect_old(mag, 5)
    new = detect_new(mag, 5)
    if old != [(40, 5.0)]:
        failures.append("peaks the fixture is not the disease (the old law "
                        "must keep the first-scanned)")
    if new != [(42, 9.0)]:
        failures.append("peaks the taller close peak must WIN (the newcomer "
                        "evicts), got %r" % (new,))
    # (2) the weaker newcomer still waits
    mag2 = [0.0] * 100
    mag2[40] = 9.0
    mag2[43] = 5.0
    if detect_new(mag2, 5) != [(40, 9.0)]:
        failures.append("peaks a WEAKER close newcomer must not evict")
    # (3) distant peaks coexist; the output stays amplitude-sorted
    mag3 = [0.0] * 200
    mag3[10] = 3.0
    mag3[50] = 7.0
    mag3[120] = 5.0
    out = detect_new(mag3, 5)
    if out != [(50, 7.0), (120, 5.0), (10, 3.0)]:
        failures.append("peaks distant peaks coexist, amplitude-sorted: %r"
                        % (out,))
    # (4) a chain: 30/32/34 are all mutually within minDistance=5 — the
    # evictions collapse the cluster to its TALLEST survivor (34)
    mag4 = [0.0] * 100
    mag4[30] = 2.0
    mag4[32] = 4.0
    mag4[34] = 6.0
    out4 = detect_new(mag4, 5)
    if out4 != [(34, 6.0)]:
        failures.append("peaks the eviction chain must collapse the cluster "
                        "to its tallest survivor, got %r" % (out4,))


# ---------------------------------------------- S14-10(5): the IM local max
def power_db(re_, im_, k):
    p = re_[k] * re_[k] + im_[k] * im_[k]
    return 10.0 * math.log10(p) if p > 0 else -math.inf


def power_db_local_max(re_, im_, k, half=2):
    """The R47 law: the max power over the +/-half bin neighbourhood."""
    best = -math.inf
    lo = max(1, k - half)
    hi = min(len(re_) - 1, k + half)
    for i in range(lo, hi + 1):
        p = re_[i] * re_[i] + im_[i] * im_[i]
        if p > best:
            best = p
    return 10.0 * math.log10(best) if best > 0 else -math.inf


def check_im(failures):
    n = 512
    re_ = [0.0] * n
    im_ = [0.0] * n
    # two tones at bins 100 and 130 (power 1.0 each)
    re_[100] = 1.0
    re_[130] = 1.0
    # the IM3 products: 2*100-130 = 70 and 2*130-100 = 160 — the true
    # products land ONE BIN OFF (non-coherent tones): 71 and 159
    re_[71] = 0.001
    re_[159] = 0.001
    # (1) THE DISEASE: the exact-bin read misses the product entirely
    if power_db(re_, im_, 70) != -math.inf:
        failures.append("im the fixture is not the disease (the exact-bin "
                        "read at 70 must be empty)")
    # (2) THE LAW: the +/-2 neighbourhood finds the product's true power
    want = 10.0 * math.log10(0.001 ** 2)
    if abs(power_db_local_max(re_, im_, 70) - want) > 1e-12:
        failures.append("im the local-max read must find the +/-1-off "
                        "product at its true power")
    if abs(power_db_local_max(re_, im_, 160) - want) > 1e-12:
        failures.append("im the high product's local max must read true")
    # (3) the local max never INVENTS power where the neighbourhood is empty
    if power_db_local_max(re_, im_, 300) != -math.inf:
        failures.append("im an empty neighbourhood must stay empty")
    # (4) the clamp: the window never reads outside [1, bins-1]
    re2 = [0.002] * 8
    im2 = [0.0] * 8
    if power_db_local_max(re2, im2, 1) != 10.0 * math.log10(0.002 ** 2):
        failures.append("im the clamped window must read the edge bin")
    # (5) the tallest in the window wins (the scalloping disease: the
    # product smeared over two bins)
    re_ = [0.0] * n
    im_ = [0.0] * n
    re_[100] = 1.0
    re_[130] = 1.0
    re_[70] = 0.0008
    re_[71] = 0.0012   # the taller smear bin
    got = power_db_local_max(re_, im_, 70)
    if abs(got - 10.0 * math.log10(0.0012 ** 2)) > 1e-12:
        failures.append("im the local max must take the TALLEST bin of the "
                        "smeared product")


def main():
    failures = []
    check_export(failures)
    check_peaks(failures)
    check_im(failures)
    if failures:
        print("MIRROR R47 FAILURES:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R47 mirror: the export rides G17 (round-trip on BOTH TFMs) with "
          "non-finite JSON slots as null (json.loads ACCEPTS the file — the "
          "old bare NaN/Infinity was rejected whole), the peak detector "
          "keeps the TALLEST of a MinDistanceBins neighbourhood (the "
          "first-scanned's silent drop is dead; a weaker newcomer still "
          "waits; distant peaks coexist amplitude-sorted), and the IM3/IMD "
          "products read the +/-2-bin local maximum (a product one bin off "
          "is found at its true power, the smeared product reads its "
          "tallest bin, an empty neighbourhood stays empty)")
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
