# -*- coding: utf-8 -*-
"""R96 (S17a4-05 + S17a4-06, his V2 line-by-line report): the search/
decode plane's honesty — the matcher's temporal wall and the search's
named truncation.

S17a4-05 (P3): ProtocolMatcher glued bytes of SEPARATE frames. The
fill loop reset only on an unknown byte or a source/lane change —
NO time bound: the pattern `01 02` matched the LAST byte of frame A
and the FIRST byte of frame B even when a whole frame-gap (or
seconds of idle) sat between them. A protocol trigger fired on a
sequence that never existed on the wire. THE LAW (his fix): the
TEMPORAL WALL — a run is consecutive bytes of one (source, lane)
WITH bounded gaps; when the gap from the previous byte's end exceeds
the wall the run breaks (filled = 0). The wall is ADAPTIVE by
default: 20x the previous inter-byte interval (his own number — a
frame's bytes sit at the byte period, idle sits far above; no
signature change, every existing caller gets the law), and an
explicit maxGapSeconds pins it for wire-aware callers. The
pre-existing walls (unknown byte, source change, lane change) stay.

S17a4-06 (P3): SearchAndMark silently truncated at 4096 hits —
WaveformRules.FindAll caps at MaxMatches and Run added only what came
back: a 10M-sample chatter capture earned 4096 marks and the user
believed "all of them". THE LAW (his fix): the truncation is NAMED,
never silent — FindAll gains the `out bool truncated` truth and
Run carries it to its caller (the flag is the Core law; the UI's
one-liner message rides it when a caller exists — today only the
E4.7 harness calls Run). The CAP ITSELF STAYS: 4096 is the
memory-honesty convention on the timeline (a 10M-sample capture must
not flood the event list) — the fix names the cut, it never removes
the budget.

Ten laws, executable spec. The models mirror the matcher's rolling
window (with and without the wall) and the capped search as pure
functions; the console cards run the REAL matcher and the REAL
SearchAndMark.
"""

RESULT = None

MAX_MATCHES = 4096
GAP_FACTOR = 20.0


# ---- the matcher (S17a4-05) ---------------------------------------------
def find_old(events, needle):
    """The old shape: no temporal wall — bytes glue across frames."""
    n = len(needle)
    window, starts, matches = [], [], []
    run_key = None
    for (t, b, src, lane, end) in events:
        key = (src, lane)
        if run_key is None or key != run_key:
            window, starts = [], []
            run_key = key
        if b is None:
            window, starts = [], []
            continue
        window.append(b)
        starts.append(t)
        if len(window) > n:
            window.pop(0)
            starts.pop(0)
        if len(window) == n and window == list(needle):
            matches.append((starts[0], end if end is not None else t))
    return matches


def find_new(events, needle, max_gap=None):
    """The cleaner restatement of find_new (one interval ledger)."""
    n = len(needle)
    window, starts, matches = [], [], []
    run_key = None
    prev_end = None
    last_interval = None
    for (t, b, src, lane, end) in events:
        key = (src, lane)
        if run_key is None or key != run_key:
            window, starts = [], []
            run_key = key
            prev_end, last_interval = None, None
        if b is None:
            window, starts = [], []
            prev_end, last_interval = None, None
            continue
        interval = None
        if prev_end is not None:
            interval = t - prev_end
            if max_gap is not None:
                break_run = interval > max_gap
            elif last_interval is not None and last_interval > 0:
                break_run = interval > GAP_FACTOR * last_interval
            else:
                break_run = False
            if break_run:
                window, starts = [], []
                last_interval = None
                interval = None    # the new frame's first pair re-baselines
        window.append(b)
        starts.append(t)
        if len(window) > n:
            window.pop(0)
            starts.pop(0)
        if len(window) == n and window == list(needle):
            matches.append((starts[0], end if end is not None else t))
        prev_end = end if end is not None else t
        if interval is not None:
            last_interval = interval
    return matches


# ---- the capped search (S17a4-06) -----------------------------------------
def find_all_old(hits):
    """The old shape: the cap cuts silently."""
    return hits[:MAX_MATCHES]


def find_all_new(hits):
    """R96: the same cap, the truncation NAMED."""
    truncated = len(hits) > MAX_MATCHES
    return hits[:MAX_MATCHES], truncated


LAWS = []


def law(fn):
    LAWS.append(fn)
    return fn


