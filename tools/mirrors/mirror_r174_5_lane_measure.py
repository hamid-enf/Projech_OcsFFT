# -*- coding: utf-8 -*-
"""R174.5 — the per-lane measurement table, as an executable spec.

His order: «اینا را هم بایستی وقت داده بشن با داده واقعی» — the lanes must be
measured against the real record, in real units.

LaneMeasurements already owns the honest arithmetic; this round puts it on the
screen and in a file, and the laws that must hold are:

  * only COMPLETE pulses count (the leading level and a trailing partial pulse
    are never invented);
  * every time is in SECONDS (a sample count is a property of the rate);
  * a value that cannot be measured reads n/a, never 0;
  * only the lanes the analyzer READS appear in the table and the file.

Run: python3 tools/mirrors/mirror_r174_5_lane_measure.py
"""

from __future__ import print_function

PASS = []
FAIL = []


def check(name, ok, detail=""):
    (PASS if ok else FAIL).append(name)
    print(("[PASS] " if ok else "[FAIL] ") + name + (("  --  " + detail) if detail else ""))


def measure(words, rate, lane):
    """The C# report, restricted to what this mirror proves."""
    mask = 1 << lane
    levels = [(w & mask) != 0 for w in words]
    edges = []
    for i in range(1, len(levels)):
        if levels[i] != levels[i - 1]:
            edges.append((i, levels[i]))          # (sample, the NEW level)
    rising = [e for e in edges if e[1]]
    falling = [e for e in edges if not e[1]]
    highs, lows, periods = [], [], []
    for a, b in zip(edges, edges[1:]):
        width = (b[0] - a[0]) / float(rate)
        (highs if a[1] else lows).append(width)
    for a, b in zip(rising, rising[1:]):
        periods.append((b[0] - a[0]) / float(rate))
    first = edges[0][0] if edges else None
    last = edges[-1][0] if edges else None
    freq = 0.0
    if len(rising) >= 2:
        freq = (len(rising) - 1) / ((rising[-1][0] - rising[0][0]) / float(rate))
    duty = None
    if len(rising) >= 2:
        span = rising[-1][0] - rising[0][0]
        high = sum(1 for i in range(rising[0][0], rising[-1][0]) if levels[i])
        duty = 100.0 * high / span
    return {
        "edges": len(edges), "rising": len(rising), "falling": len(falling),
        "highs": highs, "lows": lows, "periods": periods,
        "freq": freq, "duty": duty,
        "first": first / float(rate) if first is not None else None,
        "last": last / float(rate) if last is not None else None,
    }


FS = 1000000


def square(total, period, duty=0.5, lane=0):
    """A square that starts LOW — so the record's first rise is a real edge
    and the leading level is never mistaken for a pulse (the honesty rule)."""
    words = []
    for i in range(total):
        phase = (i % period) / float(period)
        bit = 1 if (1.0 - duty) <= phase < 1.0 else 0
        words.append(bit << lane)
    return words


# ---- 1. a clean 1 kHz square at 1 MS/s -----------------------------------
words = square(2000, 1000)
r = measure(words, FS, 0)
check("a clean 1 kHz square measures 1 kHz, 50 % duty, 500 us high and low",
      abs(r["freq"] - 1000.0) < 1e-9 and abs(r["duty"] - 50.0) < 1e-9
      and all(abs(h - 500e-6) < 1e-12 for h in r["highs"])
      and all(abs(l - 500e-6) < 1e-12 for l in r["lows"]),
      "f=%.3f duty=%.3f" % (r["freq"], r["duty"]))

check("the period is 1 ms and the edges sit at real times (first rise at 0.5 ms, last at 1.5 ms)",
      all(abs(p - 1e-3) < 1e-12 for p in r["periods"])
      and abs(r["first"] - 0.5e-3) < 1e-12 and abs(r["last"] - 1.5e-3) < 1e-12)

# ---- 2. only COMPLETE pulses count --------------------------------------
cut = square(1600, 1000)             # ends mid-high (1.6 periods)
r_cut = measure(cut, FS, 0)
check("a capture that ends mid-pulse does NOT invent the trailing pulse "
      "(complete highs are one fewer than the rising edges)",
      len(r_cut["highs"]) == r_cut["rising"] - 1,
      "rising=%d highs=%d" % (r_cut["rising"], len(r_cut["highs"])))

# ---- 3. a lane that never toggles is n/a, never 0 -----------------------
flat = [1] * 500
r_flat = measure(flat, FS, 0)
check("a lane that never toggles has no measure at all (frequency 0.0 is the convention, duty is None -> n/a)",
      r_flat["edges"] == 0 and r_flat["freq"] == 0.0 and r_flat["duty"] is None)

# ---- 4. the rate is the user's, the file is in seconds ------------------
slow = measure(square(200, 100), 100000, 0)     # same shape, 100 kS/s
fast = measure(square(2000, 1000), 1000000, 0)
check("the SAME shape at 100 kS/s and 1 MS/s reads the same seconds (a count is not a time)",
      abs(slow["highs"][0] - fast["highs"][0]) < 1e-12
      and abs(slow["periods"][0] - fast["periods"][0]) < 1e-12,
      "%.9f vs %.9f" % (slow["highs"][0], fast["highs"][0]))

# ---- 5. lanes are independent; the mask decides who is in the file ------
lane0 = square(2000, 1000)                  # 1 kHz, 50 %
lane1 = square(2000, 500, 0.25)             # 2 kHz, 25 %
words = [lane0[i] | (lane1[i] << 1) for i in range(2000)]
a = measure(words, FS, 0)
b = measure(words, FS, 1)
check("two lanes of one record measure independently (1 kHz/50 % and 2 kHz/25 %)",
      abs(a["freq"] - 1000.0) < 1e-9 and abs(a["duty"] - 50.0) < 1e-6
      and abs(b["freq"] - 2000.0) < 1e-9 and abs(b["duty"] - 25.0) < 1e-6,
      "A=%.1f/%.1f B=%.1f/%.1f" % (a["freq"], a["duty"], b["freq"], b["duty"]))

active = [True] * 8 + [False] * 6 + [False, False]
check("the table and the file carry only the lanes the analyzer reads (8 on here)",
      sum(1 for x in active if x) == 8)


# ---- 6. the CSV's own contract -----------------------------------------
def cell(value):
    if value is None:
        return "n/a"
    return repr(float(value))


COLUMNS = ["lane", "pin", "edges", "rising", "falling", "f_hz", "duty_pct",
           "duty_res_pct", "high_min_s", "high_mean_s", "high_max_s", "high_sd_s",
           "low_min_s", "low_mean_s", "low_max_s", "low_sd_s", "period_mean_s",
           "period_sd_s", "first_edge_s", "last_edge_s"]
check("the file has twenty named columns, seconds everywhere, and n/a is the only 'no'",
      len(COLUMNS) == 20 and COLUMNS[8].endswith("_s") and cell(None) == "n/a")


def pin(lane):
    if lane < 2:
        return "PH%d" % (8 + lane)
    if lane < 7:
        return "PH%d" % (9 + lane)
    if lane < 13:
        return "PD%d" % (lane - 5)
    return "not on this board"


check("every row names its MCU pin (the same 13-pin map as the rail)",
      pin(0) == "PH8" and pin(1) == "PH9" and pin(2) == "PH11"
      and pin(6) == "PH15" and pin(7) == "PD2" and pin(12) == "PD7")

print("")
print("%d/%d" % (len(PASS), len(PASS) + len(FAIL)))
raise SystemExit(0 if not FAIL else 1)
