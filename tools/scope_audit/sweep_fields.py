#!/usr/bin/env python3
"""Field liveness sweep for the scope panel.

Finds fields that are DECLARED but never used, and fields that are
WRITTEN but never READ. Precisely, because the first version of this
script reported `++x >= 240` as a write -- a pre/post increment both
reads and writes, and a counter compared against a threshold is very
much alive.

A "read" is any reference that is not the whole LHS of an assignment and
not the operand of a ++/--. A "write" additionally requires the target
to be the LHS.
"""
import re, sys, os

TARGET = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"
DECL = re.compile(
    r'\s*(?:private|internal|protected|public)\s+(?:static\s+)?(?:readonly\s+)?'
    r'(?:volatile\s+)?[\w<>\[\],\.\? ]+?\s+(_\w+)\s*(?:=|;)')


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    path = os.path.join(os.path.abspath(os.path.join(here, '..', '..')), TARGET)
    lines = open(path, encoding='utf-8-sig').read().split('\n')

    fields = {}
    for i, l in enumerate(lines, 1):
        m = DECL.match(l)
        if m:
            fields[m.group(1)] = i

    never_used, write_only = [], []
    for name, decl in fields.items():
        pat = re.compile(r'\b' + re.escape(name) + r'\b')
        reads = writes = 0
        for i, l in enumerate(lines, 1):
            if i == decl or not pat.search(l):
                continue
            for m in pat.finditer(l):
                after = l[m.end():m.end() + 3]
                before = l[max(0, m.start() - 3):m.start()]
                if re.match(r'\s*(?:\+\+|--)\s*(?:;|\)|,)', after) or re.match(r'\s*=', after):
                    # ++x / x++ / x-- / x = ...
                    if re.match(r'\s*=', after) and not re.match(r'\s*==', after):
                        writes += 1
                    else:
                        reads += 1; writes += 1     # increment: both
                elif re.search(r'(?:\+\+|--)\s*$', before):
                    reads += 1; writes += 1
                elif re.match(r'\s*(\+=|-=|\*=|/=|%=|\|=|&=|\^=)', after):
                    writes += 1
                else:
                    reads += 1
        if reads == 0 and writes == 0:
            never_used.append((decl, name))
        elif reads == 0:
            write_only.append((decl, name, writes))

    print(f"fields declared: {len(fields)}")
    print(f"\nNEVER USED (declared, zero references):  {len(never_used)}")
    for d, n in sorted(never_used):
        print(f"  L{d:<7} {n}")
    print(f"\nWRITE-ONLY (written, never read):        {len(write_only)}")
    for d, n, w in sorted(write_only):
        print(f"  L{d:<7} {n:<32} writes={w}")
    if never_used or write_only:
        sys.exit(1)


if __name__ == '__main__':
    main()
