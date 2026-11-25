#!/usr/bin/env python3
"""Asset, name and wiring regression for the ENF Instrument Studio rebrand.

No Pillow or WPF needed to check the committed artwork; Windows visual review
and the actual file-sharing behavior still require a Windows run.
"""
from pathlib import Path
import struct
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1] / 'OcsFFT_Solution' / 'src'
APP = ROOT / 'OcsFFT.App'
NAME = 'ENF Instrument Studio'

def check(condition, label):
    if not condition:
        raise AssertionError(label)
    print('PASS', label)

projects = list(ROOT.glob('*/OcsFFT.*.csproj'))
projects += list((Path(__file__).resolve().parents[1] / 'OcsFFT_Solution/tests').rglob('*.csproj'))
check(projects and all(ET.parse(p).findtext('.//Product') == NAME for p in projects),
      'all product and test assemblies carry one display product name')
check('<AssemblyName>Enf.OcsFFT.App</AssemblyName>' in (APP / 'OcsFFT.App.csproj').read_text(),
      'binary identity remains backward compatible')
for folder in (APP / 'Views', APP / 'Dialogs'):
    for xaml in folder.glob('*.xaml'):
        ET.parse(xaml)
check(all('ENF OcsFFT' not in p.read_text(encoding='utf-8-sig') for p in APP.rglob('*.xaml')),
      'no stale display name in XAML')
check((APP / 'Dialogs/AboutDialog.xaml').read_text(encoding='utf-8-sig').count(NAME) >= 2,
      'About and title show the new name')
check('Resources\\enf-instrument-studio-mark-ui.png' in (APP / 'OcsFFT.App.csproj').read_text(),
      'high-resolution About mark is an embedded WPF resource')
for png in (APP / 'Resources/enf-instrument-studio-mark-ui.png', APP / 'splash.png'):
    data = png.read_bytes()
    check(data[:8] == b'\x89PNG\r\n\x1a\n' and min(struct.unpack('>II', data[16:24])) >= 360,
          png.name + ' is a sufficiently large PNG')
icon = (APP / 'Resources/app.ico').read_bytes()
check(struct.unpack_from('<HHH', icon) == (0, 1, 7), 'Windows icon has 7 entries')
entries = [struct.unpack_from('<BBBBHHII', icon, 6 + i * 16) for i in range(7)]
check([256 if e[0] == 0 else e[0] for e in entries] == [16, 24, 32, 48, 64, 128, 256]
      and all(e[5] == 32 and icon[e[7]:e[7]+8] == b'\x89PNG\r\n\x1a\n' for e in entries),
      'all Windows icon resolutions contain 32-bit PNG frames')
check('public const string RuleNamePrefix = "ENF OcsFFT UDP"' in
      (APP / 'Services/FirewallGate.cs').read_text(),
      'existing firewall rule identity remains stable for upgrades')
