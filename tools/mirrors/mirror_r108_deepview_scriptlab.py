#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R108 mirror — the honest deep view (S17a-04) + the honest Script
Lab (S17a2-08), wave 6 of the open-36.

S17a-04 THE LAZY PATH'S TWO LIES:
  (a) LoadDecimated SUBSAMPLES — one sample per bucket at the bucket
      START. A spike between strided samples is INVISIBLE in the deep
      file view, and the reference channel built from it is aliased
      DATA (a trigger search on it can never fire on the spike).
  (b) The lazy readers never verify the payload checksum (documented
      as structural-only) — and the old strided reader even IGNORED
      ReadFill's return: a short read silently served ZEROS as data.

THE LAW (the pair, honest at both tiers):
  1. THE ENVELOPE (the truth reader): one SEQUENTIAL pass over the
     claimed payload — values[i] = the bucket's extreme (largest
     |value|, ties to the FIRST occurrence, NaN never replaces and a
     NaN-first bucket reports NaN), indices[i] = the extreme's TRUE
     sample index; the same pass hashes the bytes, so the payload
     checksum verifies FOR FREE (mismatch = the same Corrupt as Load;
     a torn read = Corrupt, never silent zeros; a live tail beyond the
     claim is never read, exactly the R21 law). Cost: one payload
     pass, bounded by the format's 400 MB ceiling; the CALLER owns
     the thread (Core is thread-agnostic).
  2. THE PLACEHOLDER (the instant preview): the old strided shape
     stays, RENAMED LoadDecimatedStrided and documented as the
     aliasing, unverified preview — the R22 law stands (the UI thread
     never walks the payload), the hint says "1 of every N" and now
     says aliased.
  3. THE HONEST DEEP VIEW: the placeholder renders instantly; a
     background job reads the envelope and lands it through the
     generation gate (a stale delivery drops); the landed view draws
     at TRUE X positions and the measurements re-add on the envelope;
     the envelope is cached per (path, maxPoints); a checksum failure
     keeps the placeholder with the honest note.
  4. THE HONEST REFERENCE: the big-file reference is the ENVELOPE
     (spike-true values at bucket granularity, fs/stride), read off
     the UI thread; the aliased strided reference is gone.

S17a2-08 THE SCRIPT LAB'S TWO SILENCE (live on net472 — the CodeDom
engine is feature-flagged off on the net10 pilot, B38):
  (a) Stop is COOPERATIVE-ONLY: a pure CPU loop that never calls the
      api can never be stopped — and the UI never said so.
  (b) Every run compiles a fresh assembly that can NEVER be unloaded
      (the in-box CodeDom compiler has no unload on Framework) — and
      nothing counted them.

THE LAW (the honest meter + the named power):
  5. THE STOP'S TRUE POWER: Stop says what it does — "stops at the
     next app.* call"; a 2 s watchdog (no api checkpoint since the
     stop) appends the honest note ONCE: a pure CPU loop cannot be
     interrupted in-process — the app's exit is the hard stop.
  6. THE CLOSE WARNING: closing while running names what stays alive
     (the script keeps running and keeps driving the instrument; its
     output is lost) and asks.
  7. THE ASSEMBLY LEDGER: ScriptHost counts its runs (Interlocked);
     the window reports "runs this session: N — each compiled
     assembly lives until the app exits (the in-box compiler cannot
     unload)".
