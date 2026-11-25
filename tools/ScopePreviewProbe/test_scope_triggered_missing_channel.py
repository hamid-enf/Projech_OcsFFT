"""Wiring guard: a missing channel in a new triggered capture owns no old view."""
import unittest
from pathlib import Path

SOURCE = (Path(__file__).resolve().parents[2] /
          'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


def section(start, end):
    return SOURCE.split(start, 1)[1].split(end, 1)[0]


class MissingTriggeredChannel(unittest.TestCase):
    def test_missing_capture_retires_view_record_and_record_meter(self):
        retire = section('private void RetireMissingTriggeredChannel(', 'private void DisplayTriggered(')
        for token in ('_deepWindow[ch] = null;', '_frozenRecord[ch] = null;',
                      '_frozenPre[ch] = 0;', '_frozenDrawnStart[ch] = 0;',
                      '_measurements[ch].Reset();'):
            self.assertIn(token, retire)
        capture = section('private void DisplayTriggered(', 'private void RedrawFrozenRecord(')
        missing = capture.split('if (window == null || window.Length == 0 || (requireRunning && _sources[ch] == null))', 1)[1].split('if (window.Length > maxWindowLength)', 1)[0]
        self.assertLess(missing.index('RetireMissingTriggeredChannel(ch);'), missing.index('ScopeChart.ClearLine(ch);'))
        self.assertIn('_deepWindowFullRate = false;', capture)
        self.assertLess(capture.index('_deepWindowFullRate = false;'), capture.index('_deepWindowFullRate = true;'))

    def test_consumers_cannot_report_or_mark_previous_capture(self):
        measure = section('private void OnDeepMeasure(', 'private void ShowDeepResult(')
        triggered = measure.split('else if (_triggerMode)', 1)[1].split('else if (_deepBuffer[ch].Count > 1)', 1)[0]
        self.assertIn('if (_deepWindow[ch] == null || _deepWindow[ch].Length == 0)', triggered)
        self.assertIn('return;', triggered)
        search = section('private void StartSearchScan(', 'private sealed class SearchScanResult')
        absent = search.split('if (view == null || view.Length < 2)', 1)[1].split('if (!_deepWindowFullRate)', 1)[0]
        self.assertIn('InvalidateSearchForNewWindow();', absent)
        self.assertIn('_liveSearchBusy = _liveSearchPending = false;', absent)
        redraw = section('private void RedrawTriggeredVertical()', 'private double[] Transform(')
        self.assertIn('if (window == null || window.Length < 2 || (_running && _sources[ch] == null))', redraw)
        self.assertIn('ScopeChart.ClearLine(ch);', redraw)
        refresh = section('private void RefreshOrInvalidateSearchForNewWindow(',
                          'private void InvalidateSearchForNewWindow()')
        self.assertLess(refresh.index('InvalidateSearchForNewWindow();'),
                        refresh.index('if (!immediate && (_liveSearchBusy'))
        self.assertIn('_liveSearchBusy = _liveSearchPending = false;', refresh)

    def test_auto_sweep_retires_missing_raw_and_reshaped_outputs(self):
        sweep = section('private void AutoSweep()', 'public bool StopIfRunningForFaultStorm()')
        self.assertIn('_lastAutoSweepChunk = null;', sweep)
        self.assertIn('_deepWindowFullRate = false;', sweep)
        self.assertEqual(sweep.count('RetireMissingTriggeredChannel(ch);'), 3)
        self.assertIn('else if (!_displayHold)', sweep)
        self.assertIn('RefreshOrInvalidateSearchForNewWindow(false);', sweep)


if __name__ == '__main__':
    unittest.main()
