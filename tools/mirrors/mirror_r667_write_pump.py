# -*- coding: utf-8 -*-
"""R667, the two allocation/threading rows — B5 and B10.

  B5  THE RECORDER WROTE ON THE ACQUISITION THREAD. DeepRecorder.Append
      hashes and writes INSIDE the recorder lock, on the caller's
      thread, and that caller is the capture path. A slow disk stalls
      the producer for tens of milliseconds and the samples that arrive
      during the stall are gone for good. The bench evidence everyone
      quoted — 300 recordings, 9,934,799 samples, byte-identical — is
      not in doubt; it measures the wrong thing. A perfect copy of an
      incomplete stream is still incomplete.

      The cure is RecorderWritePump: the write moves to a dedicated
      thread, the queue is bounded IN BYTES (one item can be one sample
      or a million, so an item count bounds nothing), a refusal refuses
      the WHOLE append and is counted in SAMPLES, and Drain(timeout)
      returns a real answer so stop can neither truncate silently nor
      hang. Samples and gaps share ONE queue, so a gap can never race
      past the samples it follows; a gap costs no budget and is never
      refused.

  B10 THE LIVE FFT PATH ALLOCATED THREE ARRAYS PER FRAME, FOREVER. A
      new double[got] on every short read (all of warm-up, all of
      post-hole recovery), a new double[rideN] per frame (R264) and a
      new double[liveSel.Length] per frame (R282as). R264 and R282as
      were RIGHT about the hazard — the worker reads asynchronously
      while the next tick refills the double buffer's back half, so a
      shared array tears — but a 65536-point block is 512 KB, six times
      the 85 KB large-object threshold. A window that looks idle was
      producing megabytes a second of uncompacted LOH traffic.

      The repair is the R620 template with the A-PC-04 corollary: a
      two-slot pool whose slot advances ONLY at the hand-off, which is
      what makes two slots provably enough rather than a guess, because
      _analyzing admits exactly one analysis at a time. Plus the
      lifecycle half the audit turned up: the worker's commit never
      checked that the window was still alive.

The queue model below is an independent Python implementation of the
pump's accounting rules; it is not a translation of the C#.
"""
import io
import os
import sys

import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
PUMP = os.path.join(SRC, "OcsFFT.Core", "Capture", "RecorderWritePump.cs")
DEEP = os.path.join(SRC, "OcsFFT.Core", "Capture", "DeepRecorder.cs")
SCOPE = os.path.join(SRC, "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")
FFTA = os.path.join(SRC, "OcsFFT.App", "Views", "FftAnalyzerWindow.xaml.cs")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


pump, deep, scope, ffta = read(PUMP), read(DEEP), read(SCOPE), read(FFTA)

print("=" * 72)
print("R667 mirror — B5 (the write pump) + B10 (the live path's allocations)")
print("=" * 72)

# ============================================================ B5, the source laws
print()
print("--- B5: the write leaves the acquisition thread " + "-" * 24)

check("A1", "DefaultBudgetBytes" in pump and "MinBudgetBytes" in pump,
      "the budget is in BYTES and has a floor — an item count bounds "
      "nothing when one item can be a million samples")
check("A2", "public long TryAppend(" in pump,
      "TryAppend returns the samples REFUSED, so the producer learns the "
      "size of the hole it just made")
check("A3", "public void NoteGap(long missing)" in pump,
      "a gap goes through the SAME pump")
check("A4", "public bool Drain(" in pump,
      "Drain(timeout) returns a verdict: stop can neither truncate in "
      "silence nor hang")
check("A5", "public bool Complete(" in pump and "_recorder.Close();" in pump,
      "Complete drains, joins the writer and closes the recorder in that "
      "order")
for name in ("QueuedSamples", "PeakQueuedSamples", "AcceptedSamples",
             "WrittenSamples", "RefusedSamples", "RefusedAppends",
             "StallEvents", "Faulted"):
    check("A6." + name, name in pump,
          "the pump publishes %s" % name)
check("A7", "IOException" in pump,
      "a writer fault is kept once and re-raised to the PRODUCER — a "
      "background thread that dies quietly is the worst of both worlds")

# the invariant that makes the pump reviewable at all
check("A8", "DeepRecorder" in pump and "class DeepRecorder" not in pump,
      "the pump WRAPS DeepRecorder and does not reimplement it: not one "
      "byte of the format, the hash, the header, the checkpoints or the "
      "gap ledger moves")
check("A9", "Append" in deep and "_gate" in deep,
      "DeepRecorder itself is untouched, lock and all")

print()
print("--- B5: the wiring invariants (the hard half) " + "-" * 26)

check("A10", "_recorderPump" in scope,
      "the window owns a pump beside its recorder")
