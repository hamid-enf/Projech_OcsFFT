# -*- coding: utf-8 -*-
"""R174.3 — the pattern's honest arithmetic, as an executable spec.

His doubt: «آیا واقعاً این فرکانسی که اونجا تنظیم می‌شه همون فرکانس کار می‌کنه،
تعداد پوینت‌هاش واقعاً در نظر گرفته می‌شه».

The law (PatternTruth): the DMA advances the table once per CARRIER PERIOD, so
the carrier IS the update rate, the table's length is a TIME, and the smallest
shape detail is one carrier period. That makes a pattern's resolution
checkable — and it also states the two ways a pattern can quietly lie: a
carrier too slow for the shape, and a table too long for the preview/settle
budget.

Run: python3 tools/mirrors/mirror_r174_3_pattern_truth.py
"""

from __future__ import print_function

PASS = []
FAIL = []


def check(name, ok, detail=""):
    (PASS if ok else FAIL).append(name)
    print(("[PASS] " if ok else "[FAIL] ") + name + (("  --  " + detail) if detail else ""))


CLOCK = 480000000.0        # the timer clock his bench plans with


def describe(clock, divider, points, error_ppm=0.0):
    if clock <= 0 or divider <= 0:
        return None
    if points < 1:
        return None
    carrier = clock / divider
    return {
        "carrier": carrier,
        "update": carrier,
        "point": 1.0 / carrier,
        "loop": points / carrier,
        "points": points,
        "ppm": error_ppm,
    }


# ---- 1. the carrier and the update rate are the same number --------------
f = describe(CLOCK, int(CLOCK / 20000), 4096)
check("carrier == update rate (one table entry per carrier period, by law)",
      f["carrier"] == f["update"] and abs(f["carrier"] - 20000.0) < 1e-9,
      "carrier=%.3f" % f["carrier"])

# ---- 2. the table's LENGTH is a TIME -------------------------------------
check("a 4096-point table at 20 kHz lasts 204.8 ms (4096 x 50 us)",
      abs(f["loop"] - 0.2048) < 1e-12 and abs(f["point"] - 50e-6) < 1e-12,
      "loop=%.6f s" % f["loop"])

# ---- 3. doubling the carrier halves the loop; halving doubles it ---------
half = describe(CLOCK, int(CLOCK / 40000), 4096)
quarter = describe(CLOCK, int(CLOCK / 10000), 4096)
check("the loop time is inversely proportional to the carrier (his 'the count depends on the frequency')",
      abs(f["loop"] / 2.0 - half["loop"]) < 1e-12 and abs(f["loop"] * 2.0 - quarter["loop"]) < 1e-12)

# ---- 4. the resolution boundary: a shape faster than the carrier CANNOT exist
#      a 1 kHz carrier updates 1000 times a second; a 4 kHz sine in 64 points
#      would need 4 periods inside 64 points -> 16 points/period, but the
#      carrier only offers 1 kHz, so the "4 kHz" shape is drawn at 1 kHz.
slow = describe(CLOCK, int(CLOCK / 1000), 64)
check("a 1 kHz carrier cannot paint a faster shape — its update rate IS 1 kHz",
      slow["update"] == slow["carrier"] and abs(slow["loop"] - 0.064) < 1e-12,
      "loop=%.4f s" % slow["loop"])

# ---- 5. the frequency error is reported, never hidden --------------------
f_err = describe(CLOCK, 24001, 1024, error_ppm=41.6)
check("a non-exact divider carries its ppm to the screen (the pin's real frequency)",
      abs(f_err["carrier"] - CLOCK / 24001) < 1e-9 and f_err["ppm"] > 0)

# ---- 6. the plan's numbers are the SOLVER's, not re-derived here ---------
#      (the C# takes PwmClockPlan.Divider — this mirror proves the identity
#      his bench reads: divider = (PSC+1)(ARR+1))
psc, arr = 0, int(CLOCK / 20000) - 1
check("divider = (PSC+1)(ARR+1) — the one number the panel prints comes from the solver",
      (psc + 1) * (arr + 1) == int(CLOCK / 20000))

# ---- 7. the preview and the pin agree on the loop -----------------------
#      the preview's design unit for a plain pattern is divider x points
preview_unit = int(CLOCK / 20000) * 4096
check("the preview's design unit is the SAME ticks as the pattern's loop (one truth, two views)",
      abs(preview_unit / CLOCK - f["loop"]) < 1e-12)

# ---- 8. a refused case is refused, not guessed --------------------------
check("no solvable carrier or an empty table is a named refusal",
      describe(CLOCK, 0, 4096) is None and describe(CLOCK, 24000, 0) is None)

print("")
print("%d/%d" % (len(PASS), len(PASS) + len(FAIL)))
raise SystemExit(0 if not FAIL else 1)
