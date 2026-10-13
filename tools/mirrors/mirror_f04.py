#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f04 — the GPT-F04 twin: the FFT live session cursor.

The C# law (FftAnalyzerWindow, this round):
  * THE SESSION CURSOR: PullLiveSnapshot arms a cursor (RunId, rate,
    channel). A scope-run restart (new RunId), a rate change, or a channel
    change RESETS the state — the block, the read buffer, the counters, the
    mask (its bins were the OLD session's) — and the pull re-arms only when
    the NEW run's ring holds signal (the pull's own >= 16 law). The OLD
    shape kept _liveBlock across the restart and RunAnalysis re-read the
    hub's rate AT ANALYSIS TIME: run A's spectrum under run B's header, and
    a 10x frequency-axis lie on a rate change.
  * THE MID-PULL RECHECK: the tap is fed on the streamer's thread; a
    restart landing between the pull's header read and its snapshot
    DISCARDS the pull whole — a block never mixes two runs' samples.
  * THE PAIR LAW: the block and its rate commit TOGETHER
    (_liveBlockFs = header.SampleRateHz at the pull's swap); RunAnalysis
    reads the PAIR, never the hub (the report's immutable-request clause).

Proofs:
  T1 the same-rate restart — during run B's warm-up the block stays None
     (no analysis fires; the state names the warm-up), and the first B
     block re-arms tagged B
  T2 the OLD-law counterfactual — the same restart with no cursor: run A's
     block is analyzed under run B's header (the ghost the report caught)
  T3 the rate change — the first B block pairs with B's rate; the OLD law
     pairs A's block with B's rate (a 10x frequency-axis lie, by number)
  T4 the channel change — the cursor resets; no cross-channel block
  T5 the mid-pull restart — the pull discards; the block never mixes two
     runs' samples; the next tick's cursor resets
  T6 the mask retire — a mask set on run A dies at the cursor reset (its
     bins were A's), and the pair law holds: every analyzed (block, fs)
     carries ONE run tag
  T7 the warm-up threshold — no analysis until the new ring holds >= 16
     samples (the pull's own law), then exactly the new run's samples
"""

import sys


class Hub(object):
    """The tap twin: one header + per-channel ring fill."""

    def __init__(self):
        self.run_id = 1
        self.fs = 100000.0
        self.running = False
        self.channels = 2
        self.fill = [0, 0]          # samples available per channel

    def start_run(self, run_id, fs, channels=2):
        self.run_id = run_id
        self.fs = fs
        self.channels = channels
        self.running = True
        self.fill = [0] * channels

    def stop(self):
        self.running = False

    def feed(self, channel, n):
        self.fill[channel] += n


class Window(object):
    """The lawful FFT twin: the cursor + the recheck + the pair law."""

    def __init__(self, hub, wanted=1024):
        self.hub = hub
        self.wanted = wanted
        self.cursor_run = -1
        self.cursor_fs = 0.0
        self.cursor_ch = -1
        self.block = None            # (run_tag, samples_len)
        self.block_fs = 0.0          # THE PAIR
        self.mask = None             # (run_tag,) — the mask's session
        self.analysis_log = []       # (block_tag, fs) — the pair audit
        self.hint = None
        self.state = None
        self.channel = 0

    def pull(self):
        h = self.hub
        if not h.running or h.channels <= self.channel:
            return
        # GPT-F04: the session cursor
        if h.run_id != self.cursor_run or h.fs != self.cursor_fs \
                or self.channel != self.cursor_ch:
            armed = self.cursor_run != -1 or self.cursor_ch != -1
            self.cursor_run = h.run_id
            self.cursor_fs = h.fs
            self.cursor_ch = self.channel
            if armed:
                self.block = None
                self.block_fs = 0.0
                self.mask = None
                self.hint = "New run — the previous run's block was RETIRED. Warming up…"
                self.state = "warmup"
        wanted = self.wanted
        got = min(h.fill[self.channel], wanted)
        # GPT-F04: the mid-pull recheck
        if h.run_id != self.cursor_run or h.fs != self.cursor_fs:
            return
        if got < 16:
            if self.block is None:
                self.state = "warmup"
            return
        # the pair commits together
        self.block = (self.cursor_run, got)
        self.block_fs = self.cursor_fs
        self.state = "live"

    def run_analysis(self):
        if self.block is None:
            return False           # the warm-up hold — nothing to analyze
        tag, _ = self.block
        self.analysis_log.append((tag, self.block_fs))   # the PAIR, never the hub
        return True


class OldWindow(Window):
    """The counterfactual: no cursor, the rate re-read at analysis time."""

    def pull(self):
        h = self.hub
        if not h.running or h.channels <= self.channel:
            return
        got = min(h.fill[self.channel], self.wanted)
        if got < 16:
            return
        self.block = (self.block[0] if self.block else h.run_id, got)   # the tag NEVER updates — the old block survives
        self.state = "live"

    def run_analysis(self):
        if self.block is None:
            return False
        tag, _ = self.block
        self.analysis_log.append((tag, self.hub.fs))    # THE OLD LAW: the hub re-read at analysis time
        return True


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def main():
    ok = True

    # T1 + T2: the same-rate restart (the report's own scenario) ----------
    hub = Hub()
    hub.start_run(101, 100000.0)
    hub.feed(0, 4096)                       # run A fills
    w = Window(hub)
    w.pull()
    w.run_analysis()
    hub.stop()
    hub.start_run(102, 100000.0)            # the restart — SAME rate, new RunId
    for _ in range(3):                      # warm-up ticks: the ring is empty
        w.pull()
        w.run_analysis()
    ok &= check("T1 the same-rate restart: during run B's warm-up the block is RETIRED — no analysis fires (A's spectrum never rides B's header)",
                w.block is None and w.state == "warmup"
                and all(tag == 101 for tag, _ in w.analysis_log),
                "block=%r state=%r log=%r" % (w.block, w.state, w.analysis_log))
    hub.feed(0, 4096)
    w.pull()
    w.run_analysis()
    ok &= check("T1b the first full B block re-arms TAGGED B (the pair (102, 100k))",
                w.block == (102, 1024) and w.analysis_log[-1] == (102, 100000.0),
                "block=%r last=%r" % (w.block, w.analysis_log[-1]))

    hub2 = Hub()
    hub2.start_run(101, 100000.0)
    hub2.feed(0, 4096)
    ow = OldWindow(hub2)
    ow.pull()
    ow.run_analysis()
    hub2.stop()
    hub2.start_run(102, 100000.0)
    ow.pull()                               # the ring is EMPTY — but the old block survives...
    fired = ow.run_analysis()               # ...and the old law ANALYZES it
    ok &= check("T2 the OLD-law counterfactual: the same restart analyzes run A's block under run B (the ghost the report caught)",
                fired and ow.analysis_log[-1] == (101, 100000.0) and ow.block[0] == 101,
                "log=%r" % (ow.analysis_log[-1],))

    # T3: the rate change (the 10x lie, by number) --------------------------
    hub3 = Hub()
    hub3.start_run(201, 100000.0)
    hub3.feed(0, 4096)
    w3 = Window(hub3)
    w3.pull()
    w3.run_analysis()
    hub3.start_run(202, 1000000.0)          # the rate change — a NEW session
    hub3.feed(0, 4096)
    w3.pull()
    w3.run_analysis()
    ok &= check("T3 the rate change: the first B block pairs with B's rate (the pair law)",
                w3.block == (202, 1024) and w3.analysis_log[-1] == (202, 1000000.0),
                "last=%r" % (w3.analysis_log[-1],))
    hub3b = Hub()
    hub3b.start_run(201, 100000.0)
    hub3b.feed(0, 4096)
    ow3 = OldWindow(hub3b)
    ow3.pull()
    ow3.run_analysis()
    hub3b.start_run(202, 1000000.0)
    ow3.run_analysis()                      # the old law re-reads the hub NOW
    ok &= check("T3b the OLD law pairs A's block with B's rate — a 10x frequency-axis lie, by number",
                ow3.analysis_log[-1] == (201, 1000000.0),
                "last=%r" % (ow3.analysis_log[-1],))

    # T4: the channel change -------------------------------------------------
    hub4 = Hub()
    hub4.start_run(301, 100000.0)
    hub4.feed(0, 4096)
    w4 = Window(hub4)
    w4.pull()
    w4.run_analysis()
    w4.channel = 1                          # the user switches the channel
    hub4.feed(1, 8)                         # the new ring is nearly empty
    w4.pull()
    ok &= check("T4 the channel change: the cursor resets — the cross-channel block never inherits",
                w4.block is None and w4.state == "warmup",
                "block=%r" % (w4.block,))

    # T5: the mid-pull restart ------------------------------------------------
    class FlippingHub(Hub):
        """The run flips BETWEEN the pull's header read and its snapshot."""

        def __init__(self):
            Hub.__init__(self)
            self.flip_after_read = False

        def mid_pull_flip(self):
            self.flip_after_read = True

        def fill_read(self, channel, wanted):
            got = min(self.fill[channel], wanted)
            if self.flip_after_read:        # the restart lands mid-pull
                self.run_id += 1
                self.fill = [0] * self.channels   # a real restart re-creates the ring EMPTY
                self.flip_after_read = False
            return got

    class FlippingWindow(Window):
        def pull(self):
            h = self.hub
            if not h.running or h.channels <= self.channel:
                return
            if h.run_id != self.cursor_run or h.fs != self.cursor_fs \
                    or self.channel != self.cursor_ch:
                armed = self.cursor_run != -1 or self.cursor_ch != -1
                self.cursor_run = h.run_id
                self.cursor_fs = h.fs
                self.cursor_ch = self.channel
                if armed:
                    self.block = None
                    self.block_fs = 0.0
                    self.mask = None
                    self.state = "warmup"
            got = h.fill_read(self.channel, self.wanted)
            # the mid-pull recheck
            if h.run_id != self.cursor_run or h.fs != self.cursor_fs:
                return
            if got < 16:
                if self.block is None:
                    self.state = "warmup"
                return
            self.block = (self.cursor_run, got)
            self.block_fs = self.cursor_fs
            self.state = "live"

    hub5 = FlippingHub()
    hub5.start_run(401, 100000.0)
    hub5.feed(0, 4096)
    w5 = FlippingWindow(hub5)
    w5.pull()
    ok &= check("T5 setup: the A block is armed",
                w5.block == (401, 1024), "block=%r" % (w5.block,))
    hub5.fill[0] = 4096
    hub5.mid_pull_flip()                    # the restart lands mid-pull
    w5.pull()
    ok &= check("T5 the mid-pull restart: the pull DISCARDS (the A block stays, never mixed); the next tick's cursor resets to B",
                w5.block == (401, 1024) and hub5.run_id == 402,
                "block=%r run=%d" % (w5.block, hub5.run_id))
    w5.pull()
    ok &= check("T5b the next tick's cursor resets — no torn pair ever lands",
                w5.block is None and w5.state == "warmup",
                "block=%r state=%r" % (w5.block, w5.state))

    # T6: the mask retire + the pair audit ------------------------------------
    hub6 = Hub()
    hub6.start_run(501, 100000.0)
    hub6.feed(0, 4096)
    w6 = Window(hub6)
    w6.pull()
    w6.mask = (501,)                        # a mask applied on run A
    hub6.start_run(502, 100000.0)
    hub6.feed(0, 4096)
    w6.pull()
    ok &= check("T6 a mask set on run A dies at the cursor reset (its bins were A's)",
                w6.mask is None and w6.block == (502, 1024),
                "mask=%r block=%r" % (w6.mask, w6.block))
    w6.run_analysis()
    ok &= check("T6b the pair audit: every analyzed (block, fs) carries ONE run tag — the hub is never read at analysis time",
                all(tag == 502 or tag == 501 for tag, fs in w6.analysis_log)
                and w6.analysis_log[-1] == (502, 100000.0),
                "log=%r" % (w6.analysis_log,))

    # T7: the warm-up threshold ------------------------------------------------
    hub7 = Hub()
    hub7.start_run(601, 100000.0)
    w7 = Window(hub7)
    for n in (4, 11):                       # 15 total — below the pull's own >= 16 law
        hub7.feed(0, n)
        w7.pull()
    ok &= check("T7 below 16 samples the pull holds (warm-up, no block)",
                w7.block is None and w7.state == "warmup",
                "block=%r" % (w7.block,))
    hub7.feed(0, 1)                        # 15 + 1 = 16 — exactly the threshold
    w7.pull()
    ok &= check("T7b at 16 the block arms — exactly the new run's samples",
                w7.block == (601, 16) and w7.block_fs == 100000.0,
                "block=%r" % (w7.block,))

    print()
    if not ok:
        print("RESULT: mirror_f04 FAILED")
        return 1
    print("RESULT: mirror_f04 all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
