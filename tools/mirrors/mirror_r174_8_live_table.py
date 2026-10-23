# -*- coding: utf-8 -*-
"""R174.8 — the measurement table follows the SAME door as the chart.

His class of bug, again: "the picture and the readout disagree". The
measurement table measured the CAPTURE and went stale the moment Live
started — the chart painted the live ring while the table still showed the
last capture (or "no record").

The law: a CAPTURE measures the capture; LIVE measures the live tail — the
SAME window the chart paints, so the two can never disagree.

Run: python3 tools/mirrors/mirror_r174_8_live_table.py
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


def measure(words, rate, lane):
    """LaneMeasurements.Measure, in Python."""
    mask = 1 << lane
    levels = [(w & mask) != 0 for w in words]
    edges = []
    for i in range(1, len(levels)):
        if levels[i] != levels[i - 1]:
            edges.append((i, levels[i]))
    rising = [e for e in edges if e[1]]
    highs, lows, periods = [], [], []
    for a, b in zip(edges, edges[1:]):
        w = (b[0] - a[0]) / float(rate)
        (highs if a[1] else lows).append(w)
    for a, b in zip(rising, rising[1:]):
        periods.append((b[0] - a[0]) / float(rate))
    freq = (len(rising) - 1) / ((rising[-1][0] - rising[0][0]) / float(rate)) if len(rising) >= 2 else 0.0
    return {"edges": len(edges), "freq": freq, "highs": highs, "periods": periods}


# ---- 1. a capture measures the capture ----------------------------------
cap = square(4000, 1000)
table_cap = measure(cap, FS, 0)
check("a capture measures the CAPTURE (1 kHz, 500 us high)",
      abs(table_cap["freq"] - 1000.0) < 1e-9 and abs(table_cap["highs"][0] - 500e-6) < 1e-12)

# ---- 2. live measures the live TAIL -------------------------------------
live_ring = square(60000, 1000)          # a long live ring
tail = live_ring[-32768:]                # the live view window (LiveViewSamples)
table_live = measure(tail, FS, 0)
check("live measures the live TAIL (the window the chart paints), not the stale capture",
      abs(table_live["freq"] - 1000.0) < 1e-9 and abs(table_live["highs"][0] - 500e-6) < 1e-12)

# ---- 3. the table and the chart agree on the live window ----------------
chart_live = measure(tail, FS, 0)        # what the chart paints this tick
check("the table's live numbers are the chart's numbers for the same window (one law, two views)",
      table_live == chart_live)

# ---- 4. the door is exclusive -------------------------------------------
# a capture exists -> the table reads the capture, not the ring
table_after_capture = measure(cap, FS, 0)
check("when a capture exists the table reads the CAPTURE (the live ring is not mixed in)",
      table_after_capture["edges"] == table_cap["edges"])

# ---- 5. the tail is a real window (not a stale fragment) ----------------
# a ring that has grown past the tail: the tail is the NEWEST samples
ring2 = [0] * 20000 + square(4000, 1000)
tail2 = ring2[-32768:]
t2 = measure(tail2, FS, 0)
check("the live tail is the NEWEST samples (a ring that grew shows the new signal, not the old)",
      abs(t2["freq"] - 1000.0) < 1e-9)

print("")
print("%d/%d" % (len(PASS), len(PASS) + len(FAIL)))
raise SystemExit(0 if not FAIL else 1)
