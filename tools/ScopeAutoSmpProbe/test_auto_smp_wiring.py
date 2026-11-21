"""Source-wiring guards for the STM32-only advanced Auto SMP control.

The numeric policy and wire behavior are exercised by C# Core and transport
self-tests. These assertions do not replace a Windows WPF/board test.
"""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Devices/AdcSampleTimeTable.cs'
WIRE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs'
DEV = ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs'


class AutoSmpWiring(unittest.TestCase):
    def test_advanced_drawer_is_hidden_and_auto_by_default(self):
        root = ET.parse(APP / 'OscilloscopeWindow.xaml').getroot()
        ns = {'w': 'http://schemas.microsoft.com/winfx/2006/xaml/presentation',
              'x': 'http://schemas.microsoft.com/winfx/2006/xaml'}
        expander = next(node for node in root.iter()
                        if node.get('{%s}Name' % ns['x']) == 'ExpertSampleTimeExpander')
        self.assertEqual(expander.attrib['Visibility'], 'Collapsed')
        self.assertEqual(expander.attrib['IsExpanded'], 'False')
        auto = next(node for node in expander.iter()
                    if node.get('{%s}Name' % ns['x']) == 'AdcSampleAutoCheck')
        self.assertEqual(auto.attrib['IsChecked'], 'True')
        combo = next(node for node in expander.iter()
                     if node.get('{%s}Name' % ns['x']) == 'AdcSampleTimeCombo')
        self.assertEqual(combo.attrib['IsEnabled'], 'False')
        self.assertEqual(len(list(combo)), 8)
        xaml = (APP / 'OscilloscopeWindow.xaml').read_text(encoding='utf-8-sig')
        self.assertLess(xaml.index('ExpertSampleTimeExpander'), xaml.index('<!-- Row 3: Rate dial -->'))
        self.assertLess(xaml.index('AdcResolutionCombo'), xaml.index('ExpertSampleTimeExpander'))

    def test_owner_auto_and_manual_are_distinct(self):
        ui = (APP / 'OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
        core = CORE.read_text(encoding='utf-8-sig')
        self.assertIn('if (!HasKnownH743()) return 0;', ui)
        self.assertIn('AdcSampleTimeTable.AutoCyclesX10(', ui)
        self.assertIn('Math.Max(3700.0, SelectedSampleRate())', ui)
        self.assertIn('ExpertSampleTimeExpander.Visibility = supported ? Visibility.Visible : Visibility.Collapsed;', ui)
        self.assertIn('if (_sampleTimeUiUpdating || !HasUsableSampleTimeControl()) return;', ui)
        self.assertIn('config["adc.smp.mode"] = _manualAdcSampleTime && HasUsableSampleTimeControl() ? 1 : 0;', ui)
        self.assertIn('board.SampleTimeControlSupported != false', ui)
        self.assertIn('if (!HasUsableSampleTimeControl()) return 85;', ui)
        self.assertIn('_sampleTimeSupportAtLastUiSync != firmwareSupport', ui)
        self.assertIn('IsKnownEnfH743(DeviceCapabilities caps)', core)
        self.assertIn('string.Equals(caps.DeviceId, "STM32H743IIT6"', core)
        run = ui[ui.index('private bool TryBuildSources('):]
        self.assertLess(run.index('BoardSession.EnsureOpen(link)'), run.index('long linkBudgetBps = ActiveTransportLinkBudgetBps();'))
        configured_at = run.index('board.Configure(request, xferMode, xferK, packedRawPref);')
        old_flash_at = run.index('if (HasKnownH743() && board.SampleTimeControlSupported == false)', configured_at)
        self.assertLess(configured_at, old_flash_at)
        self.assertLess(old_flash_at, run.index('board.Start(packedRawRequested);'))
        self.assertIn('rawRateHz <= MaxRateHz(rung, resolutionBits) * 0.95', core)
        self.assertIn('ApertureMinus3DbHz(rung) >= rawRateHz * 0.6', core)

    def test_fpga_wire_has_no_stm32_register(self):
        wire = WIRE.read_text(encoding='utf-8-sig')
        device = DEV.read_text(encoding='utf-8-sig')
        self.assertIn('SampleTimeX10 == 0 ? null', wire)
        self.assertIn('bool h743 = AdcSampleTimeTable.IsKnownEnfH743(_caps);', device)
        self.assertIn('int smpX10 = h743 ? request.SampleTimeCyclesX10 : 0;', device)
        self.assertIn('if (h743)', device)
        self.assertIn('if (!h743)', device)
        self.assertIn('AdcSampleTimeTable.ResetSiliconRevision();', device)
        self.assertIn('_sampleTimeControlSupported = h743 ? (bool?)echoed.SampleTimeEchoed : null;', device)


if __name__ == '__main__':
    unittest.main()
