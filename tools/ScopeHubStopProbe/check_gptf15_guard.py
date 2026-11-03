#!/usr/bin/env python3
"""Exercise the changed indentation-tolerant static log anchor itself."""
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools'))
import static_checks as checks
HUB = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs'


def test(text):
    original = checks.read_text
    def substitute(path):
        if Path(path).resolve() == HUB.resolve(): return text.encode('utf-8')
        return original(path)
    checks.read_text = substitute
    try: return checks.check_gpt_f15_lock_instrument()
    finally: checks.read_text = original


def main():
    text = HUB.read_text(encoding='utf-8-sig')
    line = '                                Enf.OcsFFT.Core.Log.Info("Tap lock stats CH"'
    if text.count(line) != 1: raise RuntimeError('ambiguous actual log line')
    variants = [
        ('actual line', text, True),
        ('different indentation', text.replace(line, '\t Enf.OcsFFT.Core.Log.Info("Tap lock stats CH"', 1), True),
        ('commented-out log', text.replace(line, '                                // Enf.OcsFFT.Core.Log.Info("Tap lock stats CH"', 1), False),
        ('removed log', text.replace(line, '                                Ignored("Tap lock stats CH"', 1), False),
    ]
    for label, sample, valid in variants:
        problems = test(sample)
        if (not problems) != valid: raise RuntimeError(label + ': unexpected static result: ' + repr(problems))
        print('PASS ' + label)
    print('GPT-F15 STATIC LOG ANCHOR: 2 positive / 2 negative controls; lexical only')
    return 0


if __name__ == '__main__': raise SystemExit(main())
