#!/usr/bin/env python3
"""Static MSO native-slice wiring and provenance guards; no WPF execution."""
from pathlib import Path
import unittest
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
VIEW = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'


def problems(xaml, handler, main):
    p = []
    # Inspect the analog handler only; the independent digital handler may
    # legitimately contain the same owner/provenance tokens.
    start = handler.find('private void OnNativeMsoAnalogPreview(')
    end = handler.find('private void OnNativeMsoDigitalPreview(', start + 1)
    if start < 0 or end < 0:
        return ['analog handler boundaries']
    handler = handler[start:end]
    button = next((x for x in ET.fromstring(xaml).iter() if x.get('Click') == 'OnNativeMsoAnalogPreviewClicked'), None)
    if button is None or '8192' not in button.get('ToolTip', '') or 'no digital/math' not in button.get('ToolTip', ''):
        p.append('labelled, opt-in MSO button')
    if not re.search(r'private\s+void\s+OnNativeMsoAnalogPreviewClicked\s*\(object\s+sender,\s*RoutedEventArgs\s+e\)\s*\{\s*OnNativeMsoAnalogPreview\(sender,\s*e\);\s*\}', main):
        p.append('XAML handler must forward to the real preview partial')
    for token in ('NativeMsoSlice.FromVisibleAnalog(_capture.Analog,',
                  '_capture.SampleRateHz, _captureSegmentLen, min, max)',
                  'MsoChart.TryGetVisibleXRange(out min, out max)',
                  '"MSO ALIGNED ANALOG VIEW"', 'ShortSourceNote(_sourceNote)',
                  'timing/continuity unverified; no digital/math; no auto-refresh',
                  'preview.Owner = this;', 'preview.Show();',
                  'The existing MSO chart and capture are unchanged.'):
        if token not in handler:
            p.append(token)
    return p


def digital_problems(xaml, handler, main):
    p = []
    button = next((x for x in ET.fromstring(xaml).iter() if x.get('Click') == 'OnNativeMsoDigitalPreviewClicked'), None)
    if button is None or '8192' not in button.get('ToolTip', '') or 'available board lanes' not in button.get('ToolTip', ''):
        p.append('labelled, bounded digital button')
    if not re.search(r'private\s+void\s+OnNativeMsoDigitalPreviewClicked\s*\(object\s+sender,\s*RoutedEventArgs\s+e\)\s*\{\s*OnNativeMsoDigitalPreview\(sender,\s*e\);\s*\}', main):
        p.append('digital handler must forward')
    for token in ('Math.Min(_capture.LaneCount, ActiveDigitalLaneLimit())',
                  'NativeMsoSlice.FromVisibleDigital(_capture.Words,',
                  '_capture.SampleRateHz, laneCount, _captureSegmentLen, min, max)',
                  'may be ZOH-aligned; timing/continuity unverified; no analog/math; no auto-refresh',
                  'new NativeDigitalPreviewWindow(snapshot, description)'):
        if token not in handler:
            p.append(token)
    return p


class MsoWiring(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.xaml = (VIEW / 'MixedSignalWindow.xaml').read_text(encoding='utf-8-sig')
        cls.cs = (VIEW / 'MixedSignalWindow.NativeTime.cs').read_text(encoding='utf-8-sig')
        cls.main = (VIEW / 'MixedSignalWindow.xaml.cs').read_text(encoding='utf-8-sig')

    def test_product_wiring(self):
        self.assertEqual([], problems(self.xaml, self.cs, self.main))

    def test_digital_product_wiring_and_negative_controls(self):
        self.assertEqual([], digital_problems(self.xaml, self.cs, self.main))
        for old, new in [('Math.Min(_capture.LaneCount, ActiveDigitalLaneLimit())', '_capture.LaneCount'),
                         ('_capture.SampleRateHz, laneCount, _captureSegmentLen, min, max)', '_capture.SampleRateHz, laneCount, 0, min, max)'),
                         ('may be ZOH-aligned; timing/continuity unverified; no analog/math; no auto-refresh', 'verified')]:
            self.assertIn(old, self.cs)
            self.assertTrue(digital_problems(self.xaml, self.cs.replace(old, new, 1), self.main))
        self.assertTrue(digital_problems(self.xaml.replace('Click="OnNativeMsoDigitalPreviewClicked"', 'Click="Other"', 1), self.cs, self.main))

    def test_guard_mutations(self):
        for old, new in [('_capture.SampleRateHz, _captureSegmentLen, min, max)', '_capture.SampleRateHz, 0, min, max)'),
                         ('ShortSourceNote(_sourceNote)', '"board"'),
                         ('preview.Owner = this;', 'preview.Owner = null;'),
                         ('timing/continuity unverified; no digital/math; no auto-refresh', 'verified')]:
            self.assertIn(old, self.cs)
            self.assertTrue(problems(self.xaml, self.cs.replace(old, new, 1), self.main))
        self.assertTrue(problems(self.xaml.replace('Click="OnNativeMsoAnalogPreviewClicked"', 'Click="Other"', 1), self.cs, self.main))
        self.assertTrue(problems(self.xaml, self.cs, self.main.replace('OnNativeMsoAnalogPreview(sender, e);', 'Other(sender, e);', 1)))


if __name__ == '__main__':
    unittest.main(verbosity=2)
