#!/usr/bin/env python3
"""Check shape/duty warning and triangle API documentation, with controls."""
from pathlib import Path
import xml.etree.ElementTree as ET
ROOT = Path(__file__).resolve().parents[2]
XAML = ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml'
GEN = ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalGenerator.cs'
DAC = ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/DacClock.cs'
def check(x, g, d):
    try:
        root = ET.fromstring(x)
        tips = [n.get('ToolTip','') for n in root.iter()]
        return (any('without anti-aliasing' in s and 'triangle starts' in s for s in tips)
                and any('asymmetric duty adds DC' in s and 'no automatic DC compensation' in s for s in tips)
                and 'zero-phase tone triangle' in g and 'harmonics can alias' in g
                and 'historical triangle begins at +1' in d and 'opposite the zero-phase SignalGenerator' in d)
    except ET.ParseError: return False
x, g, d = [p.read_text(encoding='utf-8-sig') for p in (XAML, GEN, DAC)]
assert check(x,g,d)
mutants = [(x.replace('without anti-aliasing','with anti-aliasing',1),g,d),
           (x.replace('no automatic DC compensation','automatic DC compensation',1),g,d),
           (x,g.replace('zero-phase tone triangle','triangle',1),d),
           (x,g,d.replace('historical triangle begins at +1','triangle begins at +1',1))]
for a,b,c in mutants:
    assert (a,b,c)!=(x,g,d) and not check(a,b,c)
# Conservative direct-call census of this checkout, not reflection or external clients.
sources = ROOT/'OcsFFT_Solution/src'
def unexpected_calls(extra=''):
    files = [(p, p.read_text(encoding='utf-8-sig')) for p in sources.rglob('*.cs')
             if not any(x in p.parts for x in ('obj','bin','SelfTest'))]
    files.append((Path('synthetic-negative-control.cs'), extra))
    return [str(p) for p,t in files if 'DacClock.GenerateShape(' in t]
assert not unexpected_calls(), 'direct DAC helper use outside SelfTest changed; inspect before claiming path distinction'
assert unexpected_calls('DacClock.GenerateShape('), 'call-site census negative control was inert'
print('SHAPE CONTRACT WIRING: 1/1 and 4/4 negative controls; direct-call census 1/1 (source/XML only; no WPF)')
