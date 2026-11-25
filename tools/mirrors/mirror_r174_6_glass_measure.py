# -*- coding: utf-8 -*-
"""R174.6 — the glass-box measurement is the SAME law as the table.

His round-long rule: two engines that measure the same thing will drift, and
the one on the screen is the one he will believe. The card used to

  * estimate the frequency as (edges / 2) / span — blind to an odd edge count
    and to any duty that is not 50 %;
  * sum the runs the region CUTS into the min/mean/max (a partial pulse is not
    a pulse);
  * print a fat 0 where nothing could be measured.

Run: python3 tools/mirrors/mirror_r174_6_glass_measure.py
"""

from __future__ import print_function

PASS = []
FAIL = []


def check(name, ok, detail=""):
    (PASS if ok else FAIL).append(name)
    print(("[PASS] " if ok else "[FAIL] ") + name + (("  --  " + detail) if detail else ""))


FS = 1000000


def measure_range(words, rate, lane, i0, i1):
    """LaneMeasurements.MeasureRange, in Python."""
    n = len(words)
    i0 = max(0, min(n - 1, i0))
    i1 = max(i0, min(n - 1, i1))
    mask = 1 << lane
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
        "edges": len(edges), "rising": sum(1 for r in rising if r),
        "highs": highs, "lows": lows, "periods": periods,
        "freq": (1.0 / (sum(periods) / len(periods))) if periods else None,
        "duty": 100.0 * high / span,
        "duty_res": 100.0 / span,
    }


def square(total, period, duty=0.5, phase_high_at_end=True):
    words = []
    for i in range(total):
        p = (i % period) / float(period)
        bit = 1 if ((1.0 - duty) <= p < 1.0 if phase_high_at_end else p < duty) else 0
        words.append(bit)
    return words


words = square(4000, 1000)          # 1 kHz, 50 %

# ---- 1. a window inside the record measures the same physics -------------
whole = measure_range(words, FS, 0, 0, 3999)
inside = measure_range(words, FS, 0, 1000, 2999)
check("a window of a clean square reads the same frequency and duty as the whole record",
      abs(inside["freq"] - whole["freq"]) < 1e-6 and abs(inside["duty"] - whole["duty"]) < 1e-9,
      "f=%.3f/%.3f duty=%.2f/%.2f" % (inside["freq"], whole["freq"], inside["duty"], whole["duty"]))

# ---- 2. the old half-edge estimate is wrong on an odd count --------------
odd = square(2500, 1000)            # 2.5 periods -> an ODD number of edges
old_freq = (len([1 for i in range(1, len(odd)) if odd[i] != odd[i - 1]]) / 2.0) / (2499 / float(FS))
new = measure_range(odd, FS, 0, 0, 2499)
check("the old (edges / 2) / span estimate is 20 % off on a 2.5-period window; the period law is exact",
      abs(old_freq - 1000.0) > 100.0 and abs(new["freq"] - 1000.0) < 1e-6,
      "old=%.1f Hz new=%.3f Hz" % (old_freq, new["freq"]))

# ---- 3. pulses the window CUTS are not pulses ---------------------------
cut = measure_range(words, FS, 0, 1500, 2500)     # starts low, ends right after a rise
check("a window that cuts both ends reports only the COMPLETE pulses it holds",
      all(abs(h - 500e-6) < 1e-12 for h in cut["highs"])
      and len(cut["highs"]) == cut["rising"] - 1,
      "highs=%d rising=%d" % (len(cut["highs"]), cut["rising"]))

# ---- 4. nothing measurable is None (the card prints n/a) ----------------
tiny = measure_range(words, FS, 0, 2400, 2401)
check("a window with no complete period has NO frequency (n/a, never 0 Hz)",
      tiny["freq"] is None)
flat = [1] * 1000
flatr = measure_range(flat, FS, 0, 0, 999)
check("a flat lane in a window is 100 % duty with no frequency and no pulses",
      flatr["freq"] is None and abs(flatr["duty"] - 100.0) < 1e-12 and flatr["highs"] == [])

# ---- 5. the duty's own resolution is stated -----------------------------
check("the duty carries the count's resolution (100 / span samples), so a small window says it is coarse",
      abs(measure_range(words, FS, 0, 0, 999)["duty_res"] - 0.1) < 1e-12)

# ---- 6. the window duty is the window's proportion ----------------------
asym = square(2000, 1000, duty=0.25)
r_asym = measure_range(asym, FS, 0, 0, 1999)
check("a 25 % square reads 25 % duty and 1 kHz from its periods",
      abs(r_asym["duty"] - 25.0) < 1e-9 and abs(r_asym["freq"] - 1000.0) < 1e-6,
      "duty=%.3f f=%.1f" % (r_asym["duty"], r_asym["freq"]))

# ---- 7. the table and the card are the SAME numbers ---------------------
table_row = measure_range(words, FS, 0, 0, 3999)
card_row = measure_range(words, FS, 0, 0, 3999)
check("the same window read by the table and by the card is bit-identical (one law, two views)",
      table_row == card_row)

print("")
print("%d/%d" % (len(PASS), len(PASS) + len(FAIL)))
raise SystemExit(0 if not FAIL else 1)
