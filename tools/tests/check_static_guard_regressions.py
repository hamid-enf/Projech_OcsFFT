#!/usr/bin/env python3
"""Controls for the evaluator finite-law guard and checkout verifier."""
from pathlib import Path
import sys

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root))
import tools.static_checks as checks

original_read = checks.read_text

def finite_with(mutator):
    def read(path):
        data = original_read(path)
        if str(path).endswith('ExpressionEvaluator.cs'):
            text = data.decode('utf-8-sig')
            return mutator(text).encode('utf-8')
        return data
    checks.read_text = read
    try:
        return checks.check_r282at_b53_finite_law()
    finally:
        checks.read_text = original_read

assert not finite_with(lambda s: s)
for old, new in [
    ('v = lastGood;', 'v = 0;'),
    ('count, rejectNonFinite, 0, 0.0);', 'count, false, 0, 0.0);'),
    ('sampleRateHz, count, false);', 'sampleRateHz, count, true);'),
]:
    source = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ExpressionEvaluator.cs').read_text(encoding='utf-8-sig')
    assert old in source
    problems = finite_with(lambda s, old=old, new=new: s.replace(old, new, 1))
    assert any('evaluator must hold' in item for item in problems), (old, problems)
assert not checks.check_r168_checkout_verifier()

def rolling_with(mutator):
    def read(path):
        data = original_read(path)
        if str(path).endswith('OscilloscopeWindow.xaml.cs'):
            return mutator(data.decode('utf-8-sig')).encode('utf-8')
        return data
    checks.read_text = read
    try:
        return checks.check_r26_rolling_modes_round()
    finally:
        checks.read_text = original_read

assert not rolling_with(lambda s: s)
for old, new in [
    ('skipped = missing / rawPerOutput + (missing % rawPerOutput == 0 ? 0 : 1);',
     'skipped = (missing + rawPerOutput - 1) / rawPerOutput;'),
    ('return checked(outputEnd + skipped);', 'return outputEnd + skipped;'),
    ('long nextOutput = checked(wireStart + chunk.Length);', 'long nextOutput = wireStart + chunk.Length;'),
    ('wireStart = AdvanceRollingGap(_tapWireEnd[ch], missing, rawPerOutput, out gapOut);',
     'wireStart = _tapWireEnd[ch] + missing / rawPerOutput;'),
]:
    source = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    assert old in source
    assert rolling_with(lambda s, old=old, new=new: s.replace(old, new, 1)), old
print('PASS finite-law and rolling-gap guards catch mutations; checkout verifier checks current/stale controls')
