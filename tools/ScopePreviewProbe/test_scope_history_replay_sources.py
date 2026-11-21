"""History entry channels are independent of the most recent live sources.

The companion CoreCLR probe executes the real source predicate/visibility
helper; these checks cover the integration points, not WPF rendering.
"""
import unittest
from pathlib import Path

SOURCE = (Path(__file__).resolve().parents[2] /
          'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


def section(start, end):
    return SOURCE.split(start, 1)[1].split(end, 1)[0]


class HistoryReplaySources(unittest.TestCase):
    def test_history_carries_its_own_window_and_releases_file_jobs(self):
        load = section('private void LoadHistoryEntry(HistoryEntry entry)',
                       'private void OnHistorySelectionChanged(')
        self.assertLess(load.index('BeginLiveView();'), load.index('ShowHistoryChannels(windows);'))
        self.assertLess(load.index('ShowHistoryChannels(windows);'),
                        load.index('DisplayTriggered(result, false,'))
        self.assertIn('windows[ch] = entry.Channels[i]', load)
        display = section('private void DisplayTriggered(', 'private void RedrawFrozenRecord()')
        self.assertIn('(requireRunning && _sources[ch] == null)', display)
        self.assertIn('RetireMissingTriggeredChannel(ch);', display)
        redraw = section('private void RedrawTriggeredVertical()', 'private double[] Transform(')
        self.assertIn('(_running && _sources[ch] == null)', redraw)

    def test_saved_visibility_only_applies_to_replay_not_next_live_run(self):
        show = section('private void ShowHistoryChannels(double[][] windows)',
                       'private void LoadHistoryEntry(HistoryEntry entry)')
        self.assertIn('_chanVisible[ch] = present;', show)
        self.assertIn('ScopeChart.SetLineVisible(ch, present);', show)
        self.assertNotIn('_enable[ch].IsChecked =', show)
        rolling = section('private void StartRolling()', 'private void StartTriggered(')
        triggered = section('private void StartTriggered(', 'private bool RunSegmentedCapture(')
        self.assertIn('SyncChannelVisibility();', rolling)
        self.assertIn('SyncChannelVisibility();', triggered)
        sync = section('private void SyncChannelVisibility()', 'private void MathTickEnsure(')
        self.assertIn('_chanVisible[ch] = _enable[ch].IsChecked == true;', sync)


if __name__ == '__main__':
    unittest.main()
