#!/usr/bin/env python3
"""Static guard: today's unsafe Scope order must not be labelled complete.

The separate handshake test exercises the actual transport and tap using a
synthetic sender. This guard reads the WPF source; it does not execute WPF.
When a real bounded drain is implemented, replace this guard with an
end-to-end ownership/order proof rather than preserving the old limitation.
"""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def problems(text):
    start = text.find('private void TeardownDevice(')
    end = text.find('_teardownChain = chain;', start)
    if start < 0 or end < 0: return ['Scope teardown missing']
    block = text[start:end]
    detach = block.find('tap.Dispose();')
    stop = block.find('try { device.Stop(); }')
    if detach < 0 or stop < 0: return ['Scope tap/device boundary missing']
    if detach > stop:
        return ['order changed: replace this known-gap guard with an end-to-end drain proof']
    required = ('bool scopeTailUnverified = taps.Length > 0;',
                'if (scopeTailUnverified || enfWireGaps > 0 || enfAxisWithheldFrames > 0 || stopFailure != null || !enfUnaccountedKnown || enfUnaccounted > 0)',
                'Scope acquisition tail is unverified: taps detached before STOP.',
                'sample(s) unaccounted (wire estimate)',
                'sample(s) emitted by transport (not proof of acquisition delivery)',
                'Scope acquisition tail unverified: taps were detached before device STOP',
                'if (enfAmbiguousSequence > 0 || enfAmbiguousSaturated || enfDseqSaturated || enfAxisEstimated)\n                    enfUnaccountedKnown = false;',
                'Ambiguous dseq packet ordering was rejected.',
                'if (!CanApplyTeardownHint(teardownGeneration)) return;\n                        ConfigHint.Text = "ENF wire (run just closed): "')
    missing = ['missing tail warning: ' + item for item in required if item not in block]
    if 'generation == Volatile.Read(ref _boardFaultGeneration) && !_running' not in text:
        missing.append('teardown hint lacks run generation or active-run guard')
    return missing


class ScopeTailWarning(unittest.TestCase):
    def test_current_known_gap_is_labelled(self):
        self.assertEqual([], problems(SCOPE.read_text(encoding='utf-8-sig')))

    def test_warning_is_not_suppressed_on_zero_wire_estimate(self):
        text = SCOPE.read_text(encoding='utf-8-sig')
        old = 'if (scopeTailUnverified || enfWireGaps > 0 || enfAxisWithheldFrames > 0 || stopFailure != null || !enfUnaccountedKnown || enfUnaccounted > 0)'
        self.assertIn(old, text)
        self.assertTrue(problems(text.replace(old,
            'if (enfWireGaps > 0 || enfAxisWithheldFrames > 0 || stopFailure != null || !enfUnaccountedKnown || enfUnaccounted > 0)', 1)))

    def test_transport_counter_is_not_relabelled_acquisition(self):
        text = SCOPE.read_text(encoding='utf-8-sig')
        old = 'sample(s) emitted by transport (not proof of acquisition delivery)'
        self.assertIn(old, text)
        self.assertTrue(problems(text.replace(old, 'sample(s) acquired losslessly', 1)))

    def test_ambiguous_order_cannot_claim_a_known_wire_estimate(self):
        text = SCOPE.read_text(encoding='utf-8-sig')
        guard = 'if (enfAmbiguousSequence > 0 || enfAmbiguousSaturated || enfDseqSaturated || enfAxisEstimated)\n                    enfUnaccountedKnown = false;'
        self.assertIn(guard, text)
        for condition in ('enfAmbiguousSequence > 0 || ', 'enfAmbiguousSaturated || ',
                          'enfDseqSaturated || ', ' || enfAxisEstimated'):
            self.assertIn(condition, guard)
            self.assertTrue(problems(text.replace(guard, guard.replace(condition, '', 1), 1)))

    def test_old_verdict_cannot_replace_an_active_run_hint(self):
        text = SCOPE.read_text(encoding='utf-8-sig')
        guard = 'if (!CanApplyTeardownHint(teardownGeneration)) return;\n                        ConfigHint.Text = "ENF wire (run just closed): "'
        self.assertIn(guard, text)
        self.assertTrue(problems(text.replace(guard,
            'ConfigHint.Text = "ENF wire (run just closed): "', 1)))
        self.assertTrue(problems(text.replace('generation == Volatile.Read(ref _boardFaultGeneration) && !_running',
            'generation == Volatile.Read(ref _boardFaultGeneration)', 1)))
        self.assertTrue(problems(text.replace('generation == Volatile.Read(ref _boardFaultGeneration) && !_running',
            '!_running', 1)))


if __name__ == '__main__':
    unittest.main(verbosity=2)
