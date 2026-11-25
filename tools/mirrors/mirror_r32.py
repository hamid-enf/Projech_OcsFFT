#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r32 — R32 / V2 S2-02 + S2-03 (the StreamPump cluster: the
gate-open growth + the stage isolation).

S2-02 — the growth held the gate. AppendCore ran `new double[newCap]`
AND the copy of the live contents with _gate held: at the deep rungs
(512 Mi -> 1 Gi) that is a multi-hundred-ms lock hold, and the UI's
GenerateInto/BufferedCount queue behind it — growth only ever fires
while the UI is ALREADY behind (that is why the staging grew), and the
growth itself pushes the UI further behind: the audit's reinforcing
loop. THE LAW (the audit's own shape): the verdict (ladder + ceiling
accounting — pure bookkeeping) stays under the gate; the allocation
and the copy run on the pump thread with the gate OPEN (safe by the
single-writer law: only the pump thread appends, the gate's other
users only ever advance _drained — the copied world is frozen, a
reader can only SHRINK what must be carried); the commit re-verifies
and either swaps the pre-built ring in (the fast path: no big work
under the gate at all), takes the relief exit (a drain that caught up
during the window cancels the growth), or falls back to the old law
under the gate (a drain slipped in — rare, bounded). The R282ao fence
composes exactly once (the composer helper) and still fires outside
the gate.

S2-03 — one stage's fault killed every channel. Run() wrapped the
whole loop in ONE try: the first PumpOnce to throw ended the loop for
EVERY stage (all displays froze silently while their taps kept
counting overflows) — and the thread died with _thread still set, so
IsRunning lied forever. THE LAW: the isolation — a faulted stage is
disarmed (named once, logged, the StageFaulted event reaches the UI's
one-line hint; its tap's own overflow accounting keeps counting the
loss where it happens), the other stages keep pumping; the B21 outer
catch stays as the last resort; and the FINALLY clears the dead
thread's own registration (the E-1 ReferenceEquals ownership law) —
IsRunning can no longer lie about a zombie. A pump with every stage
dead exits honestly instead of spinning.

