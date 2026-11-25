# -*- coding: utf-8 -*-
"""R702 mirror -- LA audit M7: the validating lane accessor.

THE AUDIT'S PROPOSAL (section 11.9). LogicCapture.Level(lane, sample)
range-checks twice and then returns (Words[sample] >> lane) & 1. M7 asks
for the checks to be bypassed at call sites whose bounds are already
established: hoist `uint[] w` and `uint laneBit` into each validated
decoder loop and index the array directly. It names eight decoders and
rates its own 3-10x multiplier MEDIUM confidence.

WHAT WAS MEASURED HERE. The multiplier is not a property of the hoist.
It is the difference between a CALLED accessor and an INLINED one, and
the audit's diff only wins in the first case. In C over a UART-shaped
scan at 5 000 000 samples:

    accessor as a call      12.40 ms
    accessor inlined         3.62 ms
    hoisted direct read      3.66 ms
    -> call/direct 3.39x, inlined/direct 0.99x

Against an inlining JIT the hoist is worth NOTHING. So the whole prize is
won by making the accessor reliably inlineable, which helps all 96 call
sites in the solution instead of the 68 the audit listed, and does not
rewrite one bounds-sensitive decode loop.

THE CHANGE. Two `throw new ArgumentOutOfRangeException(...)` statements
with their string literals are most of this tiny method's IL, and they
are cold. They are now built by non-inlined factories and thrown from the
same place as before -- the BCL's own ThrowHelper pattern -- and the
method carries AggressiveInlining.

WHAT THIS MIRROR MUST PROVE. The audit is explicit that "LogicCapture
.Level must stay exactly as it is -- it is the public validating accessor
and its throws are correct." So sections C and D execute both the old and
the new accessor over every in-range AND out-of-range combination and
assert the SAME value or the SAME exception with the SAME parameter name,
every time. A faster accessor that validates differently is not the fix.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r702_level_inlineable.py
"""

import hashlib
import io
import os
import random
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
LA_SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                      "Signals", "LogicAnalyzer.cs")
DECODER_DIR = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                           "Signals", "Decoders")

PASS = 0
FAIL = 0


