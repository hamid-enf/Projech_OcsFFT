#!/usr/bin/env python3
"""Structural regression guards for the Eye/CWT live-snapshot entry points.

These guards do not instantiate WPF, run a scope or prove snapshot integrity.
"""
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
VIEW = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
X = '{http://schemas.microsoft.com/winfx/2006/xaml}'


def named(root, name):
    return next(el for el in root.iter() if el.get(X + 'Name') == name)


def main():
    eye = ET.parse(VIEW / 'EyeJitterWindow.xaml').getroot()
    source = named(eye, 'SourceCombo')
    assert source.get('SelectedIndex') == '2'
    assert 'Live' in (list(source)[2].get('Content') or '')
    cs = (VIEW / 'ScalogramWindow.xaml.cs').read_text(encoding='utf-8-sig')
    xaml = ET.parse(VIEW / 'ScalogramWindow.xaml').getroot()
    assert named(xaml, 'AnalyzeButton').get('Content') == 'Snapshot / Analyze'
    ctor = cs.split('public ScalogramWindow()', 1)[1].split('private void OnDemo', 1)[0]
    assert 'SelectLiveSource();' in ctor and 'OnAnalyze(' not in ctor
    live = cs.split('private void OnLiveScope(', 1)[1].split('private bool TryCaptureLive(', 1)[0]
    assert 'if (_analyzing)' in live and 'SelectLiveSource();' in live and 'OnAnalyze(sender, e);' in live
    assert 'Closed += delegate { ReleaseLiveTap(); };' in ctor
    print('Eye and CWT structural live-snapshot guards: PASS (not a WPF test)')


if __name__ == '__main__':
    main()