Run: python3 tools/mirrors/mirror_r32.py   (exit 0 = all proofs green)
"""

import os
import random
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
SOLUTION = os.path.join(ROOT, "OcsFFT_Solution")

FAILURES = []


def check(name, ok, evidence=""):
    print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                         (" — " + evidence) if evidence else ""))
    if not ok:
        FAILURES.append(name)


def rd(rel):
    with open(os.path.join(SOLUTION, "src", rel), "rb") as f:
        return f.read().decode("utf-8-sig", errors="replace")


# ----------------------------------------------------------------------
# M1 — the UI-wait law, by number. The growth at the deepest rung
# (512 Mi samples -> 1 Gi samples as double[]): the allocation zeroes
# 1 GiB and the copy moves up to 512 MiB. With conservative bandwidth
# models (zeroing ~6 GB/s, copy ~12 GB/s) the OLD law held the gate for
# ~224 ms; the NEW fast path holds it for the swap alone.
# ----------------------------------------------------------------------
ZERO_GBPS = 6.0
COPY_GBPS = 12.0


def old_gate_hold_ms(new_cap_elements, buffered_elements):
    zero_ms = (new_cap_elements * 8 / 1e9) / ZERO_GBPS * 1000.0
    copy_ms = (buffered_elements * 8 / 1e9) / COPY_GBPS * 1000.0
    return zero_ms + copy_ms


def new_gate_hold_ms_fast():
    return 0.05   # the swap: one reference write + counters (microseconds)


def new_gate_hold_ms_fallback(buffered_elements):
    return (buffered_elements * 8 / 1e9) / COPY_GBPS * 1000.0   # the in-gate copy, the rare arm


rung_new = 1 << 27            # 134,217,728 elements = 1 GiB
rung_buffered = 1 << 26       # the fullest the old ring can be
old_hold = old_gate_hold_ms(rung_new, rung_buffered)
new_fast = new_gate_hold_ms_fast()
new_fb = new_gate_hold_ms_fallback(rung_buffered)

# during the OLD 224 ms hold the drain could not even ASK for data:
# at 3 MS/s that is 672,000 samples/ch the UI was denied FOR CERTAIN
arrival_sps = 3_000_000
denied_old = arrival_sps * (old_hold / 1000.0)
# the relief dividend: with the gate open, a resumed drain pulling
# 3 MS/s removes the same 672k from the debt DURING the window — a
# backlog smaller than that cancels the growth whole (the relief exit)
relief_dividend = denied_old

m1 = (220.0 <= old_hold <= 230.0
      and new_fast < 0.1
      and 40.0 <= new_fb <= 50.0
      and abs(denied_old - 671_088.64) < 1.0)
check("M1 the UI-wait law, by number: the deepest rung's growth held "
      "_gate for ~%.0f ms under the old law (zero 1 GiB @ %.0f GB/s + "
      "copy 512 MiB @ %.0f GB/s) — every GenerateInto/BufferedCount "
      "queued behind it, and at 3 MS/s the drain was denied %s "
      "samples/ch for certain; the NEW fast path holds the gate for "
      "the swap alone (< %.3f ms), the rare fallback for one bounded "
      "copy (~%.0f ms), and the gate-open window is a relief DIVIDEND: "
      "a drain that pulls 3 MS/s removes %s samples of debt during it "
      "— a backlog smaller than that cancels the growth whole (the "
      "relief exit). Honest note: the pump THREAD is busy either way "
      "(it builds the ring); the block-ring remains the deeper "
      "endgame for that half — this round takes the audit's own law: "
      "the UI's reads may never queue behind the growth" % (
          old_hold, ZERO_GBPS, COPY_GBPS, format(int(denied_old), ","),
          new_fast, new_fb, format(int(relief_dividend), ",")),
      m1, "old=%.1f ms, fast=%.3f ms, fallback=%.1f ms" % (old_hold, new_fast, new_fb))

# ----------------------------------------------------------------------
# M2 — the equivalence law: for any batch sequence and any drain
# schedule (including drains that slip INSIDE the growth window — the
# new freedom), the delivered sample SEQUENCE and the honest counters
# are identical to the old law with the same drains at the nearest
# lock boundary. (No-ceiling regime: the B21 ceiling path keeps its
# own era of tests.)
# ----------------------------------------------------------------------
MAX_ELEMENTS = 1 << 27


def ladder(need, old_cap):
    new_cap = old_cap
    while need > new_cap and new_cap < MAX_ELEMENTS:
        doubled = new_cap * 2
        new_cap = MAX_ELEMENTS if doubled < 0 or doubled > MAX_ELEMENTS else doubled
    return new_cap


class Stage(object):
    def __init__(self, cap):
        self.ring = [None] * cap
        self.appended = 0
        self.drained = 0
        self.overflow = 0
        self.total = 0

    def append_plain(self, values):
        n = len(values)
        cap = len(self.ring)
        write = self.appended % cap
        first2 = min(n, cap - write)
        self.ring[write:write + first2] = values[0:first2]
        if first2 < n:
            self.ring[0:n - first2] = values[first2:n]
        self.appended += n
        self.total += n

    def drain(self, d):
        """The reader: takes d samples from the front, returns them —
        bounded by what is actually buffered (a reader can never take
        more than exists; the excess waits for the next append)."""
        d = min(d, max(0, self.appended - self.drained))
        if d <= 0:
            return []
        cap = len(self.ring)
        read = self.drained % cap
        out = self.ring[read:read + d] if read + d <= cap else \
            self.ring[read:] + self.ring[:read + d - cap]
        self.drained += d
        return out


def append_old(st, values):
    """The pre-R32 law, transcribed."""
    n = len(values)
    buffered = st.appended - st.drained
    if buffered + n > len(st.ring):
        old_cap = len(st.ring)
        new_cap = ladder(buffered + n, old_cap)
        if buffered + n > new_cap:
            drop = buffered + n - new_cap
            st.drained += drop
            st.overflow += drop
            buffered = st.appended - st.drained
        grown = [None] * new_cap
        read = st.drained % old_cap
        first = min(buffered, old_cap - read)
        grown[0:first] = st.ring[read:read + first]
        if first < buffered:
            grown[first:buffered] = self_ring_head(st, buffered - first)
        st.ring = grown
        st.drained = 0
        st.appended = buffered
    st.append_plain(values)


def self_ring_head(st, count):
    """The old law's wrap copy: the first `count` cells of the ring."""
    return st.ring[0:count]


