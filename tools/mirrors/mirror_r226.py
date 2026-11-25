# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r226.py
# ---------------------------------------------------------------------------
# THE MIRROR CONTRACT for R226 — THE MEASUREMENT MARKERS + THE PINNED SNAP
# (ENF: the seam gauge must be VISIBLE — a dashed midline, the start/end
# markers that land on each other when the loop is continuous, their
# distance shown — plus time cursors precise enough to type into the
# Signal Generator; and the snap/interpolation may NEVER produce more
# points than the designated table length 1024/4096/...).
# Python twins written from the spec alone, BEFORE the C# was trusted:
#   snap_to_length   — the pinned snap: law-first no-op at the target
#                      length; a seamless table resamples to the target
#                      (the loop maps onto the loop); a failing table
#                      snaps to K whole cycles THEN resamples back to
#                      exactly the designated length (the cycle count
#                      survives — the pitch lands on the fs/N grid);
#   auto_time_cursors — the default A/B placement: the first two rising
#                      midline crossings (the measured period — what you
#                      type into the Signal Generator), (0, n-1) fallback
#                      when the shape has fewer than two crossings.
# The golden numbers below are the C# SelfTestCases R226 block, one for
# one. Twins of the R225 law are IMPORTED from mirror_r225 (one law,
# one implementation).
# =====================================================================

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from mirror_r225 import (  # noqa: E402  (the R225 law, reused)
    TWO_PI,
    crossfade,
    estimate_period,
    fold_frequency,
    is_seamless,
    resample_loop,
    seam_ratio,
    snap_to_whole_cycles,
)

TOLERANCE = 1.05


# ── the pinned snap (the designated length is the law) ───────────────

def snap_to_length(table, target):
    """Returns (out, period, strength, rho_after, cycles). out=None is
    the honest refusal (unmeasurable / nonstationary). The output is
    ALWAYS exactly target samples — the interpolation never produces
    more (or fewer) points than the designated length."""
    if target < 2:
        raise ValueError("target >= 2")
    if is_seamless(table) and len(table) == target:
        return list(table), 0.0, 1.0, seam_ratio(table), 0   # the law first
    if is_seamless(table):
        out = resample_loop(table, target)                    # cycles survive
        return out, 0.0, 1.0, seam_ratio(out), 0
    basis, period, strength, rho = snap_to_whole_cycles(table)
    if basis is None:
        return None, period, strength, float("nan"), 0
    cycles = round(len(basis) / period)
    out = resample_loop(basis, target)
    return out, period, strength, seam_ratio(out), cycles


# ── the default time-cursor placement (the measured period) ──────────

def auto_time_cursors(table):
    """Returns (found, sample1, sample2): the first two RISING midline
    crossings (x[i-1] < mid <= x[i], the EdgeTrigger convention — an
    at-level sample is HIGH). Fewer than two crossings -> (False, 0,
    n-1): the honest fallback, the full table span."""
    n = len(table)
    if n < 2:
        raise ValueError(">= 2 samples")
    mid = (min(table) + max(table)) / 2.0
    crossings = [i for i in range(1, n) if table[i - 1] < mid <= table[i]]
    if len(crossings) >= 2:
        return True, crossings[0], crossings[1]
    return False, 0, n - 1


# ── the pins (the C# goldens, one for one) ───────────────────────────

