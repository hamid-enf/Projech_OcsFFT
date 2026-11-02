#!/usr/bin/env python3
"""Static source checks for the ADC8-aggregate user warning (not WPF)."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SCOPE = ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
XAML = ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml'

def problems(cs, xaml):
    start = cs.find('private string TransferHint()')
    end = cs.find('if (_decimFactor > 1)', start)
    if start < 0 or end < start: return ['transfer hint absent']
    block = cs[start:end]
    required = ('enf.TransferMode != Enf.OcsFFT.Transport.EnfProtocol.TmRaw',
                'enf.Aggregate8ScalingUnverified',
                'WARNING: legacy 8-bit aggregate voltage scaling is unverified',
                'Sigma= is the signed i32 code sum, not energy')
    result = [token for token in required if token not in block]
    for token in ('Legacy 8-bit aggregate scaling is not yet verified.',
                  'not necessarily physical voltage RMS', 'SUM sends a signed i32 code sum, not energy'):
        if token not in xaml: result.append(token)
    if ('MINMAX keeps every peak' in xaml or 'raw i32 energy' in xaml
            or 'keeps every peak at a quarter of the wire' in cs):
        result.append('old unsupported lossless/energy/bandwidth claim')
    if 'MINMAX \\u00f74 sends a minimum and maximum per window' not in cs:
        result.append('scope rate-limit hint does not explain MINMAX reduction')
    return result

class ScopeWarning(unittest.TestCase):
    def setUp(self):
        self.cs = SCOPE.read_text(encoding='utf-8-sig')
        self.xaml = XAML.read_text(encoding='utf-8-sig')
    def test_warning_and_mode_semantics(self):
        self.assertEqual([], problems(self.cs, self.xaml))
    def test_missing_conditional_warning_is_caught(self):
        self.assertTrue(problems(self.cs.replace('enf.Aggregate8ScalingUnverified', 'false', 1), self.xaml))
    def test_false_lossless_or_energy_claim_is_caught(self):
        self.assertTrue(problems(self.cs, self.xaml.replace('MINMAX sends its minimum and maximum',
                                                           'MINMAX keeps every peak', 1)))
        self.assertTrue(problems(self.cs, self.xaml.replace('SUM sends a signed i32 code sum, not energy',
                                                           'SUM sends raw i32 energy', 1)))
        self.assertTrue(problems(self.cs.replace('sends a minimum and maximum per window',
                                                 'keeps every peak at a quarter of the wire', 1), self.xaml))

if __name__ == '__main__': unittest.main(verbosity=2)
