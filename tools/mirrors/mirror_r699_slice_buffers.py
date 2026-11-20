#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R699 / LA storage audit M5 -- the decode pass's 4 MiB LOH slices.

THE DEFECT. SliceCapture copied every planner window into a freshly
allocated uint[]. At the shipped constants that array is 4 MiB
(DefaultWindowSamples = 1<<20 samples, four bytes each), well over the
85 000-byte Large Object Heap threshold, and the pass allocates one per
window per decoder instance. Eighteen instances over a 5 000 000-sample
record is 108 LOH objects, about 432 MiB of garbage, for one pass.

THE FIX. One two-slot, exact-length buffer cache for the whole pass.
The planner's windows are one length except the last, so two slots hold
the working set, and the retained memory is provably two arrays.

WHAT THE AUDIT PROPOSED, AND WHY IT IS NOT WHAT SHIPPED.

  * Its first diff keeps `var words = new uint[length]` AND adds a
    buffer, copying twice -- the allocation it set out to remove is
    still there. The audit says so itself; it is written to expose the
    ownership problem, not to ship.

  * Its "clean fix" gives LogicCapture a (array, offset, length) window.
    That is the better end state, but the audit sizes it as "every
    direct capture.Words[...] index in the 28 decoder files (13 of them
    index Words directly)". Measured here: ZERO decoder files index
    .Words[ directly. Eleven sites in nine of them hoist
    `uint[] words = capture.Words;` and index the local. The reason to
    defer it is real but different from the one given -- an offset must
    be added at each of those eleven sites and at every other
    LogicCapture consumer, and a site that forgets it reads the wrong
    samples SILENTLY. This round takes the change that cannot do that:
    exact-length buffers, offset always zero, contract untouched.

  * Its "interim, zero-risk mitigation" is to pass a small maxWindows.
    That is not a mitigation, it is a coverage cut. DeepDecodePlanner
    sets plan.Complete = (take == all.Count) and SelectFirst keeps only
    a contiguous RUN of windows, so a smaller budget decodes LESS OF
    THE RECORD. R603 exists because the Logic Analyzer decoded only the
    newest 250 000 samples of a record holding billions; spending that
    again to save memory would re-open C40.

WHAT THIS MIRROR HOLDS.

  A. The allocation arithmetic, modelled against the real planner
     geometry, before and after.
  B. The two-slot cache is correct: exact lengths only, never oversized,
     never more than two arrays retained.
  C. The safety law the reuse SPENDS -- a decoder is a pure function of
     (LogicCapture, DecoderConfig) -- checked against the real decoder
     sources rather than quoted from a comment.
  D. Structural laws over the real C#, with mutants.
"""

import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))

WIN_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                       "Views", "LogicAnalyzerWindow.xaml.cs")
PLANNER_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                           "Signals", "DeepDecodePlanner.cs")
IDECODER_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                            "Signals", "Decoders", "IDecoder.cs")
DECODER_DIR = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                           "Signals", "Decoders")

PASSED = [0]
FAILED = [0]


def law(name, ok, detail=""):
    if ok:
        PASSED[0] += 1
        print("[PASS] %s%s" % (name, ("  -- " + detail) if detail else ""))
    else:
        FAILED[0] += 1
        print("[FAIL] %s%s" % (name, ("  -- " + detail) if detail else ""))


def read(path):
    with open(path, "r", encoding="utf-8") as fh:
        return fh.read()


def strip_comments(text):
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def mutate(text, old, new):
    """Apply a mutation, or return None when the anchor is absent.

    Never assert: an anchor is shipped source, so it is missing by
    definition when this mirror runs against pre-fix code, and an
    assert there kills the tally the ablation exists to print.
    """
    if text.count(old) < 1:
        return None
    return text.replace(old, new, 1)


# ===========================================================================
# A model of the two-slot cache, and of what it replaces
# ===========================================================================

class SliceBuffers(object):
    """The shipped cache, transcribed."""

    def __init__(self):
        self.recent = None
        self.older = None
        self.allocated = 0
        self.reused = 0

    def take(self, length):
        if self.recent is not None and len(self.recent) == length:
            self.reused += 1
            return self.recent
        if self.older is not None and len(self.older) == length:
            hit = self.older
            self.older = self.recent
            self.recent = hit
            self.reused += 1
            return hit
        self.older = self.recent
        self.recent = [0] * length
        self.allocated += 1
        return self.recent

    def live_arrays(self):
        return len([a for a in (self.recent, self.older) if a is not None])


def plan_windows(total, window, guard):
    """The planner's window geometry: owned stride = window - 2*guard."""
    stride = window - 2 * guard
    out = []
    start = 0
    while start < total:
        end = min(start + window, total)
        out.append((start, end))
        if end >= total:
            break
        start += stride
    return out


print("=" * 74)
print("R699 / LA storage M5 -- the decode pass's 4 MiB LOH slices")
print("=" * 74)
print()
print("A. the allocation arithmetic, on the real geometry")
print("-" * 74)

planner = read(PLANNER_SRC)
m_win = re.search(r"DefaultWindowSamples\s*=\s*([^;]+);", planner)
m_guard = re.search(r"DefaultGuardSamples\s*=\s*([^;]+);", planner)
law("A0 the planner still declares the constants this models",
    m_win is not None and m_guard is not None)

WINDOW = 1 << 20
GUARD = 1 << 16
law("A1 DefaultWindowSamples is 1<<20",
    m_win is not None and "1 << 20" in m_win.group(1),
    (m_win.group(1).strip() if m_win else "absent"))
law("A2 DefaultGuardSamples is 1<<16",
    m_guard is not None and "1 << 16" in m_guard.group(1),
    (m_guard.group(1).strip() if m_guard else "absent"))

wins = plan_windows(5000000, WINDOW, GUARD)
law("A3 a 5 000 000-sample record plans six windows", len(wins) == 6,
    "stride %d, windows %d" % (WINDOW - 2 * GUARD, len(wins)))

lengths = [e - s for s, e in wins]
distinct = sorted(set(lengths))
law("A4 the windows take at most TWO distinct lengths, which is why two "
    "slots suffice", len(distinct) <= 2,
    "lengths %s" % (distinct,))

# before: one allocation per window per instance; after: one shared cache
INSTANCES = 18
before = len(wins) * INSTANCES
cache = SliceBuffers()
for _ in range(INSTANCES):
    for ln in lengths:
        cache.take(ln)
after = cache.allocated

law("A5 the old shape allocated one LOH array per window per instance",
    before == 108, "%d windows x %d instances = %d" % (len(wins), INSTANCES, before))
law("A6 the pass-wide cache allocates twice in total", after == 2,
    "%d allocations, %d reuses, %.0fx fewer"
    % (after, cache.reused, before / float(after)))
law("A7 ... and holds at most two arrays alive", cache.live_arrays() <= 2,
    "%d live" % cache.live_arrays())

mib = WINDOW * 4 / (1024.0 * 1024.0)
law("A8 each full window really is above the 85 000-byte LOH threshold",
    WINDOW * 4 > 85000, "%.0f MiB per slice" % mib)
law("A9 the garbage avoided is the audit's headline number",
    abs(before * mib - 432) < 2.0,
    "%d x %.0f MiB = %.0f MiB per pass, now %.0f MiB"
    % (before, mib, before * mib, after * mib))

print()
print("B. the cache is exact-length, which is what keeps the contract")
print("-" * 74)

# LogicCapture derives SampleCount from Words.Length, so an oversized
# buffer would add samples to the capture.
c = SliceBuffers()
b1 = c.take(1000)
b2 = c.take(500)
b3 = c.take(1000)
law("B1 a buffer is only reused for its own exact length",
    len(b1) == 1000 and len(b2) == 500 and len(b3) == 1000)
law("B2 the second ask for 1000 reused the first array, it did not allocate",
    b3 is b1 and c.allocated == 2, "allocated %d, reused %d"
    % (c.allocated, c.reused))

worst = SliceBuffers()
for ln in [10, 20, 30, 40, 50] * 20:
    worst.take(ln)
law("B3 even a pathological length sequence retains only two arrays",
    worst.live_arrays() <= 2, "%d live after 100 takes" % worst.live_arrays())

ok_sizes = True
chk = SliceBuffers()
for ln in [7, 7, 9, 7, 9, 9, 11, 7]:
    if len(chk.take(ln)) != ln:
        ok_sizes = False
law("B4 Take() never returns an array longer than asked -- an oversized "
    "one would silently extend SampleCount", ok_sizes)

print()
print("C. the safety law the reuse spends, checked against the sources")
print("-" * 74)

idec = read(IDECODER_SRC)
law("C1 the decoder contract is still stated where it is spent",
    "pure function of (LogicCapture, DecoderConfig)" in idec)

# DecoderResult must not carry a sample array out of the window.
m = re.search(r"public sealed class DecoderResult\b(.*?)\n    \}", idec, re.S)
law("C2 DecoderResult still exists in the expected shape", m is not None)
if m:
    body = strip_comments(m.group(1))
    law("C3 DecoderResult carries no uint[] field -- a result that held one "
        "would outlive the buffer", "uint[]" not in body)
    law("C4 ... and no LogicCapture field either", "LogicCapture" not in body)

# No decoder may retain the capture or its array in a field.
field = re.compile(
    r"^\s*(?:private|internal|public|protected)\s+(?:readonly\s+)?"
    r"(?:static\s+)?(uint\[\]|LogicCapture)\s+\w+\s*[;=]", re.M)
offenders = []
decoders = sorted(f for f in os.listdir(DECODER_DIR) if f.endswith(".cs"))
for name in decoders:
    body = strip_comments(read(os.path.join(DECODER_DIR, name)))
    if field.search(body):
        offenders.append(name)
law("C5 no decoder holds the capture or its words in a field",
    not offenders, "%d decoder files scanned, offenders: %s"
    % (len(decoders), offenders if offenders else "none"))
law("C6 and the scan really looked at the whole decoder set",
    len(decoders) >= 28, "%d files" % len(decoders))

# The audit's sizing of the deferred fix, measured.
direct = [n for n in decoders
          if re.search(r"\.Words\s*\[", strip_comments(
              read(os.path.join(DECODER_DIR, n))))]
hoist = 0
for n in decoders:
    hoist += len(re.findall(r"uint\[\]\s+words\s*=\s*capture\.Words\s*;",
                            strip_comments(read(os.path.join(DECODER_DIR, n)))))
law("C7 the audit's '13 decoder files index Words directly' is wrong",
    len(direct) == 0,
    "measured %d files indexing .Words[ directly; %d hoist the array into "
    "a local instead" % (len(direct), hoist))

print()
print("D. the planner budget the audit called a zero-risk mitigation")
print("-" * 74)

pbody = strip_comments(planner)
law("D1 a smaller maxWindows takes only a CONTIGUOUS RUN of windows",
    "take = maxWindows < n ? maxWindows : n;" in pbody)
law("D2 ... and the plan then reports itself incomplete",
    "plan.Complete = take == all.Count;" in pbody,
    "so capping the budget decodes less of the record -- a coverage cut, "
    "not a memory mitigation")
law("D3 the shipped code did NOT adopt that suggestion",
    "DefaultMaxWindows" in pbody
    and "maxWindows" not in strip_comments(read(WIN_SRC)),
    "LogicAnalyzerWindow passes no reduced window budget")

print()
print("E. structural laws over the real C#")
print("-" * 74)

win = read(WIN_SRC)


def win_laws(text):
    body = strip_comments(text)
    return {
        "class": "private sealed class SliceBuffers" in body,
        "two_slots": ("private uint[] _recent;" in body
                      and "private uint[] _older;" in body),
        "exact_recent": "if (_recent != null && _recent.Length == length)" in body,
        "exact_older": "if (_older != null && _older.Length == length)" in body,
        "counters": "public int Allocated;" in body and "public int Reused;" in body,
        # one cache for the pass, created outside the job loop
        "pass_scope": re.search(
            r"var sliceBuffers = new SliceBuffers\(\);\s*\n\s*for \(int ji = 0;",
            body) is not None,
        "threaded": "SliceCapture(capture, win.Start, win.End, buffers, absoluteSeams)" in body,
        "sig": "SliceBuffers buffers, int[] absoluteSeams)" in body,
        # a null cache still allocates, so other callers are unchanged
        "null_safe": "buffers != null" in body and "new uint[length]" in body,
        "passed_in": "out windowsRun, out guardFrames, sliceBuffers, pass.AbsoluteSeams);" in body,
    }


laws = win_laws(win)
for key in sorted(laws):
    law("E.%s" % key, laws[key] is True)

print()
print("F. mutants")
print("-" * 74)

for title, old, new, expect in [
    ("the cache is built per job instead of per pass",
     "var sliceBuffers = new SliceBuffers();",
     "", "pass_scope"),
    ("a buffer is reused when merely BIG ENOUGH",
     "if (_recent != null && _recent.Length == length)",
     "if (_recent != null && _recent.Length >= length)", "exact_recent"),
    ("the second slot is dropped, so window/tail alternation thrashes",
     "private uint[] _older;", "", "two_slots"),
    ("SliceCapture stops taking the cache",
     "SliceCapture(capture, win.Start, win.End, buffers, absoluteSeams)",
     "SliceCapture(capture, win.Start, win.End, null, absoluteSeams)", "threaded"),
    ("the null-cache path is removed, breaking every other caller",
     "buffers != null", "false", "null_safe"),
]:
    mutated = mutate(win, old, new)
    if mutated is None:
        law("F.mutant: " + title, False,
            "anchor absent from the source under test")
        continue
    broke = win_laws(mutated)
    law("F.mutant: " + title, broke[expect] is False,
        "law '%s' must reject it" % expect)

print()
print("=" * 74)
print("mirror_r699_slice_buffers: %d passed, %d failed" % (PASSED[0], FAILED[0]))
print("=" * 74)
sys.exit(1 if FAILED[0] else 0)
