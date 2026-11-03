#!/usr/bin/env python3
"""Check phase-origin XAML/load/save wiring; not real WPF execution."""
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
XAML = ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml'
CODE = ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'
name = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'

def check(code, xaml):
    try:
        root = ET.fromstring(xaml)
        controls = [n for n in root.iter() if n.get(name) == 'SweepZeroPhaseCheck']
        if len(controls) != 1: return False
        c = controls[0]
        return (c.get('IsChecked') == 'False' and 'phase 0' in c.get('Content', '')
                and 'legacy' in c.get('Content', '').lower()
                and 'OnChannelBOptionChanged' == c.get('Checked') == c.get('Unchecked')
                and 'SweepZeroPhaseCheck.IsChecked = recipe.SweepZeroPhase;' in code
                and 'recipe.SweepZeroPhase = SweepZeroPhaseCheck != null && SweepZeroPhaseCheck.IsChecked == true;' in code
                and 'private void OnChannelBOptionChanged(' in code)
    except ET.ParseError:
        return False

code = CODE.read_text(encoding='utf-8-sig'); xaml = XAML.read_text(encoding='utf-8-sig')
assert check(code, xaml), 'phase option has missing or inconsistent UI wiring'
variants = [
    (code.replace('SweepZeroPhaseCheck.IsChecked = recipe.SweepZeroPhase;', 'SweepZeroPhaseCheck.IsChecked = true;', 1), xaml),
    (code.replace('recipe.SweepZeroPhase = SweepZeroPhaseCheck != null && SweepZeroPhaseCheck.IsChecked == true;', 'recipe.SweepZeroPhase = false;', 1), xaml),
    (code, xaml.replace('x:Name="SweepZeroPhaseCheck"', 'x:Name="MissedPhaseCheck"', 1)),
    (code, xaml.replace('Content="Start sweep at phase 0 (off: legacy one-step-ahead)"', 'Content="Phase"', 1)),
    (code, xaml.replace('IsChecked="False" Margin="0,8,0,0"\n                                      Checked="OnChannelBOptionChanged"', 'IsChecked="True" Margin="0,8,0,0"\n                                      Checked="OnChannelBOptionChanged"', 1)),
    (code, xaml.replace('Checked="OnChannelBOptionChanged" Unchecked="OnChannelBOptionChanged"\n                                      ToolTip="On: first carrier sample', 'Checked="OnChannelBOptionChanged" Unchecked="WrongHandler"\n                                      ToolTip="On: first carrier sample', 1)),
]
for i, (a, x) in enumerate(variants, 1):
    assert (a, x) != (code, xaml), 'control %d mutated nothing' % i
    assert not check(a, x), 'control %d survived' % i
print('SWEEP UI WIRING: 1/1 and 6/6 negative controls (source/XML only; no WPF)')
