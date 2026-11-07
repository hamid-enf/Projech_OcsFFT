#!/usr/bin/env python3
# =====================================================================
# R633 - C02(b): a channel the formula never names may not hold the math
# trace back.
#
# HIS REPORT. «تایم دیویژن رو باز می‌کنم، می‌ره ته ... شاید یک ثانیه عقب
# بیافته» - open the time base and the math trace goes to the end, maybe
# a second behind. R272 closed one half of that (the render FIFO). This
# is the other half, and it is the one that never stops growing.
#
# WHAT THE BUG ROW EXPECTED. C02(b) said the math tail "structurally ends
# >= one operand slice behind the channels" and asked for a bench number:
# the gap width in ms vs timebase. One slice would be a BOUNDED gap, a
# fixed strip at the right edge, annoying and harmless.
#
# WHAT IS ACTUALLY THERE. EvaluateMathAligned aligns over EVERY channel
# that has samples queued and advances only by their COMMON overlap --
# and MathTickAdd queues every channel the pump touches, named by the
# formula or not. So the math trace advances at the rate of the SLOWEST
# PULLED CHANNEL, even when the formula never mentions it. The deficit
# is never repaid: it is a rate difference, not an offset, so the gap
# grows linearly for as long as the run lasts, and the named channel's
# pending queue grows with it.
#
# THE ASYMMETRY IS NOT HYPOTHETICAL. The project's own per-channel
# census prints pull=480/470/0 and the field that holds it says "a
# starved channel names itself". Ten samples a second of starvation is
# 100 ms of lag every 4.8 s -- his «یک ثانیه عقب» after 48 seconds.
#
# THE FIX IS NOT A BIGGER BUFFER. It is that an unnamed channel never
# enters the pairing at all: MathEngine.ReferencesName decides, the mask
# re-derives itself from the live formula so no assignment site can
# leave it stale, and a formula that names no channel keeps the old
# behaviour because it has nothing to be held back by.
# =====================================================================
import io
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))

ENGINE = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                              "Signals", "MathEngine.cs"),
                 encoding="utf-8-sig").read()
SCOPE = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                             "Views", "OscilloscopeWindow.xaml.cs"),
                encoding="utf-8-sig").read()

FAILURES = []
PASSES = []
FS = 10000.0


def check(claim, ok, evidence=""):
    if ok:
        PASSES.append(claim)
        print("   [ok]   %s" % claim)
    else:
        FAILURES.append(claim)
        print("   [FAIL] %s" % claim)
    if evidence:
        print("          %s" % evidence)


# ---------------------------------------------------------------------
# the queues, ported from MathTickAdd + EvaluateMathAligned
# ---------------------------------------------------------------------
class Pairing(object):
    """A port of the shipped rolling-math pairing. `law` switches R633
    on: a channel the formula does not name is never queued."""

    def __init__(self, n_ch, named, law):
        self.n = n_ch
        self.named = named
        self.law = law
        self.pend = [[] for _ in range(n_ch)]
        self.start = [0] * n_ch
        self.wire = [0] * n_ch
        self.math_end = 0
        self.peak_queue = 0

    def add(self, ch, count):
        if count <= 0:
            return
        if self.law and ch not in self.named:
            self.wire[ch] += count
            self.pend[ch] = []
            return
        if len(self.pend[ch]) == 0:
            self.start[ch] = self.wire[ch]
        self.pend[ch].extend(range(self.wire[ch], self.wire[ch] + count))
        self.wire[ch] += count

    def evaluate(self):
        start = None
        for ch in range(self.n):
            if self.pend[ch] and (start is None or self.start[ch] > start):
                start = self.start[ch]
        if start is None:
            return
        common = None
        for ch in range(self.n):
            if not self.pend[ch]:
                continue
            skip = start - self.start[ch]
            if skip >= len(self.pend[ch]):
                continue
            avail = len(self.pend[ch]) - skip
            if common is None or avail < common:
                common = avail
        if not common or common <= 0:
            for ch in range(self.n):
                if self.pend[ch] \
                        and start - self.start[ch] >= len(self.pend[ch]):
                    self.pend[ch] = []
            return
        for ch in range(self.n):
            if not self.pend[ch]:
                continue
            skip = start - self.start[ch]
            eat = min(skip, len(self.pend[ch])) + common
            if eat >= len(self.pend[ch]):
                self.pend[ch] = []
            else:
                self.pend[ch] = self.pend[ch][eat:]
                self.start[ch] = start + common
        self.math_end = start + common
        for ch in range(self.n):
            self.peak_queue = max(self.peak_queue, len(self.pend[ch]))


def gap_after(ticks, feed, n_ch, named, law):
    p = Pairing(n_ch, named, law)
    for t in range(ticks):
        for ch in range(n_ch):
            p.add(ch, feed(t, ch))
        p.evaluate()
    edge = max(p.wire[c] for c in named)
    return edge - p.math_end, p.peak_queue


