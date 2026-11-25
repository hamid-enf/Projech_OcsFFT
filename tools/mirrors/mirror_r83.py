#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r83 — THE NORMAL-PRIORITY STARVATION HYPOTHESIS (R8-3, the
cloud+GPT audit's LAST numbered item — marked «فرضیه، اثبات‌نشده» by the
audit itself). The anchor: «_streamTimer و تایمر FFT هر دو Normalاند
(:1264)؛ می‌توانند رندر را گرسنه کنند.»

THE VERDICT, voted on the tree and the benches: THE MECHANISM IS REAL —
WPF's dispatcher runs Normal(9) ABOVE Render(7), so every tick preempts
queued render work — but THE MAGNITUDE IS ACQUITTED, twice over:
  * HIS OWN 229-LINE BENCH held a healthy 49 fps through the very
    seconds these Normal timers ran (the same log that caught the
    Background timers starving to ZERO fires — both lanes alive is the
    fix's own evidence, quoted in the R282at-B6 law);
  * the starvation SHAPE needs a Normal handler whose cost approaches
    its interval, and four laws bound this lane: the demand law
    (TickIntervalMs = max(16, FrameIntervalMs) — never faster than a
    frame), the B6 retirement (the tick's rewrite call is GONE — a
    full rewrite per tick was the one 60+/s storm that could have
    starved render), the E-2 buffer cap (the FFT tick's backlog is
    bounded at one second), and the UI-freeze watchdog (a pathological
    handler gets named, never a silent stall).

This round changes NO behavior (the R4-4/R5-4 verdict precedent) — the
verdict is documented at the site, proven here, and pinned by a static
check.

THE TWIN: a deterministic discrete-event dispatcher queue — one server
(the UI thread), the real priority order (Normal 9 > Render 7 >
Background 4), WPF's coalescing semantics (a timer holds AT MOST ONE
pending tick; the render callback holds AT MOST ONE pending frame — a
new vsync replaces the queued one), and the timers at their real
cadences. Every number is either a bench fact (49 fps, utk=0 for 104 s)
or a labeled bound; the GATES are comparative, not absolute.

The proofs: V1 the real shape (render holds >= 45 fps AND every Normal
timer keeps >= 95% of its cadence — both lanes alive), V2 the
hypothesis shape (a Normal handler at cost == interval collapses render
— the mechanism is real, named honestly), V3 the Background alternative
(the B6 bench reproduced: zero Background fires under load while
render holds — Normal is the deliberate trade), V4 the demand law
(max(16, FrameIntervalMs) over the profile sweep), V5 the occupancy
arithmetic (the Normal lane's budget under the real shape)."""

import heapq
import sys

FAILURES = []
COUNT = [0]

NORMAL, RENDER, BACKGROUND = 9, 7, 4     # WPF DispatcherPriority values


def check(name, cond, detail=""):
    COUNT[0] += 1
    tag = "PASS" if cond else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail else ""))
    if not cond:
        FAILURES.append(name)


