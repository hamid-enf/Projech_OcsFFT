"""Scope SCPI adapter refuses to label an absent channel as measured zero.

The executable probe runs the actual adapter with Core's meter/formatter.
"""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
CORE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Automation/ScpiEngine.cs').read_text(encoding='utf-8-sig')


class ScpiEmptyMeasure(unittest.TestCase):
    def test_empty_channel_gate_precedes_meter_reads(self):
        adapter = APP.split('private sealed class ScopeScpiInstrument', 1)[1].split(
            'private static readonly double[] RateLadderValues', 1)[0]
        body = adapter.split('public ScpiMeasurement Measure(int channel)', 1)[1]
        self.assertIn('RunningMeasurementSnapshot s = m.Snapshot(fs);', body)
        self.assertLess(body.index('RunningMeasurementSnapshot s = m.Snapshot(fs);'),
                        body.index('if (s.Count == 0)'))
        for field in ('Mean', 'Min', 'Max', 'Vpp', 'Rms', 'FrequencyHz'):
            self.assertIn(field + ' = double.NaN', body)
        fmt = CORE.split('public static string FormatNumber(double value)', 1)[1].split(
            '// The error queue', 1)[0]
        self.assertIn('double.IsNaN(value) || double.IsInfinity(value)', fmt)
        self.assertIn('return NotMeasurable;', fmt)


if __name__ == '__main__':
    unittest.main()
