# -*- coding: utf-8 -*-
"""R174.2 — the per-lane NOISE FILTER (his order), as an executable spec.

His words: a lane may declare a width; a pulse narrower than that width is
noise and must not be "seen" — the drawn line stays one continuous level. Two
honesty laws ride with it: the filter never SHIFTS a real edge (no timing
bias), and a width of 0 is OFF byte for byte.

Run: python3 tools/mirrors/mirror_r174_2_lane_filter.py
"""

from __future__ import print_function

PASS = []
FAIL = []


def check(name, ok, detail=""):
    (PASS if ok else FAIL).append(name)
    print(("[PASS] " if ok else "[FAIL] ") + name + (("  --  " + detail) if detail else ""))


def samples_for(us, rate):
    if rate <= 0 or us <= 0:
        return 0
    return max(1, int(us * 1e-6 * rate))


def apply_filter(words, lanes, mins):
    """The C# law, byte for byte (see LogicFilter.Apply)."""
    words = list(words)
    if not any(m > 1 for m in mins):
        return words, 0
    out = list(words)
    suppressed = 0
    n = len(words)
    for lane in range(min(lanes, len(mins))):
        m = mins[lane]
        if m <= 1:
            continue
        level = (words[0] >> lane) & 1
        pending_start = -1
        pending = 0
        for i in range(1, n):
            s = (words[i] >> lane) & 1
            if s == level:
                if pending > 0:
                    suppressed += 1
                    pending = 0
                    pending_start = -1
                continue
            if pending == 0:
                pending_start = i
            pending += 1
            if pending >= m:
                for k in range(pending_start, i + 1):
                    if s:
                        out[k] |= (1 << lane)
                    else:
                        out[k] &= ~(1 << lane)
                level = s
                pending = 0
                pending_start = -1
            else:
                if level:
                    out[i] |= (1 << lane)
                else:
                    out[i] &= ~(1 << lane)
        if pending > 0:
            suppressed += 1
    return out, suppressed


def edges(words, lane):
    if len(words) < 2:
        return 0
    e = 0
    prev = (words[0] >> lane) & 1
    for w in words[1:]:
        lvl = (w >> lane) & 1
        if lvl != prev:
            e += 1
            prev = lvl
    return e


def lane_bits(seq, lane, total):
    return [((bit & 1) << lane) for bit in (seq + [0] * total)[:total]]


# ---- 1. a glitch narrower than the width disappears -----------------------
clean = [1] * 40 + [0] * 40 + [1] * 40
glitched = list(clean)
glitched[20] = 0            # a 1-sample dropout  (width 1)
glitched[60] = 1            # a 1-sample blip     (width 1)
words = lane_bits(glitched, 0, 120)
out, sup = apply_filter(words, 1, [4])
levels = [(w >> 0) & 1 for w in out]
check("a 1-sample glitch on a clean 40/40/40 square is absorbed (the line stays continuous)",
      levels == clean and sup == 2, "suppressed=" + str(sup))

# ---- 2. a real pulse above the width survives, UNSHIFTED ------------------
words = lane_bits([0] * 10 + [1] * 8 + [0] * 10, 0, 28)
out, _sup = apply_filter(words, 1, [4])
levels = [(w >> 0) & 1 for w in out]
check("an 8-sample pulse survives a 4-sample width and keeps BOTH of its edges exactly",
      levels == [0] * 10 + [1] * 8 + [0] * 10,
      "first high=" + str(levels.index(1)) + " last high=" + str(len(levels) - 1 - levels[::-1].index(1)))

# ---- 3. the boundary: exactly the width survives, one less does not -------
at_width = lane_bits([0] * 5 + [1] * 4 + [0] * 5, 0, 14)
below = lane_bits([0] * 5 + [1] * 3 + [0] * 5, 0, 14)
ok_at, _ = apply_filter(at_width, 1, [4])
ok_below, _ = apply_filter(below, 1, [4])
check("width 4 keeps a 4-sample pulse and swallows a 3-sample one (the law's own boundary)",
      [(w & 1) for w in ok_at] == [0, 0, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 0, 0]
      and all((w & 1) == 0 for w in ok_below))

# ---- 4. width 0 is OFF, byte for byte -------------------------------------
noisy = lane_bits([1, 0, 1, 1, 0, 0, 1, 0, 1, 1], 0, 10)
out_off, sup_off = apply_filter(noisy, 1, [0])
check("a width of 0 returns the record UNTOUCHED (the default filter is none)",
      out_off == noisy and sup_off == 0)
out_one, sup_one = apply_filter(noisy, 1, [1])
check("a width of 1 sample is also OFF (nothing can be narrower)",
      out_one == noisy and sup_one == 0)

# ---- 5. lanes are independent: his «روی فلان ورودی» -----------------------
d0 = [1] * 20
d1 = [1, 0, 1] * 6 + [1, 1]
total = 20
words = [((d0[i] & 1) << 0) | ((d1[i] & 1) << 1) for i in range(total)]
out, sup = apply_filter(words, 2, [0, 4])
check("the filter touches ONLY the lane that asked for it (D0 intact, D1 de-glitched)",
      [(w & 1) for w in out] == d0
      and all(((w >> 1) & 1) == 1 for w in out)
      and sup == 6, "suppressed=" + str(sup))

# ---- 6. the honest numbers: what the panel says ---------------------------
noisy = [1, 1, 0, 0, 1, 1, 1, 1, 0, 1, 1, 0, 0, 0, 1, 1]
words = lane_bits(noisy, 0, len(noisy))
raw_edges = edges(words, 0)
out, sup = apply_filter(words, 1, [3])
filtered_edges = edges(out, 0)
check("the edge count FALLS (his «نویز الکی نبینم») and the panel can state both numbers",
      filtered_edges < raw_edges, "raw=" + str(raw_edges) + " filtered=" + str(filtered_edges))

# ---- 7. the width comes from the panel's microseconds --------------------
check("the panel's unit: 10 µs at 1 MS/s is 10 samples; 0.4 µs is still 1; 0 is off",
      samples_for(10, 1000000) == 10 and samples_for(0.4, 1000000) == 1
      and samples_for(0, 1000000) == 0 and samples_for(2, 250000) == 1)

# ---- 8. a long noisy record: the filter cannot change its length, ever ---
import random
random.seed(1742)
long_words = [random.getrandbits(4) for _ in range(5000)]
out, sup = apply_filter(long_words, 4, [3, 0, 0, 0])
check("5000 random samples: the record's LENGTH never changes and D0's edges only fall",
      # R594 audit: a third clause here read
      #   all(out[i] == long_words[i] for i in range(len(out)) if False)
      # -- `if False` empties the comprehension, so all() was vacuously
      # true and the clause asserted nothing. It was also the WRONG law:
      # D0 is the filtered lane, so its words are SUPPOSED to differ.
      # The two real clauses stand, and lanes 1..3 are checked below.
      len(out) == len(long_words) and edges(out, 0) <= edges(long_words, 0), "")

# lanes 1..3 untouched in that same record
untouched = all(((out[i] >> l) & 1) == ((long_words[i] >> l) & 1)
                for i in range(len(out)) for l in (1, 2, 3))
check("…and the three lanes that did not ask keep every sample exactly", untouched)

print("")
print("%d/%d" % (len(PASS), len(PASS) + len(FAIL)))
raise SystemExit(0 if not FAIL else 1)