print("=" * 70)
print("R633 - the math pairing gap: measured, then closed")
print("=" * 70)

# ---------------------------------------------------------------------
# 1. the bug row asked for a bench number. Here it is, and it is a RATE.
# ---------------------------------------------------------------------
print("\n-- 1. the gap the bug row asked to be measured --")
# the census's own shape: one channel pulled 10 samples/second slower
STARVED = (lambda t, ch: 480 if ch == 0 else 470)
rows = []
for ticks in (100, 200, 400, 800, 1600, 3200):
    gap, peak = gap_after(ticks, STARVED, 2, {0}, law=False)
    rows.append((ticks, gap, peak))
    print("     after %5.1f s of run: gap %7.1f ms, pending queue %6d samples"
          % (ticks * 480 / FS, gap * 1000.0 / FS, peak))

linear = all(abs(rows[i + 1][1] - 2 * rows[i][1]) <= 1
             for i in range(len(rows) - 1))
check("L1 the gap is NOT a fixed strip of one operand slice: it doubles "
      "when the run doubles, so it is a RATE and it never stops growing",
      linear and rows[-1][1] > 30000,
      "%.1f ms after %.0f s, and still climbing"
      % (rows[-1][1] * 1000.0 / FS, 3200 * 480 / FS))

one_second = next(t for t in range(1, 20000)
                  if gap_after(t, STARVED, 2, {0}, law=False)[0] >= FS)
check("L2 ... and it reaches his «یک ثانیه عقب» in well under a minute "
      "of running, from ten samples a second of starvation",
      30 < one_second * 480 / FS < 70,
      "one full second of lag after %.1f s of run"
      % (one_second * 480 / FS))

check("L3 the named channel's pending queue grows in lockstep, so the "
      "lag is a leak as well as a lie",
      rows[-1][2] >= 30000,
      "%d samples still queued and never evaluated" % rows[-1][2])

print("\n     what that gap covers on screen:")
for ms_div in (1.0, 20.0, 100.0, 1000.0):
    g = rows[2][1] * 1000.0 / FS          # the 19.2 s figure
    print("       %7.1f ms/div (window %8.0f ms): the %.0f ms gap is "
          "%6.1f%% of the screen" % (ms_div, ms_div * 10, g,
                                     g / (ms_div * 10) * 100.0))

# ---------------------------------------------------------------------
# 2. the law closes it, and the culprit is not even in the formula
# ---------------------------------------------------------------------
print("\n-- 2. the channel doing this is one the formula never names --")
gap_off, _ = gap_after(3200, STARVED, 2, {0}, law=False)
gap_on, peak_on = gap_after(3200, STARVED, 2, {0}, law=True)
check("L4 with the law, a formula naming only CH1 is not held back by "
      "CH2 at all",
      gap_on == 0,
      "gap %.1f ms without the law, %.1f ms with it"
      % (gap_off * 1000.0 / FS, gap_on * 1000.0 / FS))
check("L5 ... and the queue stops growing with it",
      peak_on <= 480,
      "peak pending %d samples, one slice" % peak_on)

# ---------------------------------------------------------------------
# 3. and it changes nothing it should not
# ---------------------------------------------------------------------
print("\n-- 3. every case that was already right stays right --")
cases = [
    ("CH1+CH2, both named, equal feed", 2, {0, 1},
     lambda t, ch: 480),
    ("CH1+CH2, both named, CH2 idle every 3rd tick", 2, {0, 1},
     lambda t, ch: 0 if (ch == 1 and t % 3 == 0) else 480),
    ("CH1 alone, nothing else pumping", 1, {0},
     lambda t, ch: 480),
    ("CH1 named, CH2 pumped at the same rate", 2, {0},
     lambda t, ch: 480),
    ("CH1 named, CH2 bursty but equal on average", 2, {0},
     lambda t, ch: 480 if ch == 0 else (1920 if t % 4 == 0 else 0)),
    ("CH1 named, CH2 pumped then stops dead", 2, {0},
     lambda t, ch: 0 if (ch == 1 and t > 100) else 480),
]
for label, n_ch, named, feed in cases:
    off, _ = gap_after(600, feed, n_ch, named, law=False)
    on, _ = gap_after(600, feed, n_ch, named, law=True)
    check("L6 %-46s unchanged" % label,
          on == off,
          "gap %.1f ms before, %.1f ms after"
          % (off * 1000.0 / FS, on * 1000.0 / FS))

# a formula naming BOTH channels must still be held by the slower one --
# that is not a bug, it is the only honest answer: CH1+CH2 cannot be
# computed where CH2 does not exist yet.
both_off, _ = gap_after(3200, STARVED, 2, {0, 1}, law=False)
both_on, _ = gap_after(3200, STARVED, 2, {0, 1}, law=True)
check("L7 a formula that DOES name the slow channel is still held by it, "
      "because CH1+CH2 cannot be computed where CH2 has not arrived",
      both_on == both_off and both_on > 0,
      "gap %.1f ms either way -- the law narrows who may hold the trace "
      "back, it does not invent data" % (both_on * 1000.0 / FS))

