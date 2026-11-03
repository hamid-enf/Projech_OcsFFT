#!/usr/bin/env python3
"""Negative controls for timestamp and index static anchors; not a WPF/board test."""
from pathlib import Path
import sys
import unittest
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
from tools import static_checks as checks

class TimestampStaticGuard(unittest.TestCase):
    def test_current_and_removed_anchors(self):
        original = checks.read_text
        path = ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs'
        text = original(str(path)).decode('utf-8-sig')
        tokens = (
            'Math.Floor((elapsedUs - 1m) * rate / 1000000m) + 1m',
            'Math.Ceiling((elapsedUs + 1m) * rate / 1000000m) - 1m',
            'uniquely constrained by the board\'s timestamp',
            'lower bound from timestamp resolution',
            'timestamp resolution allows multiple grid gaps;',
            'if (_sessionWireIndex < 0 || _sessionWireIndex > long.MaxValue - frameWidth)',
            'else if (pendingGapAxis > long.MaxValue - _sessionWireIndex - frameWidth)',
            'axis gap cannot be represented; samples retained',
            'public long UnpositionableAxisFrames',
            'public long UnpositionableAxisSamples',
            'if (indexFaultMessage != null) PublishError(indexFaultMessage, null);',
            'if (_wireGapSamples > long.MaxValue - pendingGapAxis)',
            'SumWindowsEmitted = 0;',
            'LastSumWindow = 0;',
        )
        self.assertEqual([], checks.check_gpt_f01_continuity_ledger())
        try:
            for token in tokens:
                self.assertEqual(text.count(token), 1)
                def swapped(name, token=token):
                    data = original(name)
                    if Path(name).resolve() == path:
                        return data.decode('utf-8-sig').replace(token, 'MUTATED', 1).encode('utf-8-sig')
                    return data
                checks.read_text = swapped
                self.assertTrue(checks.check_gpt_f01_continuity_ledger(), token)
            token = '_sessionEmitted = AddPackedSamples(_sessionEmitted, count);'
            self.assertEqual(text.count(token), 2)
            def swapped_one_site(name):
                data = original(name)
                if Path(name).resolve() == path:
                    return data.decode('utf-8-sig').replace(token, 'MUTATED', 1).encode('utf-8-sig')
                return data
            checks.read_text = swapped_one_site
            self.assertTrue(checks.check_gpt_f01_continuity_ledger(), 'both counter sites')
        finally:
            checks.read_text = original

if __name__ == '__main__':
    unittest.main(verbosity=2)
