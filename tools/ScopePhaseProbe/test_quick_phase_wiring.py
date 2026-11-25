"""Static integration guards for the WPF quick phase badge; not a WPF runtime test."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
VIEWS = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopePhaseDifference.cs'


class QuickPhaseWiring(unittest.TestCase):
    def test_ui_is_optional_and_follows_enabled_channels(self):
        root = ET.parse(VIEWS / 'OscilloscopeWindow.xaml').getroot()
        ns = '{http://schemas.microsoft.com/winfx/2006/xaml}'
        named = {e.get(ns + 'Name'): e for e in root.iter() if e.get(ns + 'Name')}
        self.assertEqual(named['QuickPhaseCheck'].get('IsChecked'), 'True')
        self.assertEqual(named['QuickPhaseOrder'].get('SelectedIndex'), '0')
        self.assertEqual(len(named['QuickPhaseOrder']), 2)
        self.assertEqual(named['QuickPhaseChip'].get('Visibility'), 'Collapsed')
        ui = (VIEWS / 'OscilloscopeWindow.QuickPhase.cs').read_text()
        self.assertIn('QuickPhaseCheck.IsChecked != true || Ch1Enable.IsChecked != true', ui)
        self.assertIn('ScopeChart.TrySnapshotXyPair(0, 1, QuickPhaseMaxSamples,', ui)
        self.assertIn('Task.Run(() =>', ui)
        self.assertIn('ScopePhaseDifference.EstimateAuto(ch1, ch2, fs, f1, f2)', ui)
        self.assertIn('if (result.IsDynamic)', ui)
        self.assertIn('"Δφ " + pair + " @ window mid  "', ui)
        self.assertIn('Δf " + df.ToString', ui)
        self.assertIn('" (steady in window)  "', ui)
        self.assertIn('_quickPhaseHasValue = false;\n                        _quickPhaseWasDynamic = true;', ui)
        self.assertNotIn('channel frequencies disagree', ui)
        self.assertNotIn('Math.Abs(f1 - f2) >', ui)
        self.assertIn('epoch != _quickPhaseEpoch', ui)
        self.assertIn('Math.Atan2(_quickPhaseY, _quickPhaseX)', ui)
        self.assertNotIn('IeeePulseMetrics.AnalyzeDualChannel', ui)

    def test_disabled_mode_never_reads_pair_and_seams_refused(self):
        ui = (VIEWS / 'OscilloscopeWindow.QuickPhase.cs').read_text()
        self.assertLess(ui.index('QuickPhaseCheck.IsChecked != true ||'),
                        ui.index('ScopeChart.TrySnapshotXyPair(0, 1,'))
        self.assertIn('QuickPhaseMaxSamples = 65536', ui)
        core = CORE.read_text()
        self.assertIn('while (start > 0 && Finite(first[start - 1])', core)
        self.assertIn('best.Quality1 < 0.75 || best.Quality2 < 0.75', core)
        self.assertIn('Math.Abs(drift) > 20.0 * Math.PI / 180.0', core)
        self.assertIn('Result a = haveFirst ? EstimateNear(', core)
        self.assertIn('Result b = haveSecond ? EstimateNear(', core)
        self.assertIn('FftEngine.RealForward(block, re, im)', core)
        self.assertIn('double atCenter = (n - 1) * 0.5 / fs;', core)
        self.assertIn('if (cycleDrift < 0.08)', core)
        main = (VIEWS / 'OscilloscopeWindow.xaml.cs').read_text()
        self.assertIn('TickQuickPhase(); // independent of the optional footer/status formatter', main)
        self.assertIn('_quickPhaseEpoch++; // no previous run', main)


if __name__ == '__main__':
    unittest.main()
