#!/usr/bin/env python3
"""Negative controls for the SUM/current-session structural mirror pin."""
import importlib.util
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('sum_mirror', ROOT / 'tools/mirrors/mirror_r282g.py')
MIRROR = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MIRROR)
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs'


class SumGuard(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.code = SOURCE.read_text(encoding='utf-8-sig')

    def test_current_guard(self):
        self.assertTrue(MIRROR.sum_branch_guarded(self.code))

    def test_rejects_wrong_sid_and_unaccepted_packets(self):
        for old, new in [('bool sessionPacket = accepted && _parser.LastAccepted != null\n                        && _parser.LastAccepted.Sid == _sid;',
                          'bool sessionPacket = accepted && _parser.LastAccepted != null\n                        && _parser.LastAccepted.Sid != _sid;'),
                         ('bool sessionPacket = accepted &&', 'bool sessionPacket = true &&')]:
            self.assertIn(old, self.code)
            self.assertFalse(MIRROR.sum_branch_guarded(self.code.replace(old, new, 1)))

    def test_rejects_session_guard_removed_from_either_branch(self):
        for old, new in [('if (live && sessionPacket && TransferMode == EnfProtocol.TmSum)',
                          'if (live && TransferMode == EnfProtocol.TmSum)'),
                         ('else if (live && sessionPacket)', 'else if (live)')]:
            self.assertIn(old, self.code)
            self.assertFalse(MIRROR.sum_branch_guarded(self.code.replace(old, new, 1)))


if __name__ == '__main__':
    unittest.main(verbosity=2)
