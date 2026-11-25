# -*- coding: utf-8 -*-
# mirror_r144_live_pull.py — R144 (R282.245): the live-wire DEMAND law.
#
# Bench fact (run of 0.1.244, CPU "normal"): the suite stops forever
# right after "trigger result independent of chunk size (chunk=1)" —
# the next statement is the first R20 live card:
# CaptureMulti(R20ScriptedLiveSource, chunk=4096, cancel=null).
# Root cause (R128 regression): the trigger-led rounds call
# FillChunk(triggerChannel, chunkSize) — "fill to want" — on a LIVE
# wire. The scripted wire only ever yields 530 samples (30 + 500 after
# the wait-jump); FillChunk demands 4096, sees dry, waits a 20 ms
# slice, pulls dry again... FOREVER (only exits: full or cancel, and
# cancel is null). <= one 20 ms tick of CPU per iteration ~= 0% CPU.
#
# The pre-R128 loop PULLED once per round and examined whatever had
# arrived; termination came from the WINDOW completing. The fix
# restores exactly that for the trigger channel (PullTriggerChunk)
# while keeping every R128 law: entry equalization, trigger-led
# rounds, siblings FillChunk-ed to the round's ACTUAL length, dry
# rounds consume nothing anywhere.
#
# The law, stated once: NEVER demand a fixed count from a live wire;
# demand counts only against data already PROVEN to exist (a sibling
# top-up to the trigger chunk that really arrived; an equalization
# target a sibling already emitted). WaitForData()==false cannot be
# an exhaustion signal — the slow-timebase law needs ~99 false slices
# on a 200 ms/div window — so "fill until N" on the trigger wire has
# no honest exit. Pull-what-arrived is the only correct shape.
import math, re, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TA = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Signals/TriggeredAcquisition.cs").read_text(encoding="utf-8-sig")
ST = (ROOT / "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs").read_text(encoding="utf-8-sig")

passed = failed = 0
def check(name, cond, detail=""):
    global passed, failed
    if cond: passed += 1; print(f"PASS {name}")
    else:    failed += 1; print(f"FAIL {name}  {detail}")
def section(name, fn):
    print(f"-- {name}")
    try: fn()
    except Exception as e: check(f"SECTION {name} raised", False, repr(e))

# ---------------------------------------------------------------------
# The R20 scripted live wire, faithfully (values carry their index).
class Live:
    def __init__(self, n, burst, delay_after, resume_at):
        self.samples = [math.sin(2*math.pi*1000*i/48000.0 + math.pi) for i in range(n)]
        self.burst, self.delay_after, self.resume_at = burst, delay_after, resume_at
        self.pos = 0; self.emitted = 0; self.waits = 0
    def generate(self, count):
        if self.pos >= len(self.samples): return []
        if self.delay_after <= self.pos < self.resume_at: return []
        limit = self.delay_after if self.pos < self.delay_after else len(self.samples)
        k = min(count, self.burst, limit - self.pos)
        if k <= 0: return []
        out = [(self.pos + j, self.samples[self.pos + j]) for j in range(k)]
        self.pos += k; self.emitted += k
        return out
    def wait(self):
        self.waits += 1
        if self.delay_after <= self.pos < self.resume_at:
            self.pos = self.resume_at; return True
        return self.pos < len(self.samples)

def fill_chunk(src, want, cap):
    """The R128 FillChunk exactly: first pull, then pull; dry+live ->
    wait & retry; only exits are full or cap (standing in for 'ever')."""
    acc = src.generate(want)
    steps = 0
    while len(acc) < want:
        steps += 1
        if steps > cap: return acc, steps, False
        nxt = src.generate(want - len(acc))
        if not nxt:
            src.wait(); continue
        acc += nxt
    return acc, steps, True

def pull_trigger_chunk(src, chunk_size):
    """The R144 PullTriggerChunk: one pull; dry on a live wire waits a
    slice and pulls again; whatever arrived IS the round."""
    while True:
        c = src.generate(chunk_size)
        if c: return c
        src.wait()

def hunt_and_capture(src, chunk_size, pre, post, level=0.25, pull=None, cap=100000):
    """The CaptureMulti hunt+assemble, single channel, R144 shape."""
    ring = []           # (global_index, value) pre-history, bounded
    prev = None; examined = 0
    while True:
        chunk = pull_trigger_chunk(src, chunk_size)
        examined += len(chunk)
        # find rising crossing (stream continuity via prev)
        local = -1
        seq = ([prev] if prev is not None else []) + chunk
        off = 1 if prev is not None else 0
        for i in range(1, len(seq)):
            if seq[i-1][1] < level <= seq[i][1]:
                local = i - off if prev is not None else i
                if prev is not None and i == 1: local = 0
                break
        if local < 0:
            ring = (ring + chunk)[-pre:] if pre else []
            if chunk: prev = chunk[-1]
            continue
        if local > 0:
            ring = (ring + chunk[:local])[-pre:] if pre else []
        post_samples = list(chunk[local:local+post])
        while len(post_samples) < post:
            nxt = src.generate(chunk_size)
            if not nxt:
                src.wait(); continue
            post_samples += nxt[:post-len(post_samples)]
        window = ring + post_samples
        return window, len(ring), examined

