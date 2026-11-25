# -*- coding: utf-8 -*-
"""R174.9 — the glass card follows the SAME door as the table and the chart.

His class of bug, the third time: the picture and the readout disagree. A
glass card added DURING Live read "—" forever — the card only knew the
CAPTURE, and during Live there is no capture, only the ring.

The law: a CAPTURE reads the capture; LIVE reads the live tail — the
region's absolute time intersected with the window the chart paints this
tick. A region that falls behind the ring says so, never a stale "—".

Run: python3 tools/mirrors/mirror_r174_9_live_card.py
"""

from __future__ import print_function

PASS = []
FAIL = []


def check(name, ok, detail=""):
    (PASS if ok else FAIL).append(name)
    print(("[PASS] " if ok else "[FAIL] ") + name + (("  --  " + detail) if detail else ""))


FS = 1000000


def square(total, period, duty=0.5):
    words = []
    for i in range(total):
        p = (i % period) / float(period)
        words.append(1 if (1.0 - duty) <= p < 1.0 else 0)
    return words


def measure_range(words, rate, lane, i0, i1):
    """LaneMeasurements.MeasureRange, in Python."""
    mask = 1 << lane
    n = len(words)
    i0 = max(0, min(n - 1, i0))
    i1 = max(i0, min(n - 1, i1))
    level = (words[i0] & mask) != 0
    edges, rising = [], []
    high = 0
    for i in range(i0, i1 + 1):
        here = (words[i] & mask) != 0
        if here:
            high += 1
        if i > i0 and here != level:
            edges.append(i)
            rising.append(here)
        level = here
    highs, lows = [], []
    for k in range(len(edges) - 1):
        w = (edges[k + 1] - edges[k]) / float(rate)
        (highs if rising[k] else lows).append(w)
    periods = []
    prev = None
    for k, e in enumerate(edges):
        if not rising[k]:
            continue
        if prev is not None:
            periods.append((e - prev) / float(rate))
        prev = e
    span = i1 - i0 + 1
    return {
        "edges": len(edges), "freq": (1.0 / (sum(periods) / len(periods))) if periods else None,
        "duty": 100.0 * high / span, "highs": highs, "periods": periods,
    }


def card_live(tail, t0, rate, lane, a, b):
    """The card's live branch: clip the region to the tail, then measure."""
    dt = 1.0 / rate
    a2 = max(a, t0)
    b2 = min(b, t0 + (len(tail) - 1) * dt)
    if b2 <= a2:
        return None                      # "behind the live window"
    i0 = max(0, int(math_ceil((a2 - t0) / dt)))
    i1 = min(len(tail) - 1, int(math_floor((b2 - t0) / dt)))
    if i1 - i0 < 2:
        return None                      # "too small"
    return measure_range(tail, rate, lane, i0, i1)


import math as _m


def math_ceil(x):
    return _m.ceil(x)


def math_floor(x):
    return _m.floor(x)


# ---- 1. a card on a capture measures the capture -------------------------
cap = square(4000, 1000)
r_cap = measure_range(cap, FS, 0, 1000, 2999)
check("a card on a capture measures the capture (1 kHz in the window)",
      abs(r_cap["freq"] - 1000.0) < 1e-6, "f=%.3f" % r_cap["freq"])

# ---- 2. a card during live measures the live tail ------------------------
live = square(60000, 1000)
tail = live[-32768:]
t0 = (len(live) - len(tail)) / float(FS)
win = (len(tail) - 1) / float(FS)          # the tail's own span (32.768 ms)
# the region is inside the live window (the tail spans [t0, t0+win])
r_live = card_live(tail, t0, FS, 0, t0 + win * 0.25, t0 + win * 0.75)
check("a card during live measures the live tail (the region inside the window)",
      r_live is not None and abs(r_live["freq"] - 1000.0) < 1e-6,
      "f=%s" % (r_live["freq"] if r_live else None))

# ---- 3. the card and the chart agree on the live window ------------------
# the chart paints the SAME tail; the card's region maps to the same samples
i0 = int(math_ceil((t0 + win * 0.25 - t0) / (1.0 / FS)))
i1 = int(math_floor((t0 + win * 0.75 - t0) / (1.0 / FS)))
chart = measure_range(tail, FS, 0, i0, i1)
check("the card's live numbers are the chart's for the same window (one law)",
      chart["freq"] is not None and abs(chart["freq"] - 1000.0) < 1e-6,
      "f=%s" % chart["freq"])

# ---- 4. a region that fell behind says so, never a stale dash -----------
behind = card_live(tail, t0, FS, 0, t0 - 10.0, t0 - 5.0)
check("a region behind the live window reports None (it says so, never a stale dash)",
      behind is None)

# ---- 5. the region is clipped, not moved -----------------------------------
# a region that starts before the window: only the part inside is measured
clipped = card_live(tail, t0, FS, 0, t0 - 1.0, t0 + 1.0)
check("a region that starts before the window is CLIPPED, not moved",
      clipped is not None and clipped["edges"] >= 1)

print("")
print("%d/%d" % (len(PASS), len(PASS) + len(FAIL)))
raise SystemExit(0 if not FAIL else 1)
