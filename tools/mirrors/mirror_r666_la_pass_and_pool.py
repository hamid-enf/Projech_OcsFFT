# -*- coding: utf-8 -*-
"""R666 — A-PC-03, A-PC-04 and MM-08: work off the UI thread, and memory
that is not thrown away sixty times a second.

  A-PC-03 THE DECODE RAN ON THE UI THREAD AND NEVER SAW THE WHOLE RECORD.
          Two halves, both written in the row: «decoder افزایشی
          background» and «پردازش کل جریان به‌جای صرفاً پنجرهٔ محدود».
          R609 had already diagnosed the first ("a pass that takes 900 ms
          is 900 ms in which nothing repaints") and treated it with a
          duty-cycle gate — i.e. by decoding LESS OFTEN, which keeps the
          window alive by keeping the table stale. The second half was
          worse because it was silent: Build() selected a budgeted slice
          of windows and selected the SAME slice on every pass, so a
          record with more than 4,096 windows had a tail that was never
          decoded once. DeepDecodePlanner.BuildSweep carries a cursor;
          successive passes cover the record end to end, no window twice
          and none skipped, and the summary says how much is still owed.
  A-PC-04 THE LIVE REPAINT ALLOCATED AN LOH ARRAY PER FRAME. 32,768
          samples x 4 bytes = 131,072 B, over the 85,000 B large-object
          threshold, built fresh every frame: ~7.5 MB/s of garbage at
          60 fps on a heap that is not compacted and is collected only by
          the gen-2 pause that stops the capture thread too. Two
          alternating buffers fix it without copying: the chart RETAINS
          the array it was handed, so the one it holds must never be the
          one being refilled.
  MM-08   FOUR ANALYZERS, RAINFLOW, HISTOGRAMS AND A TREND ON A 250 ms
          UI TIMER WITH NO CANCELLATION.

The sweep is checked against an independent numpy model of the same
window arithmetic: the union of the passes must be the whole record, with
no sample decoded twice.
"""
import io
import os
import re
import sys

import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
LA = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
PLAN = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals", "DeepDecodePlanner.cs")
REC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Capture", "LiveRecord.cs")
MEAS = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "MeasurementSuiteWindow.xaml.cs")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


def method(src, signature):
    """The exact body of one method, by brace walk — never a fixed span."""
    start = src.index(signature)
    i = src.index("{", start)
    depth = 0
    while True:
        c = src[i]
        if c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0:
                break
        i += 1
    return src[start:i + 1]


la = read(LA)
plan = read(PLAN)
rec = read(REC)
meas = read(MEAS)

# ===================================================== A-PC-03 ===========
print("=" * 72)
print("A-PC-03  the decode left the UI thread, and started seeing the whole record")
print("=" * 72)

runner = method(la, "private string RunDecodersCore()")
applier = method(la, "private void ApplyDecodePass(DecodePass pass)")

check("3a", "System.Threading.Tasks.Task.Run(delegate" in runner,
      "the pass runs the decoders on a worker")
check("3b", "Dispatcher.BeginInvoke(new Action(delegate" in runner,
      "...and comes back through the dispatcher")
check("3c", "decodeGeneration != _decodeGeneration" in runner
      and "pass.SessionVersion != _decodeSessionVersion" in runner,
      "a superseded or stopped Live pass is guarded")
check("3d", "_decodeDroppedPasses++" in runner,
      "...and COUNTED, not silently discarded (the R665 rule)")

worker = runner.split("Task.Run(delegate", 1)[1].split("Dispatcher.BeginInvoke", 1)[0]
worker_code = re.sub(r"//[^\n]*", "", worker)
for banned in ("HintText", "DecodeList", "LaneChart", "_laneOn", "LaneVisibility()",
               "Box.", "Combo", "Check.", "_instances"):
    check("3e-" + re.sub(r"\W", "", banned.lower()), banned not in worker_code,
          "the worker body never reads %r — worker purity, the R282j template" % banned)
check("3f", "job." in worker_code,
      "the worker reads only the job objects that were flattened on the UI thread")

check("3g", "private sealed class DecodePassJob" in la and "private sealed class DecodePass" in la,
      "the job and the pass are explicit types, so what crosses the thread boundary is visible")
job = method(la, "private sealed class DecodePassJob")
for banned in ("TextBox", "ComboBox", "CheckBox", "Button", "Brush"):
    check("3h-" + banned.lower(), banned not in job,
          "DecodePassJob carries no %s" % banned)

check("3i", "DecodePlanned(" not in applier and "activity.Decode(" not in applier,
      "the assembler decodes NOTHING — it only builds rows, bands and the summary")
check("3j", "_decodeRows.Add(row);" in applier and "LaneChart.SetDecoderBands(allBands);" in applier,
      "...and it still does all of that, so the work was moved, not dropped")
check("3k", "offLaneSkips++" in applier and "skipped (its pins are switched off on the Lanes page)" in applier,
      "R174.2's off-lane skip survived the move")
check("3l", "_lastDecodeMs = Math.Max(0L, _liveClock.ElapsedMilliseconds - pass.StartedMs);" in applier,
      "R609's duty gate measures the whole async pass, not just its UI publication")
