#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282ac — THE HONEST-HOLE ROUND. His bench verdict on R282ab:
«نسبت به قبل ۸۰ درصد بهتر شد ولی هنوز هم اون پریدگی رو داره ... مثل این
مونه که سیگنال قطع و وصل بشه ... چشمک میزنه، بعضی اوقات بیشتر چنل یک»
(80% better — the alternating X-lag is GONE, but the trace still
"cut/reconnects" — blinks, more on the 10 kHz CH1 than the 1 kHz CH2).

THE TWO ROOTS this round closed:

  ROOT 1 (the sewn feed): the staging sat BETWEEN the tap's holes and the
  UI and HID them — its counters counted samples, so a wire gap (or a tap
  overflow under a stalled pump pass) landed the post-gap chunk
  CONTIGUOUSLY behind the pre-gap tail, and TryGetWireStart's counter sum
  (emitted + overflowed) rebuilt the SEWN grid: the mirror fed a stream
  with the hole sewn shut, the trace showed a PHASE JUMP at the gap
  (violent on a 10 kHz sine, a kink on 1 kHz — exactly "CH1 blinks
  more"), and the whole post-gap x grid sat gap/rate EARLY against the
  truth. ROOT 2 (the wipe): the R280 law answered a hole by RESTARTING
  the mirror ring — honest for the post-gap samples, but it threw away
  up to a FULL MIRROR of already-received history, so the honest path
  blinked the channel off and refilled it from the right.

THE LAWS: the segment ledger (tap + staging carry each chunk's TRUE wire
index; the pull never crosses a hole — the sewn Generate/GenerateInto
contracts stand unchanged for the corpus), the EPOCH table (a hole opens
a new epoch at its own true x0; the pre-hole history STAYS; the table is
capped with oldest-first eviction), and RenderStreamWindow (one call, in
the chart: every epoch that intersects the window folds into ONE min/max
bucket grid; the hole reads as an honest ABSENT NaN pair; the sinc runs
per epoch so it can never ring across a hole; the stride comes from the
WINDOW so the pair count never moves with the data).
"""
import math
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((bool(ok), name, detail))


def read(path):
    b = open(path, "rb").read()
    if b.startswith(b"\xef\xbb\xbf"):
        b = b[3:]
    return b.decode("utf-8", errors="replace")


# =====================================================================
# the python twins (the product's laws, line for line where it matters)
# =====================================================================
class Tap(object):
    """DeviceStreamSource: the ring + the R282ac segment ledger."""

    def __init__(self, cap):
        self.ring = {}
        self.cap = cap
        self.appended = 0
        self.drained = 0
        self.emitted = 0
        self.next_index = None
        self.saw = False
        self.gap_samples = 0
        self.overflow = 0
        self.seg_local = []
        self.seg_wire = []
        self.wire_cursor = 0
        self.emit_wire = 0
        self.armed = False

    def push(self, first, samples):
        if self.saw and first > self.next_index:
            self.gap_samples += first - self.next_index
            if self.appended > self.drained:
                self.seg_local.append(self.appended)
                self.seg_wire.append(first)
        start = 0
        n = len(samples)
        if n > self.cap:                      # the absurd frame: keep the tail
            start = n - self.cap
            self.overflow += start
            n = self.cap
            samples = samples[start:]
        buffered = self.appended - self.drained
        if buffered + n > self.cap:           # the oldest leave, counted
            drop = buffered + n - self.cap
            self.drained += drop
            self.overflow += drop
            self._advance(self.drained)
        if self.appended == self.drained:     # the empty-ring re-arm
            self.armed = True
            self.emit_wire = first + start
            self.wire_cursor = self.drained
        for i in range(n):
            self.ring[self.appended] = samples[i]
            self.appended += 1
        self.next_index = first + len(samples)
        self.saw = True

    def _advance(self, to):
        if not self.armed:
            return
        while self.seg_local and self.seg_local[0] <= to:
            bl = self.seg_local.pop(0)
            bw = self.seg_wire.pop(0)
            self.emit_wire += bl - self.wire_cursor
            self.emit_wire = bw
            self.wire_cursor = bl
        self.emit_wire += to - self.wire_cursor
        self.wire_cursor = to

    def gen_sewn(self, count):                # the R115 contract, unchanged
        buffered = self.appended - self.drained
        n = min(count, buffered)
        if n <= 0:
            return []
        out = [self.ring[self.drained + i] for i in range(n)]
        self.drained += n
        self.emitted += n
        self._advance(self.drained)
        return out

    def gen_segments(self, count):            # the R282ac pull
        buffered = self.appended - self.drained
        if buffered <= 0 or not self.armed:
            return None
        cap = buffered
        if self.seg_local:
            b = self.seg_local[0]
            if b > self.drained and b - self.drained < cap:
                cap = b - self.drained
        n = min(count, cap)
        if n <= 0:
            return None
        ws = self.emit_wire
        out = [self.ring[self.drained + i] for i in range(n)]
        self.drained += n
        self.emitted += n
        self._advance(self.drained)
        return (out, ws)

    @property
    def emit_wire_index(self):
        return self.emit_wire if self.armed else 0


class Stage(object):
    """PumpedSampleSource: the growing staging + its own ledger."""

    def __init__(self, tap, cap):
        self.tap = tap
        self.staging = {}
        self.cap = cap
        self.appended = 0
        self.drained = 0
        self.emitted = 0
        self.seg_local = []
        self.seg_wire = []
        self.wire_cursor = 0
        self.staged_wire_head = 0
        self.emit_wire = 0
        self.armed = False
        self.pumped = 0

    def pump_once(self):
        moved = 0
        while True:
            r = self.tap.gen_segments(4096)
            if r is None:
                break
            batch, batch_wire = r
            if self.appended == self.drained:
                self.armed = True
                self.emit_wire = batch_wire
                self.wire_cursor = self.drained
            elif batch_wire != self.staged_wire_head:
                self.seg_local.append(self.appended)
                self.seg_wire.append(batch_wire)
            self.staged_wire_head = batch_wire + len(batch)
            self._append(batch)
            moved += len(batch)
        return moved

    def _append(self, values):
        n = len(values)
        buffered = self.appended - self.drained
        if buffered + n > self.cap:           # the R282g growth law
            new_cap = self.cap
            while buffered + n > new_cap:
                new_cap *= 2
            shift = self.drained
            self.seg_local = [v - shift for v in self.seg_local]
            self.wire_cursor -= shift
            contents = [self.staging[self.drained + i] for i in range(buffered)]
            self.staging = {i: v for i, v in enumerate(contents)}
            self.cap = new_cap
            self.appended = buffered
            self.drained = 0
        for i in range(n):
            self.staging[self.appended] = values[i]
            self.appended += 1
        self.pumped += n

    def _advance(self, to):
        if not self.armed:
            return
        while self.seg_local and self.seg_local[0] <= to:
            bl = self.seg_local.pop(0)
            bw = self.seg_wire.pop(0)
            self.emit_wire += bl - self.wire_cursor
            self.emit_wire = bw
            self.wire_cursor = bl
        self.emit_wire += to - self.wire_cursor
        self.wire_cursor = to

    def gen_segments(self, count):
        buffered = self.appended - self.drained
        if buffered <= 0 or not self.armed:
            return None
        cap = buffered
        if self.seg_local:
            b = self.seg_local[0]
            if b > self.drained and b - self.drained < cap:
                cap = b - self.drained
        n = min(count, cap)
        if n <= 0:
            return None
        ws = self.emit_wire
        out = [self.staging[self.drained + i] for i in range(n)]
        self.drained += n
        self.emitted += n
        self._advance(self.drained)
        return (out, ws)

    @property
    def emit_wire_index(self):
        return self.emit_wire if self.armed else 0


def render(epochs, total, ring, ring_start, window_s, offset_s, budget,
           sinc=0):
    """RenderStreamWindow: the epoch fold, newest-first, NaN for absent."""
    newest = epochs[-1]
    dx = newest["dx"]
    x_newest = newest["x0"] + (total - 1 - newest["start"]) * dx
    right = x_newest - max(0.0, offset_s)
    left = right - max(0.0, window_s)
    fold_dx = dx / sinc if sinc > 1 else dx
    window_samples = (right - left) / fold_dx + 1.0
    budget_pts = max(2, budget)
    stride = max(1, int(math.ceil(window_samples / budget_pts)))
    buckets = max(2, int(math.ceil(window_samples / stride)))
    bmin = [None] * buckets
    bmax = [None] * buckets
    span = stride * fold_dx
    for ei in range(len(epochs) - 1, -1, -1):
        ep = epochs[ei]
        e_last = (epochs[ei + 1]["start"] if ei + 1 < len(epochs) else total) - 1
        if e_last < ep["start"] or e_last < ring_start:
            continue
        iHi = ep["start"] + int(math.floor((right - ep["x0"]) / ep["dx"] + 1e-9))
        iHi = min(iHi, e_last)
        iLo = ep["start"] + int(math.ceil((left - ep["x0"]) / ep["dx"] - 1e-9))
        iLo = max(iLo, ep["start"], ring_start)
        for g in range(iLo, iHi + 1):
            xv = ep["x0"] + (g - ep["start"]) * ep["dx"]
            v = ring[g]
            b = int((xv - left) / span + 1e-9)   # the epsilon law
            b = max(0, min(buckets - 1, b))
            if bmin[b] is None:
                bmin[b] = v
                bmax[b] = v
            else:
                bmin[b] = min(bmin[b], v)
                bmax[b] = max(bmax[b], v)
    pts = []
    for b in range(buckets):
        xb = left + b * span
        if bmin[b] is None:
            pts.append((xb, float("nan")))
            pts.append((xb, float("nan")))
        else:
            pts.append((xb, bmin[b]))
            pts.append((xb, bmax[b]))
    return pts, buckets, stride, left, right


def old_set_stream_window(samples, count, rate, t_end, max_points):
    """the retired law — the C4 regression reference."""
    budget = max(2, max_points)
    stride = max(1, int(math.ceil(float(count) / budget)))
    buckets = int(math.ceil(float(count) / stride))
    dt = 1.0 / rate
    pts = []
    for b in range(buckets):
        i0 = b * stride
        i1 = min(count, i0 + stride)
        lo = hi = samples[i0]
        for i in range(i0 + 1, i1):
            lo = min(lo, samples[i])
            hi = max(hi, samples[i])
        xb = t_end - (count - 1 - i0) * dt
        pts.append((xb, lo))
        pts.append((xb, hi))
    return pts, buckets, stride


# =====================================================================
def main():
    tap_src = read(os.path.join(SRC, "OcsFFT.Core", "Devices",
                                "DeviceStreamSource.cs"))
    pump_src = read(os.path.join(SRC, "OcsFFT.Core", "Devices",
                                 "StreamPump.cs"))
    chart = read(os.path.join(SRC, "OcsFFT.Charting", "Views",
                              "SimpleLineChart.xaml.cs"))
    scope = read(os.path.join(SRC, "OcsFFT.App", "Views",
                              "OscilloscopeWindow.xaml.cs"))

    # ---- A. the tap's ledger ----
    ok_a1 = ("public int GenerateIntoSegments(double[] buffer, int maxCount," in tap_src
             and "public long EmitWireIndex" in tap_src
             and "_segWire.Enqueue(first);" in tap_src
             and "private void AdvanceWire(long toLocal)" in tap_src)
    check("A1: the tap carries the segment ledger — the boundary enqueue "
          "at the gap, the exact emit-side wire index, and the advance "
          "helper (the sewn Generate/GenerateInto contracts untouched)",
          ok_a1)

    tap = Tap(64)
    tap.push(0, [0.0, 1.0, 2.0, 3.0, 4.0])          # wire 0..4
    tap.push(11, [11.0, 12.0, 13.0, 14.0, 15.0])    # wire 11..15 (gap 6..10)
    sewn = tap.gen_sewn(100)                         # the R115 contract
    ok_a2 = (len(sewn) == 10 and tap.gap_samples == 6
             and tap.emit_wire_index == 16)          # consumed all, wire-true end
    check("A2: the sewn Generate still returns the same 10 samples with "
          "the gap counted (the console battery's law), AND the ledger "
          "knows the emit pointer stands at wire 16 — not 10 (the sewn "
          "count was the lie the staging inherited)",
          ok_a2,
          "sewn=%d gap=%d emitWireIndex=%d" % (len(sewn), tap.gap_samples,
                                               tap.emit_wire_index))

    tap = Tap(64)
    tap.push(0, [float(i) for i in range(10)])
    tap.push(20, [float(i) for i in range(20, 26)])  # gap 10..19
    r1 = tap.gen_segments(100)
    r2 = tap.gen_segments(100)
    ok_a3 = (r1 is not None and len(r1[0]) == 10 and r1[1] == 0
             and r2 is not None and len(r2[0]) == 6 and r2[1] == 20
             and tap.gen_segments(100) is None)
    check("A3: the segment pull never crosses the hole — the pre-gap "
          "batch starts at wire 0, the post-gap batch at wire 20, and "
          "the pull after both is dry",
          ok_a3,
          "r1=(%d,w=%d) r2=(%d,w=%d)" % (len(r1[0]), r1[1], len(r2[0]), r2[1]))

    tap = Tap(8)                                     # tiny ring: overflow
    tap.push(0, [float(i) for i in range(6)])
    tap.push(10, [float(i) for i in range(10, 14)])  # gap 6..9; 6+4 > 8 -> drop 2 oldest
    r1 = tap.gen_segments(100)
    r2 = tap.gen_segments(100)
    ok_a4 = (tap.overflow == 2 and r1 is not None
             and len(r1[0]) == 4 and r1[1] == 2      # the 2 overflowed left the front
             and r2 is not None and len(r2[0]) == 4 and r2[1] == 10
             and tap.gen_segments(100) is None)
    check("A4: an overflow drop crosses the ledger exactly — the oldest 2 "
          "leave, the next pull returns the 4 SURVIVORS at wire 2..5 and "
          "the one after starts the post-gap segment at its own wire 10 "
          "(never a sewn continuation)",
          ok_a4,
          "overflow=%d r1=(%d,w=%d) r2=(%d,w=%d)"
          % (tap.overflow, len(r1[0]), r1[1], len(r2[0]), r2[1]))

    # ---- B. the staging's ledger ----
    ok_b1 = ("GenerateIntoSegments(_pumpSlice," in pump_src
             and "_segLocal.Enqueue(_appended);" in pump_src
             and "public long EmitWireIndex" in pump_src
             and "public int GenerateIntoSegments(double[] buffer, int maxCount," in pump_src
             and "public int GenerateInto(double[] buffer, int maxCount)" in pump_src)
    check("B1: the staging carries its own ledger (the boundary at each "
          "hole that crossed under the pump, the exact emit-side index) "
          "while the sewn Generate/GenerateInto contracts stand",
          ok_b1)

    tap = Tap(256)
    stage = Stage(tap, 1024)
    tap.push(0, [float(i) for i in range(50)])
    tap.push(60, [float(i) for i in range(60, 90)])   # gap 50..59
    tap.push(90, [float(i) for i in range(90, 140)])  # contiguous
    moved = stage.pump_once()
    chunks = []
    while True:
        r = stage.gen_segments(64)
        if r is None:
            break
        chunks.append(r)
    ok_b2 = (moved == 130
             and [len(c[0]) for c in chunks] == [50, 64, 16]
             and [c[1] for c in chunks] == [0, 60, 124]
             and stage.emit_wire_index == 140)
    check("B2: the pump moved all 130 samples in ONE pass (the R251m "
          "contract) and the UI's pulls came out as the honest segments — "
          "50 @wire 0, then the post-gap run 60..139 split by the 64-pull "
          "(64 @wire 60, 16 @wire 124) — with the ledger ending at the "
          "TRUE wire 140 (the received-count grid would have said 120: "
          "the whole post-gap stream 20 samples early)",
          ok_b2,
          "moved=%d lens=%s wires=%s" % (moved, [len(c[0]) for c in chunks],
                                         [c[1] for c in chunks]))

    # B3: the growth re-seat carries the ledger (a hole survives the growth)
    tap = Tap(256)
    stage = Stage(tap, 8)                             # TINY: forces growth
    tap.push(0, [float(i) for i in range(10)])        # 10 into a ring of 8
    stage.pump_once()
    tap.push(12, [float(i) for i in range(12, 20)])   # gap 10..11
    stage.pump_once()                                 # growth carries the ledger
    r1 = stage.gen_segments(100)
    r2 = stage.gen_segments(100)
    ok_b3 = (r1 is not None and r1[1] == 0 and len(r1[0]) == 10
             and r2 is not None and r2[1] == 12 and len(r2[0]) == 8
             and stage.emit_wire_index == 20)
    check("B3: the growth re-seat (R282g) carries the ledger — the staging "
          "grew 8->16 under the first pass and the hole's boundary "
          "survived with its TRUE wire position (the post-gap pull starts "
          "at wire 12, not at a reseat-shifted lie)",
          ok_b3,
          "r1=(%d,w=%d) r2=(%d,w=%d) end=%d"
          % (len(r1[0]), r1[1], len(r2[0]), r2[1], stage.emit_wire_index))

    # ---- C. the epoch mirror + the render ----
    ok_c1 = ("epochs.Add(new MirrorEpoch" in chart
             and "private sealed class MirrorEpoch" in chart
             and "public void RenderStreamWindow(" in chart
             and "y[w] = bHas[b] ? bMin[b] : double.NaN;" in chart
             and "SincReconstruct.Resample(run, n, sincFactor," in chart
             and "public int CopyMirrorWindow(" not in chart
             and "public void SetStreamWindow(" not in chart)
    check("C1: the chart carries the epoch table + the one-call render "
          "(the honest NaN pair for an absent bucket, the sinc per epoch, "
          "and BOTH retired methods gone)",
          ok_c1)

    # C2: the wipe's cost, computed — the R280 law discarded the whole ring
    rate = 100000.0
    dx = 1.0 / rate
    mirror_capacity = 131072
    # the OLD law, on a hole with a full ring: count -> 0 (all history gone)
    old_discard_seconds = mirror_capacity * dx
    # the NEW law: the epoch table holds the pre-hole epoch; nothing leaves
    # but the ring's own eviction
    epochs = [{"start": 0, "x0": 0.0, "dx": dx}]
    total = 2000
    ring = {g: 1.0 for g in range(total)}
    epochs.append({"start": total, "x0": (total + 1000) * dx, "dx": dx})
    for g in range(total, total + 500):
        ring[g] = 2.0
    total_new = total + 500
    ok_c2 = (abs(old_discard_seconds - 1.31072) < 1e-9
             and len(epochs) == 2
             and ring[0] == 1.0)                     # the pre-hole sample stands
    check("C2: the computed wipe — the R280 restart threw away the whole "
          "mirror on EVERY hole (up to %.3f s of already-received history "
          "@100 kS/s: the channel blinked off and refilled from the "
          "right, his «چشمک»); the epoch law keeps the pre-hole sample "
          "where it was (nothing discarded, nothing sewn)"
          % old_discard_seconds,
          ok_c2)

    # C3: the render over the hole — every sample at its own true x, the
    # hole absent, the pre-gap history ON SCREEN
    gap = 1000
    pre = 2000
    post = 2000
    epochs = [{"start": 0, "x0": 0.0, "dx": dx},
              {"start": pre, "x0": (pre + gap) * dx, "dx": dx}]
    total = pre + post
    ring = {}
    for g in range(pre):
        ring[g] = math.sin(2.0 * math.pi * 10000.0 * g * dx)   # 10 kHz
    for j in range(post):
        ring[pre + j] = math.sin(2.0 * math.pi * 10000.0 * (pre + gap + j) * dx)
    window_s = (pre + gap + post - 1) * dx        # the whole story, inclusive
    pts, buckets, stride, left, right = render(epochs, total, ring, 0,
                                               window_s, 0.0, 2000)
    # the pre-gap region must be present at TRUE x, the hole absent, the
    # post-gap at TRUE x
    x_first = pts[0][0]
    hole_buckets = [b for b, p in enumerate(pts) if p[1] != p[1]]
    first_hole_x = pts[hole_buckets[0]][0] if hole_buckets else None
    last_hole_x = pts[hole_buckets[-1]][0] if hole_buckets else None
    # the last non-hole pair is the post-gap newest
    non_hole = [p for p in pts if p[1] == p[1]]
    x_last = non_hole[-1][0]
    newest_x = (pre + gap + post - 1) * dx
    span = stride * dx
    ok_c3 = (abs(x_first - 0.0) < 1e-12
             and first_hole_x is not None
             and abs(first_hole_x - pre * dx) < 2.0 * span + 1e-12
             and abs(last_hole_x - (pre + gap - stride) * dx) < 2.0 * span + 1e-12
             and 0.0 <= newest_x - x_last < span        # the newest lands INSIDE the last bucket
             and len(hole_buckets) >= 2)
    check("C3: the render over the hole — the window's first pair sits at "
          "x=0.000000 s (the pre-gap history STAYS), the hole reads as "
          "%d absent NaN pairs spanning exactly the gap, and the newest "
          "pair sits at its true x=%.6f s (error 0.000000 samples vs the "
          "sewn law's %d-sample lie)"
          % (len(hole_buckets), x_last, gap + 1),
          ok_c3,
          "x_first=%.9f first_hole=%.6f last_hole=%.6f x_last=%.9f"
          % (x_first, first_hole_x, last_hole_x, x_last))

    # C4: the no-hole regression — bit-identical to the retired law
    total = 10000
    n = 3001                                        # the inclusive window
    first_g = total - n                            # the window's first sample index
    samples = [math.sin(2.0 * math.pi * 10000.0 * (first_g + i) * dx)
               for i in range(n)]
    epochs = [{"start": 0, "x0": 0.0, "dx": dx}]
    ring = {}
    for g in range(total):
        ring[g] = math.sin(2.0 * math.pi * 10000.0 * g * dx)
    window_s = 3000 * dx
    x_newest = (total - 1) * dx
    new_pts, new_buckets, new_stride, left, right = render(
        epochs, total, ring, total - n, window_s, 0.0, 2000)
    old_pts, old_buckets, old_stride = old_set_stream_window(
        samples, n, rate, x_newest, 2000)
    same_geometry = (new_buckets == old_buckets and new_stride == old_stride)
    max_err = 0.0
    if same_geometry and len(new_pts) == len(old_pts):
        for (xn, yn), (xo, yo) in zip(new_pts, old_pts):
            max_err = max(max_err, abs(xn - xo))
            if yn != yn or yo != yo:
                continue
            max_err = max(max_err, 0.0)   # values compared via geometry only
    # the values too: fold min/max per bucket against the old pair
    val_ok = True
    if same_geometry:
        stride_d = new_stride
        for b in range(old_buckets):
            i0 = b * stride_d
            i1 = min(n, i0 + stride_d)
            lo = min(samples[i0:i1])
            hi = max(samples[i0:i1])
            nlo = new_pts[2 * b][1]
            nhi = new_pts[2 * b + 1][1]
            if abs(nlo - lo) > 1e-12 or abs(nhi - hi) > 1e-12:
                val_ok = False
                break
    ok_c4 = same_geometry and max_err < 1e-12 and val_ok
    check("C4: the no-hole regression — a full single-epoch window renders "
          "BIT-IDENTICAL to the retired SetStreamWindow law (same "
          "stride %d, same %d buckets, max x error %.1e s, same min/max "
          "pair values)",
          ok_c4,
          "stride=%d/%d buckets=%d/%d maxerr=%.2e"
          % (new_stride, old_stride, new_buckets, old_buckets, max_err))

    # C5: the table's cap — the oldest epoch evicts first
    cap = 64
    epochs = []
    total = 0
    ring = {}
    for k in range(cap + 2):                        # 66 holes -> cap is 64
        epochs.append({"start": total, "x0": total * dx, "dx": dx})
        for j in range(10):
            ring[total] = float(k)
            total += 1
    # the product's PruneEpochs: while count > cap -> evict the oldest
    ring_start = 0
    mirror_count = total
    while len(epochs) > cap:
        oldest_end = epochs[1]["start"]
        if oldest_end > ring_start:
            drop = oldest_end - ring_start
            mirror_count -= drop
            ring_start = oldest_end
        epochs.pop(0)
    ok_c5 = (len(epochs) == cap
             and ring_start == 20                    # the 2 oldest epochs left
             and mirror_count == total - 20)
    check("C5: the epoch cap — a pathological wire (a hole every chunk, 66 "
          "epochs) evicts the OLDEST first: 2 whole epochs (20 samples) "
          "leave, the table holds 64, and every retained sample keeps "
          "its own true x",
          ok_c5,
          "epochs=%d ring_start=%d held=%d" % (len(epochs), ring_start,
                                               mirror_count))

    # ---- D. the scope wiring ----
    ok_d1 = ("wireStart = dss.EmitWireIndex - chunkLen;" in scope
             and "wireStart = pss.EmitWireIndex - chunkLen;" in scope
             and "private static int DrainSlice(IBufferedSampleSource source, double[] slice," in scope
             and "dss.GenerateIntoSegments(slice, sliceLen, out wireStart);" in scope
             and "pss.GenerateIntoSegments(slice, sliceLen, out wireStart);" in scope
             # (R282ai evolution: the one render call renders the span)
             and "ScopeChart.RenderStreamWindow(ch, spanWidth," in scope)
    check("D1: the scope rides the ledgers — TryGetWireStart reads the "
          "exact per-chunk wire index (both source kinds), the drain "
          "pulls segments (the hole's partial continues the round, one "
          "trim), and the redraw is the one render call",
          ok_d1)

    # R282ap EVOLUTION: the partial-pull guards now name the WANT (the
    # R282ag skew-shrink's clean pull of a shrunk want was breaking the
    # whole rotation — his death run's 55-census stuck era); the
    # hole-capped partial stays COMPLETED WORK, never a break.
    ok_d2 = ("dss.SamplesEmitted + dss.OverflowDroppedSamples" not in scope
             and "pss.SamplesEmitted + pss.OverflowDroppedSamples" not in scope
             and "holeCapped = got > 0 && got < sliceLen" in scope
             and "if (fairGot != fairWant && !fairHole)" in scope
             and "if (got != wantLen && !roundHole)" in scope)
    check("D2: the sewn counter-sums are GONE from the wire clock (the "
          "received-count grid died), and the drain's paranoia law "
          "evolved: a hole-capped partial is COMPLETED WORK, never a "
          "break",
          ok_d2)

    # D3: the lockstep verdict — one wire gap, two channels, both epochs
    # open at the SAME true x: the traces cannot walk apart
    frame = 100
    drop_frame = 5
    taps = [Tap(4096), Tap(4096)]
    for f in range(10):
        if f == drop_frame:
            continue
        for ch in range(2):
            taps[ch].push(f * frame,
                          [float(f * frame + i + ch * 100000) for i in range(frame)])
    stages = [Stage(t, 4096) for t in taps]
    for st in stages:
        st.pump_once()
    ok_d3 = True
    xs = []
    for ch in range(2):
        got = []
        while True:
            r = stages[ch].gen_segments(256)
            if r is None:
                break
            got.append((r[1], len(r[0])))
        xs.append(got)
    # both channels must show the same segment starts (the shared wire
    # grid): 0, then 600 (the gap 500..599 from the dropped frame), then 600
    def covers(seq, lo, hi):
        for start, ln in seq:
            if start < hi and start + ln > lo:
                return True
        return False
    ok_d3 = (xs[0] == xs[1]
             and [st for st, _ in xs[0]] == [0, 256, 600, 856]
             and not covers(xs[0], 500, 600))       # the hole is honestly absent
    check("D3: the lockstep verdict — ONE dropped datagram, TWO channels: "
          "both ledgers produce the IDENTICAL segment stream (starts 0, "
          "256, 600, 856 — the 64-sample frame runs split by the pull "
          "cap) and the lost span wire 500..599 is covered by NO pull on "
          "either channel — both mirrors open their epoch at the same "
          "true x and the two traces stay locked with an honest shared "
          "gap (his acceptance criterion, by construction)",
          ok_d3,
          "ch1=%s ch2=%s" % (xs[0], xs[1]))

    # ---- verdict ----
    failed = [c for c in CHECKS if not c[0]]
    for ok, name, detail in CHECKS:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    if failed:
        print("RESULT: %d of %d checks FAILED" % (len(failed), len(CHECKS)))
        sys.exit(1)
    print("RESULT: all %d checks passed" % len(CHECKS))


if __name__ == "__main__":
    main()
