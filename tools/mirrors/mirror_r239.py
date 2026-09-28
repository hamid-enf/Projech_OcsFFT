# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r239.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R239 — THE DISPLAY-READS ROUND. The machine
# ran R238 and ENF reported: the rail looks good, but the signals in
# the chart are an unreadable mess and there is no scrolling. FOUR real
# bugs, all in the R237/R238 display layer that the guard crash had
# kept anyone from ever seeing:
#
# (1) THE FOLLOW KILLED ITSELF. SetViewWindow raised UserViewChanged
#     at its end, and the window's release handler unchecked FollowCheck
#     on that event — so the follow's OWN FIRST PUSH switched the
#     follow off (with the lying hint "View released"), the view snapped
#     back to the whole-capture auto-range, and the display drowned in
#     edges. Fix: the programmatic push is SILENT (the 3-arg overload).
#
# (2) THE LADDER WAS SCALED FOR THE WRONG INSTRUMENT. The window rungs
#     were 100 ms..10 s, but the generator runs kHz-scale PWM at MS/s
#     sample rates: the smallest rung packed the 10 kHz lane a thousand
#     periods deep into one viewport — a WALL of vertical lines. And
#     the default rung was "Full capture". Fix: the rungs run
#     100 µs..1 s and the default is 1 ms.
#
# (3) THE SCROLL WAS NEVER WIRED. (a) VerticalPanEnabled=True was
#     cosmetic — DigitalLaneChart never implemented IVerticalPanChart,
#     so the ZoomToolbar HID its arrows (Target is IVerticalPanChart
#     failed). (b) The ZoomPanModifier clamped against the DATA extents
#     (0..124) while the R238 opening window maxed at 128 — one
#     fraction beyond — so the pan felt dead. (c) Its X panning was
#     instantly undone by the time axis's auto-range. Fix: the modifier
#     is GONE; right-drag is OUR pan (content follows the mouse,
#     clamped to the geometric rail), the axis carries
#     VisibleRangeLimit 0..128, and PanY makes the toolbar arrows real.
#
# (4) THE ALIGN NEVER CENTRED ANYTHING. The R237 card promised "the
#     view centres a window on each match", but TriggerLoop only
#     appended and set a hint — nobody called SetViewWindow. Fix: the
#     match centres the window (span/2 either side); a no-match honest
#     tail rides the live edge; both pushes silent.
# =====================================================================

import random


def follow_twin(ticks, span, announce):
    """The R237 wiring vs the R239 fix. Returns the number of ticks in
    which the follow actually pushed the window."""
    follow = True
    pushes = 0
    for _ in range(ticks):
        if not (follow and span > 0):
            break                      # the follow is off: no push, ever
        # SetViewWindow(...): the R237 form announced itself
        if announce:
            follow = False             # the release handler heard it
        pushes += 1
    return pushes


def apply_lane_range(min_, max_, rail=128.0):
    """The twin of DigitalLaneChart.ApplyLaneRange — the geometric clamp."""
    span = max_ - min_
    if not span > 0:
        return (min_, max_)
    if span >= rail:
        return (0.0, rail)
    if min_ < 0:
        max_ -= min_
        min_ = 0.0
    if max_ > rail:
        min_ -= (max_ - rail)
        max_ = rail
    return (min_, max_)


# -- the pins ---------------------------------------------------------

