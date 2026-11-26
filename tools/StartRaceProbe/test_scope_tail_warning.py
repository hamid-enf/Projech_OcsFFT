"""Static guard for Scope STOP/EOS barrier and recorder retirement order.

This checks source wiring only. The transport handshake probe uses a synthetic
sender; neither test proves lossless UDP delivery or a physical-board tail.
"""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def problems(text):
    start = text.find('private void TeardownDevice(')
    end = text.find('_teardownChain = chain;', start)
    if start < 0 or end < 0:
        return ['Scope teardown missing']
    block = text[start:end]
    names = ('drain', 'trigger', 'pump', 'previous', 'device', 'resources')
    positions = [block.find('TeardownChain.Stage("' + name + '"') for name in names]
    if any(pos < 0 for pos in positions) or positions != sorted(positions):
        return ['teardown order must be drain -> trigger -> pump -> previous -> device -> resources']

    device = block[positions[4]:positions[5]]
    resources = block[positions[5]:]
    sink_detach = resources.find('tap.SetRecordSink(null)')
    close = resources.find('CloseRunRecorder(recorder,')
    dispose = resources.find('tap.Dispose();')
    required = (
        'StopAndObserveTail(1500, out deviceStopConfirmed)' in device,
        'tailMarkerRequired = device is Enf.OcsFFT.Transport.EnfDevice;' in block,
        'deviceStopConfirmed = true;' in device,
        'tailMarkerObserved = ((Enf.OcsFFT.Transport.EnfDevice)device)' in device,
        'bool scopeTailUnverified = taps.Length > 0\n                    && (!deviceStopConfirmed || (tailMarkerRequired && !tailMarkerObserved));' in block,
        'Scope acquisition tail unverified: taps remained subscribed through STOP, but STOP was unconfirmed or the required END_OF_SESSION marker was not observed.' in block,
        'STOP was acknowledged, but the Scope tail is unverified: the required END_OF_SESSION marker was not observed.' in block,
        'Device STOP was not acknowledged; the board may still be running.' in block,
        'if (scopeTailUnverified || enfWireGaps > 0' in block,
        'sample(s) unaccounted (wire estimate)' in block,
        'sample(s) emitted by transport (not proof of acquisition delivery)' in block,
        'if (enfAmbiguousSequence > 0 || enfAmbiguousSaturated || enfDseqSaturated || enfAxisEstimated)\n                    enfUnaccountedKnown = false;' in block,
        'Ambiguous dseq packet ordering was rejected.' in block,
        'if (!CanApplyTeardownHint(teardownGeneration)) return;\n                        ConfigHint.Text = "ENF wire (run just closed): "' in block,
        0 <= resources.find('SummarizeStreamAccounting(stages, taps)') < resources.find('DisposePumpBundle(pump, stages);'),
        0 <= sink_detach < close < dispose,
        'CloseRunRecorder(recorder, recordOfferedSamples, recordSinkFaults,' in resources,
        'deviceStopConfirmed, tailMarkerRequired, tailMarkerObserved, recordStartIncomplete);' in resources,
        'rawArchive.CloseAndReport(deviceStopConfirmed, tailMarkerObserved)' in block,
    )
    missing = ['missing STOP/EOS/accounting invariant'] if not all(required) else []
    if 'generation == Volatile.Read(ref _boardFaultGeneration) && !_running' not in text:
        missing.append('teardown hint lacks run generation or active-run guard')
    return missing


class ScopeTailWarning(unittest.TestCase):
    def test_stop_eos_barrier_precedes_resource_retirement(self):
        self.assertEqual([], problems(SCOPE.read_text(encoding='utf-8-sig')))

    def test_missing_end_marker_cannot_be_called_a_complete_tail(self):
        text = SCOPE.read_text(encoding='utf-8-sig')
        old = '&& (!deviceStopConfirmed || (tailMarkerRequired && !tailMarkerObserved));'
        self.assertIn(old, text)
        self.assertTrue(problems(text.replace(old, '&& (!deviceStopConfirmed || !tailMarkerObserved);', 1)))

    def test_tap_must_remain_attached_until_end_marker_wait(self):
        text = SCOPE.read_text(encoding='utf-8-sig')
        old = 'StopAndObserveTail(1500, out deviceStopConfirmed)'
        self.assertIn(old, text)
        self.assertTrue(problems(text.replace(old, 'Stop()', 1)))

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
        self.assertTrue(problems(text.replace(guard, 'ConfigHint.Text = "ENF wire (run just closed): "', 1)))
        self.assertTrue(problems(text.replace('generation == Volatile.Read(ref _boardFaultGeneration) && !_running',
            'generation == Volatile.Read(ref _boardFaultGeneration)', 1)))
        self.assertTrue(problems(text.replace('generation == Volatile.Read(ref _boardFaultGeneration) && !_running',
            '!_running', 1)))


if __name__ == '__main__':
    unittest.main(verbosity=2)
