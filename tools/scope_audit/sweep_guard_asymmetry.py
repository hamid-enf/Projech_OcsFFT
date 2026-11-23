#!/usr/bin/env python3
"""Arrays that can hold a null element, and whether their uses test it.

The D-06 finding was an intra-method asymmetry: curFs tested
`_sources[i] != null` and a sibling read twenty lines below did not.
That shape is always either a bug or an undocumented reachability
argument, and both deserve a sentence in the source.

CALIBRATION, AND WHY THE FIRST VERSION WAS USELESS

  The first cut reported 135 candidates, nearly all of them arrays built
  in the constructor that can never hold null (_vdiv, _position,
  _chanCfg, the readouts). 135 items of noise is worse than no report:
  nobody reads the second half.

  The narrow question is WHICH ARRAYS CAN HOLD A NULL ELEMENT. The file
  answers it itself: only those it assigns null into. Four qualify
  (_deepWindow, _frozenRecord, _mathWarmBuf, _sources). Every other array
  is a construction constant and is skipped.

WHAT THE NARROWED REPORT FOUND

  _sources      tested, 14 dereferences   -- the file knows it can be absent
  _deepWindow   tested, 18 dereferences   -- same
  _frozenRecord never DIRECTLY dereferenced; every use goes through a
                local that IS tested (RecordAcquired... style)
  _mathWarmBuf  one `_mathWarmBuf[ch]` passed straight to Array.Copy with
                no test, fifteen lines above a use of the SAME field that
                DOES test it -- fixed in R743q.

  So the tool's honest value: it finds the field, not the line. Read the
  uses after it names one.
"""
import re, sys, os

TARGET = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    path = os.path.join(os.path.abspath(os.path.join(here, '..', '..')), TARGET)
    lines = open(path, encoding='utf-8-sig').read().split('\n')

    # 1) which fields can hold a null ELEMENT
    nullable = set()
    for l in lines:
        m = re.search(r'(_\w+)\s*\[[^\]]*\]\s*=\s*null\s*;', l)
        if m:
            nullable.add(m.group(1))

    if not nullable:
        print("no array field can hold a null element")
        return 0

    print("ARRAY FIELDS THAT CAN HOLD A NULL ELEMENT\n")
    any_gap = False
    for f in sorted(nullable):
        pat_test = re.compile(re.escape(f) + r'\s*\[[^\]]*\]\s*(!=|==)\s*null')
        tested_lines = [i + 1 for i, l in enumerate(lines) if pat_test.search(l)]

        # a use is:  _f[...] followed by '.'  OR  passed as an argument
        uses = []
        for i, l in enumerate(lines):
            code = l.split('//')[0]
            for m in re.finditer(re.escape(f) + r'\s*\[[^\]]*\]', code):
                after = code[m.end():].lstrip()
                if after.startswith('.') or after.startswith(',') or after.startswith(')'):
                    uses.append(i + 1)

        gap = len(tested_lines) == 0 and len(uses) > 0
        marks = "NO null test" if gap else ("tested" if tested_lines else "no direct use")
        print(f"  {f:<16} uses={len(uses):<3} tests={len(tested_lines):<3} {marks}")
        if gap:
            any_gap = True
            for ln in uses[:6]:
                print(f"        L{ln}: {lines[ln - 1].strip()[:70]}")

    print()
    print("  A field with uses and no test is EITHER a defect or an")
    print("  untested invariant. Read its uses; do not trust the count.")
    return 0


if __name__ == '__main__':
    sys.exit(main())
