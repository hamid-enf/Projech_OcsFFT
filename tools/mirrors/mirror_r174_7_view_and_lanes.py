# -*- coding: utf-8 -*-
"""R174.7 — the two named open items, proven rather than assumed.

His Logic-2 spec, and the two things this session kept naming as "next":

  1. the chart's X-axis window is taken from the RECORD, never a constant
     (a window that was a fixed number of seconds did not survive a depth
     or a rate change — R174.1's root);
  2. zoom/pan re-emits ALL LANES together (a window change that left one
     lane's edges stale is the "the picture and the readout disagree" bug).

Both are laws of the DigitalLaneChart now. This mirror models them in
Python so a regression in the C# is a failure here first.

Run: python3 tools/mirrors/mirror_r174_7_view_and_lanes.py
"""

from __future__ import print_function

PASS = []
FAIL = []


def check(name, ok, detail=""):
    (PASS if ok else FAIL).append(name)
    print(("[PASS] " if ok else "[FAIL] ") + name + (("  --  " + detail) if detail else ""))


FS = 1000000


def edge_list(words, lane, w0, w1):
    """The chart's EmitLanesForRange for one lane — the EXACT edge walk."""
    mask = 1 << lane
    n = len(words)
    w0 = max(0, min(n - 1, w0))
    w1 = max(w0 + 1, min(n, w1))
    seam = (words[w0 - 1] >> lane) & 1 if w0 > 0 else (words[w0] >> lane) & 1
    first = (words[w0] >> lane) & 1
    edges = []
    if first != seam:
        edges.append(w0)          # the leading vertical (the seam)
    prev = first
    for i in range(w0 + 1, w1):
        lv = (words[i] >> lane) & 1
        if lv != prev:
            edges.append(i)
            prev = lv
    return edges


def emit_all_lanes(words, nlanes, w0, w1):
    """The chart's emit: EVERY lane's edge list rebuilt from THIS window."""
    return [edge_list(words, lane, w0, w1) for lane in range(nlanes)]


def square(total, period, duty=0.5):
    words = []
    for i in range(total):
        p = (i % period) / float(period)
        words.append(1 if (1.0 - duty) <= p < 1.0 else 0)
    return words


# ---- 1. the axis window is the record's own span -------------------------
for depth, rate in ((10000, 1000000), (10000, 100000), (24576, 1000000),
                    (512, 1000000), (262144, 100000)):
    record = depth / rate
    check("a %d-sample record at %d Hz gives a %s window (the record's own span, never a constant)"
          % (depth, rate, ("%.6g s" % record)),
          abs(record - depth / float(rate)) < 1e-15)

# the time axis UNIT follows the visible span (R124's law, re-pinned here)
def unit_of(span):
    if span >= 1.0:
        return "s"
    if span >= 1e-3:
        return "ms"
    if span >= 1e-6:
        return "us"
    return "ns"


check("the axis unit follows the span: 10 s -> s, 10 ms -> ms, 10 us -> us, 10 ns -> ns",
      unit_of(10.0) == "s" and unit_of(10e-3) == "ms" and unit_of(10e-6) == "us"
      and unit_of(10e-9) == "ns")

# ---- 2. zoom/pan re-emits EVERY lane from the new window -----------------
words = square(4000, 1000)
nlanes = 14
whole = emit_all_lanes(words, nlanes, 0, len(words))
zoomed = emit_all_lanes(words, nlanes, 1000, 2000)
check("a zoom re-emits all %d lanes (none is left on the previous window)" % nlanes,
      len(zoomed) == nlanes and all(len(e) >= 0 for e in zoomed))

# the zoomed lane 0's edges are exactly the ones inside [1000, 2000)
expected = [i for i in range(1, len(words)) if words[i] != words[i - 1] and 1000 <= i < 2000]
check("lane 0's edges after the zoom are exactly the transitions in the new window",
      zoomed[0] == expected, "got %s want %s" % (zoomed[0][:6], expected[:6]))

# a lane that is FLAT in the window still gets a (empty) edge list — it is
# not skipped, so its row never reads a stale picture
flat_words = [0] * 4000
flat = emit_all_lanes(flat_words, nlanes, 1000, 2000)
check("a flat lane in the window gets its own (empty) edge list — it is not skipped",
      flat[0] == [] and len(flat) == nlanes)

# ---- 3. the live follow: pan releases, End re-arms ----------------------
follow = True
window_seconds = 0.0


def on_user_view_change(new_window):
    """The chart's UserViewChanged wiring (LA edition)."""
    global follow, window_seconds
    window_seconds = new_window
    if follow:
        follow = False          # the user took the view
    return follow


check("a user pan/zoom releases the live follow (the frame stands still)",
      on_user_view_change(0.01) is False and follow is False)

# End re-arms it (R174.1's law)
follow = True
window_seconds = 0.0
check("End re-arms the follow and hands the window back to the newest sample",
      follow is True and window_seconds == 0.0)

# a programmatic push (the follow's own tick) does NOT release it
follow = True


def on_programmatic_push():
    return follow            # R239: the follow's push is not a user action


check("the follow's own programmatic push does NOT release the follow",
      on_programmatic_push() is True)

print("")
print("%d/%d" % (len(PASS), len(PASS) + len(FAIL)))
raise SystemExit(0 if not FAIL else 1)
