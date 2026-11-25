#!/usr/bin/env python3
"""Structural warning check; does not execute WPF or the parser."""
import pathlib
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[2]
SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def warning_problems(source):
    anchor = 'Log.Warn("wire gap burst — "'
    pos = source.find(anchor)
    if pos < 0:
        return ['missing warning']
    end = source.find(');', pos)
    if end < 0:
        return ['unterminated warning']
    text = source[pos:end + 2]
    required = ('wireGaps - _censusWireGapBase',
                'dseq position(s) skipped at accepted forward jumps',
                'during the census interval',
                'cause and physical sample loss unknown',
                'late or rejected datagrams may contribute')
    bad = [token for token in required if token not in text]
    if 'this second' in text or 'host receive path under a stall, or the link' in text:
        bad.append('unjustified timing or cause')
    return bad


class WarningTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = SCOPE.read_text(encoding='utf-8-sig')

    def test_current_warning(self):
        self.assertEqual([], warning_problems(self.source))

    def test_bad_labels_are_detected(self):
        mutations = [
            ('dseq position(s) skipped at accepted forward jumps', 'independent loss events'),
            ('during the census interval', 'this second'),
            ('cause and physical sample loss unknown', 'host receive path under a stall, or the link'),
            ('late or rejected datagrams may contribute', 'all missing from the wire'),
            ('wireGaps - _censusWireGapBase', 'wireGaps'),
        ]
        for old, new in mutations:
            with self.subTest(old=old):
                self.assertIn(old, self.source)
                self.assertTrue(warning_problems(self.source.replace(old, new, 1)))


if __name__ == '__main__':
    unittest.main(verbosity=2)
