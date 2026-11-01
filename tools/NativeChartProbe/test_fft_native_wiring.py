#!/usr/bin/env python3
"""Guard the real FFT XAML-to-partial entry point; no real WPF is executed."""
import re
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

VIEW = Path(__file__).resolve().parents[2] / 'OcsFFT_Solution/src/OcsFFT.App/Views'


def problems(xaml, main, partial):
    issues = []
    button = next((x for x in ET.fromstring(xaml).iter()
                   if x.get('Content') == 'Native spectrum…'), None)
    if button is None or button.get('Click') != 'OnNativeSpectrumPreviewClicked':
        issues.append('the FFT native preview button must invoke the paired code-behind handler')
    wrapper = (r'private\s+void\s+OnNativeSpectrumPreviewClicked\s*'
               r'\(object\s+sender,\s*RoutedEventArgs\s+e\)\s*\{\s*'
               r'OnNativeSpectrumPreview\(sender,\s*e\);\s*\}')
    if not re.search(wrapper, main):
        issues.append('the real XAML handler must forward to the native preview partial')
    if not re.search(r'private\s+void\s+OnNativeSpectrumPreview\s*\(', partial):
        issues.append('the preview partial must implement the forwarded handler')
    return issues


class FftNativeWiring(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.xaml = (VIEW / 'FftAnalyzerWindow.xaml').read_text(encoding='utf-8-sig')
        cls.main = (VIEW / 'FftAnalyzerWindow.xaml.cs').read_text(encoding='utf-8-sig')
        cls.partial = (VIEW / 'FftAnalyzerWindow.NativeSpectrum.cs').read_text(encoding='utf-8-sig')

    def test_actual_wiring(self):
        self.assertEqual([], problems(self.xaml, self.main, self.partial))

    def test_wrong_xaml_handler_is_caught(self):
        self.assertIn('Click="OnNativeSpectrumPreviewClicked"', self.xaml)
        broken = self.xaml.replace('Click="OnNativeSpectrumPreviewClicked"', 'Click="Other"', 1)
        self.assertTrue(problems(broken, self.main, self.partial))

    def test_disconnected_forwarder_is_caught(self):
        self.assertIn('OnNativeSpectrumPreview(sender, e);', self.main)
        broken = self.main.replace('OnNativeSpectrumPreview(sender, e);', 'Other(sender, e);', 1)
        self.assertTrue(problems(self.xaml, broken, self.partial))

    def test_missing_partial_is_caught(self):
        self.assertIn('private void OnNativeSpectrumPreview(', self.partial)
        broken = self.partial.replace('private void OnNativeSpectrumPreview(', 'private void Other(', 1)
        self.assertTrue(problems(self.xaml, self.main, broken))


if __name__ == '__main__':
    unittest.main(verbosity=2)