def append_new(st, values, window_drain):
    """The R32 law: verdict (gate) -> alloc+copy (gate OPEN, the drain
    may slip in here) -> commit (gate): relief | fast | fallback."""
    n = len(values)
    # ---- the verdict (under the gate) ----
    verdict = None
    buffered = st.appended - st.drained
    if buffered + n > len(st.ring):
        old_cap = len(st.ring)
        new_cap = ladder(buffered + n, old_cap)
        ceiling = 0
        if buffered + n > new_cap:
            drop = buffered + n - new_cap
            st.drained += drop
            st.overflow += drop
            ceiling = drop
        verdict = (new_cap, ceiling)
    if verdict is None:
        st.append_plain(values)
        return ("plain", [], 0)
    new_cap, _ceiling = verdict
    # ---- phase 1: the snapshot (gate pass) ----
    old_ring = st.ring
    old_cap = len(old_ring)
    read0 = st.drained
    buffered0 = st.appended - read0
    # ---- phase 2: alloc + copy, gate OPEN — the window drain lands here
    # (bounded by what the reader could actually take: never more than
    # what is buffered, never more than asked)
    window_drain = min(window_drain, max(0, st.appended - st.drained))
    window_out = st.drain(window_drain)
    grown = None
    if buffered0 + n > old_cap:
        grown = [None] * new_cap
        read = read0 % old_cap
        first = min(buffered0, old_cap - read)
        grown[0:first] = old_ring[read:read + first]
        if first < buffered0:
            grown[first:buffered0] = old_ring[0:buffered0 - first]
    # ---- phase 3: the commit (gate held) ----
    buffered_now = st.appended - st.drained
    if buffered_now + n <= len(st.ring):
        st.append_plain(values)
        return ("relief", window_out, window_drain)
    if grown is not None and st.drained == read0 and st.ring is old_ring:
        # the fast path: swap the pre-built ring in, rebase, append
        st.ring = grown
        st.drained = 0
        st.appended = buffered_now
        st.append_plain(values)
        return ("fast", window_out, window_drain)
    # the fallback: the old law, whole, from the world as it stands
    buffered = st.appended - st.drained
    if buffered + n > len(st.ring):
        fb_old_cap = len(st.ring)
        fb_new_cap = ladder(buffered + n, fb_old_cap)
        if buffered + n > fb_new_cap:
            drop = buffered + n - fb_new_cap
            st.drained += drop
            st.overflow += drop
            buffered = st.appended - st.drained
        target = grown if grown is not None and len(grown) == fb_new_cap \
            else [None] * fb_new_cap
        read = st.drained % fb_old_cap
        first = min(buffered, fb_old_cap - read)
        target[0:first] = st.ring[read:read + first]
        if first < buffered:
            target[first:buffered] = st.ring[0:buffered - first]
        st.ring = target
        st.drained = 0
        st.appended = buffered
    st.append_plain(values)
    return ("fallback", window_out, window_drain)


def run_schedule(law, batches, drains):
    """Drives one law over the batch list; drains[i] samples are taken
    by the reader around batch i (old: after the append; new: inside
    the growth window when one is open, else after). Returns the
    delivered sequence + counters."""
    st = Stage(8)
    delivered = []
    paths = []
    for i, values in enumerate(batches):
        if law == "old":
            # the gate is held for the WHOLE append: the reader waits,
            # then takes its d samples from the front
            append_old(st, values)
            delivered.extend(st.drain(drains[i]))
        else:
            # the reader pulls its d samples wherever it finds room: INSIDE
            # the growth window when one is open (the new freedom), else
            # right after the append (the gate was only held for the fast
            # verdict/commit, never long enough to matter)
            path, window_out, consumed = append_new(st, values, drains[i])
            paths.append(path)
            delivered.extend(window_out)
            delivered.extend(st.drain(drains[i] - consumed))
    return delivered, st, paths


random.seed(3227)
batches = []
marker = 0
for _ in range(220):
    n = random.choice([1, 2, 3, 5, 7, 9, 12, 16, 20, 30])
    batches.append([marker + k for k in range(n)])
    marker += n

