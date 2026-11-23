#!/usr/bin/env python3
"""Check that every markdown table in a set of docs is rectangular.

The audit's own documents carry several tables with DIFFERENT shapes
(verdict rows are 6 cells, a "the seven fixed ones" summary is 3).  A
checker that pools all rows beginning with "| E-" across the file and
compares widths will report the 3-cell summary as a defect in the
6-cell verdict table -- a false alarm that costs a round every time.

So this groups rows by the table they actually live in, and holds each
table to its own shape.  It also verifies that a table's header agrees
with its rows, which the pooled version cannot see at all.

Exit code 0 when every table is rectangular, 1 otherwise -- so a caller
can gate a commit on it.

Usage:
    python3 tools/scope_audit/check_tables.py docs/scope_audit/units/*.md
    python3 tools/scope_audit/check_tables.py --quiet docs/scope_audit/*.md
"""
import glob
import re
import sys


def split_row(line):
    """Split one markdown table line into trimmed cells."""
    s = line.strip()
    cells = re.split(r'(?<!\\)\|', s)
    if cells and cells[0] == '':
        cells = cells[1:]
    if cells and cells[-1] == '':
        cells = cells[:-1]
    return [c.strip() for c in cells]


def tables(text):
    """Yield (header_cells, [(line_number, row_cells), ...]) per table."""
    current = None
    for number, line in enumerate(text.splitlines(), 1):
        if not line.strip().startswith('|'):
            if current:
                yield current
                current = None
            continue
        cells = split_row(line)
        # the |---|---| separator is not a row
        if all(re.fullmatch(r':?-{2,}:?', c) for c in cells if c):
            continue
        if current is None:
            current = (cells, number, [])
        else:
            current[2].append((number, cells))
    if current:
        yield current


def main(argv):
    quiet = '--quiet' in argv
    paths = []
    for arg in argv:
        if arg.startswith('--'):
            continue
        expanded = glob.glob(arg)
        paths.extend(expanded if expanded else [arg])

    if not paths:
        print('usage: check_tables.py [--quiet] FILE...', file=sys.stderr)
        return 2

    bad = 0
    checked = 0
    for path in sorted(set(paths)):
        with open(path, encoding='utf-8-sig') as handle:
            text = handle.read()
        for header, header_line, rows in tables(text):
            checked += 1
            widths = sorted({len(r) for _, r in rows})
            label = '%s:%d' % (path, header_line)
            if not rows:
                continue
            if len(widths) > 1:
                bad += 1
                print('RAGGED %s -- one table holds %d different row widths %s'
                      % (label, len(widths), widths))
                for number, cells in rows:
                    if len(cells) != len(header):
                        print('      %s:%d has %d cells, header has %d'
                              % (path, number, len(cells), len(header)))
            elif widths[0] != len(header):
                bad += 1
                print('HEADER %s -- header has %d cells, every row has %d'
                      % (label, len(header), widths[0]))

    if not quiet:
        print('\n%d table(s) checked, %d problem(s)' % (checked, bad))
    return 1 if bad else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