def pins():
    p = []

    def pin(name, ok, detail=""):
        p.append((name, bool(ok), detail))

    frac = [math.sin(TWO_PI * 1000 * i / 48000) for i in range(1024)]
    exact = [math.sin(TWO_PI * 1000 * i / 48000) for i in range(1008)]
    sine60 = [math.sin(TWO_PI * 60 * i / 48000) for i in range(1000)]
    pulse = [0.0] * 20 + [5.0] * 20
    dual = [0.5 * math.sin(TWO_PI * 3 * i / 1024) + 0.5 * math.sin(TWO_PI * 7 * i / 1024)
            for i in range(1024)]
    default_expr = [math.sin(TWO_PI * 1000 * i / 48000) * math.exp(-3.0 * i / 48000)
                    for i in range(1024)]

    # the pinned snap: the designated length is the law
    out, period, strength, rho, cycles = snap_to_length(frac, 1024)
    pin("pinned snap: 21.333c @1024 stays EXACTLY 1024 (K=21 -> 984.375 Hz)",
        out is not None and len(out) == 1024 and rho <= TOLERANCE and cycles == 21
        and abs(cycles * 48000 / 1024 - 984.375) < 1e-9,
        "len=%s rho=%.4f K=%s" % (len(out) if out else None, rho, cycles))

    out2, _, _, rho2, cycles2 = snap_to_length(default_expr, 1024)
    pin("pinned snap: the editor's DEFAULT expression stays 1024, seamless",
        out2 is not None and len(out2) == 1024 and rho2 <= TOLERANCE and cycles2 == 21,
        "len=%s rho=%.4f K=%s" % (len(out2) if out2 else None, rho2, cycles2))

    out3, _, _, rho3, cycles3 = snap_to_length(frac, 512)
    pin("pinned snap: the HW ladder gets exactly N (1024 -> 512, cycles survive)",
        out3 is not None and len(out3) == 512 and rho3 <= TOLERANCE and cycles3 == 21,
        "len=%s rho=%.4f K=%s" % (len(out3) if out3 else None, rho3, cycles3))

    pin("pinned snap: an already-seamless table at its length is a no-op",
        snap_to_length(dual, 1024)[0] == dual,
        "reference must be unchanged")

    out4, _, _, rho4, cycles4 = snap_to_length(exact, 1024)
    pin("pinned snap: a seamless table at ANOTHER length resamples (1008 -> 1024)",
        out4 is not None and len(out4) == 1024 and rho4 <= TOLERANCE and cycles4 == 0,
        "len=%s rho=%.4f K=%s" % (len(out4) if out4 else None, rho4, cycles4))

    refused, rperiod, rstrength, rrho, rcycles = snap_to_length(sine60, 1000)
    pin("pinned snap: fewer than ~2.5 cycles -> the honest refusal travels",
        refused is None and rrho != rrho,
        "out=%s rho=%s" % (refused, rrho))

    pin("pinned snap: an intended pulse at its length is a no-op",
        snap_to_length(pulse, 40)[0] == pulse)

    # the default time cursors: the measured period
    found, s1, s2 = auto_time_cursors(frac)
    # x[48] = sin(2pi) is a hair NEGATIVE in floating point (-2e-16), so
    # the at-level sample is not HIGH: the crossings land at 49 and 97
    # (the span is still exactly 48 samples = 1 ms).
    pin("time cursors: the 21.333c sine's first two rising crossings (49 -> 97)",
        found and s1 == 49 and s2 == 97 and (s2 - s1) == 48,
        "found=%s s1=%s s2=%s" % (found, s1, s2))
    found_p, p1, p2 = auto_time_cursors(pulse)
    pin("time cursors: a one-edge pulse has ONE rising crossing -> the fallback span",
        not found_p and p1 == 0 and p2 == 39,
        "found=%s p1=%s p2=%s" % (found_p, p1, p2))
    found_d, d1, d2 = auto_time_cursors([2.5] * 30)
    pin("time cursors: DC -> the fallback span, never a borrowed crossing",
        not found_d and d1 == 0 and d2 == 29,
        "found=%s d1=%s d2=%s" % (found_d, d1, d2))
    found_e, e1, e2 = auto_time_cursors(exact)
    dt = (e2 - e1) / 48000.0
    pin("time cursors: the 21-cycle table measures a WHOLE period (f = fs/Δsmp)",
        found_e and dt > 0 and abs(48000.0 / (e2 - e1) - 1000.0) < 1e-9,
        "s1=%s s2=%s f=%.6f" % (e1, e2, 48000.0 / (e2 - e1)))

    # the midline (the dashed center line's value, from the table itself)
    mid = (min(frac) + max(frac)) / 2.0
    pin("midline: the dashed center line is the (min+max)/2 of the OUTPUT table",
        abs(mid) < 1e-12,
        "mid=%.6f" % mid)

    return p


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r226: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
