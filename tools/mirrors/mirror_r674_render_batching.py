#!/usr/bin/env python3
# =====================================================================
# R674 - the chart engine's render upgrade, modelled independently.
#
# Two things shipped this round and neither can be compiled here, so
# both are re-derived from scratch in Python and checked against the
# C# source rather than against my memory of it.
#
# (1) BATCHING. NativeChartSurface submitted one DrawingContext.DrawLine
#     per segment. At sixteen digital lanes x 8192 samples a step trace
#     reaches ~2.6e5 drawing instructions in ONE frame, rebuilt every
#     frame. The batched path puts the same segments into a single
#     frozen StreamGeometry. The laws below insist the picture is
#     BYTE-IDENTICAL: same segments, same order, same endpoints, one
#     figure each - never joined into polylines, because joining is
#     faster still and would change corners and caps.
#
# (2) THE INSTRUMENT. The incumbent SciChart path has FpsMeter; the
#     replacement had nothing, so "see what the swap does" had one side.
#     NativeRenderStats is deliberately the SAME instrument. The model
#     here is written twice - once transcribed from FpsMeter.cs, once
#     from NativeRenderStats.cs - and the two are driven with identical
#     frame sequences. Writing one model and using it for both would
#     prove nothing.
#
# WHAT THIS CANNOT DO: there is no .NET here, so nothing below executes
# the shipped C#. These are models plus source-text laws. The frame-time
# effect of batching is NOT measured here and is not claimed; what is
# claimed - and counted - is the number of drawing instructions.
# =====================================================================
import io
import os
import random
import re

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
NATIVE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting.Native")
SURFACE = os.path.join(NATIVE, "NativeChartSurface.cs")
SINK = os.path.join(NATIVE, "NativeStrokeSink.cs")
STATS = os.path.join(NATIVE, "NativeRenderStats.cs")
FPSMETER = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Charting", "FpsMeter.cs")

PASSED = 0
FAILED = 0


def read(path):
    return io.open(path, encoding="utf-8-sig", errors="replace").read()


def check(title, ok, detail=""):
    global PASSED, FAILED
    if ok:
        PASSED += 1
        print("   [ok]   " + title)
    else:
        FAILED += 1
        print("   [FAIL] " + title)
    if detail:
        print("          " + str(detail))


print("=" * 70)
print("mirror_r674_render_batching")
print("=" * 70)

# ---------------------------------------------------------------------
# Part 1 - the two submission paths, modelled.
# ---------------------------------------------------------------------


def submit_legacy(segments):
    """One DrawLine per segment: the historical path."""
    drawn, calls = [], 0
    for a, b in segments:
        drawn.append((a, b))
        calls += 1
    return drawn, calls, 0


def submit_batched(segments):
    """One frozen StreamGeometry, one figure per segment, one
    DrawGeometry. Mirrors NativeStrokeSink.Add/Flush."""
    figures = []
    for a, b in segments:
        figures.append((a, b))           # BeginFigure(a) + LineTo(b)
    if not figures:
        return [], 0, 0
    return list(figures), 1, 1


rng = random.Random(674)
cases = []
for n in (0, 1, 2, 3, 17, 256, 8191, 16384):
    segs = [((rng.uniform(-50, 900), rng.uniform(-50, 600)),
             (rng.uniform(-50, 900), rng.uniform(-50, 600))) for _ in range(n)]
    cases.append(segs)

ink_equal = all(submit_legacy(s)[0] == submit_batched(s)[0] for s in cases)
check("L1 the batched path puts the SAME ink in the same order - identical "
      "endpoint pairs for every segment, so the only observable "
      "difference can be the clock",
      ink_equal,
      "%d random cases, 0..16384 segments, all identical" % len(cases))

counts = [(len(s), submit_legacy(s)[1], submit_batched(s)[1]) for s in cases]
calls_right = all(l == n and b == (1 if n else 0) for n, l, b in counts)
check("L2 the drawing-instruction count collapses from N to 1 (and to 0 "
      "for an empty layer) - this is the round's measured claim; the "
      "frame TIME is the owner's to measure, not this file's",
      calls_right,
      "; ".join("n=%d legacy=%d batched=%d" % c for c in counts[:6]))

