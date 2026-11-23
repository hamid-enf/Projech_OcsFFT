#!/usr/bin/env python3
"""Find 'busy'/'in-flight' flags set before a call that may throw.

The AUTO-handoff defect (R743b) was: a guard flag set to true, a long
operation, and the flag cleared only at the end. Any throw strands it and
the guarded feature goes permanently silent.

A flag is suspect when it is
  * named like a guard (contains InFlight, Busy, Pending, Armed, Locked),
  * assigned true somewhere,
  * assigned false ONLY at points later in the same method than the last
    risky statement, with no try/finally visible in that method.

This is a heuristic and it knows it: it reports candidates for a human to
read, not verdicts. Three of this directory's four sweeps have already
been wrong at least once.
"""
import re, sys, os, collections

TARGET = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"
INPUTS = ('xaml.cs',)

GUARD = re.compile(r'(InFlight|Busy|Pending|Armed|Locked|Stopping|Deferred)$')


def methods(lines):
    """Yield (name, start, end) by brace matching on declaration lines."""
    decl = re.compile(r'^\s*(?:private|internal|protected|public)\s+'
                      r'(?:static\s+)?(?:async\s+)?(?:volatile\s+)?'
                      r'[\w<>\[\],\.\? ]+?\s+(\w+)\s*\([^;]*$')
    i = 0
    n = len(lines)
    while i < n:
        m = decl.match(lines[i])
        if m and '{' in ''.join(lines[i:i + 3]):
            depth = 0
            started = False
            j = i
            while j < n:
                for ch in lines[j]:
                    if ch == '{':
                        depth += 1; started = True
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

    # guard flags in the whole file
    flags = set()
    for l in lines:
        for m in re.finditer(r'\b(_\w*(?:InFlight|Busy|Pending|Armed|Locked|Stopping|Deferred))\b', l):
            flags.add(m.group(1))

    suspects = []
    for name, a, b in methods(lines):
        body = lines[a - 1:b]
        text = '\n'.join(body)
        has_try = re.search(r'\btry\b', text) is not None
        has_finally = re.search(r'\bfinally\b', text) is not None
        for f in flags:
            p = re.compile(r'\b' + re.escape(f) + r'\s*=\s*true')
            q = re.compile(r'\b' + re.escape(f) + r'\s*=\s*false')
            sets_true = [i for i, l in enumerate(body) if p.search(l)]
            sets_false = [i for i, l in enumerate(body) if q.search(l)]
            if sets_true and sets_false:
                # both in one method: is the LAST false after the LAST true,
                # and is there any try/finally covering it?
                if max(sets_false) > max(sets_true) and not (has_try and has_finally):
                    suspects.append((name, a + max(sets_true), f,
                                     a + max(sets_false), has_try))
            elif sets_true and not sets_false:
                suspects.append((name, a + max(sets_true), f, None, has_try))

    print(f"guard-named flags in file: {len(flags)}")
    print(f"\nCANDIDATES (set true here, cleared late or elsewhere, no try/finally): {len(suspects)}")
    seen = set()
    for meth, tl, f, fl, ht in suspects:
        k = (meth, f)
        if k in seen:
            continue
        seen.add(k)
        where = f"cleared L{fl}" if fl else "never cleared in this method"
        print(f"  {meth:<38} {f:<28} set L{tl:<6} {where}")
    return 0


if __name__ == '__main__':
    sys.exit(main())