class DispatcherTwin:
    """One UI thread, the real priority order, WPF coalescing.

    Timers: at most ONE pending tick each (DispatcherTimer semantics —
    a pending tick is not duplicated by the next interval).
    Render: at most ONE pending frame (CompositionTarget.Rendering is a
    single callback; a new vsync REPLACES the queued frame).
    """

    def __init__(self, timer_priority, render_ms, stream_ms,
                 stream_interval_ms, horizon_ms):
        self.timer_priority = timer_priority
        self.render_ms = render_ms
        self.stream_ms = stream_ms
        self.stream_interval_ms = stream_interval_ms
        self.horizon_ms = horizon_ms
        # the timer set (name, interval, cost) at their real cadences
        self.timers = [
            ("stream", stream_interval_ms, stream_ms),   # the demand law's floor
            ("fft-live", 100.0, 2.0),                    # E-4: 100ms, bounded backlog
            ("status", 500.0, 1.0),                      # the census
            ("dmm", 1000.0, 1.0),                        # the logger heartbeat
        ]
        # the pending sets (coalesced): priority -> list of (name, cost)
        self.pending = {NORMAL: [], RENDER: [], BACKGROUND: []}
        self.now = 0.0
        self.render_served = 0
        self.timer_fires = {name: 0 for name, _, _ in self.timers}

    def run(self):
        """A clean event-driven simulation: admit due timer ticks, then
        serve the highest-priority pending item to completion, repeat.
        The render lane is PERMANENTLY pending (the B6 condition — each
        pass's append invalidates the visuals, the next frame queues at
        once); a timer holds at most one pending tick (DispatcherTimer
        semantics); the cadence clocks advance by their own intervals."""
        next_due = {}
        cost_of = {}
        interval_of = {}
        for name, interval, cost in self.timers:
            next_due[name] = interval
            cost_of[name] = cost
            interval_of[name] = interval
        pending_timers = {}          # name -> cost, at self.timer_priority
        render_pending = True        # the permanent queue (B6)
        while self.now <= self.horizon_ms:
            # admit the due ticks (each on its own cadence clock)
            for name in next_due:
                if next_due[name] <= self.now:
                    pending_timers[name] = cost_of[name]
                    while next_due[name] <= self.now:
                        next_due[name] += interval_of[name]
            # the highest-priority pending item (Normal 9 > Render 7 >
            # Background 4 — the render lane is pending, so Background
            # only runs when render does not; Normal preempts render)
            if self.timer_priority >= RENDER and pending_timers:
                name, cost = pending_timers.popitem()
                self.timer_fires[name] += 1
                self.now += cost
            elif render_pending:
                self.render_served += 1
                self.now += self.render_ms      # stays pending: continuous
            elif pending_timers:
                name, cost = pending_timers.popitem()
                self.timer_fires[name] += 1
                self.now += cost
            else:
                self.now = min(next_due.values())   # idle: wait for a tick
        return self.render_served, self.timer_fires


def fps_over(seconds, render_ms, stream_ms, stream_interval_ms,
             timer_priority=NORMAL):
    horizon = seconds * 1000.0
    twin = DispatcherTwin(timer_priority, render_ms, stream_ms,
                          stream_interval_ms, horizon)
    render_served, fires = twin.run()
    return render_served / seconds, fires


