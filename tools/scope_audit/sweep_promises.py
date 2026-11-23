#!/usr/bin/env python3
"""Find quantitative PROMISES in comments -- the places code can drift from.

The one real defect in unit C (8 MiB per tick) sat forty lines below a
comment promising "no per-pull array can ever reach the LOH". The promise
was specific, checkable, and wrong, and nothing checked it because a
convincing comment is not a tested one.

This sweep extracts the promise-shaped claims and lists them for a human
to test. It is a READING AID, not a checker: it cannot tell whether the
promise holds. What it does is refuse to let a promise pass unexamined.

The categories, from the comments actually in this file:
  * allocation   -- "never", "zero-alloc", "no GC", "LOH", "per-tick"
  * timing       -- "never blocks", "no wait", "< N ms", "instant"
  * safety       -- "cannot", "never", "impossible", "always"
  * arithmetic   -- "exactly", "bit-identical", "no rounding"
"""
import re, sys, os, glob

PANEL = "OcsFFT_Solution/src/OcsFFT.App/Views/"
FILES = sorted(glob.glob(os.path.join(PANEL, "OscilloscopeWindow*.cs")))

CATS = [
    ("alloc", re.compile(r'\b(never reach(es)? the LOH|zero-alloc|zero alloc|'
                         r'no GC|LOH|no per-|allocation-free|no allocations?)\b', re.I)),
    ("timing", re.compile(r'\b(never blocks?|no (manual )?wait|'
                          r'instant(ly)?|zero wait|non-blocking)\b', re.I)),
    ("safety", re.compile(r'\b(can ?not|cannot|impossible|'
                          r'never (happen|fails?|throws?|orphaned|leaks?)|'
                          r'always (runs?|fires?|lands?|holds?))\b', re.I)),
    ("exact", re.compile(r'\b(bit-identical|exactly|no rounding|'
                         r'arithmetic-exact|lossless)\b', re.I)),
]


def main():
    counts = {c: 0 for c, _ in CATS}
    per_file = {}
    for path in FILES:
        if not os.path.isfile(path):
            continue
        name = os.path.basename(path)
        for i, l in enumerate(open(path, encoding='utf-8-sig').read().split('\n'), 1):
            s = l.strip()
            if not (s.startswith('//') or s.startswith('///') or s.startswith('*')):
                continue
            for cat, rx in CATS:
                if rx.search(s):
                    counts[cat] += 1
                    per_file.setdefault((cat, name), []).append(i)
                    break

    total = sum(counts.values())
    print("QUANTITATIVE PROMISES IN PANEL COMMENTS")
    print(f"  total: {total}\n")
    for cat, n in counts.items():
        print(f"  {cat:<8} {n}")
    print()
    print("  By file:")
    for (cat, name), lines in sorted(per_file.items()):
        print(f"    {name:<40} {cat:<8} {len(lines):>4}   e.g. L{lines[0]}")
    print()
    print("  This is a READING LIST, not a defect count. Every one of these")
    print("  is a place where a comment asserts something a test could refute.")
    return 0


if __name__ == '__main__':
    sys.exit(main())
