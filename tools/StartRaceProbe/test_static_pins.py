#!/usr/bin/env python3
"""Negative controls for existing static checks after R433 transport changes.

The synthetic mutations affect only the text seen by each check, not product
files. The companion real C# and firmware fixtures remain the executable gates.
"""
import importlib.util
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('ocsfft_static_checks', ROOT / 'tools/static_checks.py')
CHECKS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(CHECKS)


class TransportStaticPins(unittest.TestCase):
    def mutated(self, fn, old, new):
        original = CHECKS.read_text
        matched = [0]
        def read(path):
            raw = original(path)
            if str(path).replace('\\', '/').endswith('/OcsFFT.Transport/EnfDevice.cs'):
                text = raw.decode('utf-8-sig')
                self.assertIn(old, text)
                text = text.replace(old, new, 1)
                matched[0] += 1
                return text.encode('utf-8')
            return raw
        try:
            CHECKS.read_text = read
            result = fn()
        finally:
            CHECKS.read_text = original
        self.assertGreater(matched[0], 0)
        return result

    def test_sum_current_sid_guard_is_required(self):
        failures = self.mutated(CHECKS.check_r282g_no_drop_law,
            'if (live && sessionPacket && TransferMode == EnfProtocol.TmSum)',
            'if (live && TransferMode == EnfProtocol.TmSum)')
        self.assertTrue(any('current-SID guard' in f or 'guarded lockstep' in f for f in failures), failures)

    def test_parser_acceptance_is_required(self):
        failures = self.mutated(CHECKS.check_gpt_f02_f03_transactional_parser,
            'bool accepted = _parser.Feed(dgram, length);',
            'bool accepted = true;')
        self.assertTrue(any('bool accepted = _parser.Feed' in f for f in failures), failures)

    def test_stop_timeout_must_leave_idle(self):
        failures = self.mutated(CHECKS.check_r31_honest_exit_round,
            'if (_state == DeviceState.Streaming || _state == DeviceState.Armed)\n                            _state = DeviceState.Idle;\n                    }\n                    throw;',
            'if (_state == DeviceState.Streaming || _state == DeviceState.Armed)\n                            _state = DeviceState.Armed;\n                    }\n                    throw;')
        self.assertTrue(any("Stop's catch must land Idle" in f for f in failures), failures)

    def test_start_cannot_clear_other_response(self):
        failures = self.mutated(CHECKS.check_r62_stragglers_round,
            'ReplayStartupDatagrams();',
            '_pending.Clear(); ReplayStartupDatagrams();')
        self.assertTrue(any('START must not clear a later in-flight' in f for f in failures), failures)


if __name__ == '__main__':
    unittest.main(verbosity=2)
