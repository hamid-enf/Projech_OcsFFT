#!/usr/bin/env python3
"""Static UI contract: every live instrument has a distinct vector pictogram.

This checks layout/coverage and path arity without claiming to run WPF on Linux.
"""
from pathlib import Path
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
app = ROOT / 'OcsFFT_Solution/src/OcsFFT.App'
core = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Workbench.cs').read_text()
icons = (app / 'Controls/InstrumentRailIcons.cs').read_text()
code = (app / 'MainWindow.xaml.cs').read_text()
markup = (app / 'MainWindow.xaml').read_text()
ET.parse(app / 'MainWindow.xaml')

catalog = core.split('public static readonly Instrument[] All =', 1)[1].split('public static bool IsKnown', 1)[0]
ids = re.findall(r'new Instrument\((\w+),', catalog)
geometry = icons.split('private static string GeometryFor(string id)', 1)[1]
colors = icons.split('private static string AccentFor(string id)', 1)[1].split('private static string GeometryFor', 1)[0]
glyphs = re.findall(r'case WorkbenchInstruments\.(\w+):\s*return "([^"]+)";', geometry)
assert len(ids) >= 25 and len(ids) == len(set(ids))
assert {key for key, path in glyphs} == set(ids), (len(glyphs), set(ids) - {x[0] for x in glyphs})
assert len({path for key, path in glyphs}) == len(ids), 'each instrument needs its OWN icon'
for key, path in glyphs:
    for command, coords in re.findall(r'([MLCZ])([^MLCZ]*)', path):
        numbers = re.findall(r'-?\d+(?:\.\d+)?', coords)
        arity = {'M': 2, 'L': 2, 'C': 6, 'Z': 0}[command]
        assert not numbers if not arity else len(numbers) >= arity and len(numbers) % arity == 0, (key, command)
assert colors.count('case WorkbenchInstruments.') >= len(ids)
for theme in ('Dark', 'Light'):
    text = (app / f'Themes/{theme}.xaml').read_text()
    for color in set(re.findall(r'return "(Brush\.\w+)";', colors)):
        assert f'x:Key="{color}"' in text, (theme, color)
assert 'InstrumentRailCardStyle' in markup and 'ContentPresenter HorizontalAlignment="Stretch"' in markup
assert 'Width="292"' in markup and 'Grid.SetColumn(title, 1)' in code
assert 'Grid.SetColumn(status, 1)' in code and 'InstrumentRailIcons.Create(instrument.Id, dot)' in code
assert '_railDots[instrument.Id] = dot;' in code and 'dot.Opacity = busy' in code
assert 'WorkbenchInstruments.IsSimulationOnly(instrument.Id)' in code
print(f'PASS: {len(ids)} distinct theme-aware vector icons, fixed left alignment, status LED and SIM quarantine')