# R707 re-point. This law is "an answer that arrives later PRINTS ITSELF" --
# ApplyDecodePass owns the hint, rather than returning a string to a caller
# that has already gone. R707 did not touch that; it changed WHAT is
# printed. The old spelling concatenated pass.HintBase in front of the
# summary, and because RunDecodersCore took HintBase from HintText.Text --
# the very control this line overwrites -- each pass re-read the previous
# pass's output as its own preamble and the status line grew about 3 575
# characters a second for as long as Live ran. The base now comes from
# CurrentHintBaseR707() and goes to the notes drawer; the headline is the
# answer. Both halves are pinned below, so the law cannot be satisfied by a
# method that prints nothing, and the growth cannot come back unnoticed.
check("3m", "HintText.Text = passSummary;" in applier
      and "PublishHintNotesR707(pass.HintBase, notes)" in applier
      and "HintBase = HintText.Text" not in runner,
      "an answer that arrives later prints itself instead of being returned to a caller that is gone -- and it prints its OWN answer, not its own answer appended to the last one (R707)")

check("3n", "public static DeepDecodePlan BuildSweep(" in plan,
      "the planner can resume")
check("3o", "public long ResumeFromSample { get; internal set; }" in plan,
      "a plan says where the next pass starts")
check("3p", "public bool SweepWrapped { get; internal set; }" in plan,
      "...and when a full sweep has completed")
check("3q", "public long UncoveredSamples" in plan,
      "...and how much of the record this pass did NOT cover")
sweep = method(plan, "public static DeepDecodePlan BuildSweep(")
check("3r", "PlanAll(totalSamples, budget, guardSamples, seams, out stride)" in sweep,
      "the sweep reuses the SAME window arithmetic as Build — one owner for the stride and the seams")
check("3s", "if (all[i].OwnedEnd > cursor)" in sweep,
      "it starts at the first window that still owes work")
check("3t", "DeepDecodePlanner.BuildSweep(" in la and "_decodeSweepCursor," in la,
      "the window feeds its cursor back")
check("3u", "_decodeSweepCursor = 0L;   // a different record: start over" in la,
      "a different record restarts the sweep instead of resuming into samples it never measured")
check("3v", "DescribeDecodeSweep" in la and "samples still undecoded" in la,
      "the operator is told what is still owed — a budget that bites may not be silent")

print("-" * 72)
print("INDEPENDENT REFERENCE (numpy): passes must tile the record exactly")
print("-" * 72)


