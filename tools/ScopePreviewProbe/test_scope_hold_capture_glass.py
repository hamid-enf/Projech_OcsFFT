"""Source-level regression for HOLD's capture/visible-glass boundary.

Not a WPF render, Dispatcher scheduling, board or Stop-during-HOLD test.
"""
import unittest
from pathlib import Path

SOURCE = (Path(__file__).resolve().parents[2] /
          'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


def section(start, end):
    return SOURCE.split(start, 1)[1].split(end, 1)[0]


class HoldCaptureGlass(unittest.TestCase):
    def test_triggered_capture_keeps_acquiring_but_not_redrawing_glass(self):
        body = section('private void DisplayTriggered(', 'private void RedrawFrozenRecord(')
        self.assertLess(body.index('_deepWindow[ch] = window;'), body.index('bool showCh ='))
        self.assertIn('_measurements[ch].AddWindow(window,', body)
        self.assertIn('if (!_displayHold) ApplyGraticule();', body)
        self.assertIn('if (display == 1 && !_displayHold) ScopeChart.SetAxisAutoRange', body)
        self.assertIn('if (display == 0 && !IsChartRenderMuted && !_displayHold) ScopeChart.ClearLine(ch)', body)
        self.assertIn('bool showCh = !IsChartRenderMuted && (_chanVisible == null || _chanVisible[ch]) && !_displayHold;', body)
        self.assertIn('if (!IsChartRenderMuted && !_viewLocked && !_displayHold)', body)
        render = body.split('if (!_displayHold)\n            {\n                UpdateCursorReadout();', 1)[1].split('if (display == 0) DrawMask();', 1)[0]
        self.assertIn('DrawReference();', render)
        self.assertIn('DrawMath();', render)
        trailing = body.split('if (display == 0) DrawMask();', 1)[1]
        self.assertIn('if (!holdThisCapture && !_displayHold)\n            {\n                UpdateAnalysisOverlays();', trailing)
        self.assertLess(body.index('bool holdThisCapture = _displayHold;'), body.index('DrawMask();'))
        self.assertIn('RefreshOrInvalidateSearchForNewWindow(false);', trailing)

    def test_mask_actions_remain_live_while_markers_are_held(self):
        body = section('private void DrawMask(bool forceMarkers = false)',
                       'private MaskActionSettings CurrentMaskActionSettings()')
        self.assertIn('if (!IsChartRenderMuted && !_displayHold) DrawMaskOverlay();', body)
        self.assertIn('if (!IsChartRenderMuted && !_displayHold\n                    && (forceMarkers ||', body)
        self.assertIn('LIVE behind HOLD', body)
        self.assertIn('FeedMaskVerdict(ch, verdict);', body)

    def test_auto_fallback_does_not_clear_lines_or_slide_axis(self):
        body = section('private void AutoSweep()', 'public bool StopIfRunningForFaultStorm()')
        # Missing source, missing raw chunk and empty reshaped output each
        # retire a line only when the glass is not held.
        self.assertEqual(body.count('if (display == 0 && !IsChartRenderMuted && !_displayHold) ScopeChart.ClearLine(ch);'), 3)
        self.assertIn('else if (!IsChartRenderMuted && !_displayHold)', body)
        self.assertIn('!_viewLocked && !_displayHold && _lastWindowSpanSeconds > 0', body)
        self.assertIn('if (!_displayHold) RefreshOrInvalidateSearchForNewWindow(false);', body)
        self.assertIn('if (!_displayHold) UpdateTriggerLevelMarker();', body)
        self.assertIn('_deepWindow[ch] = published;', body)

    def test_release_rejoins_latest_triggered_yt_without_waiting_for_capture(self):
        body = section('private void OnDisplayHold(', 'private long VisibleSampleSpan(')
        self.assertIn('_searchGeneration++;', body)
        self.assertIn('_liveSearchBusy = false;', body)
        self.assertIn('if (_running && _triggerMode && DisplayMode == 0 && !IsChartRenderMuted)', body)
        self.assertIn('RedrawTriggeredVertical();', body)
        self.assertIn('RefreshOrInvalidateSearchForNewWindow(true);', body)
        self.assertIn('DrawMask(true);', body)

    def test_inflight_or_manual_search_cannot_mark_behind_hold(self):
        scan = section('private void StartSearchScan(', 'private sealed class SearchScanResult')
        self.assertIn('if (_running && _displayHold)', scan)
        self.assertLess(scan.index('if (_running && _displayHold)'), scan.index('double[] view ='))
        callback = scan.split('Dispatcher.BeginInvoke(new Action(() =>', 1)[1]
        self.assertLess(callback.index('if (generation != _searchGeneration) return;'),
                        callback.index('_liveSearchBusy = false;'))
        refresh = section('private void RefreshOrInvalidateSearchForNewWindow(',
                          'private void InvalidateSearchForNewWindow()')
        self.assertIn('if (_running && _displayHold) return;', refresh)
        guide = section('private void UpdateTriggerLevelMarker()', 'private void ',)
        self.assertIn('if (_running && _displayHold) return;', guide)


if __name__ == '__main__':
    unittest.main()