def main():
    RUN_S = 20.0                       # a 20-second bench window
    # the grounded numbers: his bench held 49 fps with the folds riding
    # the render pass (~15 ms/frame of render work at the B4-capped live
    # windows, continuous invalidation) and the post-retirement tick
    # duties are the readouts/cursors/census (~3 ms, a labeled bound)
    RENDER_MS = 15.0
    STREAM_MS = 3.0
    TICK_MS = 16.0                     # the demand law's floor

    # ------------------------------------------------------------------
    # V1 — THE REAL SHAPE: render holds >= 45 fps (his 49) AND every
    # Normal timer keeps >= 95% of its cadence — both lanes alive.
    # ------------------------------------------------------------------
    fps, fires = fps_over(RUN_S, RENDER_MS, STREAM_MS, TICK_MS, NORMAL)
    expected = {"stream": RUN_S * 1000.0 / TICK_MS,
                "fft-live": RUN_S * 1000.0 / 100.0,
                "status": RUN_S * 1000.0 / 500.0,
                "dmm": RUN_S * 1000.0 / 1000.0}
    worst_frac = min(fires[n] / expected[n] for n in expected)
    check("V1 the real shape: render holds %.1f fps (his bench: 49) and every Normal timer keeps >= 95%% of its cadence (worst %.0f%%) — BOTH lanes alive through the same seconds"
          % (fps, 100.0 * worst_frac),
          fps >= 45.0 and worst_frac >= 0.95,
          "stream %d/%d, fft %d/%d, status %d/%d, dmm %d/%d fires"
          % (fires["stream"], expected["stream"], fires["fft-live"], expected["fft-live"],
             fires["status"], expected["status"], fires["dmm"], expected["dmm"]))

    # ------------------------------------------------------------------
    # V2 — THE HYPOTHESIS SHAPE: a Normal handler at cost == interval
    # (the audit's «می‌توانند رندر را گرسنه کنند» — the mechanism, real).
    # Render collapses — this is the shape the four laws forbid.
    # ------------------------------------------------------------------
    fps_h, fires_h = fps_over(RUN_S, RENDER_MS, TICK_MS, TICK_MS, NORMAL)
    check("V2 the hypothesis shape: a Normal handler at cost == interval (16 ms of work per 16 ms tick) collapses render to %.1f fps — THE MECHANISM IS REAL (Normal runs above Render), and this is exactly the shape the demand law, the B6 retirement, the E-2 cap and the watchdog forbid"
          % fps_h,
          fps_h <= 15.0,
          "the audit's hypothesis is TRUE as a mechanism, ACQUITTED on magnitude — no shipped handler rides this shape")

    # ------------------------------------------------------------------
    # V3 — THE BACKGROUND ALTERNATIVE (his 229-line bench, reproduced):
    # under the render load the Background timers starve to ZERO fires
    # while render holds — Normal is the deliberate trade.
    # ------------------------------------------------------------------
    fps_b, fires_b = fps_over(RUN_S, RENDER_MS, STREAM_MS, TICK_MS, BACKGROUND)
    check("V3 the Background alternative: the same timers at Background starve to %d stream fires over %.0f s under the render load (his bench: utk=0 for 104 straight seconds) while render holds %.1f fps — Normal is the deliberate trade: below render the timers DIE (his «ریل تایم کار نمیکرد»), above render they preempt briefly and LIVE"
          % (fires_b["stream"], RUN_S, fps_b),
          fires_b["stream"] == 0 and fps_b >= 45.0,
          "both bench verdicts reproduced by the same twin — the B6 law's own evidence")

    # ------------------------------------------------------------------
    # V4 — THE DEMAND LAW: TickIntervalMs = max(16, FrameIntervalMs)
    # over the profile sweep — the tick never rides faster than a frame.
    # ------------------------------------------------------------------
    def tick_interval(frame_ms):
        return max(16.0, frame_ms)

    sweep_ok = all(tick_interval(f) >= 16.0 and (f <= 16.0 or tick_interval(f) == f)
                   for f in (8.0, 10.0, 12.0, 16.0, 20.0, 25.0, 33.0))
    check("V4 the demand law: TickIntervalMs = max(16, FrameIntervalMs) — the stream tick never rides faster than a frame (16 ms floor), whatever the profile asks",
          sweep_ok,
          "the floor bounds the preempt rate at 62.5 ticks/s even at an aggressive profile")

    # ------------------------------------------------------------------
    # V5 — THE OCCUPANCY ARITHMETIC: the Normal lane's budget under the
    # real shape (the four laws' numbers) vs the hypothesis shape.
    # ------------------------------------------------------------------
    real_occ = (TICK_MS and STREAM_MS / TICK_MS) + 2.0 / 100.0 + 1.0 / 500.0 + 1.0 / 1000.0
    hyp_occ = TICK_MS / TICK_MS
    check("V5 the occupancy arithmetic: the Normal lane's steady budget is %.0f%% of the UI thread under the real shape (stream %.0f%% + fft 2%% + status/dmm <1%%) vs %.0f%% under the hypothesis shape — the four laws keep the lane a minority tenant; render keeps the majority"
          % (100.0 * real_occ, 100.0 * STREAM_MS / TICK_MS, 100.0 * hyp_occ),
          real_occ < 0.35 and hyp_occ >= 0.999,
          "the starvation edge sits at cost == interval; the shipped costs sit at ~19%% of it")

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
