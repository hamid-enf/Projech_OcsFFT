"""Source gate for one SCPI meter snapshot across Count/mean/range/frequency.

The method and Core probes exercise behavior; this checks adapter wiring.
"""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
METER = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/RunningMeasurements.cs').read_text(encoding='utf-8-sig')


class ScpiAtomicSnapshot(unittest.TestCase):
    def test_adapter_reads_one_snapshot_before_projection(self):
        body = APP.split('public ScpiMeasurement Measure(int channel)', 1)[1].split(
            '        }\n\n        // R70:', 1)[0]
        self.assertEqual(body.count('m.Snapshot(fs)'), 1)
        self.assertNotIn('m.Mean', body)
        self.assertNotIn('m.Min', body)
        self.assertNotIn('m.FrequencyHz(fs)', body)
        self.assertIn('Count = s.Count', body)
        self.assertIn('FrequencyHz = s.FrequencyHz', body)

    def test_core_holds_meter_gate_for_all_fields(self):
        body = METER.split('public RunningMeasurementSnapshot Snapshot(double sampleRateHz)', 1)[1].split(
            'public long Count', 1)[0]
        self.assertLess(body.index('lock (_gate)'), body.index('Count = Count,'))
        self.assertLess(body.index('lock (_gate)'), body.index('FrequencyHz = FrequencyHz(sampleRateHz)'))
        self.assertIn('NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz")', body)


if __name__ == '__main__':
    unittest.main()
