#!/usr/bin/env python3
"""Sentinels that are also values: `x = 1`, `x = -1`, `x = 0` used as real data.

The D-08 finding was `int maxWindowLength = 1`. The 1 existed so that
several divisions could not be 0/0 -- a correct, deliberate choice. But
when no channel produced a window, the SAME variable was read as the
window's length, and a one-sample frame was drawn and exported as a
record.

The pattern: a local initialised to a neutral-looking constant, never
re-assigned on some path, and then CONSUMED where the constant means
something else. This sweep finds the initialisation sites; a human
decides whether a given one can escape un-reassigned.

WHAT IT LISTS
  Local declarations of the form  int x = <small constant>;  where, in the
  same member, x is later read on a line that does NOT test x first (no
  `if (x`, `x ==`, `x >`, `x <`, `Math.Max(x`, `x !=`...). Those are the
  reads that would receive the sentinel.

CALIBRATION -- AND ITS HONEST LIMIT, WHICH IS LARGE

  First run: 92 hits. Nearly all are plain accumulators -- `int count = 0`
  followed by count++, which this regex does not count as a reassignment.
  The list also flagged `long rawPerOutput = 1`, which is not a sentinel
  at all: 1 is the true conversion ratio for DecimFactor 1 in Sample mode.

  So the tool cannot, by itself, distinguish three things:
    * a sentinel that can escape   (D-08's maxWindowLength -- a real bug)
    * an accumulator              (count = 0, then count++)
    * a genuine value that looks like a sentinel  (rawPerOutput = 1)

  It is kept because of how it was USED rather than what it reports:
  D-08 was found by reading this list with the question "which of these
  is a length/span/count that a consumer trusts?". That question is the
  user's, not the script's.

  Treat the output as a question generator. If a future reader wants a
  smaller list, the narrowing that worked for sweep_guard_asymmetry --
  ask the FILE which variables reach a consumer -- is the pattern.
"""
import re, sys, os

TARGET = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"
INIT = re.compile(r'^\s*(?:int|long|short|byte)\s+([A-Za-z_]\w*)\s*=\s*(-?\d+)\s*;')


def test_pattern(var):
    """Built per variable -- an f-string cannot hold the braces a regex needs."""
    v = re.escape(var)
    return re.compile(
        r'(if\s*\([^)]*\b' + v + r'\b'
        r'|\b' + v + r'\s*(==|!=|<=|>=|<|>)'
        r'|(==|!=|<=|>=|<|>)\s*\b' + v + r'\b'
        r'|Math\.(Max|Min)\s*\([^)]*\b' + v + r'\b'
        r'|\b' + v + r'\b[^;]*\?)')


def members(lines):
    decl = re.compile(r'^\s*(?:private|public|internal|protected)\s+'
                      r'(?:static\s+)?(?:virtual\s+)?(?:override\s+)?'
                      r'[\w<>\[\],\.\? ]+?\s+(\w+)\s*\([^;]*$')
    i, n = 0, len(lines)
    while i < n:
        m = decl.match(lines[i])
        if m and '{' in ''.join(lines[i:i + 4]):
            depth, started = 0, False
            j = i
            while j < n:
                for ch in lines[j]:
                    if ch == '{':
                        depth += 1
                        started = True
                    elif ch == '}':
                        depth -= 1
                if started and depth == 0:
                    yield (m.group(1), i + 1, j + 1)
                    break
                j += 1
            i = j + 1
        else:
            i += 1


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    path = os.path.join(os.path.abspath(os.path.join(here, '..', '..')), TARGET)
    lines = open(path, encoding='utf-8-sig').read().split('\n')

    hits = []
    for name, a, b in members(lines):
        body = lines[a - 1:b]
        for i, l in enumerate(body):
            m = INIT.match(l.split('//')[0])
            if not m:
                continue
            var, const = m.group(1), m.group(2)
            if const not in ('0', '1', '-1'):
                continue
            assigns = 0
            unguarded = []
            pat_test = test_pattern(var)
            for j in range(i + 1, len(body)):
                code = body[j].split('//')[0]
                if re.search(r'\b' + re.escape(var) + r'\s*=[^=]', code):
                    assigns += 1
                if re.search(r'\b' + re.escape(var) + r'\b', code) and not pat_test.search(code):
                    unguarded.append(a + j)
            if unguarded:
                hits.append((name, a + i, var, const, assigns, unguarded[:3]))

    hits.sort(key=lambda h: h[4])
    print(f"sentinel-shaped locals read without a test: {len(hits)}\n")
    print("  member                             line   var          init  reassigns  first unguarded read")
    for name, ln, var, const, assigns, reads in hits[:30]:
        print(f"  {name:<34} L{ln:<6} {var:<12} {const:<5} {assigns:<10} L{reads[0]}")
    print()
    print("  Read the FEWEST-reassignment rows first: those are the ones")
    print("  where the sentinel is most likely to survive to a consumer.")
    return 0


if __name__ == '__main__':
    sys.exit(main())