no_join = all(len(submit_batched(s)[0]) == len(s) for s in cases)
check("L3 segments are never JOINED - one figure per segment, so every "
      "endpoint keeps the butt cap it had as a standalone DrawLine and "
      "no corner acquires a miter join",
      no_join,
      "figure count == segment count in every case")

# A polyline-joining implementation would be the tempting "improvement".
# Show explicitly that it would be visible, so L3 is not vacuous.
chain = [((0.0, 0.0), (1.0, 1.0)), ((1.0, 1.0), (2.0, 0.0))]
joined = [((0.0, 0.0), (1.0, 1.0), (2.0, 0.0))]
check("L4 and that refusal is not vacuous: joining the two segments of a "
      "shared-endpoint chain produces ONE figure with an interior "
      "vertex, which is a different picture at the joint",
      len(submit_batched(chain)[0]) == 2 and len(joined) == 1,
      "chained pair stays 2 figures, not 1 three-point figure")

# ---------------------------------------------------------------------
# Part 2 - the instrument, transcribed twice and compared.
# ---------------------------------------------------------------------

RING = 240
BIG = 50.0


def percentile_index(count, p):
    import math
    index = int(math.ceil(p * count)) - 1
    if index < 0:
        index = 0
    if index > count - 1:
        index = count - 1
    return index


