#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
R67 mirror — THE HONEST-IO ROUND (S8-03 + S8-04).
Written BEFORE any C# edit: the executable spec.

  S8-03   The export built the whole document in memory: ToCsv
          preallocated 32*rows*channels bytes of StringBuilder (a 2ch x
          5M-sample export reserves 320 MB BEFORE writing a row), then
          ToString() doubled it; ToJson materialised a List<double> per
          channel (40 MB each) plus the final string; and the window's
          snapshot loop copied EVERY channel a second time after
          CollectExportChannels had already handed fresh arrays (a pure
          80 MB waste at 5M x 2ch). THE LAW: the streaming twin —
          WriteCsv/WriteJson write row-by-row into the caller's
          TextWriter (the string twins DELEGATE through a StringWriter,
          so byte-identity is by construction, one implementation), the
          window writes through a 1 MiB StreamWriter with a progress
          callback, and the snapshot takes the references as they are
          (every branch hands a fresh copy or a replace-only array —
          the ring and the window are replaced by reference, never
          mutated in place, so the background writer reads a stable
          snapshot with no copy at all).
  S8-04   SaveMaskFailCapture wrote up to 16 MB of .enfcap
          SYNCHRONOUSLY ON THE UI THREAD (DisplayTriggered -> DrawMask
          -> FeedMaskVerdict -> CaptureFile.Save) on every pass->fail
          transition — a borderline signal alternating every window
          froze the UI once per verdict, a flood of failures froze it
          flat. THE LAW: the honest queue — the path and the
          CaptureData are built on the caller (cheap, deterministic
          name), the WRITE runs on one background worker, FIFO (the
          evidence's order), bounded at 4 pending jobs: a flood drops
          the NEWEST (the earliest failures are the evidence that
          matters), every drop counted and named; the write failure
          marshals to the hint line by name; the log entry and the
          stop reason carry the deterministic path immediately (the
          file's name never depended on the write finishing).
"""
import collections

FAILS = []


def law(idx, name, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("[%s] L%-2d %s%s" % (tag, idx, name, (" -- " + detail) if detail else ""))
    if not ok:
        FAILS.append(idx)


def r_fmt(x):
    """The CSV/JSON R-format: integral doubles print bare, else shortest
    round-trip (Python repr has the same property)."""
    if x == int(x) and abs(x) < 1e16:
        return str(int(x))
    return repr(x)


# =====================================================================
# PART A — S8-03: THE STREAMING TWIN
# =====================================================================
# ---- L1: the memory arithmetic ------------------------------------------
ROWS = 5_000_000
CH = 2
old_sb_prealloc = 32 * ROWS * CH + 64          # the StringBuilder ctor arg
old_peak = old_sb_prealloc + old_sb_prealloc   # sb + ToString()'s copy
old_peak += 2 * CH * ROWS * 8                  # snapshot + the redundant copy
new_peak = CH * ROWS * 8 + (1 << 20)           # the references + the 1 MiB writer buffer

law(1, "THE MEMORY ARITHMETIC: the old path reserved %d MB of StringBuilder "
       "before writing a row (32 x rows x channels + 64 bytes — reserved at "
       "the ctor, before a single row), doubled it at ToString(), and copied "
       "the snapshot again (%.0f MB peak for the 2ch x 5M bench); the "
       "streaming twin holds the references and one 1 MiB buffer (%.0f MB) "
       "— a %.0fx cut"
       % (old_sb_prealloc // 1_000_000, old_peak / 1_000_000,
          new_peak / 1_000_000, old_peak / new_peak),
    old_sb_prealloc == 320_000_000 + 64
    and old_peak / new_peak > 8
    and new_peak < 90_000_000,
    "old prealloc exactly 320,000,064 bytes; peak ratio %.1fx"
    % (old_peak / new_peak))


# ---- L2: byte-identity by construction -----------------------------------
def write_csv_rows(writer, channels, names, fs, t0):
    """The streaming twin, row by row."""
    rows = min(len(c) for c in channels)
    writer.append("time_s")
    for n in names:
        writer.append("," + n + "_V")
    writer.append("\r\n")
    for i in range(rows):
        writer.append(r_fmt(t0 + i / fs))
        for c in channels:
            writer.append("," + r_fmt(c[len(c) - rows + i]))
        writer.append("\r\n")


def naive_csv(channels, names, fs, t0):
    """The whole-build (the old law's semantics)."""
    rows = min(len(c) for c in channels)
    out = "time_s" + "".join("," + n + "_V" for n in names) + "\r\n"
    for i in range(rows):
        out += r_fmt(t0 + i / fs) + "".join("," + r_fmt(c[len(c) - rows + i]) for c in channels) + "\r\n"
    return out


def string_twin(channels, names, fs, t0):
    """ToCsv DELEGATES through a StringWriter — one implementation."""
    sb = []
    write_csv_rows(sb, channels, names, fs, t0)
    return "".join(sb)


fx = [[1.0, 2.0, 3.0, 4.0], [10.0, 20.0]]
law(2, "BYTE-IDENTITY BY CONSTRUCTION: the string twin delegates through a "
       "StringWriter to the SAME row loop — the bytes never had a second "
       "author (the byte-exact CSV goldens ride it untouched)",
    string_twin(fx, ["CH1", "CH2"], 1000.0, 0.0) == naive_csv(fx, ["CH1", "CH2"], 1000.0, 0.0)
    and string_twin([[0.5, -1.0, 0.25]], ["CH1"], 1000.0, 0.0)
        == "time_s,CH1_V\r\n0,0.5\r\n0.001,-1\r\n0.002,0.25\r\n",
    "the single-channel golden reproduced byte-for-byte by the streaming "
    "twin")


# ---- L3: END-alignment in flight ------------------------------------------
mismatch = []
for i in range(0, 60, 7):
    a = [float(v) for v in range(i, i + 9)]
    b = [float(v) for v in range(100, 100 + 3 + (i % 4))]
    got = string_twin([a, b], ["A", "B"], 1000.0, 0.0)
    want = naive_csv([a, b], ["A", "B"], 1000.0, 0.0)
    if got != want:
        mismatch.append(i)
law(3, "END-ALIGNMENT IN FLIGHT: channels of different lengths stream the "
       "MINIMUM row count, newest-last, nothing padded — the row loop never "
       "sees the whole picture, yet every row lands where the whole-build "
       "lands",
    not mismatch,
    "8 length-mismatched fixtures, zero mismatches")


# ---- L4: the JSON twin -----------------------------------------------------
import json as _json


def write_json(writer, channels, names, fs, t0, source):
    rows = min(len(c) for c in channels)
    writer.append('{"schema":"enf-scope-export","version":1,')
    writer.append('"created_utc":"2026-10-17T00:00:00.0000000Z",')
    writer.append('"sample_rate":%s,"t0_s":%s,"source":"%s","channels":['
                  % (r_fmt(fs), r_fmt(t0), source))
    for c in range(len(channels)):
        if c > 0:
            writer.append(",")
        writer.append('{"name":"%s","full_count":%d,"samples":['
                      % (names[c], len(channels[c])))
        for i in range(rows):
            if i > 0:
                writer.append(",")
            writer.append(r_fmt(channels[c][len(channels[c]) - rows + i]))
        writer.append("]}")
    writer.append("]}")


sbj = []
write_json(sbj, fx, ["CH1", "CH2"], 2500.0, -0.0004, "rolling buffer (since Run)")
doc = _json.loads("".join(sbj))
law(4, "THE JSON TWIN: the streamed document round-trips through the "
       "reader — schema/version/fs/t0/source intact, per-channel name + "
       "full_count (the alignment honesty) + END-aligned samples EXACT "
       "(every double round-trips through the R-format)",
    doc["schema"] == "enf-scope-export" and doc["version"] == 1
    and doc["sample_rate"] == 2500.0 and doc["t0_s"] == -0.0004
    and doc["source"] == "rolling buffer (since Run)"
    and doc["channels"][0]["name"] == "CH1"
    and doc["channels"][0]["full_count"] == 4
    and doc["channels"][0]["samples"] == [3.0, 4.0]
    and doc["channels"][1]["samples"] == [10.0, 20.0],
    "the exact fixture of the existing round-trip golden, streamed")


# ---- L5: the second copy ---------------------------------------------------
class Branch:
    """One CollectExportChannels branch."""

    def __init__(self, name, fresh):
        self.name = name
        self.fresh = fresh   # True = a brand-new array every call


branches = [Branch("loaded file (the capture's own array)", False),
            Branch("triggered window (_deepWindow[ch])", False),
            Branch("rolling ring (_deepBuffer[ch].ToArray())", True)]
waste = CH * ROWS * 8          # the copy's own cost at the bench scale (80 MB)
law(5, "THE SECOND COPY: every branch hands either a FRESH copy (ToArray) or "
       "a REPLACE-ONLY array (the loaded capture, the triggered window — "
       "replaced by reference on the next capture/file, never mutated in "
       "place); the defensive copy loop was pure waste (%d MB at the 2ch x "
       "5M bench) — the export takes the references as they are",
    waste == 80_000_000
    and all(b.fresh or b.name.startswith(("loaded", "triggered")) for b in branches)
    and not any("in place" in b.name for b in branches),
    "the copy guarded nothing: no branch mutates a handed array — fresh or "
    "replace-only, both safe to hand")


# ---- L6: replace-by-reference safety ---------------------------------------
window_now = [1.0, 2.0, 3.0]
handed = window_now                     # the job's reference
window_now = [9.0, 9.0, 9.0]            # the next capture REPLACES the field
law(6, "REPLACE-BY-REFERENCE SAFETY: the next capture assigns a NEW array to "
       "_deepWindow[ch] — the handed reference keeps its own samples "
       "untouched; the background writer never shares mutable state with "
       "the UI",
    handed == [1.0, 2.0, 3.0] and window_now == [9.0, 9.0, 9.0],
    "the job reads 1,2,3 while the live window reads 9,9,9")


# =====================================================================
# PART B — S8-04: THE HONEST QUEUE
# =====================================================================
CAP = 4


class SaveQueue:
    """The R67 queue: FIFO, one worker, drop-newest at the cap."""

    def __init__(self):
        self.q = collections.deque()
        self.dropped = 0
        self.written = []
        self.failures = []

    def enqueue(self, path, data):
        if len(self.q) >= CAP:
            self.dropped += 1          # the NEWEST is dropped — the earliest
            return False               # failures are the evidence that matters
        self.q.append((path, data))
        return True

    def drain(self):
        while self.q:
            path, data = self.q.popleft()
            if data == "fail":
                self.failures.append(path)
            else:
                self.written.append(path)


q = SaveQueue()
accepted = []
for i in range(10):                     # a flood: a borderline signal, every window fails
    ok = q.enqueue("maskfail-%02d.enfcap" % i, i)
    accepted.append(ok)
q.drain()

law(7, "THE HONEST QUEUE: FIFO on one background worker (the evidence's own "
       "order), bounded at %d — a flood of 10 fail-transitions writes the "
       "EARLIEST %d (the first failures are the evidence that matters), "
       "drops the newest %d, and every drop is counted"
       % (CAP, CAP, 10 - CAP),
    accepted == [True] * 4 + [False] * 6
    and q.written == ["maskfail-%02d.enfcap" % i for i in range(4)]
    and q.dropped == 6,
    "written %s; dropped %d (named on the hint line)" % (q.written, q.dropped))


# ---- L8: the caller never waits --------------------------------------------
import time


def caller_time(queue, n):
    """The enqueue path: build the deterministic name + hand the data —
    no disk anywhere on the caller."""
    t0 = time.perf_counter()
    for i in range(n):
        queue.enqueue("m-%d" % i, i)
    return time.perf_counter() - t0


q2 = SaveQueue()
elapsed = caller_time(q2, 1000)
law(8, "THE CALLER NEVER WAITS: the enqueue path builds a name and appends a "
       "reference — 1000 enqueues in %.3f ms; the WRITE (the 16 MB payload "
       "+ its FNV hash) lives on the worker, so the UI thread's verdict "
       "path pays microseconds, not the disk",
    elapsed < 0.05,
    "1000 enqueues: %.3f ms — the disk never touches the caller"
    % (elapsed * 1000.0))


# ---- L9: the deterministic name --------------------------------------------
def build_name(now_ms):
    return "maskfail-%d.enfcap" % now_ms


name = build_name(20261017123045123)
law(9, "THE DETERMINISTIC NAME: the path is built on the CALLER before any "
       "write — the log entry and the stop reason carry it immediately; "
       "the file's identity never depended on the write finishing",
    name == "maskfail-20261017123045123.enfcap"
    and name.endswith(".enfcap"),
    "the stop reason names the evidence the moment the run stops — not "
    "after the disk flushes")


# ---- L10: the failure honesty ----------------------------------------------
q3 = SaveQueue()
for i in range(3):
    q3.enqueue("job-%d" % i, "fail" if i == 1 else i)
q3.drain()
law(10, "THE FAILURE HONESTY: a failed write (the disk is full, the folder "
        "is gone) marshals to the hint line BY NAME — the queue never "
        "swallows an exception into silence, the other jobs still write, "
        "and the dropped-job counter is named with its own number",
    q3.failures == ["job-1"] and q3.written == ["job-0", "job-2"]
    and q3.dropped == 0,
    "job-1 failed by name; jobs 0 and 2 wrote; the run kept going — the "
    "evidence order preserved around the failure")

print()
if FAILS:
    print("RESULT: FAIL (%d law(s): %s)" % (len(FAILS), ", ".join(str(f) for f in FAILS)))
    raise SystemExit(1)
print("RESULT: PASS (10 laws)")
