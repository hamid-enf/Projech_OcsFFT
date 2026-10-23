# -*- coding: utf-8 -*-
"""R174.1 — the executable spec of the round that came from his bench:

  1. the preview must NEVER append an unsorted series (his popup:
     "Data has been Appended to a DataSeries which is unsorted in the
     X-Direction"), and its window must be exactly `periods` copies of the
     design unit whatever the carrier frequency is;
  2. the Logic Analyzer's live record must FOLLOW the newest sample (the
     window advances, the signal does not crawl under a fixed axis), must
     stand still the moment the user pans/zooms, must return to the live edge
     on End, and its depth must be the user's number — the old code armed the
     board's whole budget and every run lasted the same 32 ms.

Run: python3 tools/mirrors/mirror_r174_1_preview_and_live.py
"""

from __future__ import print_function

import math

PASS = []
FAIL = []


def check(name, ok, detail=""):
    (PASS if ok else FAIL).append(name)
    print(("[PASS] " if ok else "[FAIL] ") + name + (("  --  " + detail) if detail else ""))


# ---------------------------------------------------------------------------
# 1. THE PREVIEW WINDOW (PreviewDensity.DesignUnit + the window law)
# ---------------------------------------------------------------------------
CLOCK_HZ = 480000000      # any timer clock: the law is in TICKS
CEILING = 4000000
MAX_POINTS = 131072


