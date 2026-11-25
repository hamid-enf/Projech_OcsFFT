#!/usr/bin/env python3
"""Structural UI/plan checks with negative controls; no WPF execution."""
from pathlib import Path
import xml.etree.ElementTree as ET
ROOT=Path(__file__).resolve().parents[2]
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'
XAML=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml'
PREVIEW=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.RecipePreview.cs'
PLANNER=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalLabDacPlanner.cs'

def check(code, xml, preview, planner):
    try:
        root=ET.fromstring(xml)
        tips=[n.get('ToolTip','') for n in root.iter()]
        xy=code.split('private void OnXyToggle(',1)[1].split('private readonly List<double> _retainedPlayA',1)[0]
        view=code.split('private void OnChartViewModeChanged(',1)[1].split('private void OnMathOperationChanged(',1)[0]
        retained=code.split('private void RenderRetainedPlayedFrame(',1)[1].split('private int SelectedChartViewIndex(',1)[0]
        tick=code.split('private void OnPlayTick(',1)[1].split('private void FinishTimedRun(',1)[0]
        return (any('fixed 0.5 per numeric unit' in t and 'fixed numeric scale of 3' in t
                    and 'not a DAC rail' in t and 'without automatic normalization' in t for t in tips)
            and 'EnsureRetainedChannelBSynthesized' not in code
            and xy.index('if (_playing && _playPair == null)') < xy.index('SetDisplayMode(true)')
            and 'SignalFactory.CreatePair(' not in xy and 'No paired B history was retained' in xy
            and 'SignalFactory.CreatePair(' not in view and 'ChartViewCombo.SelectedIndex = 0;' in view
            and 'Signal 2 was not part of this play' in view
            and retained.index('if (_retainedPlayB.Count != arrA.Length)') < retained.index('arrB = _retainedPlayB.ToArray();')
            and 'Signal 2 and math history are unavailable' in retained
            and 'catch (Exception ex)' in tick and 'PendingSamplesA' in tick and 'PendingSamplesB' in tick
            and 'discarded when playback stopped' in tick and 'A dry source is not assumed finished' in tick
            and '" of " + count + " paired samples @ "' in preview
            and planner.index('rawVolts.Length != effectivePoints') < planner.index('double v = rawVolts[i] + dcBias;')
            and 'if (a.Length != b.Length)' in planner and 'throw new ArgumentNullException("b")' in planner)
    except (ET.ParseError,ValueError,IndexError): return False

code,xml,preview,planner=[p.read_text(encoding='utf-8-sig') for p in (UI,XAML,PREVIEW,PLANNER)]
assert check(code,xml,preview,planner),'paired math/UI contract missing'
mutants=[
 (code,xml.replace('fixed 0.5 per numeric unit','adjustable AM depth',1),preview,planner),
 (code+'\nvoid EnsureRetainedChannelBSynthesized() {}',xml,preview,planner),
 (code.replace('if (_playing && _playPair == null)','if (false)',1),xml,preview,planner),
 (code.replace('ChartViewCombo.SelectedIndex = 0;','ChartViewCombo.SelectedIndex = 1;',1),xml,preview,planner),
 (code.replace('Signal 2 and math history are unavailable','Signal 2 and math are available',1),xml,preview,planner),
 (code.replace('if (_retainedPlayB.Count != arrA.Length)','if (false)',1),xml,preview,planner),
 (code.replace('discarded when playback stopped','pending preserved forever',1),xml,preview,planner),
 (code.replace('A dry source is not assumed finished','source definitely finished',1),xml,preview,planner),
 (code,xml,preview.replace('" of " + count + " paired samples @ "','" samples @ "',1),planner),
 (code,xml,preview,planner.replace('rawVolts.Length != effectivePoints','false',1)),
 (code,xml,preview,planner.replace('if (a.Length != b.Length)','if (false)',1)),
 (code,xml,preview,planner.replace('throw new ArgumentNullException("b")','return a',1)),
]
for i,variant in enumerate(mutants,1):
    assert variant!=(code,xml,preview,planner),'mutation %s changed nothing'%i
    assert not check(*variant),'mutation %s survived'%i
print('PAIR UI/PLAN WIRING: 1/1 and 12/12 negative controls (source/XML; not WPF)')
