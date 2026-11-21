#!/usr/bin/env python3
"""Source-level UI wiring controls; Core pacing is exercised by its self-test.

This does not build WPF, emulate decoder throughput or measure a board.
"""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.DecodedGate.cs'
XAML = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml'
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Capture/DecodedGateRetention.cs'
UI = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs'
CHART = ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/NativeLogicAnalyzerChart.cs'
NAME = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'


class LiveGateWiring(unittest.TestCase):
    def test_record_is_optional_and_does_not_require_a_file_label(self):
        root = ET.parse(XAML).getroot()
        controls = {element.get(NAME): element for element in root.iter() if element.get(NAME)}
        self.assertEqual('Display only — no file needed', controls['GateFileText'].get('Text'))
        self.assertEqual('False', controls['GateChooseFileButton'].get('IsEnabled'))
        for event in ('Checked', 'Unchecked'):
            self.assertEqual('OnGateRecordChanged', controls['GateRecordCheck'].get(event))
        app = APP.read_text(encoding='utf-8-sig')
        ui = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs').read_text(encoding='utf-8-sig')
        self.assertIn('private void OnGateRecordChanged(object sender, RoutedEventArgs e)', ui)
        self.assertIn('RefreshGateRecordChoice();', ui)
        self.assertIn('GateChooseFileButton.IsEnabled = !_liveRunning && record;', app)
        self.assertIn('if (_liveRunning || GateRecordCheck.IsChecked != true) return;', app)
        self.assertIn('RefreshGateRecordChoice();', app)

    def test_live_and_stop_share_rate_scaled_bounded_scan(self):
        app = APP.read_text(encoding='utf-8-sig')
        core = CORE.read_text(encoding='utf-8-sig')
        self.assertEqual(2, app.count('int owned = DecodedGateRetention.ScanOwnedSamples(_gateRate);'))
        self.assertEqual(1, app.count('int guard = GateScanGuard(_gateRate,'))
        self.assertIn('guard = GateScanGuard(_gateRate > 0 ? _gateRate : _liveRate,', app)
        self.assertIn('DecodedGateRetention.ScanGuardSamples(rate)', app)
        self.assertNotIn('Math.Min(262144, Math.Max(1024, _gateRate / 20))', app)
        self.assertIn('Math.Min(4194304, Math.Max(1024, sampleRateHz / 10))', core)
        self.assertIn('oldest > _gateNext', app)  # never skip unscanned input
        self.assertIn('RecordLost(', app)        # Record still refuses truncation
        self.assertIn('next to scan=', app)      # actionable evidence on failure

    def test_100k_capture_routes_to_host_and_live_stop_is_explained(self):
        ui = UI.read_text(encoding='utf-8-sig')
        transport = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs').read_text()
        self.assertIn('bool deepStreamCapture = !useArmedTrigger && depth > effDepthHint;', ui)
        self.assertIn(': depth > LogicLaws.BoardDepthCeiling(groups, board.Capabilities)', ui)
        self.assertNotIn('StreamedCaptureFloorSamples', ui + transport)
        self.assertIn('depth < LogicLaws.MinDepth || depth > LogicLaws.HostFreezeMaximumSamples', transport)
        self.assertIn('No shorter Capture was substituted.', transport)
        self.assertIn('STOP-ON-LOSS is ON: the host ring holds ', ui)
        self.assertIn('state += " [STOP-ON-LOSS: host cap "', ui)
        self.assertIn('StopLive(true);\n                    if (_liveRunning) return; // joined later; not frozen yet\n                    string reason = "Live stopped: " + failure', ui)
        self.assertNotIn('StopLive(freezeAfterPushInterruption);', ui)
        self.assertIn('decoded rows remain hidden until the first match', APP.read_text())
        gate = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.DecodedGate.cs').read_text()
        self.assertIn('if (_liveRunning) StopLive(true);', gate)
        self.assertIn('"raw Live · decoded matcher failed; ungated decode"', gate)
        self.assertIn('_displayGateFromSeconds = _gateFailure == null', gate)

    def test_instance_latched_and_raw_chart_independent_of_interval_file(self):
        root = ET.parse(XAML).getroot()
        controls = {element.get(NAME): element for element in root.iter() if element.get(NAME)}
        self.assertIn('exact decoder instance', controls['GateInstanceCombo'].get('ToolTip'))
        app = APP.read_text(encoding='utf-8-sig')
        ui = UI.read_text(encoding='utf-8-sig')
        self.assertIn('SelectedGateJob(GateInstanceCombo.SelectedIndex,', ui)
        self.assertIn('GateInstanceCombo.SelectedIndex, _liveLaneExtent', app)
        self.assertIn('new List<GateDecoderJob> { _finiteGateJob }', app)
        self.assertIn('GateInstanceCombo.IsEnabled = false;', app)
        self.assertIn('PublishCapture(raw, raw.Length,', app)
        self.assertIn('PublishCapture(words, words.Length, "raw Live', app)
        self.assertIn('Array.Copy(raw, gate.StartSample, selected, 0, length);', app)
        self.assertIn('SliceAbsolute(_gate.StartSample, selectedAfter,', app)
        self.assertIn('SaveGateInterval(_gateFile, selected, selectedSeams,', app)
        self.assertIn('Words = words,', app)  # interval argument, not the full raw window
        self.assertIn('if (!publishedRaw) RestorePreviousFiniteGateDisplay();', app)
        self.assertNotIn('if (!publishedRaw) { _capture = null; LaneChart.ClearAll(); }', app)

    def test_ignore_masks_chart_before_interval_result_filter_and_hover(self):
        app = APP.read_text(encoding='utf-8-sig')
        ui = UI.read_text(encoding='utf-8-sig')
        chart = CHART.read_text(encoding='utf-8-sig')
        self.assertIn('long visibleCount = count;', ui)
        self.assertNotIn('if (beforeMatch > 0)', ui)
        self.assertNotIn('alignedMin = Math.Max(alignedMin, _gate.StartSample / rate)', ui)
        self.assertIn('_displayGateFromSeconds = double.PositiveInfinity;', app)
        self.assertIn('|| !_displayIgnore.IsEmpty', ui)
        self.assertLess(ui.index('foreach (DecoderRow row in result.Rows)',
                                 ui.index('private void ApplyDecodePass(')),
                        ui.index('RestrictDecodedResultToGate(result);'))
        # A skipped RX byte must not blank the neighbouring TX/clock/CS lane.
        self.assertIn('? 1u << row.Lane : 0u;', ui)
        self.assertNotIn('mask |= 1u << pin.Value;', ui)
        self.assertIn('LaneChart.SetIgnoredDecodedSpans(ignoredSpans);', ui)
        self.assertIn('SetDecodedGateOverlay(_displayGateFromSeconds, _displayGateToSeconds,', app)
        self.assertIn('if (IsIgnoredAt(lane, hoverTime))', chart)
        self.assertIn('if (IsIgnoredAt(_hoverLane, _t0 + sample / _rate)) return;', chart)
        self.assertIn('&& !IgnoredIntersects(_hoverLane, run.Start, run.End)', chart)
        self.assertIn('(_decodedGateEnd ?? double.PositiveInfinity)', chart)


if __name__ == '__main__':
    unittest.main(verbosity=2)
