#!/usr/bin/env python3
"""Static LA parallel controls/data-flow guard with deliberate negative controls.

This verifies source wiring, not real WPF rendering or interaction.
"""
from pathlib import Path
import xml.etree.ElementTree as ET
ROOT = Path(__file__).resolve().parents[2]
XAML = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml'
CODE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs'
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/ParallelBusDecoder.cs'
NS = {'x': 'http://schemas.microsoft.com/winfx/2006/xaml/presentation'}
NAME = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
CONTROLS = {
    'ParallelEdgeCombo': ['Rising', 'Falling'],
    'ParallelFormatCombo': ['Hex', 'Decimal', 'Binary'],
    'ParallelEnableCombo': ['High', 'Low'],
}


def validate(xaml, code, core):
    root = ET.fromstring(xaml)
    for name, labels in CONTROLS.items():
        matches = [e for e in root.iter() if e.get(NAME) == name]
        assert len(matches) == 1, f'{name} must exist once'
        e = matches[0]
        assert e.get('SelectedIndex') == '0' and 'SelectionChanged' not in e.attrib
        assert [child.get('Content') for child in e] == labels, name
        assert f'{name}.SelectionChanged += OnPageSettingSelected;' in code, name + ' event'
    fragments = [
        'new DecoderPin(EnablePin, false)',
        'config.SetOption(ParallelBusDecoder.WidthOption, ParallelWidthBox.Text.Trim())',
        'config.SetOption(ParallelBusDecoder.EdgeOption, ParallelEdgeCombo.SelectedIndex == 1 ? "falling" : "rising")',
        'config.SetOption(ParallelBusDecoder.FormatOption, ParallelFormatCombo.SelectedIndex == 1 ? "dec"',
        'config.SetOption(ParallelBusDecoder.EnableLevelOption, ParallelEnableCombo.SelectedIndex == 1 ? "low" : "high")',
        'ParallelEdgeCombo.SelectedIndex = config.Option(ParallelBusDecoder.EdgeOption, "rising")',
        'string parallelFormat = config.Option(ParallelBusDecoder.FormatOption, "hex")',
        'ParallelFormatCombo.SelectedIndex = parallelFormat == "dec"',
        'ParallelEnableCombo.SelectedIndex = config.Option(ParallelBusDecoder.EnableLevelOption, "high")',
        'foreach (KeyValuePair<string, int> pin in stackInst.Config.PinMap)',
        'foreach (KeyValuePair<string, string> opt in stackInst.Config.Options)',
        'config[prefix + "opt." + opt.Key] = opt.Value;',
        'stackInst.Config.MapPin(pin.Role, lane);',
        'stackInst.Config.SetOption(optKey, kv.Value.ToString());',
    ]
    for fragment in fragments:
        assert fragment in (core if 'new DecoderPin(' in fragment else code), fragment
    handler = code.split('private void OnPageSettingChanged(', 1)[1].split('private void OnPageSettingSelected(', 1)[0]
    for fragment in ('if (_loadingEditor) return;', 'HarvestEditor();', 'ScheduleAutoDecode();'):
        assert fragment in handler, 'change propagation ' + fragment


def main():
    xaml, code, core = (p.read_text(encoding='utf-8-sig') for p in (XAML, CODE, CORE))
    validate(xaml, code, core); print('[PASS] 3 controls, map, harvest, reload, persistence and debounce')
    mutants = [
        (xaml.replace('x:Name="ParallelEdgeCombo"', 'x:Name="RemovedCombo"'), code, core),
        (xaml.replace('<ComboBoxItem Content="High" /><ComboBoxItem Content="Low" />',
                      '<ComboBoxItem Content="Low" /><ComboBoxItem Content="High" />'), code, core),
        (xaml, code.replace('ParallelFormatCombo.SelectionChanged += OnPageSettingSelected;', ''), core),
        (xaml, code.replace('config.SetOption(ParallelBusDecoder.EdgeOption, ParallelEdgeCombo.SelectedIndex == 1 ? "falling" : "rising")', ''), core),
        (xaml, code.replace('ParallelEnableCombo.SelectedIndex = config.Option(ParallelBusDecoder.EnableLevelOption, "high")', ''), core),
        (xaml, code.replace('config[prefix + "opt." + opt.Key] = opt.Value;', ''), core),
        (xaml, code.replace('stackInst.Config.MapPin(pin.Role, lane);', ''), core),
        (xaml, code, core.replace('new DecoderPin(EnablePin, false)', '')),
        (xaml, code.replace('            ScheduleAutoDecode();\n        }\n\n        private void OnPageSettingSelected', '\n        }\n\n        private void OnPageSettingSelected'), core),
    ]
    for i, mutant in enumerate(mutants, 1):
        assert mutant != (xaml, code, core), 'mutation anchor missing'
        try: validate(*mutant)
        except (AssertionError, ET.ParseError): print(f'[PASS] negative control {i}')
        else: raise AssertionError(f'mutant {i} survived')
    print(f'PARALLEL UI WIRING: {len(mutants) + 1}/{len(mutants) + 1}; source guard only, not WPF')


if __name__ == '__main__': main()