def t_hang_reproduced():
    src = Live(2000, 4096, 30, 1500)
    acc, steps, done = fill_chunk(src, 4096, cap=5000)
    check("OLD FillChunk(trigger,4096) NEVER completes on the R20 wire (hang reproduced)",
          not done and steps > 5000, f"done={done} steps={steps}")
    check("OLD: it accumulated only the 530 deliverable samples, then waited forever",
          len(acc) == 530 and src.waits > 4000, f"acc={len(acc)} waits={src.waits}")
    check("OLD: the trigger at 26 was never even examined (hunt starved inside the fill)",
          src.emitted == 530, f"emitted={src.emitted}")

def t_new_capture():
    src = Live(2000, 4096, 30, 1500)
    window, trig_idx, examined = hunt_and_capture(src, 4096, 10, 10)
    idx = [g for g, _ in window]
    want = list(range(16, 26)) + [26, 27, 28, 29] + list(range(1500, 1506))
    check("NEW pull semantics: the R20 card completes with the exact window",
          idx == want, f"got {idx}")
    check("NEW: TriggerIndexInWindow == 10, exactly ONE wait was needed",
          trig_idx == 10 and src.waits == 1, f"tiw={trig_idx} waits={src.waits}")
    check("NEW: hunt examined only the first 30-sample burst",
          examined == 30, f"examined={examined}")

def t_new_chunk1():
    src = Live(2000, 1, 30, 1500)
    window, trig_idx, _ = hunt_and_capture(src, 1, 10, 10)
    idx = [g for g, _ in window]
    want = list(range(16, 26)) + [26, 27, 28, 29] + list(range(1500, 1506))
    check("NEW: chunk=1 live card — identical window (chunk-size independence holds)",
          idx == want and trig_idx == 10, f"got {idx}")
    check("NEW: chunk=1 waited across the silent span exactly once",
          src.waits == 1, f"waits={src.waits}")

def t_micro_regression():
    # The cleanest pin of the class: total script (40) < chunkSize, no
    # silent span at all. Old shape hangs; new shape completes.
    src_old = Live(40, 4096, 40, 40)
    acc, steps, done = fill_chunk(src_old, 4096, cap=2000)
    check("micro: OLD hangs even with NO silence (40-sample script vs want=4096)",
          not done and len(acc) == 40, f"done={done} acc={len(acc)}")
    src = Live(40, 4096, 40, 40)
    window, trig_idx, _ = hunt_and_capture(src, 4096, 10, 10)
    idx = [g for g, _ in window]
    check("micro: NEW completes a sub-chunk live script, window [16..35]",
          idx == list(range(16, 36)) and trig_idx == 10, f"got {idx}")

def t_source_laws():
    check("PullTriggerChunk exists and both hunt loops pull the trigger channel with it",
          TA.count("PullTriggerChunk(sources[triggerChannel], chunkSize") == 2
          and "private static bool PullTriggerChunk(" in TA)
    check("NO FillChunk demand remains on the trigger channel (the hang's shape is gone)",
          "FillChunk(sources[triggerChannel]" not in TA)
    check("siblings still FillChunk to the round's ACTUAL length (R128 law kept)",
          TA.count("FillChunk(sources[ch], triggerChunk.Length") == 2)
    check("PullTriggerChunk: dry live pull waits, dry finite pull returns the empty round",
          "live.WaitForData(LiveWaitSliceMs);" in TA
          and "Never demand a count from a live wire" in TA)
    check("the bench carries the R144 micro-card (sub-chunk live script)",
          "R144 live script shorter than one chunk still captures" in ST)

for name, fn in [("hang reproduced (old FillChunk demand)", t_hang_reproduced),
                 ("new pull capture (R20 card exact)", t_new_capture),
                 ("new pull capture chunk=1", t_new_chunk1),
                 ("the micro regression shape", t_micro_regression),
                 ("source laws", t_source_laws)]:
    section(name, fn)

print(f"TOTAL {passed} passed, {failed} failed")
print("R144 MIRROR: ALL PASS" if failed == 0 else "R144 MIRROR: FAULT")
sys.exit(0 if failed == 0 else 1)
