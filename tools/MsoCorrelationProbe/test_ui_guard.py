#!/usr/bin/env python3
"""Check the actual MSO UI gates correlation before analyzing burst seams."""
from pathlib import Path
import unittest

PATH = Path(__file__).resolve().parents[2] / 'OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs'


def violations(text):
    start = text.find('private void UpdateCorrelationBar()')
    end = text.find('private void ', start + 12)
    if start < 0 or end < 0:
        return ['correlation method not found']
    body = text[start:end]
    parts = ['if (_captureSegmentLen > 0)', 'Correlation unavailable for multi-burst data:',
             'return;', 'MixedCorrelationMath.Analyze(_capture, aCh, dLane, rising)',
             'n/a (non-finite or excessive analog samples)',
             'if (rep.MatchedDelayCount > 0 && rep.DelayIsMeasured', 'rep.DelayFloorSeconds',
             'Cross-domain delay unavailable:', 'rep.CaptureAlignment.Describe()']
    result = [part for part in parts if part not in body]
    if not result:
        gate = body.index(parts[0]); warning = body.index(parts[1]);
        ret = body.index(parts[2], warning); analyze = body.index(parts[3])
        if not gate < warning < ret < analyze:
            result.append('burst refusal must precede analysis')
        if body.index('rep.DelayIsMeasured') < analyze:
            result.append('alignment verdict must be read after analysis')
    return result


class MsoCorrelationUi(unittest.TestCase):
    def test_real_ui(self):
        self.assertEqual([], violations(PATH.read_text(encoding='utf-8-sig')))

    def test_guard_mutations(self):
        text = PATH.read_text(encoding='utf-8-sig')
        for a, b in [('if (_captureSegmentLen > 0)', 'if (false)'),
                     ('Correlation unavailable for multi-burst data:', 'Correlation ok:'),
                     ('n/a (non-finite or excessive analog samples)', '0 V'),
                     ('if (rep.MatchedDelayCount > 0 && rep.DelayIsMeasured', 'if (rep.MatchedDelayCount > 0 && true'),
                     ('rep.CaptureAlignment.Describe()', '"always aligned"')]:
            self.assertIn(a, text)
            self.assertTrue(violations(text.replace(a, b, 1)))


if __name__ == '__main__':
    unittest.main(verbosity=2)