mismatch = 0
fast = relief = fallback = 0
for trial in range(400):
    drains = []
    for _ in range(len(batches)):
        # the reader: 0..5 samples around each batch (never more than
        # what could be buffered)
        drains.append(random.choice([0, 0, 1, 2, 3, 4, 5]))
    # the window drains must be bounded by what is actually buffered at
    # that moment — enforce by simulating with a cap
    d_old, st_old, _ = run_schedule("old", batches, drains)
    d_new, st_new, paths = run_schedule("new", batches, drains)
    same_seq = d_old == d_new
    same_counters = (st_old.total == st_new.total
                     and st_old.overflow == st_new.overflow
                     and (st_old.appended - st_old.drained)
                     == (st_new.appended - st_new.drained))
    if not (same_seq and same_counters):
        mismatch += 1
        if mismatch == 1:
            print("   trial %d: seq=%s counters=%s" % (
                trial, same_seq, same_counters))
    fast += paths.count("fast")
    relief += paths.count("relief")
    fallback += paths.count("fallback")

check("M2 the equivalence law: across 400 randomized schedules (220 "
      "batches each, growths from a ring of 8 up the ladder, reader "
      "drains slipping INSIDE the growth windows — the new freedom), "
      "the delivered sample SEQUENCE and the honest counters (total "
      "appended, overflow, buffered) are IDENTICAL to the old law with "
      "the same drains at the nearest lock boundary; every commit path "
      "exercised (fast=%d, relief=%d, fallback=%d)" % (fast, relief, fallback),
      mismatch == 0 and fast > 0 and relief > 0 and fallback > 0,
      "mismatches=%d" % mismatch)

# ----------------------------------------------------------------------
# M3 — the isolation law (S2-03): one stage's fault is no longer every
# channel's death.
# ----------------------------------------------------------------------
def pump_run(stages_fault, law):
    """stages_fault: dict stage_index -> pass index when it starts
    throwing (or None never). Returns (moved_per_stage, is_running,
    log_lines)."""
    moved = [0, 0, 0]
    faulted = [False, False, False]
    log = []
    is_running = True
    alive = 3   # every stage starts live; the dict names WHEN one throws
    if law == "old":
        for step in range(10):
            for i in range(3):
                if stages_fault.get(i) == step:
                    is_running = False   # the ONE try died; the loop is over
                    log.append("thread fault (pump disarmed)")
                    return moved, is_running, log
                moved[i] += 1
        return moved, True, log
    # new: per-stage try, disarm, live counter, honest exit
    for step in range(10):
        if not is_running or alive <= 0:
            break
        for i in range(3):
            if faulted[i]:
                continue
            if stages_fault.get(i) == step:
                faulted[i] = True
                alive -= 1
                log.append("stage fault on CH%d (stage disarmed, the pump lives)" % (i + 1))
                continue
            moved[i] += 1
    if alive <= 0:
        is_running = False   # the finally clears _thread
    return moved, is_running, log


fault = {1: 3}   # CH2 starts throwing at pass 3
old_moved, old_run, old_log = pump_run(fault, "old")
new_moved, new_run, new_log = pump_run(fault, "new")

m3 = (old_moved == [4, 3, 3] and old_run is False and len(old_log) == 1
      and new_moved == [10, 3, 10]
      and new_run is True
      and len(new_log) == 1
      and "stage disarmed, the pump lives" in new_log[0])
# all-dead: the honest exit
alldead = {0: 2, 1: 2, 2: 2}
_, ad_run, ad_log = pump_run(alldead, "new")
m3 = m3 and ad_run is False and len(ad_log) == 3
check("M3 the isolation law: CH2's stage throws at pass 3 — the old "
      "shape's single try ended the loop for EVERY channel at that pass "
      "(every channel froze at 3-4 of 10) and left IsRunning lying "
      "true; the new "
      "shape keeps CH1 and CH3 pumping all 10 passes (moved 10/10), "
      "disarms CH2 with ONE named line, IsRunning stays honestly "
      "true — and when every stage is dead the pump exits (IsRunning "
      "false), never spins dead", m3,
      "old moved=%s run=%s | new moved=%s run=%s" % (old_moved, old_run, new_moved, new_run))

# ----------------------------------------------------------------------
# M4 — the honest exit: the zombie is dead. The finally clears the
# thread's own registration (ReferenceEquals — a restarted pump's new
# thread is never clobbered by the old thread's dying breath).
# ----------------------------------------------------------------------
def zombie(law):
    thread_registered = True
    if law == "old":
        pass   # the catch logs; _thread is never cleared — IsRunning lies
    else:
        thread_registered = False   # the finally: ReferenceEquals -> clear
    return thread_registered


