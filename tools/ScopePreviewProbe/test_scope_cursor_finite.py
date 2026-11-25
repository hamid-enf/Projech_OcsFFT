"""Source wiring guard: the chart readout must not turn a gap into volts.

Core self-tests exercise the finite arithmetic. This is not a WPF chart test.
"""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CHART = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs').read_text(encoding='utf-8-sig')
SCOPE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


class ScopeCursorFiniteWiring(unittest.TestCase):
    def test_chart_refuses_invalid_sample_before_reporting_success(self):
        body = CHART.split('private bool TryGetDrawnValueAtLocked(', 1)[1].split('public int StreamEpochCount(', 1)[0]
        self.assertIn('if (double.IsNaN(t) || double.IsInfinity(t)) return false;', body)
        self.assertIn('|| double.IsNaN(y0) || double.IsInfinity(y0)) return false;', body)
        self.assertIn('|| double.IsNaN(y1) || double.IsInfinity(y1)) return false;', body)
        self.assertLess(body.index('double.IsNaN(y0)'), body.index('value = y0;'))
        self.assertIn('if (double.IsNaN(win[k]) || double.IsInfinity(win[k]))', body)
        self.assertIn('return !double.IsNaN(value) && !double.IsInfinity(value);', body)

    def test_ui_unavailable_not_nan_or_infinite_voltage(self):
        body = SCOPE.split('private static string FormatCursorVolts(', 1)[1].split('private static string FormatCursorSeconds(', 1)[0]
        self.assertIn('double.IsNaN(volts.Value) || double.IsInfinity(volts.Value)', body)
        self.assertIn('double.IsNaN(divisions) || double.IsInfinity(divisions)', body)
        self.assertIn('ScopeChart.TryGetDrawnValueAt(ch, _cursorTimeA, out atAValue)', SCOPE)


if __name__ == '__main__':
    unittest.main()