# ---------------------------------------------------------------------
# 4. the name test must be a NAME test
# ---------------------------------------------------------------------
print("\n-- 4. 'CH1' is not hiding inside 'CH10' --")


def refs(expr, name):
    return re.search(r"(?<![A-Za-z0-9_])" + re.escape(name)
                     + r"(?![A-Za-z0-9_])", expr) is not None


for expr, name, want in [
        ("CH1 * 2", "CH1", True),
        ("CH10 * 2", "CH1", False),
        ("CH1 * 2", "CH10", False),
        ("movavg(CH1, 4) + CH2", "CH2", True),
        ("movavg(CH1, 4) + CH2", "CH3", False),
        ("CH11+CH12", "CH1", False),
        ("lp(CH2,10)-CH1", "CH1", True),
        ("MYCH1", "CH1", False)]:
    check("L8 %-24s names %-5s : %s" % ('"' + expr + '"', name, want),
          refs(expr, name) == want, "")

# Those eight rows test a PORT. A port proves the rule is right; it
# cannot prove the shipped method implements it -- a C# body mutated to
# "if (true) return true;" would leave every row above green. So the
# shipped body is read and its control flow constrained directly.
_rn_at = ENGINE.find("public static bool ReferencesName(")
_rn_end = ENGINE.find("\n        }", _rn_at)
_rn = ENGINE[_rn_at:_rn_end] if _rn_at >= 0 else ""
check("L9 the engine's own test uses the same identifier boundary the "
      "rest of the language uses",
      "char.IsLetterOrDigit(expression[before])" in _rn
      and "char.IsLetterOrDigit(expression[after])" in _rn,
      "")
check("L9b ... and the shipped body may not return a hit any other way: "
      "its ONLY 'return true' is the one both boundaries guard",
      _rn.count("return true;") == 1
      and "if (leftClear && rightClear) return true;" in _rn,
      "%d unguarded exits found in the shipped method"
      % max(0, _rn.count("return true;") - 1))
check("L9c ... and a match that fails the boundary test keeps searching "
      "rather than giving up, so CH1 is still found in 'CH10+CH1'",
      "at = expression.IndexOf(name, at + 1, StringComparison.Ordinal);"
      in _rn,
      "")

# ---------------------------------------------------------------------
# 5. the C# wiring
# ---------------------------------------------------------------------
print("\n-- 5. the wiring, where it has to be --")
check("L10 the gate is in MathTickAdd, so an unnamed channel is never "
      "copied into a queue in the first place",
      re.search(r"private void MathTickAdd\(.*?bool\[\] uses = MathUsesChannels\(\);"
                r".*?if \(ch < uses\.Length && !uses\[ch\]\)",
                SCOPE, re.S) is not None,
      "")
# The gate's OWN block, not "somewhere later in a 17000-line file": a
# wildcard that may cross the whole source would have been satisfied by
# any unrelated _mathPendLen write, and the control that deleted this
# line would have passed. (The mirror's first run did exactly that.)
_gate_at = SCOPE.find("if (ch < uses.Length && !uses[ch])")
_gate_block = SCOPE[_gate_at:_gate_at + 260] if _gate_at >= 0 else ""
check("L11 ... and it empties any queue that channel already had, so the "
      "law takes effect on the tick the formula changes",
      _gate_at >= 0 and "_mathPendLen[ch] = 0;" in _gate_block
      and _gate_block.index("_mathPendLen[ch] = 0;")
      < _gate_block.index("return;"),
      "checked inside the gate's own block, not across the file")
check("L12 the mask is keyed to the formula it was built from, so none "
      "of the formula's several assignment sites can leave it stale",
      "_mathUsesFormula" in SCOPE
      and "string.Equals(_mathUsesFormula, formula, StringComparison.Ordinal)"
      in SCOPE,
      "")
check("L13 a formula that names no channel at all keeps every channel, "
      "because a bare constant has nothing to be held back by",
      re.search(r"if \(!any\)\s*\{\s*for \(int ch = 0; ch < mask\.Length; ch\+\+\) "
                r"mask\[ch\] = true;", SCOPE) is not None,
      "")
check("L14 and the mask is rebuilt when the channel count changes, not "
      "just when the text does",
      "_mathUsesChannel.Length == _sources.Length" in SCOPE,
      "")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r633_math_pairing_gap: %d FAILED of %d"
          % (len(FAILURES), len(FAILURES) + len(PASSES)))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r633_math_pairing_gap: %d/%d laws hold"
      % (len(PASSES), len(PASSES)))
print("=" * 70)
