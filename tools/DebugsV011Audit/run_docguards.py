#!/usr/bin/env python3
"""Run existing static checks which inspect documentation (not the full suite).

Some selected checks run computational mirrors requiring NumPy/SciPy. Supply
those dependencies through PYTHONPATH as described in the v0.11 reference.
A pass here is not an execution of Windows/WPF, firmware or the whole suite.
"""
import inspect
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
from tools import static_checks as checks  # noqa: E402

TOKENS = ('MANUAL_TESTS', 'TEST_QUEUE', 'SESSION_LOG', 'ROADMAP.md',
          'NEXT_AGENT_HANDOFF', 'AGENT_BUILD_AND_TEST_PLAYBOOK',
          'REPORTS_REVIEW', 'docs/')


def main():
    selected = []
    for name, fn in checks.CHECKS:
        try:
            source = inspect.getsource(fn)
        except (OSError, TypeError):
            continue
        if any(token.lower() in source.lower() for token in TOKENS):
            selected.append((name, fn))
    if not selected:
        print('[FAIL] no documentation-related checks selected')
        return 1
    failed = 0
    for name, fn in selected:
        try:
            problems = fn()
        except Exception as exc:
            problems = ['check crashed: ' + repr(exc)]
        if problems:
            failed += 1
            print('[FAIL] {}: {}'.format(name, problems), flush=True)
        else:
            print('[PASS] ' + name[:100], flush=True)
    print('DOC-RELATED GUARDS: {}/{} passed'.format(len(selected) - failed, len(selected)))
    return int(failed != 0)


if __name__ == '__main__':
    sys.exit(main())