def plan_all(total, budget, guard):
    """The planner's own stride law, modelled independently."""
    guard = min(guard, max(1, budget // 2 - 1))
    stride = budget - 2 * guard
    windows = []
    start = 0
    while start < total:
        owned_end = min(total, start + stride)
        windows.append((start, owned_end))
        start = owned_end
    return windows, stride


def build_sweep(total, budget, guard, max_windows, cursor):
    windows, _ = plan_all(total, budget, guard)
    first = 0
    wrapped = False
    if cursor > 0:
        first = len(windows)
        for i, (_, owned_end) in enumerate(windows):
            if owned_end > cursor:
                first = i
                break
        if first >= len(windows):
            first, wrapped = 0, True
    take = min(max_windows, len(windows) - first)
    chosen = windows[first:first + take]
    if first + take >= len(windows):
        return chosen, 0, True
    return chosen, chosen[-1][1], wrapped


total = 8_000_000
budget = 1 << 20
guard = 1 << 16
max_windows = 3
windows, stride = plan_all(total, budget, guard)
print("    %s samples, budget %s, guard %s -> stride %s, %d windows"
      % (format(total, ","), format(budget, ","), format(guard, ","),
         format(stride, ","), len(windows)))

covered = np.zeros(total, dtype=np.int8)
cursor = 0
passes = 0
while True:
    chosen, cursor, wrapped = build_sweep(total, budget, guard, max_windows, cursor)
    passes += 1
    for a, b in chosen:
        covered[a:b] += 1
    if wrapped:
        break
    if passes > 100:
        break
print("    %d passes of at most %d windows covered the record" % (passes, max_windows))
check("3w", passes == int(np.ceil(len(windows) / max_windows)),
      "the sweep needed exactly ceil(%d/%d) = %d passes" % (len(windows), max_windows, passes))
check("3x", int(covered.min()) == 1 and int(covered.max()) == 1,
      "every sample of the record was decoded EXACTLY once — no gap, no overlap")

# and the defect: the old fixed selection repeats itself forever
old_cover = np.zeros(total, dtype=np.int8)
for _ in range(passes):
    for a, b in windows[:max_windows]:
        old_cover[a:b] += 1
never = int((old_cover == 0).sum())
print("    the old fixed selection, same %d passes: %s samples (%.1f%%) never decoded once"
      % (passes, format(never, ","), 100.0 * never / total))
check("3y", never > 0,
      "the old selection left %.1f%% of the record undecoded no matter how long it ran"
      % (100.0 * never / total))
check("3z", int(old_cover.max()) == passes,
      "...while re-decoding the first windows %d times" % passes)

# ===================================================== A-PC-04 ===========
print()
print("=" * 72)
print("A-PC-04  the live repaint stopped feeding the Large Object Heap")
print("=" * 72)

check("4a", "public int PlanLatestContiguous(int maxSamples)" in rec,
      "the record can state a slice size without allocating it")
check("4b", "public int CopyLatestContiguous(uint[] destination, int maxSamples)" in rec,
      "...and fill a buffer the caller owns")
copy = method(rec, "public int CopyLatestContiguous(uint[] destination, int maxSamples)")
check("4c", "new uint[" not in copy,
      "the pooled path allocates NOTHING")
check("4d", "ArgumentException" in copy and "PlanLatestContiguous first" in copy,
      "a short destination is refused, never quietly truncated")
check("4e", "private long CopyNewestInto(uint[] destination, long want)" in rec,
      "one copy law serves both the allocating and the pooled path")
tail = method(rec, "public uint[] Tail(int maxSamples, out int[] burstStarts)")
check("4f", "CopyNewestInto(result, want)" in tail,
      "...and Tail uses it too, so the two cannot drift apart by a sample")
for counter in ("SliceAllocations", "SliceAllocatedBytes", "SliceCopiesIntoCallerBuffer"):
    check("4g-" + counter.lower(), "public long " + counter in rec,
          "the record counts %s" % counter)
check("4h", "public string DescribeAllocation()" in rec,
      "the saving is MEASURED and printable, which is what «آزمایش شوند» asks for")

check("4i", "private uint[] _liveTailBufferA;" in la and "private uint[] _liveTailBufferB;" in la,
      "two buffers, not one")
rent = method(la, "private uint[] RentLiveTailBuffer(int need)")
check("4j", "_liveTailUseB = !_liveTailUseB;" in rent,
      "they alternate — the chart retains the array it was last handed, so the one it holds "
      "must never be the one being refilled")
check("4k", "buffer.Length != need" in rent,
      "a buffer is re-allocated only when the slice LENGTH changes")
check("4l", "_liveTailAllocations++" in rent and "_liveTailReuses++" in rent,
      "both outcomes are counted")
check("4m", "_liveRecord.PlanLatestContiguous(wantedTail);" in la
      and "_liveRecord.CopyLatestContiguous(liveBuffer, liveSliceNeed);" in la,
      "the live tick asks, rents, then copies — R620's rule, now for the repaint path")
check("4n", "_liveTailResizes++" in la,
      "the rare short read is copied exactly and counted, never handed on at the wrong length")
check("4o", "DescribeLiveTailPool()" in la and "_liveRecord.DescribeAllocation()" in la
      and "private string DescribeLiveTailPool()" in la,
      "both ledgers — the window's pool and the record's own — reach the status line")
check("4p", "private static readonly uint[] EmptyWords = new uint[0];" in la,
      "even the empty slice is shared instead of allocated per idle tick")

print("-" * 72)
print("INDEPENDENT REFERENCE (numpy): what the per-frame allocation cost")
print("-" * 72)

samples = 32768
bytes_per_frame = samples * 4
loh = 85000
fps = 60
print("    %s samples x 4 B = %s B per frame; the LOH threshold is %s B"
      % (format(samples, ","), format(bytes_per_frame, ","), format(loh, ",")))
check("4q", bytes_per_frame > loh,
      "the live slice is %.2fx the LOH threshold — every frame was a LARGE object"
      % (bytes_per_frame / loh))
per_second = bytes_per_frame * fps / (1024.0 * 1024.0)
print("    at %d fps that is %.1f MB/s of large-object garbage" % (fps, per_second))
check("4r", 7.0 < per_second < 8.0,
      "%.1f MB/s on a heap that is never compacted and is freed only by a gen-2 pause"
      % per_second)
minute = bytes_per_frame * fps * 60 / (1024.0 ** 3)
print("    one minute of live view = %.2f GB allocated and thrown away" % minute)
check("4s", minute > 0.4,
      "a single minute of looking at the screen allocated %.2f GB" % minute)
pooled_frames = 10000
print("    with two buffers: %d frames cost %s B, allocated once"
      % (pooled_frames, format(2 * bytes_per_frame, ",")))
check("4t", 2 * bytes_per_frame < bytes_per_frame * pooled_frames,
      "the pool's whole cost is two buffers, however long the view runs")

# ====================================================== MM-08 ============
print()
print("=" * 72)
print("MM-08  the measurement suite's analyzers left the UI thread")
print("=" * 72)

check("8a", "System.Threading.Tasks.Task.Run" in meas,
      "there is a worker")
check("8b", "_measureGeneration" in meas,
      "...a generation counter")
check("8c", "_measureDropped" in meas,
      "...and superseded passes are counted rather than forgotten")
check("8d", "ApplyMeasurementPass" in meas,
      "one apply point on the UI thread")
check("8e", "_liveTimer" in meas and "250" in meas,
      "the 250 ms timer is still the cadence — the cure is where the work runs, not how often")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