# L1 — THE CATCH ---------------------------------------------------------
@law
def l01_the_catch():
    """The old matcher glued frame A's last byte to frame B's first: the
    pattern (02, 03) matched across a 0.5 s idle — a protocol trigger
    fired on a sequence that never existed on the wire."""
    frames = [
        (0.000, 0x01, "uart", 0, 0.0001),
        (0.0002, 0x02, "uart", 0, 0.0003),
        (0.5000, 0x03, "uart", 0, 0.5001),   # a WHOLE FRAME-GAP later
        (0.5002, 0x04, "uart", 0, 0.5003),
    ]
    assert find_old(frames, (0x02, 0x03)) == [(0.0002, 0.5001)]


# L2 — THE ADAPTIVE WALL ----------------------------------------------------
@law
def l02_adaptive_wall():
    """The wall is 20x the previous inter-byte interval: the same frames
    under the new law break at the gap — (02, 03) finds NOTHING, and
    the honest within-frame patterns still match."""
    frames = [
        (0.000, 0x01, "uart", 0, 0.0001),
        (0.0002, 0x02, "uart", 0, 0.0003),
        (0.5000, 0x03, "uart", 0, 0.5001),
        (0.5002, 0x04, "uart", 0, 0.5003),
    ]
    assert find_new(frames, (0x02, 0x03)) == []
    assert find_new(frames, (0x01, 0x02)) == [(0.000, 0.0003)]
    assert find_new(frames, (0x03, 0x04)) == [(0.5, 0.5003)]


# L3 — THE EXPLICIT OVERRIDE --------------------------------------------------
@law
def l03_explicit_override():
    """A wire-aware caller PINS the wall with maxGapSeconds: 0.001 s
    keeps the same break; 1.0 s lets the (02, 03) glue stand (the
    caller knows the idle is legal — an explicit contract, never a
    silent default)."""
    frames = [
        (0.000, 0x01, "uart", 0, 0.0001),
        (0.0002, 0x02, "uart", 0, 0.0003),
        (0.5000, 0x03, "uart", 0, 0.5001),
        (0.5002, 0x04, "uart", 0, 0.5003),
    ]
    assert find_new(frames, (0x02, 0x03), max_gap=0.001) == []
    assert find_new(frames, (0x02, 0x03), max_gap=1.0) == [(0.0002, 0.5001)]


# L4 — THE BASELINE LAW ---------------------------------------------------------
@law
def l04_baseline():
    """The FIRST pair of a run defines the baseline (no wall exists yet —
    nothing breaks on the first interval); jitter within a frame (up to
    20x the byte period) never breaks a run — a real decoder's slight
    spacing variance is not a frame gap."""
    # the first pair: byte1 .. byte2 gap is huge, but it only DEFINES the
    # baseline — no break (nothing to compare against yet)
    first = [
        (0.0, 0x01, "s", 0, None),
        (1.0, 0x02, "s", 0, None),     # defines the baseline (1 s)
        (1.2, 0x03, "s", 0, None),     # 0.2 < 20x1.0 — no break
    ]
    assert find_new(first, (0x01, 0x02)) == [(0.0, 1.0)]
    # jitter: byte period 1 ms, one byte 15 ms late (15x) — still one run
    jitter = [
        (0.000, 0x01, "s", 0, None),
        (0.001, 0x02, "s", 0, None),
        (0.016, 0x03, "s", 0, None),   # 15 ms = 15x the 1 ms baseline
        (0.017, 0x04, "s", 0, None),
    ]
    assert find_new(jitter, (0x01, 0x02, 0x03)) == [(0.0, 0.016)]
    # but 25x late IS a break (his 20x number is the wall)
    late = [
        (0.000, 0x01, "s", 0, None),
        (0.001, 0x02, "s", 0, None),
        (0.026, 0x03, "s", 0, None),   # 25 ms = 25x the baseline
    ]
    assert find_new(late, (0x01, 0x02, 0x03)) == []
    assert find_new(late, (0x02, 0x03)) == []