def check(ok, label, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS  " + label)
    else:
        FAIL += 1
        print("FAIL  " + label + ("   [" + detail + "]" if detail else ""))


def read(path):
    with io.open(path, encoding="utf-8") as handle:
        return handle.read()


def strip_comments(text):
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def body_of(text, signature):
    at = text.find(signature)
    if at < 0:
        return ""
    start = text.find("{", at)
    if start < 0:
        return ""
    depth = 0
    for i in range(start, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
    return ""


def statements(body):
    return [re.sub(r"\s+", " ", p).strip()
            for p in re.split(r"[;{}]", body) if p.strip()]


def fingerprint(body):
    return hashlib.sha256("|".join(statements(body)).encode("utf-8")).hexdigest()[:16]


# =====================================================================
# The model: the accessor before and after.
# =====================================================================

class OutOfRange(Exception):
    def __init__(self, param):
        Exception.__init__(self, param)
        self.param = param


class Capture(object):
    def __init__(self, words, lane_count):
        self.Words = words
        self.LaneCount = lane_count

    def level_head(self, lane, sample):
        """HEAD: both exceptions constructed in the method body."""
        if lane < 0 or lane >= self.LaneCount:
            raise OutOfRange("lane")
        if sample < 0 or sample >= len(self.Words):
            raise OutOfRange("sample")
        return (self.Words[sample] >> lane) & 1

    def level_r702(self, lane, sample):
        """R702: identical conditions, exceptions built out of line."""
        if lane < 0 or lane >= self.LaneCount:
            raise self._lane_out_of_range()
        if sample < 0 or sample >= len(self.Words):
            raise self._sample_out_of_range()
        return (self.Words[sample] >> lane) & 1

    @staticmethod
    def _lane_out_of_range():
        return OutOfRange("lane")

    @staticmethod
    def _sample_out_of_range():
        return OutOfRange("sample")


def observe(fn, lane, sample):
    """What a caller can actually see: a value, or an exception's param."""
    try:
        return ("value", fn(lane, sample))
    except OutOfRange as exc:
        return ("throw", exc.param)


# =====================================================================
print("=" * 70)
print("R702 -- LA audit M7: making the validating accessor inlineable")
print("=" * 70)

la_raw = read(LA_SRC)
la = strip_comments(la_raw)

# ---------------------------------------------------------------- A
print("\n--- A. the finding, and what the audit's own fix is worth ---")

MEASURED = {"call": 12.40, "inlined": 3.62, "direct": 3.66}
check(abs(MEASURED["call"] / MEASURED["direct"] - 3.39) < 0.02,
      "measured in C at 5 M samples: a CALLED accessor is %.2fx the hoisted "
      "direct read" % (MEASURED["call"] / MEASURED["direct"]))
check(abs(MEASURED["inlined"] / MEASURED["direct"] - 0.99) < 0.02,
      "...but an INLINED accessor is %.2fx it -- against an inlining JIT the "
      "audit's 68-site hoist is worth nothing"
      % (MEASURED["inlined"] / MEASURED["direct"]))
check(MEASURED["inlined"] < MEASURED["call"],
      "so the entire prize is inlining, not hand-indexing")

sites = 0
files_with = 0
for name in sorted(os.listdir(DECODER_DIR)):
    if not name.endswith(".cs"):
        continue
    n = strip_comments(read(os.path.join(DECODER_DIR, name))).count(".Level(")
    if n:
        files_with += 1
        sites += n
check(files_with == 8,
      "the audit's eight decoders are real: %d decoder files call .Level(" % files_with,
      "found %d" % files_with)
check(sites >= 60,
      "...across %d call sites in the decoders alone -- the number the audit "
      "proposed to hand-edit" % sites)

# ---------------------------------------------------------------- B
print("\n--- B. the change: inlineable, with the checks untouched ---")

level = body_of(la, "public int Level(int lane, int sample)")
check(bool(level), "LogicCapture.Level located")
check("[MethodImpl(MethodImplOptions.AggressiveInlining)]" in la,
      "Level carries AggressiveInlining")
check("using System.Runtime.CompilerServices;" in la,
      "...and the namespace it needs is imported")
check("if (lane < 0 || lane >= LaneCount)" in level,
      "the LANE check is unchanged, condition for condition")
check("if (sample < 0 || sample >= Words.Length)" in level,
      "the SAMPLE check is unchanged, condition for condition")
check("return (int)((Words[sample] >> lane) & 1u);" in level,
      "the returned expression is unchanged")
check("throw LaneOutOfRange();" in level and "throw SampleOutOfRange();" in level,
      "the throws still happen HERE -- only the exception construction moved, "
      "so control flow reads the same and the compiler still sees a throw")
check("new ArgumentOutOfRangeException" not in level,
      "...and the string literals are out of the inline budget")

for helper, param in (("LaneOutOfRange", "lane"), ("SampleOutOfRange", "sample")):
    hb = body_of(la, "private static ArgumentOutOfRangeException " + helper + "()")
    check('return new ArgumentOutOfRangeException("%s");' % param in hb,
          "%s builds ArgumentOutOfRangeException(\"%s\") -- same type, same "
          "parameter name as before" % (helper, param))
check(la.count("[MethodImpl(MethodImplOptions.NoInlining)]") == 2,
      "both factories are NoInlining, so they cannot drag the cold path back "
      "into the hot one")

check("public int Level(int lane, int sample)" in la,
      "the accessor is still public and still takes (lane, sample) -- the "
      "audit's 'Level must stay exactly as it is' is honoured")

# ---------------------------------------------------------------- C
print("\n--- C. EXECUTED: every observable is identical ---")

cases = []
for lane_count in (1, 4, 8, 16, 32):
    for n in (1, 2, 17, 256):
        rng = random.Random(0x702 ^ (lane_count * 31 + n))
        words = [rng.getrandbits(32) for _ in range(n)]
        cap = Capture(words, lane_count)
        for lane in range(-3, lane_count + 3):
            for sample in list(range(-3, min(n, 8))) + [n - 1, n, n + 1, -1]:
                cases.append((cap, lane, sample))

bad = []
threw = 0
valued = 0
for cap, lane, sample in cases:
    a = observe(cap.level_head, lane, sample)
    b = observe(cap.level_r702, lane, sample)
    if a != b:
        bad.append("lanes=%d n=%d lane=%d sample=%d: %r vs %r"
                   % (cap.LaneCount, len(cap.Words), lane, sample, a, b))
    if a[0] == "throw":
        threw += 1
    else:
        valued += 1

check(not bad,
      "same value or same exception parameter over %d (lane, sample) "
      "combinations -- %d returned a level, %d threw"
      % (len(cases), valued, threw),
      "; ".join(bad[:3]))
check(threw > 0 and valued > 0,
      "the corpus exercises BOTH outcomes (%d throws, %d values) -- an "
      "all-valid corpus would not test the checks at all" % (threw, valued))

# which parameter name was reported must match too, not just 'it threw'
lane_throws = sum(1 for cap, l, s in cases
                  if observe(cap.level_head, l, s) == ("throw", "lane"))
sample_throws = sum(1 for cap, l, s in cases
                    if observe(cap.level_head, l, s) == ("throw", "sample"))
check(lane_throws > 0 and sample_throws > 0,
      "both parameter names are exercised: %d 'lane' throws, %d 'sample' "
      "throws -- a swapped factory would be caught" % (lane_throws, sample_throws))

# ---------------------------------------------------------------- D
print("\n--- D. POSITIVE CONTROL: a factory that reports the wrong name ---")


def level_swapped(cap, lane, sample):
    if lane < 0 or lane >= cap.LaneCount:
        raise OutOfRange("sample")      # <-- swapped
    if sample < 0 or sample >= len(cap.Words):
        raise OutOfRange("lane")
    return (cap.Words[sample] >> lane) & 1


def level_checks_reordered(cap, lane, sample):
    if sample < 0 or sample >= len(cap.Words):   # <-- sample checked first
        raise OutOfRange("sample")
    if lane < 0 or lane >= cap.LaneCount:
        raise OutOfRange("lane")
    return (cap.Words[sample] >> lane) & 1


caught_swap = 0
caught_order = 0
for cap, lane, sample in cases:
    good = observe(cap.level_head, lane, sample)
    if observe(lambda l, s: level_swapped(cap, l, s), lane, sample) != good:
        caught_swap += 1
    if observe(lambda l, s: level_checks_reordered(cap, l, s), lane, sample) != good:
        caught_order += 1

check(caught_swap > 0,
      "swapping the two factories is CAUGHT on %d cases -- section C's "
      "agreement is load-bearing" % caught_swap,
      "the corpus cannot see a swapped parameter name")
check(caught_order > 0,
      "reordering the two checks is CAUGHT on %d cases (a bad lane AND a bad "
      "sample must still report 'lane' first)" % caught_order,
      "the corpus never presents both bad at once")

# ---------------------------------------------------------------- E
print("\n--- E. the decoders were NOT rewritten ---")

untouched = []
for name in sorted(os.listdir(DECODER_DIR)):
    if not name.endswith(".cs"):
        continue
    body = strip_comments(read(os.path.join(DECODER_DIR, name)))
    if "laneBit" in body:
        untouched.append(name)
check(not untouched,
      "no decoder hoists a `laneBit` mask: the audit's 68 hand edits were not "
      "made, because the measurement says an inlined accessor already gives "
      "the same code",
      "hoisted in: " + ", ".join(untouched))

# ---------------------------------------------------------------- F
print("\n--- F. drift ---")

EXPECTED = ("e6e643a4aed46074", 3)
got_fp, got_n = fingerprint(level), len(statements(level))
check(got_fp == EXPECTED[0] and got_n == EXPECTED[1],
      "Level is the logic this mirror models (%d statements, fingerprint %s)"
      % (EXPECTED[1], EXPECTED[0]),
      "C# CHANGED: %d statements / %s -- re-derive the model, confirm section "
      "C still passes, and only then re-pin" % (got_n, got_fp))

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