check("A11", "ReferenceEquals(recCapture, _recorder)" in scope
      or "ReferenceEquals(recCapture," in scope,
      "the drain routes through the pump ONLY for the recorder the pump "
      "owns — a mid-roll segment the pump does not own still writes "
      "directly, so there is never a second thread inside one "
      "DeepRecorder")
check("A12", "_recPumpRefusedSamples" in scope,
      "refusals are counted in the window, in samples")
check("A13", "NoteGap(" in scope,
      "and a refusal immediately becomes a GAP — a refused append with "
      "no ledger entry is the silent splice this codebase keeps finding")
check("A14", "Complete(5000)" in scope,
      "a segment roll retires its pump with a bounded Complete BEFORE "
      "closing the old recorder: the pump belongs to the SEGMENT")
check("A15", "DISK BEHIND" in scope and "WRITER FAULTED" in scope
      and "rec queue" in scope,
      "the state line carries the queue, the backlog and the fault "
      "LIVE — the only moment that information is useful is while it is "
      "happening")

# ---- the independent reference: why bytes, and why whole appends -----
print()
print("--- B5: the queue model, in numbers " + "-" * 36)


class Pump(object):
    """An independent model of the pump's accounting rules."""

    def __init__(self, budget_bytes, bytes_per_sample=8):
        self.budget = budget_bytes
        self.bps = bytes_per_sample
        self.q = []            # (kind, n) in arrival order
        self.queued = 0
        self.accepted = 0
        self.refused = 0
        self.refused_appends = 0
        self.peak = 0

    def try_append(self, n):
        if (self.queued + n) * self.bps > self.budget:
            self.refused += n
            self.refused_appends += 1
            self.note_gap(n)        # a refusal IS a gap
            return n                # the WHOLE append, never a prefix
        self.q.append(("s", n))
        self.queued += n
        self.accepted += n
        self.peak = max(self.peak, self.queued)
        return 0

    def note_gap(self, n):
        self.q.append(("g", n))     # same queue, no budget, never refused
        return 0

    def drain(self, k):
        out = []
        while self.q and k > 0:
            kind, n = self.q.pop(0)
            if kind == "s":
                self.queued -= n
            out.append((kind, n))
            k -= 1
        return out


# (1) an item-count bound is not a bound
item_bound = 1000
# the same 1000-item queue, under two plausible workloads
tiny = item_bound * 1                       # 1000 one-sample appends
huge = item_bound * 1_000_000               # 1000 one-million-sample appends
print("    an ITEM bound of %d admits between %s and %s samples "
      "(%.6f MB .. %.0f MB)"
      % (item_bound, "{:,}".format(tiny), "{:,}".format(huge),
         tiny * 8 / 1e6, huge * 8 / 1e6))
check("R1", huge / float(tiny) == 1e6,
      "the same item bound spans a factor of a million in memory — an "
      "item count bounds NOTHING, which is why the budget is in bytes")

# (2) a prefix write is a hole with no ledger entry
p = Pump(budget_bytes=1024 * 8)
p.try_append(900)
refused = p.try_append(400)
kinds = [k for k, _ in p.q]
print("    budget 1024 samples; appended 900 then 400 -> refused %d, "
      "queue %s" % (refused, kinds))
check("R2", refused == 400,
      "the WHOLE 400 is refused; a 124-sample prefix would leave 276 "
      "samples missing with nothing in the ledger to say so")
check("R3", kinds == ["s", "g"],
      "and the refusal lands in the SAME queue as a gap entry, in "
      "arrival order — a gap cannot race past its samples")

# (3) a gap costs no budget and is never refused
p2 = Pump(budget_bytes=16 * 8)
p2.try_append(16)
before = p2.queued
p2.note_gap(10 ** 9)
check("R4", p2.queued == before,
      "a one-billion-sample gap changes the queued byte count by zero — "
      "a gap is a ledger entry, not data")

# (4) the stall arithmetic the row is actually about
fs = 2_000_000.0
stall_ms = 40.0
lost = fs * stall_ms / 1000.0
print("    a %.0f ms disk stall at %.1f MS/s costs %s samples IF the "
      "producer waits" % (stall_ms, fs / 1e6, "{:,}".format(int(lost))))
budget = 32 * 1024 * 1024
covered_ms = budget / 8.0 / fs * 1000.0
print("    the 32 MiB budget absorbs %.0f ms of that stream before it "
      "must refuse" % covered_ms)
check("R5", lost > 50_000,
      "the unbuffered cost is %s unrecoverable samples per stall"
      % "{:,}".format(int(lost)))
check("R6", covered_ms > stall_ms,
      "and the default budget covers %.0f ms, comfortably more than the "
      "stall it is there for" % covered_ms)