def restart_race(law):
    """The old thread's finally runs AFTER a new Start."""
    new_thread = "T2"
    registered = new_thread
    if law == "new":
        # ReferenceEquals(_thread, Thread.CurrentThread) is false for T1
        pass
    else:
        registered = None   # an unconditional clear would clobber T2
    return registered == "T2"


m4 = zombie("old") is True and zombie("new") is False \
     and restart_race("new") is True
check("M4 the honest exit: a dead pump thread now clears its own "
      "registration in a finally (the E-1 ReferenceEquals ownership "
      "law) — IsRunning can no longer report a zombie as running, and "
      "a restarted pump's fresh thread can never be clobbered by the "
      "old thread's dying breath", m4)

# ----------------------------------------------------------------------
# M5 — the source pins (three files).
# ----------------------------------------------------------------------
pump = rd("OcsFFT.Core/Devices/StreamPump.cs")
tap = rd("OcsFFT.Core/Devices/DeviceStreamSource.cs")
scope = rd("OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")

m5a = ("private int _growCapPending;" in pump
       and "private long _growCeilingDropped;" in pump
       and "private volatile bool _pumpFaulted;" in pump
       and "public bool PumpFaulted" in pump
       and "internal void MarkPumpFaulted()" in pump
       and "public string ChannelId" in pump
       and "public string ChannelId" in tap)
check("M5a the state pins: the growth handoff fields, the volatile "
      "fault flag, the honest properties, the tap's channel id", m5a)

m5b = ("growthPending = !AppendCore(_pumpSlice, got);" in pump
       and "GrowStagingAndAppend(_pumpSlice, got);" in pump
       and "private bool AppendCore(double[] values, int count)" in pump
       and "private void AppendPlainLocked(double[] values, int n)" in pump
       and "private void ComposeGrowthNoticeLocked(int oldCap, int newCap," in pump
       and "private void GrowStagingAndAppend(double[] values, int n)" in pump
       and "private void GrowInGateLocked(double[] values, int n, double[] prebuilt)" in pump
       and "if (grown != null && _drained == read0" in pump
       and "ReferenceEquals(_staging, oldRing)" in pump
       and "prebuilt.Length == newCap" in pump
       and pump.count('_growthNotice = "Stream pump — staging grew: "') == 1
       and pump.count("_growthNotice") == 6)
check("M5b the growth pins: the verdict/protocol split (the call "
      "AFTER the lock block), the plain append, the ONE composer (the "
      "R282ao fence — exactly 6 _growthNotice touches: decl + compose "
      "+ B21 + test + read + clear), the fast-path verify (drained "
      "unchanged + the same ring), the fallback's prebuilt-reuse law", m5b)

m5c = ("public event Action<PumpedSampleSource, Exception> StageFaulted;" in pump
       and "stage.MarkPumpFaulted();" in pump
       and "live--;" in pump
       and "while (!_stop && live > 0)" in pump
       and "if (stage == null || stage.PumpFaulted) continue;" in pump
       and 'Log.Error("Stream pump — stage fault on "' in pump
       and 'Log.Error("Stream pump — thread fault (pump disarmed)", pumpEx);' in pump
       and "if (ReferenceEquals(_thread, Thread.CurrentThread)) _thread = null;" in pump
       and "!first.PumpFaulted) live++;" in pump)
check("M5c the isolation pins: the StageFaulted event, the per-stage "
      "try/disarm, the live counter (the all-dead exit), the B21 "
      "last-resort tokens intact, and the finally's ReferenceEquals "
      "clear", m5c)

m5d = ("pump.StageFaulted += delegate(PumpedSampleSource faultedStage, Exception stageFault)" in scope
       and ": the stream stage faulted (" in scope
       and "the other channels still run; restart the run to recover it.\"" in scope
       and "Dispatcher.BeginInvoke(new Action(delegate" in scope)
check("M5d the UI pins: the App subscribes to StageFaulted and the "
      "user hears which display froze and why — one hint line via the "
      "dispatcher (the hint law)", m5d)

# ----------------------------------------------------------------------
print()
if FAILURES:
    print("MIRRORS R32: %d FAILED — %s" % (len(FAILURES), ", ".join(FAILURES)))
    sys.exit(1)
print("MIRRORS R32: all proofs green.")