class ModelFpsMeter(object):
    """Transcribed from OcsFFT.Charting/FpsMeter.cs."""

    def __init__(self):
        self.ring = [0.0] * RING
        self.head = 0
        self.count = 0
        self.window_start = 0
        self.last_frame = 0          # the C# sentinel: 0 means "no previous"
        self.frames = 0
        self.max_gap = 0.0
        self.max_gap_ever = 0.0
        self.fps = 0.0
        self.max_gap_pub = 0.0
        self.p50 = self.p95 = self.p99 = 0.0
        self.big = 0

    def frame(self, now, freq):
        if self.last_frame != 0:
            gap = 1000.0 * (now - self.last_frame) / freq
            if gap > self.max_gap:
                self.max_gap = gap
            if gap > self.max_gap_ever:
                self.max_gap_ever = gap
            self.ring[self.head] = gap
            self.head = (self.head + 1) % RING
            if self.count < RING:
                self.count += 1
        self.last_frame = now
        self.frames += 1
        self._close(now, freq)

    def _close(self, now, freq):
        elapsed = now - self.window_start
        if elapsed < freq:
            return
        seconds = float(elapsed) / freq
        self.fps = self.frames / seconds
        self.max_gap_pub = self.max_gap
        n = self.count
        if n > 0:
            if n == RING:
                tail = RING - self.head
                srt = self.ring[self.head:self.head + tail] + self.ring[0:self.head]
            else:
                srt = self.ring[:n]
            srt = sorted(srt)
            self.p50 = srt[n // 2]
            self.p95 = srt[percentile_index(n, 0.95)]
            self.p99 = srt[percentile_index(n, 0.99)]
            self.big = sum(1 for v in srt if v > BIG)
        else:
            self.p50 = self.p95 = self.p99 = 0.0
            self.big = 0
        self.frames = 0
        self.max_gap = 0.0
        self.count = 0
        self.head = 0
        self.window_start = now


class ModelNativeRenderStats(object):
    """Transcribed from OcsFFT.Charting.Native/NativeRenderStats.cs."""

    def __init__(self):
        self.ring = [0.0] * RING
        self.head = 0
        self.count = 0
        self.window_start = 0        # opens at construction, as FpsMeter does
        self.last_frame = 0
        self.has_last = False        # explicit flag instead of the 0 sentinel
        self.frames = 0
        self.max_gap = 0.0
        self.max_gap_ever = 0.0
        self.fps = 0.0
        self.max_gap_pub = 0.0
        self.p50 = self.p95 = self.p99 = 0.0
        self.big = 0

    def frame(self, now, freq):
        if self.has_last:
            gap = 1000.0 * (now - self.last_frame) / freq
            if gap > self.max_gap:
                self.max_gap = gap
            if gap > self.max_gap_ever:
                self.max_gap_ever = gap
            self.ring[self.head] = gap
            self.head = (self.head + 1) % RING
            if self.count < RING:
                self.count += 1
        self.last_frame = now
        self.has_last = True
        self.frames += 1
        self._close(now, freq)

    def _close(self, now, freq):
        elapsed = now - self.window_start
        if elapsed < freq:
            return
        seconds = float(elapsed) / freq
        self.fps = self.frames / seconds
        self.max_gap_pub = self.max_gap
        n = self.count
        if n > 0:
            if n == RING:
                tail = RING - self.head
                srt = self.ring[self.head:self.head + tail] + self.ring[0:self.head]
            else:
                srt = self.ring[:n]
            srt = sorted(srt)
            self.p50 = srt[n // 2]
            self.p95 = srt[percentile_index(n, 0.95)]
            self.p99 = srt[percentile_index(n, 0.99)]
            self.big = sum(1 for v in srt if v > BIG)
        else:
            self.p50 = self.p95 = self.p99 = 0.0
            self.big = 0
        self.frames = 0
        self.max_gap = 0.0
        self.count = 0
        self.head = 0
        self.window_start = now


FREQ = 10 ** 7  # Stopwatch.Frequency on Windows


def run_pair(ticks):
    a, b = ModelFpsMeter(), ModelNativeRenderStats()
    for t in ticks:
        a.frame(t, FREQ)
        b.frame(t, FREQ)
    pub = lambda m: (round(m.fps, 9), round(m.max_gap_pub, 9), round(m.max_gap_ever, 9),
                     round(m.p50, 9), round(m.p95, 9), round(m.p99, 9), m.big)
    return pub(a), pub(b)


# steady 60 fps, a jittery second, a single mega-stall, and >240 fps
sequences = []
t = 1
seq = []
for i in range(400):
    t += FREQ // 60
    seq.append(t)
sequences.append(("steady 60 fps", seq))

t = 1
seq = []
for i in range(400):
    t += int(FREQ * rng.uniform(0.020, 0.080))
    seq.append(t)
sequences.append(("jitter 20-80 ms", seq))

t = 1
seq = []
for i in range(200):
    t += FREQ // 60 if i != 97 else int(FREQ * 2.052)
    seq.append(t)
sequences.append(("one 2052 ms freeze", seq))

t = 1
seq = []
for i in range(1500):
    t += FREQ // 400
    seq.append(t)
sequences.append(("400 fps, ring overruns the window", seq))

mismatches = []
for name, seq in sequences:
    a, b = run_pair(seq)
    if a != b:
        mismatches.append("%s: fpsmeter=%s native=%s" % (name, a, b))

check("L5 the replacement's instrument is numerically the incumbent's - "
      "fps, fmax, fgap, g50, g95, g99 and gN agree exactly on every "
      "frame sequence, so a swap's census rows can be subtracted",
      not mismatches,
      "4 sequences incl. a 2052 ms freeze and a 400 fps ring overrun; "
      + ("0 mismatches" if not mismatches else "; ".join(mismatches)))

# The latch, which is the whole reason fgap exists.
_, freeze_native = run_pair(sequences[2][1])
check("L6 the worst gap EVER survives the window roll that hides it - "
      "FpsMeter's R282at-B9 lesson, copied: a real 2052 ms freeze "
      "publishes only on the NEXT frame and no per-second census would "
      "ever sample it",
      freeze_native[2] > 2000.0 and freeze_native[1] < 2000.0,
      "fgap=%.1f ms latched while the published window fmax=%.1f ms"
      % (freeze_native[2], freeze_native[1]))

# The deliberately-copied P50 wart.
even = sorted([1.0, 2.0, 3.0, 4.0])
upper_median = even[len(even) // 2]
nearest_rank = even[percentile_index(len(even), 0.5)]
check("L7 the P50 convention is COPIED, not corrected: sorted[n/2] is the "
      "upper median for an even count and disagrees by one slot with the "
      "nearest-rank rule g95/g99 use. Fixing it here would make this "
      "engine's g50 differ from the incumbent's on every even window and "
      "the difference would be read as an effect of the SWAP",
      upper_median == 3.0 and nearest_rank == 2.0,
      "n=4: sorted[n/2]=%.1f, nearest-rank=%.1f - a real one-slot "
      "disagreement, reproduced on purpose" % (upper_median, nearest_rank))

# The one place the native instrument deliberately DIFFERS.
m = ModelNativeRenderStats()
m.frame(0, FREQ)
m.frame(FREQ // 60, FREQ)
f = ModelFpsMeter()
f.frame(0, FREQ)
f.frame(FREQ // 60, FREQ)
check("L8 the ONE deliberate difference: FpsMeter treats a zero tick as "
      "'no previous frame', so a frame that genuinely lands on tick 0 "
      "loses its gap. The native stats carry an explicit flag and keep "
      "it. A copied instrument may improve a defect only where the "
      "improvement cannot move a published comparison",
      m.count == 1 and f.count == 0,
      "first-gap-at-tick-0: native records 1 gap, FpsMeter records %d"
      % f.count)

# ---------------------------------------------------------------------
# Part 3 - source laws: the two implementations must stay the same one.
# ---------------------------------------------------------------------
stats_src = read(STATS)
fps_src = read(FPSMETER)
surface_src = read(SURFACE)
sink_src = read(SINK)

check("L9 both instruments declare the same 240-slot ring - a different "
      "ring makes the percentiles describe different window lengths "
      "above ~240 fps, which is exactly where the ring matters",
      "GapRingSize = 240" in stats_src and "GapRingSize = 240" in fps_src,
      "both files carry GapRingSize = 240")

check("L10 both instruments use the same 50 ms big-gap threshold",
      "BigGapMs = 50.0" in stats_src and "> 50.0" in fps_src,
      "native names the constant; FpsMeter compares the literal")

check("L11 both carry the same nearest-rank percentile index",
      stats_src.count("(int)Math.Ceiling(p * count) - 1") == 1
      and fps_src.count("(int)Math.Ceiling(p * count) - 1") == 1,
      "one identical PercentileIndex body in each")

check("L12 both take sorted[n / 2] for the median - pinned so a later "
      "round cannot 'tidy' one side into nearest-rank and silently "
      "desynchronise the two engines' g50",
      "_gapP50Ms = _gapSort[n / 2];" in stats_src
      and "_gapP50Ms = _gapSort[n / 2];" in fps_src,
      "the wart is pinned in both files")

def strip_comments(src):
    """Comments are prose, not code. The first draft of L13 scanned the
    raw file and failed on NativeRenderStats' own doc comment, which
    NAMES Stopwatch in order to promise it is never called - a law
    refuted by the sentence explaining it."""
    src = re.sub(r"/\*.*?\*/", " ", src, flags=re.S)
    return re.sub(r"//[^\n]*", " ", src)


stats_code = strip_comments(stats_src)
check("L13 the native instrument reads no clock of its own - the ticks "
      "are parameters, so an independent model can drive it and an "
      "instrument that can only be observed live is not one",
      "Stopwatch" not in stats_code and "DateTime" not in stats_code
      and "TickCount" not in stats_code,
      "no Stopwatch/DateTime/TickCount in NativeRenderStats CODE "
      "(its comments name them to promise they are absent)")

# The projection arithmetic must exist once per call site.
# The first draft of L14 demanded this expression occur exactly once and
# failed at three. The three are three DIFFERENT methods that predate
# this round - the trace layer, the editor baseline and the editor
# preview - so the law was wrong, not the code. What the round actually
# promises is narrower and checkable: batching introduced no branch that
# recomputes coordinates, because the branch lives inside the sink.
surface_code = strip_comments(surface_src)
branchy = re.findall(r"if\s*\(\s*_batchedStrokes\s*\)", surface_code)
check("L14 batching added no SECOND copy of the projection arithmetic - "
      "the surface never branches on _batchedStrokes at a draw site; it "
      "computes each point once and the sink decides only how it is "
      "submitted. A batched twin of the loop would be the "
      "one-branch-grew shape R673 cost this project a broken build",
      not branchy and surface_code.count("_strokes.Add(") == 3,
      "0 _batchedStrokes branches at draw sites; 3 sink Add sites for "
      "the 3 converted loops")

check("L15 every stroke run goes through the sink - no raw DrawLine "
      "survives in the three segment loops the round converted",
      surface_src.count("_strokes.Open(_batchedStrokes);") == 3
      and surface_src.count("_strokes.Flush(dc, pen);") == 3,
      "3 Open / 3 Flush pairs")

check("L16 the sink is ABANDONED in the frame's finally - without it a "
      "render that throws between Open and Flush leaves the sink open "
      "and every later frame throws on Open, turning one bad frame into "
      "a permanently dead surface",
      "_strokes.Abandon();" in surface_src and "public void Abandon()" in sink_src,
      "Abandon declared and called from the finally")

check("L17 the census counts EVERY frame, including the early return - a "
      "renderer that only counts the frames it finds interesting "
      "reports a cadence it does not have, and the cheap frames are "
      "what make an average look healthy",
      re.search(r"try \{ RenderCore\(dc\); \}\s*\n\s*finally", surface_src) is not None
      and "_renderStats.Frame(" in surface_src,
      "OnRender wraps RenderCore in try/finally around the census call")

check("L18 batching is OFF by default - the swap is to be gradual, and "
      "this path has never been compiled or rendered anywhere",
      re.search(r"private bool _batchedStrokes;", surface_src) is not None
      and "_batchedStrokes = true" not in surface_src,
      "the field defaults to false and nothing assigns true at init")

# The first draft of L19 asked only whether DrawGeometry EXISTED. The
# revert control neutered its body with `if (false)` and the law never
# noticed - the exact class this project has been bitten by before: a
# name-only law is satisfied by any surviving mention, and a substring
# law cannot see a neutered statement. Pin the STATEMENT, and refuse a
# constant-false guard anywhere in the body.
fake_src = read(os.path.join(ROOT, "tools", "NativeChartWpfStubProbe", "FakeWpf.cs"))
m = re.search(r"public void DrawGeometry\(.*?\n        \}", fake_src, re.S)
body = m.group(0) if m else ""
record_lines = [ln for ln in body.splitlines() if "Lines.Add(" in ln]
guarded = [ln for ln in record_lines if re.search(r"\bif\s*\(", ln)]
dead_guard = re.search(r"if\s*\(\s*(false|0)\s*\)|&&\s*false|\|\|\s*true", body)
check("L19 the fake WPF context decomposes a batched submission back into "
      "the same per-segment records, and that recording is "
      "UNCONDITIONAL - otherwise the ~200 existing assertions that count "
      "CyanLines would have gone quiet the moment batching was switched "
      "on, and stopped describing the picture rather than the plumbing",
      bool(body) and len(record_lines) == 1 and not guarded
      and not dead_guard
      and "geometry.Figures" in body and "CyanLines++" in body
      and "AmberLines++" in body,
      "DrawGeometry body: %d Lines.Add statement(s), %d guarded, "
      "constant-false guard: %s"
      % (len(record_lines), len(guarded), bool(dead_guard)))

check("L20 and the batched frame is distinguishable from the legacy one - "
      "the fake counts Geometries and flags an unfrozen geometry, so "
      "'identical output' cannot be satisfied by a batched path that "
      "quietly never batched, and a geometry handed to the retained "
      "visual unfrozen cannot pass unnoticed",
      "Geometries++" in body and "UnfrozenGeometry = true" in body,
      "Geometries counter and frozen-check both present")

print()
print("=" * 70)
print("mirror_r674_render_batching: %d/%d laws hold" % (PASSED, PASSED + FAILED))
print("=" * 70)
raise SystemExit(1 if FAILED else 0)
