"""Static owner/boundary checks for Stop while HOLD; not WPF timing."""
import unittest
from pathlib import Path

SOURCE = (Path(__file__).resolve().parents[2] /
          'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


def section(start, end):
    return SOURCE.split(start, 1)[1].split(end, 1)[0]


class StopHoldOwner(unittest.TestCase):
    def test_stop_only_queues_when_new_data_arrived_behind_hold(self):
        stop = section('private void Stop(string reason)', 'private void ApplyRecordWindow(')
        self.assertIn('bool heldWithNewData = (_displayHold', stop)
        self.assertIn('|| _stopHoldRefreshPending;', stop)
        self.assertIn('_stopHoldRefreshPending = false;', stop)
        self.assertIn('_stopHoldRefreshPending = true;', stop)
        self.assertIn('LifetimeSamples() > _holdSamplesAtStart', stop)
        self.assertIn('_captureCount != _holdCapturesAtStart', stop)
        self.assertLess(stop.index('Interlocked.Increment(ref _drainGeneration)'),
                        stop.index('Dispatcher.BeginInvoke(DispatcherPriority.Background,'))
        self.assertLess(stop.index('ScopeChart.EndStream();'),
                        stop.index('Dispatcher.BeginInvoke(DispatcherPriority.Background,'))
        self.assertIn('new Action(() => RefreshStoppedHoldView(stoppedGeneration, stoppedTriggerMode))', stop)

    def test_owner_guard_and_stopped_record_are_one_delivery(self):
        delivery = section('private void RefreshStoppedHoldView(', 'private void Stop(string reason)')
        for token in ('stopGeneration != _triggerGeneration', '_running', '_displayHold',
                      '_triggerMode != stoppedTriggerMode', '_loadedCapture != null',
                      '_viewLocked'):
            self.assertIn(token, delivery)
        self.assertLess(delivery.index('string currentHint = ConfigHint.Text;'), delivery.index('RedrawFrozenRecord();'))
        self.assertLess(delivery.index('if (stopGeneration != _triggerGeneration) return;'),
                        delivery.index('_stopHoldRefreshPending = false;'))
        self.assertIn('ConfigHint.Text = currentHint;', delivery)
        self.assertIn('ScopeChart.ClearPointMarkers("scope.mask-fail");', delivery)
        self.assertNotIn('DrawMask(', delivery)  # a redraw cannot re-feed stop/save/log
        redraw = section('private void RedrawFrozenRecord()', 'private void ',)
        self.assertIn('if (record == null || record.Length < 2)', redraw)
        self.assertIn('ScopeChart.ClearLine(ch);', redraw)
        self.assertIn('_deepWindow[ch] = null;', redraw)
        self.assertIn('if (retainedCount < 2)', redraw)
        no_data = redraw.split('if (retainedCount < 2)', 1)[1].split('long fullRecordCap', 1)[0]
        self.assertIn('_deepWindow[ch] = null;', no_data)
        self.assertIn('ScopeChart.ClearLine(ch);', no_data)
        self.assertIn('InvalidateSearchForNewWindow();', no_data)
        self.assertIn('_deepBuffer[ch].Count > retainedCount', redraw)
        self.assertNotIn('int ch0 = FirstEnabledChannel();', redraw)

    def test_consumers_wait_until_deferred_stop_view_is_owned(self):
        measure = section('private void OnDeepMeasure(', 'private void ShowDeepResult(')
        self.assertLess(measure.index('if (!_running && _stopHoldRefreshPending)'),
                        measure.index('double[] data;'))
        search = section('private void StartSearchScan(', 'private sealed class SearchScanResult')
        self.assertLess(search.index('if (!_running && _stopHoldRefreshPending)'),
                        search.index('double[] view ='))
        export = section('private double[][] CollectExportChannels(', 'private void OnExportData(')
        self.assertLess(export.index('if (!_running && _stopHoldRefreshPending)'),
                        export.index('if (!_running && _loadedCapture != null'))
        self.assertIn('export after the redraw', export)
        jobs = section('private void RetireFileViewJobs()', 'private void RetireLazyScan()')
        self.assertIn('_stopHoldRefreshPending = false;', jobs)

    def test_mask_markers_are_retired_when_latest_channel_is_absent(self):
        mask = section('private void DrawMask(bool forceMarkers = false)',
                       'private MaskActionSettings CurrentMaskActionSettings()')
        absent = mask.split('if (window == null || window.Length == 0)', 1)[1].split('WaveformMaskResult verdict', 1)[0]
        self.assertIn('if (!_displayHold)', absent)
        self.assertIn('ScopeChart.ClearPointMarkers("scope.mask-fail");', absent)


if __name__ == '__main__':
    unittest.main()
