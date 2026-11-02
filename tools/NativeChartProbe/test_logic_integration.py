#!/usr/bin/env python3
"""Check LA native feature and both SDK probe project links, without WPF.

The Linux runners use explicit source lists; the SDK project files are a
separate build path and must include the same new product adapter/handler.
"""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
PURE = ROOT / 'tools/NativeChartProbe/NativeChartProbe.csproj'
STUB = ROOT / 'tools/NativeChartWpfStubProbe/NativeChartWpfStubProbe.csproj'
XAML = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml'


def includes(xml):
    return {node.get('Include', '').replace('\\', '/') for node in ET.fromstring(xml).iter('Compile')}


def missing(pure, stub):
    a, b = includes(pure), includes(stub)
    needed = {
        'pure native LA slice': '../../OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeLogicSlice.cs' in a,
        'fake native sources': '../../OcsFFT_Solution/src/OcsFFT.Charting.Native/*.cs' in b,
        'fake product LA handler': '../../OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.NativePreview.cs' in b,
    }
    return [name for name, ok in needed.items() if not ok]


class LogicIntegration(unittest.TestCase):
    def test_sdk_project_links_and_negative_controls(self):
        pure, stub = PURE.read_text(), STUB.read_text()
        self.assertEqual([], missing(pure, stub))
        for path in ('../../OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeLogicSlice.cs',
                     '../../OcsFFT_Solution/src/OcsFFT.Charting.Native/*.cs',
                     '../../OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.NativePreview.cs'):
            self.assertTrue(missing(pure.replace(path, 'missing.cs'), stub.replace(path, 'missing.cs')))

    def test_actual_button_handler_and_live_warning(self):
        xaml = ET.parse(XAML).getroot(); x = '{http://schemas.microsoft.com/winfx/2006/xaml}'
        button = next((e for e in xaml.iter() if e.get(x + 'Name') == 'NativeLogicPreviewButton'), None)
        self.assertIsNotNone(button)
        self.assertEqual('OnNativeLogicPreview', button.get('Click'))
        self.assertEqual('Native snapshot', button.get('Content'))
        self.assertIn('Stop Live', button.get('ToolTip', ''))
        self.assertIn('8192', button.get('ToolTip', ''))


if __name__ == '__main__':
    unittest.main(verbosity=2)
