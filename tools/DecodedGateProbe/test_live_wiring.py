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
        self.assertEqual(2, app.count('DecodedGateRetention.ScanGuardSamples(_gateRate)'))
        self.assertNotIn('Math.Min(262144, Math.Max(1024, _gateRate / 20))', app)
        self.assertIn('Math.Min(4194304, Math.Max(1024, sampleRateHz / 10))', core)
        self.assertIn('oldest > _gateNext', app)  # never skip unscanned input
        self.assertIn('RecordLost(', app)        # Record still refuses truncation
        self.assertIn('next to scan=', app)      # actionable evidence on failure


if __name__ == '__main__':
    unittest.main(verbosity=2)
