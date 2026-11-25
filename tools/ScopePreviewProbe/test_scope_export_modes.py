#!/usr/bin/env python3
"""Keep the Scope logger's six export choices aligned with the Core enum.

The production Core self-test covers actual files, CRC, min/max and ZIP parts.
"""
from pathlib import Path
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2] / 'OcsFFT_Solution/src'
app = ROOT / 'OcsFFT.App/Views'
xaml = (app / 'OscilloscopeWindow.xaml').read_text(encoding='utf-8-sig')
code = (app / 'OscilloscopeWindow.ScopeLogger.cs').read_text(encoding='utf-8-sig')
core = (ROOT / 'OcsFFT.Core/Capture/ScopeSessionConversion.cs').read_text()
ET.parse(app / 'OscilloscopeWindow.xaml')
combo = re.search(r'<ComboBox x:Name="LogConvertFormat"[^>]*SelectedIndex="(\d+)"[^>]*>(.*?)</ComboBox>', xaml, re.S)
assert combo and combo.group(1) == '0'
labels = re.findall(r'<ComboBoxItem Content="([^"]+)"', combo.group(2))
assert len(labels) == 6 and 'Excel-friendly' in labels[0] and 'Excel-friendly' in labels[1]
assert 'full' in labels[2] and 'full' in labels[3] and 'MAT' in labels[4] and 'full' in labels[5]
for index, name in enumerate(('CsvPreview', 'ExcelPreview', 'Csv', 'Excel', 'Mat', 'CsvGzip')):
    assert f'case {index}: return ScopeSessionOutputFormat.{name};' in code
    assert f'case ScopeSessionOutputFormat.{name}:' in core
assert 'EXCEL-FRIENDLY VIEW:' in code and 'MessageBoxButton.YesNo' in code
print('PASS: default view, six UI choices, enum mapping, explicit lossy verdict and full XLSX warning')