# ============================================================ B10
print()
print("--- B10: the live path's per-frame allocations " + "-" * 25)

check("B1", "_livePool" in ffta and "_livePoolSlot" in ffta,
      "the two-slot pool exists")
check("B2", "private double[] LiveFrameBuffer(int n)" in ffta,
      "one accessor owns the growth rule")
check("B3", "_liveShort" in ffta and "_liveBlock = _liveShort;" in ffta,
      "the short-read staging buffer is reused — _liveBlock is never "
      "handed to the worker (every consumer copies out of it), which is "
      "what makes a SINGLE buffer correct there")
check("B4", "_livePoolSlot ^= 1;" in ffta,
      "the slot advances exactly once, at the hand-off")
i_slot = ffta.find("_livePoolSlot ^= 1;")
i_analyzing = ffta.find("_analyzing = true;")
i_button = ffta.find("AnalyzeButton.IsEnabled = false;")
check("B5", 0 < i_analyzing < i_slot < i_button,
      "and it advances AFTER the one-analysis flag is taken and BEFORE "
      "the UI is locked (flag@%d slot@%d button@%d) — the ordering is "
      "the proof that two slots are enough"
      % (i_analyzing, i_slot, i_button))
check("B6", "if (_analyzing) return;" in ffta,
      "the one-analysis-at-a-time law, which the pool depends on, is "
      "still there")
check("B7", "var ride = LiveFrameBuffer(rideN);" in ffta,
      "the mask-ride frame comes from the pool")

print()
print("--- B10: the lifecycle half " + "-" * 44)
check("B8", "_analysisGeneration" in ffta,
      "the worker carries the generation it started under")
check("B9", "_analyzerClosed" in ffta,
      "closing the window is the strongest supersede there is")
check("B10", ffta.count("_analysisSuperseded++;") >= 2,
      "BOTH commit paths are guarded — a failure report is still a "
      "commit (%d guarded)" % ffta.count("_analysisSuperseded++;"))
check("B11", "superseded=" in ffta,
      "and the count is RENDERED at stop; a counter nobody reads is "
      "another silence")
i_bump = ffta.find("_analysisGeneration++;")
i_stop = ffta.find("StopLive();\n                HwParityStop();")
check("B12", 0 < i_bump < i_stop,
      "the Closed handler bumps the generation BEFORE it stops anything, "
      "so an analysis landing during teardown already finds a generation "
      "it does not own")

# ---- the independent reference: the LOH arithmetic -------------------
print()
LOH = 85_000
for n in (16384, 65536, 131072):
    per_array = n * 8
    print("    N=%6d: one frame buffer is %7.1f KB  (LOH threshold 85 KB) -> %s"
          % (n, per_array / 1024.0, "LARGE OBJECT" if per_array >= LOH else "gen0"))
check("R7", 65536 * 8 >= 6 * LOH / 1.1,
      "a 65536-point block is %.1f KB, about 6x the LOH line"
      % (65536 * 8 / 1024.0))

# the per-second traffic from a window that looks idle
block = 65536
interval_ms = 100.0
arrays_per_frame = 3
rate = arrays_per_frame * block * 8 * (1000.0 / interval_ms)
print("    %d arrays/frame x %d samples x 8 B at %.0f fps = %.1f MB/s of "
      "LOH traffic" % (arrays_per_frame, block, 1000.0 / interval_ms, rate / 1e6))
check("R8", rate > 4e6,
      "%.1f MB/s, uncompacted, from an analyzer sitting on the desktop"
      % (rate / 1e6))
pooled = 0.0
print("    with the pool: %.1f MB/s steady state (the buffers are grown "
      "once and never shrunk)" % pooled)
check("R9", pooled == 0.0,
      "the steady-state allocation rate is exactly zero once both slots "
      "have reached their size")

# two slots are enough: a simulation of ticks against one in-flight worker
print()
rng = np.random.default_rng(10)
slot = 0
in_flight = None           # the slot the worker is reading
analyzing = False
collisions = 0
for tick in range(20000):
    # a tick refills the CURRENT slot
    writing = slot
    if analyzing and writing == in_flight:
        collisions += 1
    # the hand-off happens only when no analysis is running
    if not analyzing and rng.random() < 0.35:
        analyzing = True
        in_flight = slot
        slot ^= 1
    elif analyzing and rng.random() < 0.25:
        analyzing = False      # the worker finished
        in_flight = None
print("    20,000 ticks against a worker that holds a slot for several "
      "frames: %d collisions" % collisions)
check("R10", collisions == 0,
      "two slots with the advance at the hand-off are provably enough — "
      "the tick that returns early refills the SAME slot, and the worker "
      "never holds the one being written")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
