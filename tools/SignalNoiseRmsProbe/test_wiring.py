#!/usr/bin/env python3
"""Check actual XAML/recipe mode wiring with isolated negative controls."""
from pathlib import Path
import xml.etree.ElementTree as ET
ROOT=Path(__file__).resolve().parents[2]
app=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs').read_text(encoding='utf-8-sig')
xaml=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml').read_text(encoding='utf-8-sig')
name='{http://schemas.microsoft.com/winfx/2006/xaml}Name'
def good(a,x):
 try:
  root=ET.fromstring(x);nodes=[n for n in root.iter() if n.get(name)=='NoiseNormalizeCheck']
  return len(nodes)==1 and nodes[0].get('IsChecked')=='True' and 'statistical' in nodes[0].get('Content','') \
   and 'legacy' in nodes[0].get('ToolTip','').lower() and nodes[0].get('Checked')=='OnNoiseRmsModeChanged' \
   and nodes[0].get('Unchecked')=='OnNoiseRmsModeChanged' \
   and 'NoiseNormalizeCheck.IsChecked = recipe.NoiseNormalizeOutputRms;' in a \
   and 'recipe.NoiseNormalizeOutputRms = NoiseNormalizeCheck != null && NoiseNormalizeCheck.IsChecked == true;' in a \
   and 'private void OnNoiseRmsModeChanged(' in a
 except ET.ParseError:return False
assert good(app,xaml), 'real source/XAML does not wire the opt-in mode through load and build'
mutants=[(app.replace('NoiseNormalizeCheck.IsChecked = recipe.NoiseNormalizeOutputRms;','NoiseNormalizeCheck.IsChecked = true;',1),xaml),
 (app.replace('recipe.NoiseNormalizeOutputRms = NoiseNormalizeCheck != null && NoiseNormalizeCheck.IsChecked == true;',
              'recipe.NoiseNormalizeOutputRms = false;',1),xaml),
 (app,xaml.replace('Content="Target output RMS (statistical)"','Content="RMS"',1)),
 (app,xaml.replace('IsChecked="True"\n                                      Content="Target output RMS (statistical)"',
                   'IsChecked="False"\n                                      Content="Target output RMS (statistical)"',1))]
for a,x in mutants:assert not good(a,x), 'UI wiring mutation survived'
print('NOISE RMS UI WIRING: 1/1 and 4/4 negative controls (source/XAML only, not WPF)')