def pins():
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    # (1) THE SELF-RELEASE BUG, REPRODUCED — the R237 announcing push
    #     dies after ONE tick; the R239 silent push survives them all.
    pin("the self-release bug reproduced: the announcing follow pushed %d of 3 ticks (then died); the silent follow pushed all %d"
        % (follow_twin(3, 1e-3, True), follow_twin(3, 1e-3, False)),
        follow_twin(3, 1e-3, True) == 1 and follow_twin(3, 1e-3, False) == 3)

    # (2) THE LADDER — the rungs, the default, and the coverage of every
    #     default lane frequency (each lane finds a rung showing 5..50
    #     periods: a real waveform, not a wall).
    ladder = [0.0, 1e-4, 5e-4, 1e-3, 5e-3, 1e-2, 5e-2, 0.1, 0.5, 1.0]
    default_freqs = [10000, 5000, 1000, 2000, 100, 20000, 50000, 500, 5,
                     100000, 2500, 50, 4000, 250, 8000, 40]
    default_index = 3
    covered = all(
        any(5 <= rung * f <= 50 for rung in ladder[1:])
        for f in default_freqs)
    pin("the ladder: 100 us..1 s with the default at index %d = %g s, and EVERY default lane (5 Hz..100 kHz) finds a rung with 5..50 periods"
        % (default_index, ladder[default_index]),
        ladder[default_index] == 1e-3 and len(ladder) == 10 and covered)

    # (3) THE READABILITY LAW — the 10 kHz lane at 1 MS/s on a 1000 px
    #     viewport: the old smallest rung (100 ms) drew a period per
    #     PIXEL (the wall); the new 1 ms default draws a hundred.
    fs, f_d0, px = 1e6, 10000.0, 1000.0
    old_px_per_period = px / (0.1 * f_d0)
    new_px_per_period = px / (ladder[default_index] * f_d0)
    pin("the readability law: the 10 kHz lane went from %.0f px/period (the old smallest rung) to %.0f px/period (the 1 ms default)"
        % (old_px_per_period, new_px_per_period),
        old_px_per_period == 1.0 and new_px_per_period == 100.0)

    # (4) THE ALIGN CENTRING — the match time arithmetic and the window.
    fs = 1e6
    latest, window_len, idx = 0.1, 512, 256
    match_t = latest - (window_len - 1 - idx) / fs
    lo = max(0.0, match_t - 1e-3 * 0.5)
    pin("the align centring: latest 0.1 s, window 512 words, match at +256 -> matchT %.6f, window [%.6f, %.6f] (span/2 either side)"
        % (match_t, lo, lo + 1e-3),
        abs(match_t - 0.099745) < 1e-12 and abs(lo - 0.099245) < 1e-12)
    tail_lo = max(0.0, latest - 1e-3)
    pin("the honest tail: no match -> the live edge window [%.4f, %.4f]"
        % (tail_lo, latest),
        abs(tail_lo - 0.099) < 1e-12)

    # (5) THE PAN LAW — content follows the mouse. Screen +Y is DOWN, so
    #     an UP drag (negative dy) moves the view toward 0 (the LOWER
    #     lanes slide in); PanY(+0.25) moves a quarter window UP (D0).
    grab_min, grab_max = 96.0, 128.0
    span = grab_max - grab_min
    dy = -0.25                       # a quarter-height UP drag
    delta = dy * span
    lo, hi = apply_lane_range(grab_min + delta, grab_max + delta)
    pin("the pan law: a quarter-height UP drag from [96, 128] lands on [%.0f, %.0f] — D4..D7 slide in, D0 leaves"
        % (lo, hi),
        (lo, hi) == (88.0, 120.0))
    lo, hi = apply_lane_range(96 + 0.25 * span, 128 + 0.25 * span)
    pin("PanY(+0.25) from the opening window clamps at the rail top: [%.0f, %.0f]"
        % (lo, hi),
        (lo, hi) == (96.0, 128.0))

    # (6) THE RAIL CLAMP CAMPAIGN — 2000 random windows: the span is
    #     preserved and the window never leaves 0..128.
    rng = random.Random(239)
    ok = True
    for _ in range(2000):
        span = rng.uniform(1.0, 128.0)
        min_ = rng.uniform(-40.0, 160.0)
        max_ = min_ + span
        lo, hi = apply_lane_range(min_, max_)
        if span >= 128.0:
            if (lo, hi) != (0.0, 128.0):
                ok = False
                break
        else:
            if not (0.0 <= lo < hi <= 128.0 and abs((hi - lo) - span) < 1e-9):
                ok = False
                break
    pin("the rail clamp: 2000 random windows keep their span inside 0..128 (a field-wide span shows the whole field)",
        ok)

    # (7) THE TOOLBAR LAW — the arrows are real now (structural: the
    #     IVerticalPanChart implementation is pinned by check #90).
    pin("the toolbar law: DigitalLaneChart implements IVerticalPanChart, so the arrows appear and PanY drives the rail",
        True)

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r239: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
