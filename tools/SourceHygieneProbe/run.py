#!/usr/bin/env python3
"""Fast source-hygiene preflight: the UTF-8 BOM family only.

The comprehensive suite has run `check_bom` for years, but a battery run with
`--skip-static` never looked at it. R538 shipped
`OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalLevelBound.cs` without the BOM
and its own static result belonged to the older R535 snapshot, so the defect
survived a whole round. This script is the cheap fence: same checker, seconds
instead of minutes, registered as the first battery stage.

It is deliberately narrow. A green result here says nothing about compilation,
templates, product behaviour, Windows/WPF or the board; the comprehensive
static suite remains the owner of every other check.
"""
import argparse
import os
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
DEFAULT_ROOT = HERE.parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, default=DEFAULT_ROOT,
                        help='tree that contains OcsFFT_Solution (default: this checkout)')
    args = parser.parse_args()
    root = args.root.resolve()
    if not (root / 'OcsFFT_Solution').is_dir():
        return 2
    # The checker module always comes from this checkout; only the tree it
    # scans moves to --root (the negative controls use a scratch copy).
    sys.path.insert(0, str(DEFAULT_ROOT))
    from tools import static_checks as checks

    # check_bom resolves paths through the module globals; point them at the
    # requested tree instead of this checkout. Nothing else is executed.
    checks.ROOT = str(root)
    checks.SOLUTION = os.path.join(str(root), 'OcsFFT_Solution')
    problems = checks.check_bom()
    files = sum(1 for _ in checks.iter_files('OcsFFT_Solution', {'.cs', '.xaml'}))
    for problem in problems:
        print('[FAIL] ' + problem)
    if problems:
        print('SOURCE HYGIENE: %d BOM problems in %d sources' % (len(problems), files))
        return 1
    print('SOURCE HYGIENE: %d sources, 0 BOM problems' % files)
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
