#!/usr/bin/env python3
"""Verify the corrected decimal format is wired at the three UI readouts."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
VIEW = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'


def missing(ms, la):
    required = [
        (ms, 'rep.DigitalDutyPercent.ToString("0.0", CultureInfo.InvariantCulture)'),
        (la, 'elapsed.ToString("0.0", CultureInfo.InvariantCulture)'),
        (la, '_boardCaptureExpectedSec.ToString("0.0", CultureInfo.InvariantCulture)'),
    ]
    return [token for text, token in required if token not in text]


class FormatContract(unittest.TestCase):
    def test_actual_wiring(self):
        ms = (VIEW / 'MixedSignalWindow.xaml.cs').read_text(encoding='utf-8-sig')
        la = (VIEW / 'LogicAnalyzerWindow.xaml.cs').read_text(encoding='utf-8-sig')
        self.assertEqual([], missing(ms, la))

    def test_old_literal_is_rejected(self):
        ms = 'rep.DigitalDutyPercent.ToString("0.1", CultureInfo.InvariantCulture)'
        la = 'elapsed.ToString("0.1", CultureInfo.InvariantCulture) _boardCaptureExpectedSec.ToString("0.1", CultureInfo.InvariantCulture)'
        self.assertEqual(3, len(missing(ms, la)))


if __name__ == '__main__':
    unittest.main(verbosity=2)
