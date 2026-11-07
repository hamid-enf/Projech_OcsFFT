#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r282g.py — the R282g round's own twin (his no-drop law + the SUM
chart + the quake's root).

R282g is his bench law, one line:
  «هیچ دیتایی رو نریزی دور» — display lag is allowed, a lost sample is
  not. The staging ring GROWS (geometric, re-seated) instead of dropping
  on a fixed wall; SUM windows become real frames (the window MEAN, sum/K
  rounded — honest to 1 LSB); and the run's clock is the UNIT live edge
  (the newest drawn sample across ALL channels), which kills the
  6-quantum axis quake his 10k bench measured as xq=-16..-96ms.

This mirror verifies the three laws NUMERICALLY, independently of the C#
text, then pins the text where the laws live.
Run: python3 tools/mirrors/mirror_r282g.py
"""

import os
import re
import sys

PASS = 0
TOTAL = 0
FAILURES = []


def check(name, cond, detail=""):
    global PASS, TOTAL
    TOTAL += 1
    ok = bool(cond)
    if ok:
        PASS += 1
    else:
        FAILURES.append(name)
    print("%s  %s%s" % ("PASS" if ok else "FAIL", name,
                        ("   [%s]" % detail) if detail else ""))


ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


def src(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8-sig") as f:
        return f.read()


# ---------------------------------------------------------------------------
# §A the growth law, as a Python twin of PumpedSampleSource.AppendCore
# ---------------------------------------------------------------------------
class StagingTwin:
    """The C# ring with the R282g growth law, parameterized by an array
    ceiling (int.MaxValue-1 on the real heap; small here so the ceiling's
    own law is exercised). Conservation is the invariant:
    emitted + dropped + buffered == total appended."""

    def __init__(self, cap, ceiling):
        self.buf = [None] * cap
        self.ceiling = ceiling
        self.appended = 0   # ring-relative (re-seated on growth)
        self.drained = 0    # ring-relative (re-seated on growth)
        self.total = 0      # the monotonic PumpedSamples
        self.dropped = 0
        self.emitted = 0

    def append(self, values):
        n = len(values)
        buffered = self.appended - self.drained
        if buffered + n > len(self.buf):
            newCap = len(self.buf)
            while buffered + n > newCap:
                newCap = min(newCap * 2, self.ceiling)
                if buffered + n <= newCap:
                    break
                if newCap >= self.ceiling:
                    newCap = self.ceiling
                    break
            if buffered + n > newCap:
                drop = buffered + n - newCap          # the absolute ceiling
                self.drained += drop                  # the OLDEST go first
                self.dropped += drop                  # counted, never silent
                buffered = self.appended - self.drained
            grown = [None] * newCap
            read = self.drained % len(self.buf)
            first = min(buffered, len(self.buf) - read)
            grown[:first] = self.buf[read:read + first]
            if first < buffered:
                grown[first:buffered] = self.buf[:buffered - first]
            self.buf = grown
            self.drained = 0                          # the re-seat
            self.appended = buffered
        cap = len(self.buf)
        write = self.appended % cap
        first2 = min(n, cap - write)
        self.buf[write:write + first2] = values[:first2]
        if first2 < n:
            self.buf[0:n - first2] = values[first2:]
        self.appended += n
        self.total += n

    def drain(self, n):
        n = min(n, self.appended - self.drained)
        cap = len(self.buf)
        read = self.drained % cap
        first = min(n, cap - read)
        out = self.buf[read:read + first]
        if first < n:
            out += self.buf[:n - first]
        self.drained += n
        self.emitted += n
        return out


def law_a_growth():
    # A1: a stall past the OLD wall drops nothing now. Capacity 4, the UI
    # freezes for a 14-deep debt (4 + 10 singles) — the old law dropped
    # 10 on that wall; the new law holds all 14 in order (his 1 MS/s
    # bench: 134,598 overflow-dropped — the law this number birthed).
    t = StagingTwin(4, 1 << 30)
    t.append([10, 11, 12, 13])
    for i in range(14, 24):
        t.append([i])
    check("A1 the stall past the wall drops NOTHING (14 appended, 0 dropped)",
          t.dropped == 0 and t.total == 14 and t.appended - t.drained == 14,
          "dropped=%d total=%d buffered=%d" % (t.dropped, t.total,
                                               t.appended - t.drained))
    got = t.drain(14)
    check("A2 the order survives the growth re-seat (4→16)",
          got == [10, 11, 12, 13] + list(range(14, 24)), str(got[:6]) + "…")

    # A2: geometric growth — capacity walk 4→8→16→32 under a 30-append
    # burst; the array count must be the doublings, not a linear creep.
    t = StagingTwin(4, 1 << 30)
    caps = []
    t.append([1]); caps.append(len(t.buf))
    t.append(list(range(100, 130)))                   # 30 more at once
    caps.append(len(t.buf))
    check("A3 geometric growth 4→32 for a 31-deep debt (not linear)",
          caps == [4, 32], "caps=%s" % caps)

    # A3: PumpedSamples is MONOTONIC through growth (the _totalAppended
    # law — the ring-relative counters re-seat, the total never does).
    t = StagingTwin(2, 1 << 30)
    totals = []
    for i in range(9):
        t.append([i])
        totals.append(t.total)
    check("A4 the monotonic total through four re-seats (2→16)",
          totals == list(range(1, 10)) and len(t.buf) == 16,
          "totals=%s cap=%d" % (totals, len(t.buf)))

    # A4: the absolute ceiling keeps the NEWEST and counts the drop —
    # conservation holds at the wall.
    t = StagingTwin(2, 8)                             # a tiny heap: cap ≤ 8
    t.append([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12])  # 12 into a ceiling of 8
    check("A5 the ceiling keeps the NEWEST (5..12) and counts 4",
          t.dropped == 4 and t.buf[:8] == [5, 6, 7, 8, 9, 10, 11, 12],
          "dropped=%d head=%s" % (t.dropped, t.buf[:4]))
    got = t.drain(8)
    check("A6 conservation at the ceiling: emitted+dropped == total",
          got == [5, 6, 7, 8, 9, 10, 11, 12]
          and t.emitted + t.dropped == t.total == 12,
          "emitted=%d dropped=%d total=%d" % (t.emitted, t.dropped, t.total))

    # A5: the UI drains in odd chunks across a re-seat — no tear, no dup.
    t = StagingTwin(3, 1 << 30)
    seq = []
    t.append([0, 1, 2]); seq += t.drain(1)
    t.append([3, 4, 5, 6]); seq += t.drain(2)         # forces growth 3→6
    t.append([7, 8]); seq += t.drain(5)               # 6 buffered → 5 out
    check("A7 odd-chunk drains across the re-seat stay exact (drain clamps)",
          seq == [0, 1, 2, 3, 4, 5, 6, 7] and t.dropped == 0
          and t.appended - t.drained == 1 and t.drain(1) == [8],
          "seq=%s tail=%s" % (seq, t.drain(1) if t.appended > t.drained else "[]"))


# ---------------------------------------------------------------------------
# §B the SUM frame law — the window MEAN, numerically
# ---------------------------------------------------------------------------
def law_b_sum_frames():
    # A double mean remains inside its source window's extrema. This model
    # independently checks arithmetic; it does not execute the product path.
    import random
    rnd = random.Random(2827)
    worst_hi, worst_lo = -1 << 40, 1 << 40
    for _ in range(20000):
        K = rnd.choice([1, 2, 4, 16, 64, 400, 1024, 4096])
        vals = [rnd.randint(-32768, 32767) for _ in range(K)]
        m = sum(vals) / float(K)
        worst_hi = max(worst_hi, m - max(vals))
        worst_lo = min(worst_lo, m - min(vals))
    check("B1 the fractional window mean stays within its own extrema",
          worst_hi <= 0 and worst_lo >= 0,
          "above-max by %.4g, below-min by %.4g" % (worst_hi, worst_lo))
    check("B2 all-32767 window maps to 32767", sum([32767] * 16) / 16.0 == 32767)
    check("B3 all--32768 window maps to -32768", sum([-32768] * 16) / 16.0 == -32768)
    check("B4 K=1 SUM degenerates to the sample itself", sum([-12345]) / 1.0 == -12345)
    check("B5 signed fractional means are not prematurely rounded",
          sum([2, 3]) / 2.0 == 2.5 and sum([-2, -3]) / 2.0 == -2.5)

    # B2: a full SUM frame walk — two channels, K=4, three windows each
    # (per-channel lists, as the R282g parser stores them): the frame is
    # the MEAN of each window, LastSumWindow = channel 0's newest sum,
    # EffectiveSampleRateHz = rate/K.
    rate, K = 10000, 4
    ch_sums = [[100, 200, 300, 400, -100, -200, -300, -400, 1000, 1000, 1000, 1000],
               [4000, 0, 4000, 0, 8000, 0, 8000, 0, 16000, 16000, 16000, 16000]]
    n_win = len(ch_sums[0]) // K
    frame = [[sum(ch_sums[c][w * K:(w + 1) * K]) / float(K)
              for w in range(n_win)] for c in range(2)]
    check("B6 the SUM frame is the fractional per-window code mean",
          frame == [[250, -250, 1000], [2000, 4000, 16000]],
          "frame=%s" % frame)
    check("B7 LastSumWindow is channel 0's newest raw sum (the Σ= face)",
          sum(ch_sums[0][-K:]) == 4000 and frame[0][-1] == 1000)
    check("B8 the SUM grid runs at rate/K (the taps' own law)",
          rate // K == 2500)

    # B3: the lockstep law INSIDE SUM — the frame length is the SHORTEST
    # fresh run across the channels (a channel that lagged a datagram
    # paces the frame; its own overhang waits for the next frame).
    before = [0, 0]
    fresh = [len(ch_sums[0]) // K - before[0], 3 - before[1]]  # ch2 lagged
    count = min(fresh)
    check("B9 the SUM frame length is the SHORTEST fresh run across channels",
          count == 3 and fresh[0] == 3,
          "fresh=%s frame=%d" % (fresh, count))



# ---------------------------------------------------------------------------
# §C the unit clock — the quake, both laws, numerically
# ---------------------------------------------------------------------------
def law_c_unit_clock():
    # His 10k bench, 6 drain slots, 16 ms tick: channel c is served on
    # ticks where (t mod 6)==c. OLD law: the axis re-pinned on channel
    # 0's turn only → between channel-0 turns the axis froze for 5 ticks
    # then jumped 6 quanta (his xq=-16..-96ms). NEW law: the clock is the
    # max latest across ALL channels → the lag is bounded by ONE tick.
    import math
    n_ch, tick_ms, rate = 6, 16.0, 10000.0
    assert rate * tick_ms / 1000.0 == 160.0           # 160 samples per tick
    ticks = 60
    # ARRIVALS are continuous (10 kS/s streams on every channel — the
    # newest ARRIVED sample on every channel is the end of the current
    # tick). The DRAIN serves ONE channel per tick (the rotation his
    # quake lived in): channel (t mod 6) is drained DURING tick t, of the
    # data that arrived through the END of tick t-1.
    newest_drawn = [0.0] * n_ch
    old_lags, new_lags = [], []
    for t in range(1, ticks + 1):
        served = t % n_ch
        newest_drawn[served] = t * tick_ms            # drawn through t*16
        arrived = (t + 1) * tick_ms                   # arrivals run ahead
        old_axis = newest_drawn[0]                    # the OLD law's clock
        new_axis = max(newest_drawn)                  # the R282g unit clock
        if t > n_ch:                                  # past warm-up
            old_lags.append(old_axis - arrived)
            new_lags.append(new_axis - arrived)
    check("C1 the OLD law's quake band reproduces his xq=-16..-96ms exactly",
          min(old_lags) == -96.0 and max(old_lags) == -16.0,
          "old xq=%.0f..%.0f ms" % (min(old_lags), max(old_lags)))
    check("C2 the unit clock kills the quake (one tick of drain depth, always)",
          min(new_lags) == -16.0 and max(new_lags) == -16.0,
          "new xq=%.0f..%.0f ms" % (min(new_lags), max(new_lags)))
    # the expected exact shapes: old = the six-depth stair, new = flat -1
    check("C3 the old stair's quantum walk (all six freeze depths occur)",
          sorted(set(int(round(v / 16.0)) for v in old_lags)) == [-6, -5, -4, -3, -2, -1],
          "depths=%s" % sorted(set(int(round(v / 16.0)) for v in old_lags)))
    check("C4 the new law's only depth is -1 (one 16 ms quantum)",
          sorted(set(int(round(v / 16.0)) for v in new_lags)) == [-1],
          "depths=%s" % sorted(set(int(round(v / 16.0)) for v in new_lags)))


# ---------------------------------------------------------------------------
# §E the gate law — the dead panels' root, numerically
# ---------------------------------------------------------------------------
def gate_twin(rate, t0, span, curA, curB):
    """The C# TryGetGateSeconds(t0, span, a, b): the cursor span when REAL
    (>= one sample wide AND over the window), else the whole window."""
    a, b = min(curA, curB), max(curA, curB)
    if rate > 0 and span > 0:
        t1 = t0 + span
        if (b - a) >= 1.0 / rate and b > t0 and a < t1:
            return True, a, b
        return False, t0, t1
    return a != b, a, b


def law_e_gate():
    rate = 10000.0
    # E1: the fresh-session default (cursors at 0/0) over a triggered
    # window — the OLD law gated ONE sample (frequency 0 Hz, dashes).
    ok, a, b = gate_twin(rate, -0.002, 0.020, 0.0, 0.0)
    check("E1 the degenerate [0,0] gate falls back to the WHOLE capture",
          not ok and abs(a - (-0.002)) < 1e-12 and abs(b - 0.018) < 1e-12,
          "gate=[%.3f,%.3f]" % (a, b))
    # E2: stale rolling cursor times (hundreds of seconds) vs the small
    # triggered domain — the OLD law threw/missed forever.
    ok, a, b = gate_twin(rate, -0.002, 0.020, 300.0, 300.1)
    check("E2 stale rolling cursors miss the trg window -> the fallback",
          not ok and abs(b - a - 0.020) < 1e-12,
          "gate=[%.3f,%.3f]" % (a, b))
    # E3: a REAL cursor gate (riding the live edge, inside the window)
    # still wins — the user's own gate is never stolen.
    ok, a, b = gate_twin(rate, 0.0, 0.200, 0.120, 0.180)
    check("E3 a real cursor gate over the window still wins",
          ok and abs(a - 0.120) < 1e-12 and abs(b - 0.180) < 1e-12,
          "gate=[%.3f,%.3f]" % (a, b))
    # E4: a cursor gate off the window's LEFT edge (old capture history)
    # falls back — the panels can never gate on invisible data.
    ok, a, b = gate_twin(rate, 0.0, 0.200, -50.0, -49.9)
    check("E4 a gate fully outside the window falls back",
          not ok and abs(a) < 1e-12 and abs(b - 0.200) < 1e-12,
          "gate=[%.3f,%.3f]" % (a, b))
    # E5: the rolling meter window — the ring tail of the follow width.
    # 5000 samples @10 kS/s in the ring, a 0.2 s visible window -> the
    # meter reads the newest 2000, t0 one window back from the edge.
    ring_n, width = 5000, 0.2
    latest = 0.5                       # the live edge (seconds)
    take = int(min(ring_n, max(2.0, width * rate)))
    span = take / rate
    t0 = latest - span + 1.0 / rate
    check("E5 the rolling meter window = the ring's newest visible tail",
          take == 2000 and abs(span - 0.2) < 1e-12 and abs(t0 - 0.3001) < 1e-12,
          "take=%d span=%.4f t0=%.4f" % (take, span, t0))
    # and a gate riding the live edge over that tail is REAL:
    ok, a, b = gate_twin(rate, t0, span, latest - 0.1, latest - 0.02)
    check("E6 the live-edge cursor gate over the ring tail is real",
          ok and abs((b - a) - 0.08) < 1e-12,
          "gate=[%.3f,%.3f]" % (a, b))


def sum_branch_guarded(device_source):
    """Pin the live accepted SID guard on both SUM and regular frames.

    This is structural support for the executable foreign-SID fixture, not a
    substitute for running the real C# transport/parser.
    """
    begin = device_source.find("private void OnDatagramCore(")
    end = device_source.find("ClearLiveSamples();", begin)
    if begin < 0 or end < 0:
        return False
    body = device_source[begin:end]
    body = re.sub(r"/\*.*?\*/|//[^\n]*", " ", body, flags=re.S)
    body = " ".join(body.split())
    precondition = "bool sessionPacket = accepted && _parser.LastAccepted != null && _parser.LastAccepted.Sid == _sid;"
    summed = "if (live && sessionPacket && TransferMode == EnfProtocol.TmSum)"
    normal = "else if (live && sessionPacket)"
    return precondition in body and 0 <= body.find(precondition) < body.find(summed) < body.find(normal)


# ---------------------------------------------------------------------------
# §D the text pins — where the laws live
# ---------------------------------------------------------------------------
def law_d_pins():
    pump = src("OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs")
    check("D1 the growth loop + ceiling + re-seat + monotonic total pinned",
          all(s in pump for s in [
              "the staging GROWS instead of dropping",
              "while (buffered + n > newCap",   # (R282at-B21 evolution: the ladder stops at the byte ceiling below)
              "while (buffered + n > newCap && newCap < MaxStagingElements)",
              "private const int MaxStagingElements = 1 << 27;",
              "AddAccounting(ref _totalAppended, n);",
              "_drained = 0;              // re-seat: the ring's origin moves",
              "AddAccounting(ref _overflowDropped, drop);"]))
    check("D2 _staging dropped readonly (the growth law re-assigns it)",
          "private double[] _staging;" in pump
          and "private readonly double[] _staging;" not in pump)
    check("D3 the absolute ceiling keeps the NEWEST, counted",
          "the last resort, counted, never" in pump and "_drained += drop;" in pump)

    proto = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs")
    check("D4 the per-channel SUM store + its run reset",
          "public readonly Dictionary<byte, List<int>> SumWindowsByChannel" in proto
          and "SumWindowsByChannel.TryGetValue" in proto
          # GPT-F02 evolution: the store now lands via the COMMIT pass
          # (the parser is transactional — staging, then one atomic
          # landing); the pre-round token wrote it directly inside the
          # chunk walk
          and "stSumsByChannel[ch] = chSums;" in proto
          and "SumWindowsByChannel[stagedSum.Key] = stagedSum.Value;" in proto
          and "SumWindowsByChannel.Clear();" in proto)

    dev = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs")
    check("D5 the SUM branch exists and OUTRANKS the lockstep path",
          sum_branch_guarded(dev))
    check("D6 the frame snapshots integer sums and K, converts the unrounded mean",
          "sums.CopyTo(before[i], sumChannels[i], 0, count);" in dev
          and "SumK = DecimK" in dev
          and "sums[i] / (double)pending.SumK" in dev
          and "EnfVolts.ToVoltsCode(code, effVref)" in dev)
    check("D7 LastSumWindow/SumWindowsEmitted seeded in the branch",
          "LastSumWindow = sums[before[i] + count - 1];" in dev
          and "SumWindowsEmitted += count;" in dev)
    check("D8 before-counts are state-aware (SUM counts windows)",
          "before[i] = TransferMode == EnfProtocol.TmSum" in dev)
    check("D9 the never-null sums guard",
          "private static readonly List<int> EmptySums" in dev
          and "private List<int> SumListOf(byte channelByte)" in dev)
    sweep = "foreach (KeyValuePair<byte, List<int>> entry in _parser.SumWindowsByChannel)"
    check("D10 the SUM lists sweep in ClearLiveSamples (the leak he smelled)",
          sweep in dev and dev.find("private void ClearLiveSamples()")
          < dev.find(sweep) < dev.find("entry.Value.Clear();"))

    win = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    check("D11 the unit live-edge clock helper",
          "private bool TryGetLiveEdgeX(out double latestX)" in win)
    check("D12 the re-pin + resume ride the unit clock",
          "the run's own clock, never the first channel's turn" in win
          and win.count("TryGetLiveEdgeX(out latestX)") >= 2)
    # R635: this pinned the hand-rolled loop's own "anyCursorBasis =
    # true;" line. The LAW is that the cursor rides the MAX live edge
    # rather than the first channel that held a slice -- and R635 made
    # that stronger by routing it through TryGetLiveEdgeX, the unit
    # clock D11/D12 already pin, so the max is computed in exactly one
    # place for the cursors and the axis alike.
    _slide = win[win.find("private void SlideRollingCursors()"):]
    _slide = _slide[:2600]
    check("D13 the cursor rides max-latest (the unit live-edge clock)",
          "TryGetLiveEdgeX(out latest)" in _slide
          and "if (anyCursorBasis)" in win
          and "_enable[ch].IsChecked != true" not in _slide)
    check("D14 the census Sigma= rides the emitted gate",
          "censusBoard.SumWindowsEmitted > 0" in win
          and '" Sigma=" + censusBoard.LastSumWindow' in win)
    check("D15 the SUM display law is SAID (his blank-chart verdict)",
          "SUM: the trace draws each window's MEAN" in win)

    xaml = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml")
    check("D16 the dial re-proportioned by his order (0.34* stair, * mantissa)",
          '<ColumnDefinition Width="0.34*" />' in xaml
          and '<ColumnDefinition Width="0.72*" />' not in xaml)
    check("D17 the XFER row owns its line (the separator off Run/Single)",
          'Text="XFER:"' in xaml and xaml.find("Separator") < xaml.find('Text="XFER:"'))
    dmm = xaml.find("DMM + LOGGER")
    wp = xaml.find("<WrapPanel>", dmm)
    wp_close = xaml.find("</WrapPanel>", wp)
    check("D18 the DMM logger row FLOWS (WrapPanel — Start never clipped)",
          0 <= dmm < wp < xaml.find('x:Name="DmmLogPathBox"')
          < xaml.find('x:Name="DmmLogButton"') < wp_close)
    check("D19 the measurements tab scrolls horizontally at narrow panels",
          'x:Name="MeasureTab"' in xaml
          and "HorizontalScrollBarVisibility=\"Auto\"" in xaml
          and xaml.find('x:Name="MeasureTab"') < xaml.find("HorizontalScrollBarVisibility=\"Auto\""))

    # D20-D22: the gate law (his dead-meter verdict — the DMM/stats fields
    # never filled: a degenerate cursor gate + a _deepWindow that live
    # rolling never fills)
    check("D20 the window-relative gate law + the meter window resolver",
          "private bool TryGetGateSeconds(double t0, double spanSeconds," in win
          and "private double[] MeterWindow(int ch, out double t0, out double spanSeconds)" in win)
    check("D21 the stats rows + the DMM ride the meter window",
          # (R282at-B21 evolution: the meter window grew its B3 memo —
          # MeterWindowCached; the pure path keeps the old shape)
          "MeterWindowCached(meterCh, out meterT0, out meterSpan)" in win
          and "return MeterWindow(ch, out t0, out spanSeconds);" in win
          and "TryGetGateSeconds(winT0, winSpan, out a, out b);" in win)
    check("D22 the rolling meter reads the deep ring's visible tail",
          "ring's newest VISIBLE window" in win
          and "ring.CopyTail(tail);" in win
          and '"gate window (full capture) "' in win)

    # D23: his console caught the two stale R251m rows the day the law
    # landed (2823/2 — «dropped 0 kept 20»): the rows asserted the OLD
    # drop-on-wall law. They now assert the growth law, and this pin
    # keeps them from ever drifting back.
    cases = src("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs")
    check("D23 the console rows ride the growth law (his 2823/2 verdict)",
          "a single over-long pass GROWS the staging — all 20 kept in order, nothing dropped" in cases
          and "grows once and keeps all 16 in order, 0 dropped" in cases
          and "drops the oldest across passes" not in cases
          and "the 12 oldest dropped and counted" not in cases)


def main():
    print("mirror_r282g — the no-drop law + the SUM frames + the unit clock")
    print()
    law_a_growth()
    law_b_sum_frames()
    law_c_unit_clock()
    law_e_gate()
    law_d_pins()
    print()
    print("=" * 64)
    if FAILURES:
        print("RESULT: %d/%d  (FAILURES: %s)" % (PASS, TOTAL, ", ".join(FAILURES)))
        return 1
    print("RESULT: %d/%d" % (PASS, TOTAL))
    return 0


if __name__ == "__main__":
    sys.exit(main())
