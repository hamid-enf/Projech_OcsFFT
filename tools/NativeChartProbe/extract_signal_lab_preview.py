#!/usr/bin/env python3
"""Extract the *actual* SignalLab OnPreview into scratch for seam tests.

The rest of SignalLab, generated XAML, product chart and Core are test doubles;
this neither builds nor executes the real application. Fail closed if the
method boundaries cease to be unique. Never write inside the checkout.
"""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'
START = '        private void OnPreview(object sender, RoutedEventArgs e)\n'
END = '        private void OnPlay(object sender, RoutedEventArgs e)\n'


def extract(output, source=SOURCE):
    output = Path(output).resolve()
    if output == ROOT or ROOT in output.parents:
        raise ValueError('extraction must write to scratch outside the checkout')
    text = Path(source).read_text(encoding='utf-8-sig')
    if text.count(START) != 1 or text.count(END) != 1:
        raise ValueError('Signal Lab method boundaries must be unique')
    begin, end = text.index(START), text.index(END)
    if end <= begin or not text[begin:end].rstrip().endswith('}'):
        raise ValueError('Signal Lab method boundaries are reversed or incomplete')
    line = text[:begin].count('\n') + 1
    prefix = ('// Extracted actual OnPreview; fake host and dependencies.\n'
              'using System;\nusing System.Windows;\nusing Enf.OcsFFT.Core;\n'
              'using Enf.OcsFFT.Core.Signals;\n'
              'namespace Enf.OcsFFT.App.Views { public partial class SignalLabWindow {\n'
              '#line ' + str(line) + ' "SignalLabWindow.xaml.cs"\n')
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(prefix + text[begin:end] + '#line default\n} }\n', encoding='utf-8')
    return output
