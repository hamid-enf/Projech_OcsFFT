#!/usr/bin/env python3
"""Static companion to the executable SignalTableProbe, not a WPF test."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
VIEWS = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'


def gaps(cs, xaml):
    required = [
        (cs, 'ParseTable(SweepListBox.Text, ref error, "sweep list")'),
        (cs, 'ParseTable(ArbTableBox.Text, ref error, "arbitrary table")'),
        (cs, 'ParseTable(FskTonesBox.Text, ref error, "FSK tones")'),
        (cs, 'SignalTableParser.TryParse'),
        (cs, 'ArbCountText.Text = "Invalid table'),
        (xaml, 'Use a decimal point; commas separate values'),
    ]
    return [token for text, token in required if token not in text]


class TableContract(unittest.TestCase):
    def test_product_wiring(self):
        cs = (VIEWS / 'SignalLabWindow.xaml.cs').read_text(encoding='utf-8-sig')
        xaml = (VIEWS / 'SignalLabWindow.xaml').read_text(encoding='utf-8-sig')
        self.assertEqual([], gaps(cs, xaml))

    def test_silent_filter_mutation_is_rejected(self):
        cs = (VIEWS / 'SignalLabWindow.xaml.cs').read_text(encoding='utf-8-sig')
        xaml = (VIEWS / 'SignalLabWindow.xaml').read_text(encoding='utf-8-sig')
        old = 'ParseTable(ArbTableBox.Text, ref error, "arbitrary table")'
        self.assertIn(old, cs)
        mutant = cs.replace(old, 'ParseTable(ArbTableBox.Text)', 1)
        self.assertEqual([old], gaps(mutant, xaml))


if __name__ == '__main__':
    unittest.main(verbosity=2)