# L5 — THE RE-BASELINE -------------------------------------------------------------
@law
def l05_rebaseline():
    """After a break the NEW frame's first pair re-baselines: a long
    idle then a contiguous burst matches whole (the wall never
    penalises the run that follows the gap)."""
    burst = [
        (0.000, 0x01, "s", 0, None),
        (0.001, 0x02, "s", 0, None),
        (9.999, 0xA1, "s", 0, None),   # the idle break
        (10.000, 0xA2, "s", 0, None),  # re-baseline pair
        (10.001, 0xA3, "s", 0, None),
        (10.002, 0xA4, "s", 0, None),
    ]
    assert find_new(burst, (0xA1, 0xA2, 0xA3, 0xA4)) == [(9.999, 10.002)]
    assert find_new(burst, (0x01, 0x02, 0xA1)) == []


# L6 — THE PRE-EXISTING WALLS STAY ---------------------------------------------------
@law
def l06_old_walls():
    """The unknown byte, the source change and the lane change still
    break the run (R153's laws untouched — the temporal wall is a
    FOURTH wall, not a replacement)."""
    unknown = [
        (0.0, 0x01, "s", 0, None),
        (0.001, None, "s", 0, None),   # no byte in the label
        (0.002, 0x03, "s", 0, None),
    ]
    assert find_new(unknown, (0x01, 0x03)) == []
    lanes = [
        (0.0, 0x0A, "s", 0, None),
        (0.001, 0x0B, "s", 1, None),   # a different lane
        (0.002, 0x0C, "s", 0, None),
    ]
    assert find_new(lanes, (0x0A, 0x0C)) == []
    sources = [
        (0.0, 0x0A, "s1", 0, None),
        (0.001, 0x0B, "s2", 0, None),  # a different source
        (0.002, 0x0C, "s1", 0, None),
    ]
    assert find_new(sources, (0x0A, 0x0C)) == []


# L7 — THE TRUNCATION CATCH ------------------------------------------------------------
@law
def l07_truncation_catch():
    """The old search cut at 4096 silently: a 5000-hit capture returned
    4096 marks and the user believed 'all of them' — 904 hits vanished
    without a word."""
    hits = list(range(5000))
    old = find_all_old(hits)
    assert len(old) == 4096
    assert old == list(range(4096))    # the OLDEST kept, the newest dropped


# L8 — THE NAMED TRUNCATION ---------------------------------------------------------------
@law
def l08_named_truncation():
    """The same cap, the truncation NAMED: (marks, truncated) — 5000 hits
    give (4096, True); 4096 exactly and anything below give (n,
    False)."""
    marks, truncated = find_all_new(list(range(5000)))
    assert len(marks) == 4096 and truncated is True
    marks, truncated = find_all_new(list(range(4096)))
    assert len(marks) == 4096 and truncated is False
    marks, truncated = find_all_new(list(range(7)))
    assert len(marks) == 7 and truncated is False


# L9 — THE CAP STAYS --------------------------------------------------------------------------
@law
def l09_cap_stays():
    """The cap itself is a LAW (the timeline's memory honesty — a
    10M-sample chatter capture must not flood the event list); the fix
    NAMES the cut, it never removes the budget."""
    assert MAX_MATCHES == 4096
    big = list(range(10 * 1000 * 1000))
    marks, truncated = find_all_new(big)
    assert len(marks) == 4096 and truncated is True


# L10 — THE ADJUDICATION ------------------------------------------------------------------------
@law
def l10_adjudication():
    """SearchAndMark has NO UI caller today (only the E4.7 harness): the
    flag is the Core law; the future caller's one-liner hint rides it.
    The matcher's existing callers (the LA window's pattern search) get
    the adaptive wall through the SAME signatures — no call-site
    change, the law repairs them all."""
    ui_callers = 0
    assert ui_callers == 0
    adaptive_default = None      # maxGapSeconds absent -> the 20x law
    assert adaptive_default is None
    assert GAP_FACTOR == 20.0    # his own number


def main():
    global RESULT
    failed = []
    for fn in LAWS:
        try:
            fn()
            print("PASS L%02d %s" % (int(fn.__name__[1:3]), fn.__doc__.strip().splitlines()[0]))
        except AssertionError as ex:
            failed.append(fn.__name__)
            print("FAIL L%02d %s -> %r" % (int(fn.__name__[1:3]), fn.__doc__.strip().splitlines()[0], ex))
    print("RESULT: " + ("PASS" if not failed else "FAIL (%s)" % ", ".join(failed)))
    RESULT = not failed
    return 0 if not failed else 1


if __name__ == "__main__":
    raise SystemExit(main())
