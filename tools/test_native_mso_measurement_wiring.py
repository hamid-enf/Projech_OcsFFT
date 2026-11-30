#!/usr/bin/env python3
"""Source wiring smoke tests only; WPF rendering/build requires Windows."""
from pathlib import Path
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
VIEWS = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
NATIVE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/NativeMsoUnifiedChart.cs'
SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs'
X = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'


class NativeWorkbenches(unittest.TestCase):
    def test_mso_window_uses_native_renderer_and_retains_controls(self):
        root = ET.parse(VIEWS / 'MixedSignalWindow.xaml').getroot()
        chart = next(e for e in root.iter() if e.get(X) == 'MsoChart')
        self.assertEqual('NativeMsoUnifiedChart', chart.tag.split('}')[-1])
        code = (VIEWS / 'MixedSignalWindow.xaml.cs').read_text(encoding='utf-8-sig')
        renderer = NATIVE.read_text()
        self.assertNotIn('SciChart.', renderer)
        self.assertIn('NativeLogicDensityProjection.Build(', renderer)
        self.assertIn('bin.SeamCount > 0', renderer)
        self.assertIn('if (!Seam(i))', renderer)
        self.assertIn('if (gap || min == double.PositiveInfinity)', renderer)
        self.assertIn('if (_gridGroup == null || _gridDirty', renderer)
        self.assertIn('WriteableBitmap _traceBitmap;', renderer)
        self.assertIn('public event EventHandler CursorsChanged;', renderer)
        self.assertIn('public event EventHandler UserViewChanged;', renderer)
        self.assertIn('NativeMsoUnifiedChart.FirstDigitalSlot', code)
        methods = set(re.findall(r'\bMsoChart\.([A-Za-z_]\w*)', code))
        for name in methods:
            self.assertRegex(renderer, r'\b' + name + r'\b', name)

    def test_measurement_wave_and_trend_use_native_and_no_second_deep_copy(self):
        root = ET.parse(VIEWS / 'MeasurementSuiteWindow.xaml').getroot()
        for name in ('WaveChart', 'TrendChart'):
            chart = next(e for e in root.iter() if e.get(X) == name)
            self.assertEqual('NativeScopeChart', chart.tag.split('}')[-1])
        app = (VIEWS / 'MeasurementSuiteWindow.xaml.cs').read_text(encoding='utf-8-sig')
        chart = SCOPE.read_text()
        self.assertIn('WaveChart.ShareStaticSamplesWithoutCopy = true;', app)
        self.assertIn('WaveChart.UserViewChanged += OnWaveViewportChanged;', app)
        self.assertIn('TrendChart.UserViewChanged += OnTrendViewportChanged;', app)
        self.assertIn('TrendChart.SetParametricData(0, _trendXs, _trendValues);', app)
        self.assertIn('_mirrorY[line] = retained;', chart)
        self.assertIn('if (_sharedStaticMirror[line])', chart)
        self.assertIn('_mirrorY[line] = null;', chart)
        self.assertIn('if (ring == null || ring.Length < cap)', chart)

    def test_fake_board_echo_and_decoded_range_warning(self):
        fake = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDeviceSelfTest.cs').read_text()
        device = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs').read_text()
        decoded = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Capture/ProtocolTriggerRange.cs').read_text()
        self.assertIn('EnfProtocol.TlvU32(0x57, (uint)LogicLaws.PortHByteSamples)', fake)
        self.assertIn('return probe.DepthMax;', device)
        self.assertIn('int boardDepth = QueryLogicDepthMax(groups);', device)
        self.assertIn('int nextEnd = FirstEndAtOrAfter(', decoded)
        self.assertIn('for (int e = nextEnd; e < ends.Count; e++)', decoded)
        self.assertNotIn('if (nextEnd < ends.Count)', decoded)


if __name__ == '__main__':
    unittest.main()
