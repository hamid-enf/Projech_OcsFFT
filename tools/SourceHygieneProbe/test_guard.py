#!/usr/bin/env python3
"""Negative controls for the source-hygiene preflight (scratch tree only).

Proves the runner accepts a BOM-correct source and rejects each known family:
a missing BOM, a double BOM, and the BOM characters pasted as text (CS1056).
The checkout is never touched; the scratch tree is deleted afterwards.
"""
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
RUNNER = HERE / 'run.py'
BOM = b'\xef\xbb\xbf'
GOOD = BOM + b'namespace X { class Y { } }\n'


def run(root):
    result = subprocess.run([sys.executable, str(RUNNER), '--root', str(root)],
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=60)
    return result.returncode, result.stdout


def case(name, payload, expect_ok):
    with tempfile.TemporaryDirectory() as tmp:
        tree = Path(tmp)
        source = tree / 'OcsFFT_Solution' / 'src' / 'X' / 'Y.cs'
        source.parent.mkdir(parents=True)
        source.write_bytes(payload)
        code, output = run(tree)
    ok = (code == 0) if expect_ok else (code == 1)
    print(('PASS ' if ok else 'FAIL ') + name + ': exit %d' % code)
    if not ok:
        print(output)
    return ok


def main():
    results = [
        case('clean source accepted', GOOD, True),
        case('missing BOM rejected', GOOD.lstrip(BOM), False),
        case('double BOM rejected', BOM + GOOD, False),
        case('pasted BOM text rejected', BOM + BOM.decode('utf-8').encode('utf-8') + b'namespace X { }', False),
    ]
    print('SOURCE HYGIENE CONTROLS: %d/%d' % (sum(results), len(results)))
    return 0 if all(results) else 1


if __name__ == '__main__':
    raise SystemExit(main())
