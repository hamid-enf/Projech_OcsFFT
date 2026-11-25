#!/usr/bin/env python3
"""Guard the actual XAML display, selection and CSV/log labels; no WPF runtime."""
from pathlib import Path
import argparse
import sys
import xml.etree.ElementTree as ET
ROOT = Path(__file__).resolve().parents[2]
XAML = ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml'
CODE = ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs'
CORE = ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/IeeePulseMetrics.cs'
p = argparse.ArgumentParser(description=__doc__)
p.add_argument('--xaml', type=Path, default=XAML); p.add_argument('--code', type=Path, default=CODE); p.add_argument('--core', type=Path, default=CORE)
a=p.parse_args(); XAML, CODE, CORE = a.xaml, a.code, a.core
text = XAML.read_text(encoding='utf-8-sig'); code = CODE.read_text(encoding='utf-8-sig'); core = CORE.read_text(encoding='utf-8-sig')
root = ET.fromstring(text); ok=0; bad=0

def check(name, test):
 global ok, bad
 print(('[PASS] ' if test else '[FAIL] ') + name)
 if test: ok+=1
 else: bad+=1

def node(name):
 key='{http://schemas.microsoft.com/winfx/2006/xaml}Name'
 return next(e for e in root.iter() if e.get(key)==name)

for combo in ('StatsMetricCombo','LogTargetCombo'):
 entries=[e for e in node(combo) if e.get('Content','').startswith('ENOB')]
 check(combo + ' identifies input amplitude and absent full-scale correction', len(entries)==1 and 'input' in entries[0].get('Content','').lower() and 'no full-scale correction' in entries[0].get('ToolTip','').lower())
check('spectral display names input amplitude and no full-scale correction', 'bits (input amplitude; not FS-corrected)' in code)
check('sine-fit display names input amplitude and no full-scale correction', 'b input amplitude; not FS-corrected)' in code)
check('CSV/log metric explicitly identifies the reference', 'ENOB (bits) [input amplitude; no FS correction]' in code)
check('numeric report fields disclose their input-amplitude reference', core.count('No full-scale amplitude correction') >= 2)
print(f'MEASUREMENT ENOB LABELS: {ok} passed / {bad} failed (source/XAML, not WPF)')
sys.exit(bool(bad))