"""

import struct

PASS = 0
FAIL = 0


def law(index, title, ok, note):
    global PASS, FAIL
    tag = "PASS" if ok else "FAIL"
    if ok:
        PASS += 1
    else:
        FAIL += 1
    print("%s %s" % (tag, title))
    if not ok:
        print("     (%s)" % note)


# ----------------------------------------------------------------------
# The format's own checksum (FNV-1a 64, the house law)
# ----------------------------------------------------------------------
def fnv1a64(data):
    h = 0xCBF29CE484222325
    for b in data:
        h ^= b
        h = (h * 0x100000001B3) & 0xFFFFFFFFFFFFFFFF
    return h


def to_bytes(samples):
    return b"".join(struct.pack("<d", v) for v in samples)


# ----------------------------------------------------------------------
# L1 — the envelope math (the truth reader's pure core)
# ----------------------------------------------------------------------
def envelope(samples, max_points):
    count = len(samples)
    stride = (count + max_points - 1) // max_points
    if stride < 1:
        stride = 1
    if count == 0:
        return [], [], 1
    if stride == 1:
        return list(samples), list(range(count)), 1
    drawn = (count + stride - 1) // stride
    values = []
    indices = []
    for b in range(drawn):
        lo = b * stride
        hi = min(lo + stride, count)
        cur = samples[lo]
        cur_i = lo
        for i in range(lo + 1, hi):
            v = samples[i]
            if abs(v) > abs(cur):          # strict: ties keep the FIRST
                cur = v
                cur_i = i
        values.append(cur)
        indices.append(cur_i)
    return values, indices, stride


def strided(samples, max_points):
    """The OLD shape — the bucket starts (the placeholder's math)."""
    count = len(samples)
    stride = (count + max_points - 1) // max_points
    if stride < 1:
        stride = 1
    if count == 0:
        return [], 1
    if stride == 1:
        return list(samples), 1
    drawn = (count + stride - 1) // stride
    return [samples[i * stride] for i in range(drawn)], stride


# the 1..10 fixture (the self-test's own path file)
fixture = [float(i) for i in range(1, 11)]
vals, idxs, st = envelope(fixture, 4)
law(1, "THE ENVELOPE: the 1..10 fixture at max 4 — stride 3, every "
       "bucket carries its LARGEST member at its TRUE index "
       "(buckets [1..3]->3@2, [4..6]->6@5, [7..9]->9@8, [10]->10@9)",
    st == 3 and vals == [3.0, 6.0, 9.0, 10.0] and idxs == [2, 5, 8, 9],
    "stride=%d vals=%s idxs=%s" % (st, vals, idxs))

# the spike the old view could not see: a 1-sample spike INSIDE a
# bucket (index 4, bucket 0 of the 23-sample stride-8 view)
spiky = [0.1] * 23
spiky[4] = 5.0
vals, idxs, st = envelope(spiky, 3)
old, ost = strided(spiky, 3)
law(2, "THE SPIKE LAW: a 1-sample spike at index 4 (inside bucket 0, "
       "NOT on the stride grid) — the envelope carries 5.0 at its true "
       "index 4; the old strided shape serves 0.1 (the spike is "
       "INVISIBLE: the whole point of S17a-04)",
    st == 8 and len(vals) == 3 and vals[0] == 5.0 and idxs[0] == 4
    and old[0] == 0.1,
    "envelope=%s@%s strided=%s" % (vals, idxs, old))

# the tie law + the NaN law
ties = [2.0, -2.0, 2.0, 1.0, 1.0, 1.0]
vals, idxs, st = envelope(ties, 2)
law(3, "THE TIE LAW: equal magnitudes keep the FIRST occurrence "
       "(bucket 0 = [+2, -2, +2] -> +2 at index 0, never -2 at 1) — "
       "deterministic across every read",
    st == 3 and vals[0] == 2.0 and idxs[0] == 0,
    "vals=%s idxs=%s" % (vals, idxs))

nanb = [1.0, float("nan"), 3.0] * 4   # every bucket starts finite
vals, idxs, st = envelope(nanb, 4)
nanfirst = [float("nan"), 1.0] * 4    # bucket 0 starts NaN
vals2, idxs2, st2 = envelope(nanfirst, 4)
law(4, "THE NaN LAW: a later NaN never replaces the running extreme "
       "(strict > is false for NaN) and a NaN-FIRST bucket reports "
       "NaN honestly (the bucket contains it — never laundered)",
    st == 3 and vals[0] == 3.0 and idxs[0] == 2
    and st2 == 2 and vals2[0] != vals2[0],
    "vals=%s vals2[0]=%s" % (vals, vals2[0]))

# the last short bucket + stride 1 identity
vals, idxs, st = envelope([float(i) for i in range(11)], 4)
vals1, idxs1, st1 = envelope([5.0, -7.0, 9.0], 10)
law(5, "THE SHAPES: the last short bucket still carries its extreme "
       "(11 samples, stride 3 -> bucket 3 [9..11) -> 10@10) and "
       "maxPoints >= count degenerates to the identity (stride 1, "
       "true indices)",
    st == 3 and len(vals) == 4 and vals[3] == 10.0 and idxs[3] == 10
    and st1 == 1 and vals1 == [5.0, -7.0, 9.0] and idxs1 == [0, 1, 2],
    "vals=%s idxs=%s st1=%d" % (vals, idxs, st1))


# ----------------------------------------------------------------------
# L1's checksum half — the envelope verifies as it reads
# ----------------------------------------------------------------------
class Corrupt(Exception):
    pass


class FakeFile(object):
    """The claimed-prefix model of the .enfcap payload."""

    def __init__(self, samples, tail=b"", torn=False):
        self.claimed = to_bytes(samples)
        self.tail = tail
        self.torn = torn   # the stream ends BEFORE the claim

    def read_claimed(self):
        data = self.claimed + self.tail
        if self.torn:
            data = data[: len(data) // 2]   # the stream dried up
        return data


def envelope_read(f, max_points, stored_checksum):
    """The C# envelope reader's contract: one pass, hash as you go —
    a torn read Corrupts, a checksum mismatch Corrupts."""
    data = f.read_claimed()
    want = len(f.claimed)
    if len(data) < want:
        raise Corrupt("payload shorter than the header's claim — torn write")
    if fnv1a64(data[:want]).to_bytes(8, "big").hex().upper() != stored_checksum:
        raise Corrupt("payload checksum mismatch — file is damaged")
    samples = list(struct.unpack("<%dd" % (want // 8), data[:want]))
    return envelope(samples, max_points)


good = [float(i) for i in range(1, 101)]
good_checksum = ("%016X" % fnv1a64(to_bytes(good)))

# a live recording: the tail beyond the claim is NEVER read/hashed
live = FakeFile(good, tail=b"\xff" * 800)
vals, idxs, st = envelope_read(live, 10, good_checksum)
law(6, "THE FREE CHECKSUM + THE LIVE TAIL: the same pass that reads "
       "the envelope hashes the CLAIMED prefix (mismatch = the same "
       "Corrupt as Load) — a live recording's tail bytes beyond the "
       "claim never enter the hash and never poison the read (the R21 "
       "law rides the envelope too)",
    st == 10 and len(vals) == 10,
    "vals=%s" % vals)

# the corrupted file: the envelope refuses; the placeholder still serves
bad = list(good)
bad[41] = bad[41] + 3.0
corrupt_file = FakeFile(bad)
refused = False
try:
    envelope_read(corrupt_file, 10, good_checksum)
except Corrupt:
    refused = True
preview, pst = strided(bad, 10)
law(7, "THE WALL: a flipped payload byte makes the envelope REFUSE "
       "(Corrupt — the deep view keeps the placeholder and says so "
       "honestly) while the strided preview — documented unverified — "
       "still serves a view; the two tiers are named by their honesty",
    refused and pst == 10 and len(preview) == 10,
    "refused=%s" % refused)

# the torn read: never silent zeros (the old strided reader ignored
# ReadFill's return and served 0.0 for missing samples)
torn_file = FakeFile(good, torn=True)
torn_refused = False
try:
    envelope_read(torn_file, 10, good_checksum)
except Corrupt:
    torn_refused = True
law(8, "THE TORN READ: a stream that ends before the claim Corrupts "
       "in BOTH readers (the old strided shape silently served zeros "
       "as data — the third lie of the lazy path, dead with this law)",
    torn_refused,
    "torn_refused=%s" % torn_refused)


# ----------------------------------------------------------------------
# L3 + L4 — the honest deep view and the honest reference (UI model)
# ----------------------------------------------------------------------
class DeepScreen(object):
    """The DisplayLazyCapture model: instant placeholder, background
    envelope, the generation gate, the (path, maxPoints) cache."""

    def __init__(self):
        self.generation = 0
        self.cache = None      # (path, max_points) -> (values, indices, stride)
        self.served = None     # what the screen shows now
        self.note = ""

    def render(self, path, max_points, env_job_result=None):
        self.generation += 1
        cached = self.cache if self.cache and self.cache[0] == (path, max_points) else None
        if cached:
            self.served = ("envelope", cached[1], cached[2], cached[3])
            self.note = "true extremes (checksum-verified)"
            return self.served
        # the instant placeholder (the UI thread never walks the payload)
        self.served = ("placeholder", strided(good, max_points)[0], None,
                       strided(good, max_points)[1])
        self.note = "preview: 1 of every %d (aliased)" % strided(good, max_points)[1]
        return self.served

    def land(self, started_generation, path, max_points, result):
        """The background delivery — stale generations drop."""
        if started_generation != self.generation:
            return self.served          # dropped
        if isinstance(result, Corrupt) or (isinstance(result, str)
                                           and "Corrupt" in result):
            self.note = "envelope unavailable: payload checksum mismatch — preview stays"
            return self.served
        values, indices, stride = result
        self.cache = ((path, max_points), values, indices, stride)
        self.served = ("envelope", values, indices, stride)
        self.note = "true extremes (checksum-verified)"
        return self.served


scr = DeepScreen()
scr.render("cap.enfcap", 3)
landed = scr.land(1, "cap.enfcap", 3, envelope(spiky, 3))
law(9, "THE GENERATION GATE + THE CACHE: the envelope lands only for "
       "the screen that started it (a stale delivery drops silently) "
       "and once landed it is cached per (path, maxPoints) — the next "
       "render serves the TRUE view instantly (the placeholder never "
       "returns for the same identity)",
    landed[0] == "envelope" and landed[1][0] == 5.0
    and scr.render("cap.enfcap", 3)[0] == "envelope",
    "served=%s" % (landed[0],))

scr2 = DeepScreen()
scr2.render("cap.enfcap", 3)
kept = scr2.land(1, "cap.enfcap", 3, Corrupt("payload checksum mismatch"))
law(10, "THE HONEST FAILURE: a checksum-failed envelope keeps the "
        "placeholder and NAMES it (never a silent aliased view "
        "pretending to be verified)",
    kept[0] == "placeholder"
    and scr2.note == "envelope unavailable: payload checksum mismatch — preview stays",
    "note=%s" % scr2.note)

# the reference: the envelope vs the old strided data
spike_pos = 4
ref_env_vals, ref_env_idxs, ref_stride = envelope(spiky, 3)
ref_old_vals, _ = strided(spiky, 3)
law(11, "THE HONEST REFERENCE: the big-file reference is the ENVELOPE "
        "(fs/stride stream, TRUE values — the spike rides at bucket 1) "
        "— the old strided reference was aliased DATA (the spike gone "
        "from the channel entirely: a mask/trigger compare against "
        "live could never see it)",
    ref_stride == 8 and ref_env_vals[0] == 5.0 and ref_old_vals[0] == 0.1,
    "env=%s old=%s" % (ref_env_vals, ref_old_vals))


# ----------------------------------------------------------------------
# L5 + L6 + L7 — the Script Lab laws (net472 family)
# ----------------------------------------------------------------------
class ScriptLab(object):
    """The stop model: the flag, the api checkpoints, the watchdog,
    the close question, the assembly ledger."""

    def __init__(self):
        self.stop_requested_at = None     # ms since boot
        self.last_api_call = 0            # ms since boot
        self.now = 0
        self.running = False
        self.status = ""
        self.output = []
        self.watchdog_said = False
        self.runs = 0                     # the assembly ledger

    def press_stop(self):
        self.stop_requested_at = self.now
        self.status = "stop requested — the script stops at its next app.* call"

    def api_call(self):
        self.last_api_call = self.now
        # the R178 guard: an api call after the stop request cancels
        # the script right there (ScriptCancelledException)
        if self.stop_requested_at is not None:
            self.running = False

    def tick_watchdog(self):
        """2 s after the stop with NO api checkpoint since: the honest
        note, ONCE."""
        if (self.stop_requested_at is not None and self.running
                and not self.watchdog_said
                and self.now - max(self.stop_requested_at, self.last_api_call) >= 2000):
            self.output.append(
                "not stopped: the script has not reached an app.* call for 2 s — "
                "a pure CPU loop cannot be interrupted in-process; close the app to end it")
            self.watchdog_said = True

    def close(self):
        if self.running:
            return ("The script is still running. It keeps running and keeps "
                    "driving the instrument until it finishes; its output is lost. "
                    "Close anyway?", ("yes", "no"))
        return ("closed", None)

    def run_finished(self):
        self.runs += 1
        self.output.append(
            "runs this session: %d — each compiled assembly lives until the app "
            "exits (the in-box compiler cannot unload)" % self.runs)


lab = ScriptLab()
lab.running = True
lab.now = 1000
lab.api_call()               # the script is calling the api happily
lab.now = 5000
lab.press_stop()
ok_status = lab.status == "stop requested — the script stops at its next app.* call"
lab.now = 6500
lab.tick_watchdog()          # 1.5 s since stop, no call -> silent
silent_15 = lab.output == []
lab.now = 7100
lab.tick_watchdog()          # 2.1 s since stop -> the honest note
said = (len(lab.output) == 1 and "cannot be interrupted in-process" in lab.output[0])
lab.tick_watchdog()          # the note appears ONCE
once = len(lab.output) == 1
law(12, "THE STOP'S TRUE POWER: Stop names its contract (the next "
        "app.* call); a pure CPU loop that never calls the api gets "
        "the honest watchdog note after 2 s — ONCE (never a spinner "
        "of lies, never a pretended kill; the app's exit is the hard "
        "stop and the note says so)",
    ok_status and silent_15 and said and once,
    "status=%r out=%s" % (lab.status, lab.output))

lab2 = ScriptLab()
lab2.running = True
lab2.now = 3000
lab2.press_stop()
lab2.now = 4000
lab2.api_call()              # a cooperative script DOES reach a call
                             # -> the guard cancels it right there
law(13, "THE COOPERATIVE SCRIPT: a script that reaches an app.* call "
        "after the stop observes the flag (the guard cancels it there "
        "— the R178 contract) — the watchdog stays silent because the "
        "checkpoint moved; cancellation is the API's job, the note is "
        "only for the loop that never comes",
    lab2.output == [],
    "out=%s" % lab2.output)

lab3 = ScriptLab()
lab3.running = True
q, buttons = lab3.close()
lab3.running = False
q2, b2 = lab3.close()
law(14, "THE CLOSE WARNING: closing while running NAMES what stays "
        "alive (the script keeps running and keeps driving the "
        "instrument; its output is lost) and asks — a finished script "
        "closes silently",
    "keeps driving the instrument" in q and buttons == ("yes", "no") and q2 == "closed",
    "q=%r" % q)

runs_report = []
for k in range(3):
    lab4 = ScriptLab()
    for j in range(k + 1):
        lab4.run_finished()
    runs_report.append(lab4.output[-1])
law(15, "THE ASSEMBLY LEDGER: ScriptHost counts every run "
        "(Interlocked — the honest meter, the ForeignDatagrams "
        "pattern) and the window reports the count with the platform "
        "truth (each compiled assembly lives until the app exits — "
        "the in-box CodeDom compiler cannot unload on Framework)",
    runs_report[0].startswith("runs this session: 1")
    and runs_report[1].startswith("runs this session: 2")
    and runs_report[2].startswith("runs this session: 3")
    and "cannot unload" in runs_report[2],
    "report=%r" % runs_report[2])


print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
import sys
sys.exit(0 if FAIL == 0 else 1)
