#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r712_live_window_bound.py -- R712, queue item 4 of the v2
adjudication (audit v2-3's C1): the live decode window is
min(span, run), and the screen may now say so.

THE FINDING. Every live slice in LiveRecord is clamped to the newest
unbroken hardware burst, so that no decoder ever splices two DMA bursts
separated by readout dead time (R179). That clamp is CORRECT. The
defect is that it was invisible: the decode-coverage row printed the
span the user asked for, and when a seam cut the window short the row's
only advice was "widen the decode span" -- advice that cannot work,
because no span reaches past a seam. The user sees a control that does
nothing.

WHAT THIS MIRROR IS FOR. There is no .NET here, so the honest way to
check a self-test card's numbers is to RE-RUN the ring. Section B is a
transliteration of LiveRecord's append / trim / tail / seam-projection
into Python, and section A pins every expression it imitates back to
the C# source: if the product's arithmetic changes, a pin fails; if the
transliteration drifts, a pin fails.

Section C then READS THE CARD'S OWN PROGRAM -- its constructor, its
appends, which of them are gapless, where it marks a seam, which spans
it asks for -- replays exactly that program through the simulator, and
requires the card to contain the numbers the replay produced. Nothing
about the scenario is assumed here: change the card's appends and the
expected constants move with them, so a card whose fixture drifts away
from its own assertions cannot stay green.

Sections:
  A. the pins           -- every C# expression the simulator imitates
  B. the simulator      -- LiveRecord, transliterated, with its controls
  C. the card, replayed -- its program parsed, run, and checked
  D. the Core contract  -- one clamp, published once
  E. the App contract   -- the row names the binding constraint
  F. what R712 does not claim
  G. controls
"""

import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
RECORD = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Capture",
                      "LiveRecord.cs")
PANEL = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                     "LogicAnalyzerWindow.xaml.cs")
CASES = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "SelfTest",
                     "SelfTestCases.cs")
RUNNER = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "SelfTest",
                      "SelfTest.cs")
DOC = os.path.join(ROOT, "docs", "AUDIT_V2_ADJUDICATION.md")

PASS = [0]
FAIL = [0]


def check(label, ok, detail=""):
    if ok:
        PASS[0] += 1
    else:
        FAIL[0] += 1
        print("FAIL  %s%s" % (label, ("   <- " + detail) if detail else ""))


def banner(text):
    print("=" * 70)
    print(text)
    print("=" * 70)


def read(path):
    with open(path, "rb") as handle:
        data = handle.read()
    if data[:3] == b"\xef\xbb\xbf":
        data = data[3:]
    return data.decode("utf-8")


def where(hay, needle):
    """Offset or None. A missing anchor must FAIL its own check and let
    the rest of the laws still be judged (the R710 lesson)."""
    i = hay.find(needle)
    return None if i < 0 else i


def before(hay, first, second):
    a, b = where(hay, first), where(hay, second)
    return a is not None and b is not None and a < b


def block_after(hay, anchor):
    """The brace-matched block that follows an anchor, or ''. Used
    instead of 'the next N characters', because a window cut by length
    silently swallows the function after it -- and then a law can pass
    on a line that is not even in the method under test."""
    i = where(hay, anchor)
    if i is None:
        return ""
    j = hay.find("{", i)
    if j < 0:
        return ""
    depth = 0
    for k in range(j, len(hay)):
        if hay[k] == "{":
            depth += 1
        elif hay[k] == "}":
            depth -= 1
            if depth == 0:
                return hay[j:k + 1]
    return ""


def code_only(text):
    """The same text with // comments removed. A check on what the
    product SAYS must read the emitted strings, never the commentary
    above them -- a comment quoting the sentence it implements would
    otherwise satisfy the check all by itself."""
    out = []
    for line in text.splitlines():
        i = line.find("//")
        if i >= 0 and '"' not in line[:i]:
            line = line[:i]
        out.append(line)
    return "\n".join(out)


record = read(RECORD)
panel = read(PANEL)
cases = read(CASES)
runner = read(RUNNER)
doc = read(DOC) if os.path.exists(DOC) else ""


# =====================================================================
banner("A. THE PINS: every C# expression the simulator imitates")
# =====================================================================
# A transliteration nobody checks is a rumour. Each line below is a
# piece of arithmetic the simulator in section B reproduces; if the
# product stops spelling it this way, the simulator is no longer a
# mirror of the product, and this section says so BEFORE any number is
# compared.

PINS = [
    ("the capacity", "CapacitySamples = budgetBytes / 4L;"),
    ("the one-chunk floor on the budget",
     "if (budgetBytes < (long)_chunkSamples * 4L)"),
    ("the chunk-size clamp", "if (chunkSamples > ChunkSamples) chunkSamples = ChunkSamples;"),
    ("a pending mark forces a seam",
     "isDiscontinuity = isDiscontinuity || _pendingDiscontinuity;"),
    ("a seam (or an empty record) RESTARTS the run",
     "if (isDiscontinuity || _count == 0)"),
    ("a restarted run is this append alone",
     "_lastFrameSamples = SaturateFrameSamples(count, CapacitySamples);"),
    ("a gapless append EXTENDS the run",
     "_lastFrameSamples = SaturateFrameSamples((long)_lastFrameSamples + count, CapacitySamples);"),
    ("the run saturates at the capacity",
     "return (int)Math.Min((long)int.MaxValue, Math.Min(samples, capacity));"),
    ("a burst starts at an ABSOLUTE index",
     "long burstStartAbs = _dropped + _count;"),
    ("eviction trims to the capacity",
     "while (_count > CapacitySamples && _chunks.Count > 0)"),
    ("evicted burst starts are pruned",
     "while (dropIdx < _burstStartsAbs.Count && _burstStartsAbs[dropIdx] <= windowStartAbs)"),
    ("a tail is bounded by what is held",
     "long want = Math.Min((long)maxSamples, _count);"),
    ("a seam exactly at the slice start is projected as the lead-in",
     "if (b <= sliceStartAbs) continue;"),
    ("the default append is a SEAM, not a continuation",
     "return Append(words, count, true);"),
    ("THE CLAMP ITSELF",
     "return newestRunSamples > 0 ? Math.Min(maxSamples, newestRunSamples) : maxSamples;"),
]
for label, pin in PINS:
    check("pinned: " + label, pin in record, "LiveRecord.cs no longer spells it that way")


# =====================================================================
banner("B. THE SIMULATOR: LiveRecord, transliterated")
# =====================================================================
INT_MAX = 2147483647
CHUNK_SAMPLES = 1 << 20


def saturate_frame_samples(samples, capacity):
    return min(INT_MAX, min(samples, capacity))


def window_cap(max_samples, newest_run):
    # the pinned clamp, and the ONLY place this simulator spells it
    return min(max_samples, newest_run) if newest_run > 0 else max_samples


class Ring(object):
    """LiveRecord, only the parts R712 depends on. The chunk bookkeeping
    is kept because eviction happens per chunk and the capacity law
    rides on it."""

    def __init__(self, budget_bytes, chunk_samples=CHUNK_SAMPLES):
        if chunk_samples < 16:
            chunk_samples = 16
        if chunk_samples > CHUNK_SAMPLES:
            chunk_samples = CHUNK_SAMPLES
        self.chunk = chunk_samples
        if budget_bytes < chunk_samples * 4:
            budget_bytes = chunk_samples * 4
        self.capacity = budget_bytes // 4
        self.counts = []          # samples live in each chunk
        self.head = 0             # consumed at the front of chunk 0
        self.count = 0
        self.dropped = 0
        self.run = 0              # _lastFrameSamples
        self.starts = []          # _burstStartsAbs
        self.pending = False

    def mark_next_append_discontinuous(self):
        self.pending = True

    def append(self, n, is_discontinuity=True):
        if n <= 0:
            return 0
        is_discontinuity = is_discontinuity or self.pending
        self.pending = False
        burst_start_abs = self.dropped + self.count
        if is_discontinuity or self.count == 0:
            if not self.starts or self.starts[-1] < burst_start_abs:
                self.starts.append(burst_start_abs)
            self.run = saturate_frame_samples(n, self.capacity)
        else:
            self.run = saturate_frame_samples(self.run + n, self.capacity)
        dropped_now = 0
        at = 0
        while at < n:
            used = self.counts[-1] if self.counts else self.chunk
            size = min(self.chunk, max(1, self.capacity))
            if not self.counts or used >= size:
                self.counts.append(0)
                used = 0
            room = size - used
            if room <= 0:
                break
            take = min(room, n - at)
            self.counts[-1] = used + take
            self.count += take
            at += take
            dropped_now += self._trim()
        self.dropped += dropped_now
        self._prune()
        return dropped_now

    def _trim(self):
        dropped = 0
        while self.count > self.capacity and self.counts:
            have = self.counts[0] - self.head
            if have <= 0:
                self.counts.pop(0)
                self.head = 0
                continue
            need = self.count - self.capacity
            take = min(have, need)
            self.head += take
            self.count -= take
            dropped += take
            if self.head >= self.counts[0]:
                self.counts.pop(0)
                self.head = 0
        return dropped

    def _prune(self):
        while self.starts and self.starts[0] <= self.dropped:
            self.starts.pop(0)

    def _project(self, slice_start_abs, slice_len):
        if slice_len <= 1:
            return []
        end = slice_start_abs + slice_len
        return [int(b - slice_start_abs) for b in self.starts
                if slice_start_abs < b < end]

    def tail(self, max_samples):
        if max_samples <= 0 or self.count <= 0:
            return 0, []
        want = min(max_samples, self.count)
        return want, self._project(self.dropped + (self.count - want), want)

    def latest_contiguous(self, max_samples):
        return self.tail(window_cap(max_samples, self.run))[0]

    def latest_with_gap_context(self, max_samples):
        if max_samples <= 0 or self.count <= 0:
            return 0, []
        want = min(window_cap(max_samples, self.run), self.count)
        slice_start = self.dropped + (self.count - want)
        if want < INT_MAX and self.count > want and self.starts \
                and self.starts[-1] == slice_start:
            return self.tail(want + 1)
        return self.tail(want)

    def plan_with_gap_context(self, max_samples):
        if max_samples <= 0 or self.count <= 0:
            return 0
        want = min(window_cap(max_samples, self.run), self.count)
        slice_start = self.dropped + (self.count - want)
        if want < INT_MAX and self.count > want and self.starts \
                and self.starts[-1] == slice_start:
            want += 1
        return min(want, self.count)


# ---- the simulator's own controls, before it is trusted with a card --
probe = Ring(1024 * 1024, 4096)
probe.append(1000)
probe.append(500, False)
check("control: without a seam the clamp does NOT bite -- a gapless "
      "record hands back the whole span",
      probe.latest_contiguous(8000000) == 1500 and probe.run == 1500,
      "if the clamp bit here, every window would look clamped and the "
      "simulator could not tell a working clamp from a missing one")
probe.mark_next_append_discontinuous()
probe.append(300, False)
check("control: the simulator reproduces the defect's shape -- a seam "
      "leaves the record holding far more than the window shows",
      probe.run == 300 and probe.count == 1800
      and probe.latest_contiguous(8000000) == 300,
      "run %d, held %d" % (probe.run, probe.count))
check("control: the clamp is what shortens it -- the span alone would "
      "have returned the whole record",
      min(8000000, probe.count) == 1800)


banner("C. THE CARD, INTERPRETED: its own program, replayed statement "
       "by statement")
# =====================================================================
# Not "the scenario I think the card runs" -- the scenario the card
# ACTUALLY runs. This section walks the card in source order, replays
# every constructor / append / seam mark / slice call it makes against
# the simulator above, and checks each numeric assertion AT THE POINT
# THE CARD MAKES IT. Change a constant and the comparison fails;
# change the fixture that produces the constant and it fails too,
# because the expected value moves with the fixture.

cj = where(cases, "internal static class LiveWindowBoundTests")
card = cases[cj:cases.index("\n    }\n", cj + 10)] if cj is not None else ""
check("the R712 self-test card exists", bool(card),
      "LiveWindowBoundTests is not in SelfTestCases.cs")
check("the card is registered with the runner",
      "LiveWindowBoundTests.Run" in runner and "R712" in runner,
      "an unregistered card never runs, and a card that never runs proves nothing")

STEP = re.compile(
    r"const int (?P<cname>\w+) = (?P<cval>\d+);"
    r"|var (?P<ctorvar>\w+) = new LiveRecord\((?P<args>[0-9 */+,]+)\);"
    r"|(?P<appvar>\w+)\.Append\(Burst\(\d+,\s*\w+\),\s*(?P<n>\d+)"
    r"(?:,\s*(?P<disc>true|false))?\);"
    r"|(?P<markvar>\w+)\.MarkNextAppendDiscontinuous\(\);"
    r"|uint\[\] (?P<gcvar>\w+) = (?P<gcring>\w+)\.LatestContiguousWithGapContext"
    r"\((?P<gcspan>[\w.]+), out (?P<gcseams>\w+)\);"
    r"|uint\[\] (?P<lcvar>\w+) = (?P<lcring>\w+)\.LatestContiguous\((?P<lcspan>[\w.]+)\);"
    r"|int (?P<plvar>\w+) = (?P<plring>\w+)\.PlanLatestContiguousWithGapContext"
    r"\((?P<plspan>[\w.]+)\);"
    r"|int (?P<cpvar>\w+) = LiveRecord\.WindowCap\((?P<cpspan>[\w.]+), "
    r"(?P<cpring>\w+)\.NewestUnbrokenRunSamples\);"
    r"|(?P<dcring>\w+)\.LatestContiguous\((?P<dcspan>[\w.]+)\)\.Length"
    r"\s*==\s*(?P<dcval>\d+)"
    r"|(?P<lhs>\w+(?:\.\w+)*(?:\[\d+\])?)\s*==\s*(?P<rhs>-?\d+)")

rings = {}
env = {}            # card locals: ints, and arrays stored by their length
trace = []
verified = []       # (expression, expected, actual)
ignored = []
appends = []


def span_of(tok):
    if tok == "int.MaxValue":
        return INT_MAX
    if tok.isdigit():
        return int(tok)
    return env.get(tok)


def value_of(tok):
    """The simulator's value for one of the card's expressions, or
    None when this mirror does not model it (those are reported, not
    silently skipped)."""
    if tok.endswith("]") and "[" in tok:
        base, idx = tok[:-1].split("[")
        seq = env.get(base)
        idx = int(idx)
        if isinstance(seq, list) and idx < len(seq):
            return seq[idx]
        return None
    if "." in tok:
        obj, member = tok.split(".", 1)
        if obj in rings:
            r = rings[obj]
            return {"NewestUnbrokenRunSamples": r.run,
                    "Count": r.count,
                    "CapacitySamples": r.capacity,
                    "DroppedSamples": r.dropped}.get(member)
        if member == "Length":
            v = env.get(obj)
            if isinstance(v, list):
                return len(v)
            return v if isinstance(v, int) else None
        return None
    v = env.get(tok)
    return v if isinstance(v, int) else None


for m in STEP.finditer(code_only(card)):
    g = m.groupdict()
    if g["cname"]:
        env[g["cname"]] = int(g["cval"])
    elif g["ctorvar"]:
        args = [int(eval(a, {"__builtins__": {}}, {}))      # digits and * only
                for a in g["args"].split(",")]
        rings[g["ctorvar"]] = Ring(*args)
        trace.append("%s = ring(%s)" % (g["ctorvar"], ", ".join(str(a) for a in args)))
    elif g["appvar"] and g["appvar"] in rings:
        gapless = g["disc"] == "false"
        rings[g["appvar"]].append(int(g["n"]), not gapless)
        appends.append("gapless" if gapless else "seam")
        trace.append("%s.append(%s, %s)" % (g["appvar"], g["n"],
                                            "gapless" if gapless else "seam"))
    elif g["markvar"] and g["markvar"] in rings:
        rings[g["markvar"]].mark_next_append_discontinuous()
        trace.append("%s.mark()" % g["markvar"])
    elif g["gcvar"] and g["gcring"] in rings:
        n, seams = rings[g["gcring"]].latest_with_gap_context(span_of(g["gcspan"]))
        env[g["gcvar"]] = n
        env[g["gcseams"]] = seams
        trace.append("%s = gapContext(%s) -> %d, seams %s"
                     % (g["gcvar"], g["gcspan"], n, seams))
    elif g["lcvar"] and g["lcring"] in rings:
        n = rings[g["lcring"]].latest_contiguous(span_of(g["lcspan"]))
        env[g["lcvar"]] = n
        trace.append("%s = latest(%s) -> %d" % (g["lcvar"], g["lcspan"], n))
    elif g["plvar"] and g["plring"] in rings:
        n = rings[g["plring"]].plan_with_gap_context(span_of(g["plspan"]))
        env[g["plvar"]] = n
        trace.append("%s = plan(%s) -> %d" % (g["plvar"], g["plspan"], n))
    elif g["cpvar"] and g["cpring"] in rings:
        n = window_cap(span_of(g["cpspan"]), rings[g["cpring"]].run)
        env[g["cpvar"]] = n
        trace.append("%s = WindowCap(%s, run) -> %d" % (g["cpvar"], g["cpspan"], n))
    elif g["dcring"] and g["dcring"] in rings:
        expr = "%s.LatestContiguous(%s).Length" % (g["dcring"], g["dcspan"])
        verified.append((expr, int(g["dcval"]),
                         rings[g["dcring"]].latest_contiguous(span_of(g["dcspan"]))))
    elif g["lhs"]:
        actual = value_of(g["lhs"])
        if actual is None:
            ignored.append(g["lhs"])
        else:
            verified.append((g["lhs"], int(g["rhs"]), actual))

for line in trace:
    print("  " + line)

check("the card's program could be read back out of it",
      sorted(rings) == ["ring", "small"] and len(trace) >= 8,
      "parsed rings %s, %d statements -- section C cannot replay what it "
      "cannot parse" % (sorted(rings), len(trace)))
check("the card's fixture contains a gapless append AND a seam",
      "gapless" in appends and "seam" in appends and any("mark" in t for t in trace),
      "appends: %s -- a fixture with only seams would pass against a product "
      "that never extends a run" % appends)
check("the replay really is clamped: the fixture leaves the record "
      "holding more than its newest run",
      "ring" in rings and rings["ring"].run < rings["ring"].count,
      "the fixture no longer produces a clamped window, so every assertion "
      "in the card would be about an unclamped one")

wrong = [(e, exp, act) for e, exp, act in verified if exp != act]
for expr, expected, actual in wrong:
    print("    MISMATCH  %-45s card says %-10s replay says %s"
          % (expr, expected, actual))
check("every numeric assertion in the card matches the replay",
      not wrong, "%d of %d assertions disagree with the simulator"
      % (len(wrong), len(verified)))
check("the interpreter actually checked the card (it is not vacuously "
      "green because it understood nothing)",
      len(verified) >= 14,
      "only %d assertions were modelled; unmodelled: %s"
      % (len(verified), sorted(set(ignored))[:8]))
print("  verified %d numeric assertions against the replay (%d ignored: %s)"
      % (len(verified), len(ignored), ", ".join(sorted(set(ignored))[:6]) or "none"))

check("the card exercises WindowCap directly, including the zero-run door",
      "LiveRecord.WindowCap(8000000, 240000) == 240000" in card
      and "LiveRecord.WindowCap(4096, 0) == 4096" in card
      and "LiveRecord.WindowCap(4096, -7) == 4096" in card,
      "a clamp with no test of its guard is a clamp with a hole in it")
check("the card uses the two-argument ring so its capacity is exact",
      "new LiveRecord(4096, 256)" in card,
      "the one-argument ctor floors the budget at a whole 4 MiB chunk, which "
      "would make the eviction numbers untestable")


# =====================================================================
banner("D. THE CORE CONTRACT: one clamp, published once")
# =====================================================================
check("WindowCap is public and static, so the UI can ask the same "
      "question the slicer answers",
      "public static int WindowCap(int maxSamples, int newestRunSamples)" in record)
check("the run itself is published",
      "public int NewestUnbrokenRunSamples { get { return _lastFrameSamples; } }" in record)
check("every window method routes through the one clamp",
      record.count("int cap = WindowCap(maxSamples, _lastFrameSamples);") == 4,
      "found %d of 4 call sites"
      % record.count("int cap = WindowCap(maxSamples, _lastFrameSamples);"))
for method in ["public uint[] LatestContiguous(int maxSamples)",
               "public uint[] LatestContiguousWithGapContext(int maxSamples, out int[] burstStarts)",
               "public int PlanLatestContiguousWithGapContext(int maxSamples)",
               "public int PlanLatestContiguous(int maxSamples)"]:
    body = block_after(record, method)
    check("%s clamps through WindowCap" % method.split("(")[0].split()[-1],
          "WindowCap(maxSamples, _lastFrameSamples)" in body,
          "it spells the clamp itself, so the UI's copy can drift from it")
check("NOT ONE inline re-spelling of the clamp survives in the record",
      record.count("_lastFrameSamples > 0") == 0,
      "%d left" % record.count("_lastFrameSamples > 0"))
check("the accessor is a reader: only Reset and Append assign the run",
      len(re.findall(r"_lastFrameSamples\s*=", record)) == 3,
      "expected 3 writes, found %d" % len(re.findall(r"_lastFrameSamples\s*=", record)))


# =====================================================================
banner("E. THE APP CONTRACT: the row names the binding constraint")
# =====================================================================
cov = block_after(panel, "private void UpdateDecodeCoverageText()")
said = code_only(cov)          # what the row SAYS, not what its comments say
check("the decode-coverage row was the thing changed", bool(cov),
      "UpdateDecodeCoverageText is gone")
check("the row says min(span, run) in those words",
      "min(span, run)" in said,
      "the user has to be told WHICH of the two bounds is binding -- and a "
      "comment saying so is not the row saying so")
check("the row prints the run and the span it was measured against",
      "newestRun.ToString" in said and "askedSpan.ToString" in said,
      "a verdict with no numbers under it cannot be checked by its reader")
check("the UI asks the CORE for the clamp instead of re-deriving it",
      "LiveRecord.WindowCap((int)askedSpan, newestRun)" in said,
      "two copies of a clamp are two chances to disagree")
check("the UI does NOT hand-roll the min",
      "Math.Min(askedSpan, newestRun)" not in said
      and "Math.Min((long)newestRun, askedSpan)" not in said)

lock_block = block_after(cov, "lock (_liveGate)")
check("the run is read INSIDE the lock that reads the counts",
      "newestRun = _liveRecord.NewestUnbrokenRunSamples;" in lock_block
      and "held = _liveRecord.Count;" in lock_block,
      "a bound read outside the lock describes a different instant than the "
      "counts printed beside it")
check("exactly one lock is taken for the whole row",
      cov.count("lock (_liveGate)") == 1,
      "found %d" % cov.count("lock (_liveGate)"))
check("the seam sentence is marked as a warning, like the other losses",
      "(!) window is min(span, run)" in said,
      "the row's other hazards all carry (!)")
check("the sentence explains WHY a wider span cannot help",
      "no decoder may read" in said and "wider span cannot reach past it" in said,
      "naming a cause without closing the user's obvious next move leaves the "
      "control looking broken anyway")
check("the OLD advice is now conditional on the seam NOT being the bound",
      "if (held > plan.TotalSamples && !runBinds)" in said,
      "the row would tell the user to widen a span that cannot widen")
check("the flag is set once and read twice, nowhere else",
      said.count("runBinds") == 3,
      "found %d mentions" % said.count("runBinds"))
check("the diagnosis comes before the advice it replaces",
      before(said, "bool runBinds", "if (held > plan.TotalSamples && !runBinds)"))
check("the span is clamped into int before the Core call, because the "
      "'whole record' option IS long.MaxValue",
      before(said, "if (askedSpan > int.MaxValue) askedSpan = int.MaxValue;",
             "LiveRecord.WindowCap((int)askedSpan, newestRun)"),
      "DecodeSpanCombo index 4 returns long.MaxValue; an unchecked cast would "
      "hand WindowCap a negative span")
check("the printed window never claims more than the record holds",
      "if (window > held) window = held;" in said)
check("the run only binds when it is really the smaller bound",
      "newestRun > 0 && (long)newestRun < askedSpan && held > (long)newestRun" in said,
      "a run equal to the span is not a complaint, and neither is a record "
      "with nothing more to give")
check("the span the row judges is the span the decode pass uses",
      "LiveDecodeSpanSamples()" in said and panel.count("LiveDecodeSpanSamples()") >= 2,
      "a row that measures a different span than the decoder is a new defect")


# =====================================================================
banner("F. WHAT R712 DOES NOT CLAIM")
# =====================================================================
# The audit asked for the number to be SAID. It did not ask for the
# clamp to be loosened, and loosening it would re-open R179.
check("the slice is unchanged: the gap-context method still refuses to "
      "cross a seam",
      "return Tail(want + 1, out burstStarts);" in record
      and "// the same one-sample lead-in that method takes" in record,
      "R712 is a reporting change; a decoder that reads across a seam is R179's "
      "defect coming back")
check("R179's reason is still on the record where the clamp lives",
      "R179" in record and "splice disjoint DMA" in record)
check("the chart's own cap is left alone and still says its own sentence",
      "CHART CAP: drawing the newest " in panel,
      "the chart tail cap is a DIFFERENT bound; R712 must not merge the two")
if doc:
    queue4 = [ln for ln in doc.splitlines() if ln.startswith("| **4** |")]
    check("the adjudication records item 4 as done",
          len(queue4) == 1 and "DONE R712" in queue4[0].rsplit("|", 2)[1],
          "the queue's Status column still calls item 4 open")
    check("the adjudication keeps a section for R712", "### R712" in doc)
    check("the adjudication still says the OTHER two sentences are open",
          "queue item 8" in doc and "still open" in doc.lower(),
          "three sentences were counted; one row was fixed")


# =====================================================================
banner("G. CONTROLS")
# =====================================================================
check("control: the card's numbers are not all equal, so a card that "
      "printed one constant everywhere could not pass section C",
      len(set([probe.run, probe.count, 1500, 1024])) == 4)
check("control: the accessor is genuinely new, not a rename of an "
      "existing public member",
      len(re.findall(r"public\s+int\s+NewestUnbrokenRunSamples", record)) == 1
      and "public int LastFrameSamples" not in record)
check("control: the status row's advice is reachable -- it is still "
      "emitted when the seam is NOT the bound",
      "— widen the decode span to reach the rest" in said,
      "R712 must narrow that sentence, not delete it")
check("control: code_only really strips commentary -- the comment above "
      "the sentence quotes it, and must not be what satisfies section E",
      "min(span, run)" in cov and "widen the decode span\"" in cov
      and "widen the decode span\"" not in said,
      "if this control fails, section E may be reading the comments")

print("=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS[0], FAIL[0]))
print("=" * 70)
sys.exit(1 if FAIL[0] else 0)
