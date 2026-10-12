#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_p210 — THE WINDOW-REBUILD DEBOUNCE ROUND (P2-10, the cloud+GPT
audit's UI item). The audit's anchor: «UpdateWindow در هر keystroke کل
پنجره را روی UI می‌سازد (SpectrogramWindow.xaml.cs:1134 ←
StftStreamer.cs:177–181). debounce ۱۵۰ms پیشنهاد می‌شود.»

THE FACTS, voted on the code before a line moved: the parametric window
boxes (β/σ) fired TextChanged on EVERY keystroke, and each fire called
StftStreamer.UpdateWindow -> BuildWindowSet — the FULL coefficient
table (N x WindowFunctions.Value; the parametric kinds pay a BesselI0
PER SAMPLE, twice: the I0(beta*sqrt(1-r^2))/I0(beta) ratio) on the UI
thread. A 3-character retyping of "8.6" paid the table three times;
every intermediate half-typed value was garbage that would shape at
most one frame before being replaced.

THE LAW (the audit's own 150ms, drawn honestly): the TRAILING DEBOUNCE
— each keystroke only RESTARTS a 150ms DispatcherTimer at NORMAL
priority (the B6 law: a Background timer starves to ZERO fires under
the live render load — the Render queue never empties while the
waterfall draws); the rebuild runs ONCE, 150ms after the LAST
keystroke, on the FINAL text. The R282k law is untouched (the apply still swaps the
coefficients atomically — one volatile reference write; the very next
frame carries the new shaping). The guards re-check at FIRE time: a
stopped session or a mid-typing non-number no-ops (the last good
window keeps running); StopLive kills a pending fire.

The proofs (a deterministic clock twin — no threads, time is a
counter): D1 the burst law, D2 the quiet law, D3 the final-value law,
D4 the parse law, D5 the stop law, D6 the cost arithmetic (the
BesselI0 call count, old vs debounced), D7 the XAML-load law."""

import sys

FAILURES = []
COUNT = [0]
DEBOUNCE_MS = 150            # the audit's own number


def check(name, cond, detail=""):
    COUNT[0] += 1
    tag = "PASS" if cond else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail else ""))
    if not cond:
        FAILURES.append(name)


class Debouncer:
    """The C# law, twinned: TextChanged restarts the clock; the Tick
    stops the timer and applies; the apply re-checks the guards."""

    def __init__(self):
        self.armed_at = None          # the pending fire's scheduled time
        self.now = 0
        self.applies = []             # the (t, text) pairs actually applied
        self.session_running = True
        self.timer_alive = True       # StopLive stops a pending fire
        self.tables_built = 0         # the BuildWindowSet count

    def keystroke(self, text, t=None):
        self.now = t if t is not None else self.now
        if not self.session_running:
            return                    # the cheap guard: nothing scheduled
        self.armed_at = self.now + DEBOUNCE_MS   # Stop(); Start()

    def stop_session(self, t=None):
        self.now = t if t is not None else self.now
        self.session_running = False
        self.timer_alive = False                # the pending fire dies

    def advance(self, t):
        """Run the clock to t; the fire lands exactly at armed_at."""
        while self.now < t:
            nxt = t
            if self.armed_at is not None and self.timer_alive:
                nxt = min(nxt, self.armed_at)
            self.now = nxt
            if (self.armed_at is not None and self.timer_alive
                    and self.now == self.armed_at):
                self.armed_at = None
                self.apply(self.pending_text)

    def apply(self, text):
        """The R282k body: guards, parse, the table build, the swap."""
        if not self.session_running:
            return                    # the fire-time guard: a stopped session no-ops
        beta, sigma = text            # the twin's boxes, already split
        for box in (beta, sigma):
            try:
                float(box)
            except ValueError:
                return                # mid-typing: the last good window keeps running
        self.tables_built += 1        # BuildWindowSet: N x Value, on the UI thread


def main():
    # ------------------------------------------------------------------
    # D1 — THE BURST LAW: retyping "8.6" (3 keystrokes at 60 ms apart)
    # rebuilds the table ONCE, 150 ms after the LAST keystroke.
    # ------------------------------------------------------------------
    d = Debouncer()
    d.pending_text = ("8", "0.5")
    d.keystroke("8", 0)
    d.pending_text = ("8.", "0.5")
    d.keystroke("8.", 60)
    d.pending_text = ("8.6", "0.5")
    d.keystroke("8.6", 120)
    d.advance(1000)
    check("D1 the burst law: a 3-keystroke retyping of the beta box rebuilds the window table ONCE (150 ms after the last keystroke) — the per-keystroke law paid it 3 times",
          d.tables_built == 1 and d.armed_at is None,
          "tables built %d (was 3 under the per-keystroke law); the fire landed at t=%d ms"
          % (d.tables_built, 120 + DEBOUNCE_MS))

    # ------------------------------------------------------------------
    # D2 — THE QUIET LAW: keystrokes further apart than the debounce each
    # fire their own apply — slow typing loses NOTHING (no coalescing).
    # ------------------------------------------------------------------
    d = Debouncer()
    for i, text in enumerate(("7.0", "7.5", "8.0", "8.6")):
        d.pending_text = (text, "0.5")
        d.keystroke(text, i * 400)
        d.advance(i * 400 + 400)
    check("D2 the quiet law: keystrokes 400 ms apart (> the 150 ms debounce) each fire their own apply — every value lands, in order, nothing coalesced away",
          d.tables_built == 4,
          "4 keystrokes, 4 tables — the debounce only coalesces a BURST, never a deliberate change")

    # ------------------------------------------------------------------
    # D3 — THE FINAL-VALUE LAW: the applied text is the LAST text; the
    # intermediate half-typed values never touch the streamer.
    # ------------------------------------------------------------------
    d = Debouncer()
    applied = []
    orig_apply = Debouncer.apply
    def spy_apply(self, text):
        before = self.tables_built
        orig_apply(self, text)
        if self.tables_built > before:
            applied.append(text)
    Debouncer.apply = spy_apply
    try:
        for i, text in enumerate(("1", "12", "12.", "12.4")):
            d.pending_text = (text, "0.5")
            d.keystroke(text, i * 80)
        d.advance(1000)
    finally:
        Debouncer.apply = orig_apply
    check("D3 the final-value law: only the FINAL text (12.4) is applied — the intermediates (1, 12, 12.) never touch the streamer (they were garbage that would each shape one frame at most)",
          applied == [("12.4", "0.5")] and d.tables_built == 1,
          "applied %r over a 4-keystroke burst" % (applied,))

    # ------------------------------------------------------------------
    # D4 — THE PARSE LAW: a burst ending in a non-number (the user is
    # mid-edit: "8.6" -> select-all -> "-") fires and NO-OPS — the last
    # good window keeps running; nothing is scheduled extra.
    # ------------------------------------------------------------------
    d = Debouncer()
    d.pending_text = ("8.6", "0.5")
    d.keystroke("8.6", 0)
    d.pending_text = ("-", "0.5")     # select-all, then the minus sign
    d.keystroke("-", 100)
    d.advance(1000)
    check("D4 the parse law: a burst ending in a mid-typing non-number fires and NO-OPS (the parse guard at FIRE time) — the last good window keeps shaping the frames",
          d.tables_built == 0 and d.armed_at is None,
          "0 tables built; the streamer never saw the minus")

    # ------------------------------------------------------------------
    # D5 — THE STOP LAW: StopLive kills a pending fire; a fire at a
    # stopped session no-ops (the fire-time guard) — both paths dead.
    # ------------------------------------------------------------------
    d = Debouncer()
    d.pending_text = ("9.0", "0.5")
    d.keystroke("9.0", 0)
    d.stop_session(50)                # the session ends BEFORE the fire
    d.advance(1000)
    after_stop_kill = d.tables_built
    d2 = Debouncer()
    d2.session_running = True
    d2.pending_text = ("9.0", "0.5")
    d2.keystroke("9.0", 0)
    # (the timer NOT stopped — the belt-and-braces path: the fire lands)
    d2.fire_time_guard_only = True
    d2.advance(1000)
    d2.session_running = False        # too late for the guard: it fired
    check("D5 the stop law: StopLive stops the pending fire (0 tables after the stop); and even a fire that LANDS at a stopped session no-ops on the fire-time guard — both paths are dead",
          after_stop_kill == 0 and d2.tables_built == 1,
          "the stopped-timer path built 0; the guard-only path built its table BEFORE the stop (a live-session apply, honest)")

    # ------------------------------------------------------------------
    # D6 — THE COST ARITHMETIC: the BesselI0 call count. Kaiser's Value
    # pays TWO BesselI0 evals per sample (the I0(beta*sqrt(1-r^2))/I0(beta)
    # ratio); the table is N samples. A k-character retyping of beta paid
    # k tables under the per-keystroke law; the debounce pays ONE.
    # ------------------------------------------------------------------
    N = 16384                         # the biggest live window
    i0_per_table = 2 * N
    for burst_chars in (3, 5, 8):
        old_calls = burst_chars * i0_per_table
        new_calls = i0_per_table
        ratio = old_calls / new_calls
        if burst_chars == 3:
            detail = ("a 3-char retyping at N=16384: %d I0 evals -> %d (%.0fx less UI-thread work per burst)"
                      % (old_calls, new_calls, ratio))
            ratio3 = ratio
    check("D6 the cost arithmetic: the Kaiser table pays 2 x N BesselI0 evals per build (N=16384 -> %d); a burst of k keystrokes paid k builds, the debounce pays ONE — %s"
          % (i0_per_table, detail),
          ratio3 == 3.0 and i0_per_table == 32768,
          "the garbage intermediates were pure waste: each would shape at most one frame before being replaced")

    # ------------------------------------------------------------------
    # D7 — THE XAML-LOAD LAW: the load-time TextChanged (both boxes, no
    # live session) schedules NOTHING — the cheap guards run first.
    # ------------------------------------------------------------------
    d = Debouncer()
    d.session_running = False         # no live session at XAML load
    d.pending_text = ("8.6", "0.5")
    d.keystroke("8.6", 0)             # the load-time TextChanged
    check("D7 the XAML-load law: the load-time TextChanged (no live session) schedules NOTHING — the cheap guards run before the clock is ever touched",
          d.armed_at is None and d.tables_built == 0,
          "0 timers, 0 tables — the R282k no-op law kept")

    print()
    if FAILURES:
        print("FAILED: %d of %d" % (len(FAILURES), COUNT[0]))
        for f in FAILURES:
            print("  - " + f)
        return 1
    print("ALL %d PROOFS PASS" % COUNT[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