def lcm(a, b):
    if a == 0:
        return b
    if b == 0:
        return a
    return abs(a // math.gcd(a, b) * b)


def design_unit(loops, carriers, ceiling=CEILING):
    unit = 0
    for v in loops:
        if v > 0:
            unit = v if unit == 0 else lcm(unit, int(v))
    for v in carriers:
        if v > 0:
            unit = v if unit == 0 else lcm(unit, int(v))
    if unit <= 0:
        return 0, False
    if unit > ceiling:
        return 0, False
    return unit, True


def step_for(window, fastest):
    span = window if window > 0 else 1
    fastest = fastest if fastest > 0 else span
    step = max(1, int(round(fastest / 16.0)))
    while span // step > MAX_POINTS:
        step *= 2
    return step


def count_for(window, step):
    return max(2, int(math.ceil(float(window) / step)))


def new_window(divider, table_len, periods, other_dividers=()):
    """The R174.1 law: unit = loops' LCM then the carriers' LCM, with the
    ceiling being the SAMPLE budget (MaxPoints x the full-resolution step),
    not a flat tick count."""
    loop = divider * table_len
    dividers = [divider] + list(other_dividers)
    fastest = min(dividers)
    ceiling = MAX_POINTS * max(1, int(round(fastest / 16.0)))
    unit, whole = design_unit([loop], dividers, ceiling)
    if not whole:
        unit = fastest
    return unit * periods, loop, whole


def old_window(divider, table_len, periods, other_dividers=()):
    """The R173 law: the carriers' LCM x periods, then stretched UP to whole
    loops. This is the code his build ran."""
    unit, _ = design_unit([], [divider] + list(other_dividers))
    span = unit * periods
    loop = divider * table_len
    return loop * int(math.ceil(float(span) / loop)), loop


# every frequency he named, three table lengths, every periods value
frequencies = (1000, 20000, 40000, 200000)
tables = (8, 64, 4096)
periods_set = (1, 2, 4, 8, 16)

bad = []
for hz in frequencies:
    divider = int(round(CLOCK_HZ / float(hz)))
    for table in tables:
        for periods in periods_set:
            window, loop, whole = new_window(divider, table, periods)
            drawn = window / float(loop)
            if not whole or abs(drawn - periods) > 1e-9:
                bad.append((hz, table, periods, drawn))
check("preview: the window is EXACTLY `periods` design units for 1 kHz .. 200 kHz, "
      "tables 8/64/4096 and periods 1/2/4/8/16", not bad, str(bad[:3]))

# 1 and 2 can never be the same picture
same = []
for hz in frequencies:
    divider = int(round(CLOCK_HZ / float(hz)))
    for table in tables:
        w1, _l1, _a = new_window(divider, table, 1)
        w2, _l2, _b = new_window(divider, table, 2)
        if w1 == w2:
            same.append((hz, table))
check("preview: periods 1 and 2 are two different windows at every configured frequency",
      not same, str(same[:3]))

marks = [new_window(480000000 // 20000, 64, p)[0] // (480000000 // 20000 * 64) - 1 for p in periods_set]
check("preview: the dashed loop marks are periods-1 (0/1/3/7/15)",
      marks == [0, 1, 3, 7, 15], str(marks))

# the old law, for the record: it collapsed
collapsed = []
for hz in frequencies:
    divider = int(round(CLOCK_HZ / float(hz)))
    for table in (64, 4096):
        w1, _ = old_window(divider, table, 1)
        w2, _ = old_window(divider, table, 2)
        if w1 == w2:
            collapsed.append((hz, table))
check("old law (R173, his build): periods 1 and 2 gave the IDENTICAL window "
      "(the reported 'nothing changes')", bool(collapsed), str(collapsed[:3]))

old_counts = [int(round(old_window(480000000 // 20000, 4096, p)[0] /
                        float(old_window(480000000 // 20000, 4096, p)[1]))) for p in periods_set]
new_counts = [int(round(new_window(480000000 // 20000, 4096, p)[0] /
                        float(new_window(480000000 // 20000, 4096, p)[1]))) for p in periods_set]
check("new law draws 1/2/4/8/16 loops where the old one collapsed to a single loop",
      new_counts == [1, 2, 4, 8, 16] and old_counts == [1, 1, 1, 1, 1],
      "old=" + str(old_counts) + " new=" + str(new_counts))

# the sample grid stays inside the payload ceiling and still ends ON the window
grid = []
for hz in frequencies:
    divider = int(round(CLOCK_HZ / float(hz)))
    for table in tables:
        for periods in periods_set:
            window, _loop, _w = new_window(divider, table, periods)
            step = step_for(window, divider)
            n = count_for(window, step)
            grid.append((n <= MAX_POINTS, n >= 2, (n - 1) * step <= window))
check("preview: the integer sample grid never exceeds 131 072 points and never runs past the window",
      all(all(t) for t in grid))

# ---------------------------------------------------------------------------
# 2. THE POOLED EMIT (the crash), in the chart's own arithmetic
# ---------------------------------------------------------------------------
def pooled_old(w0, n, blocks):
    xs = []
    for c in range(blocks):
        s = w0 + c * (n - w0) // blocks
        e = max(s + 1, w0 + (c + 1) * (n - w0) // blocks)
        xs.extend([s, s, min(e, n)])          # the R174 end: min(e,n) -- one past the end
    xs.append(n - 1)
    return xs


def pooled_new(w0, n, blocks):
    xs = []
    for c in range(blocks):
        s = w0 + c * (n - w0) // blocks
        e = max(s + 1, w0 + (c + 1) * (n - w0) // blocks)
        e_end = max(s, min(e, n) - 1)
        xs.extend([s, s, e_end])
    xs.append(n - 1)
    return xs


def monotonic(xs):
    return all(xs[i] >= xs[i - 1] for i in range(1, len(xs)))


ranges = [(0, 4096, 1024), (0, 65536, 2048), (1000, 65536, 4001), (7, 300, 11)]
old_bad = [r for r in ranges if not monotonic(pooled_old(*r))]
new_bad = [r for r in ranges if not monotonic(pooled_new(*r))]
check("pooled emit: the OLD block end (min(e,n)) appended PAST the end anchor — "
      "his SciChart unsorted crash", len(old_bad) == len(ranges), str(old_bad[:2]))
check("pooled emit: the NEW block end (min(e,n)-1) is non-decreasing for every range "
      "and ends exactly on w1-1", not new_bad and all(pooled_new(*r)[-1] == r[1] - 1 for r in ranges))


def emit_guard(xs):
    out = []
    for x in xs:
        if out and x < out[-1]:
            x = out[-1]
        out.append(x)
    return out


check("the emit guard clamps any future stray x instead of letting SciChart throw",
      monotonic(emit_guard(pooled_old(0, 4096, 1024))))


# ---------------------------------------------------------------------------
# 3. THE LIVE RECORD (depth, follow, pause, End)
# ---------------------------------------------------------------------------
def live_chunk(requested, depth_max):
    chunk = requested if requested > 0 else 24576
    if depth_max > 0 and chunk > depth_max:
        chunk = depth_max
    chunk = max(512, min(262144, chunk))
    return chunk


def seconds(samples, rate):
    return samples / float(rate)


RATE = 1000000
durations = [seconds(live_chunk(d, 24576), RATE) for d in (1000, 10000, 100000)]
check("live: the depth combo now decides the chunk (1k/10k/100k -> 1/10/24.576 ms, not a constant)",
      abs(durations[0] - 0.001) < 1e-9 and abs(durations[1] - 0.010) < 1e-9
      and abs(durations[2] - 0.024576) < 1e-9, str(durations))
check("live: his 32 ms was the OLD fixed tail — 32 768 samples at 1 MS/s",
      abs(seconds(32768, RATE) - 0.032768) < 1e-12
      and seconds(live_chunk(10000, 24576), RATE) != seconds(32768, RATE))
check("live: a requested depth past the board's budget is the board's number, said out loud",
      live_chunk(100000, 24576) == 24576)


def follow_edges(samples_seq, window, follow):
    """The axis' right edge across a live run: it rides the newest sample
    while following, and stays where the user left it when not."""
    edges = []
    frozen = None
    for count in samples_seq:
        if follow:
            edges.append(count / float(RATE))
        else:
            if frozen is None:
                frozen = count / float(RATE)
            edges.append(frozen)
    return edges


growing = [10000, 20000, 30000, 40000]
followed = follow_edges(growing, 0.01, True)
held = follow_edges(growing, 0.01, False)
check("live: following advances the right edge with every record (10 -> 40 ms)",
      followed[0] == 0.01 and followed[-1] == 0.04)
check("live: after the user pans the edge STANDS STILL while the record grows",
      len(set(held)) == 1 and held[0] == 0.01)


def end_returns(count, window):
    return count / float(RATE)


check("live: End puts the view back on the newest sample (his exact ask)",
      end_returns(40000, 0.01) == 0.04)


print("")
print("%d/%d" % (len(PASS), len(PASS) + len(FAIL)))
raise SystemExit(0 if not FAIL else 1)
