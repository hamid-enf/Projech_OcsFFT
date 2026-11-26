#!/usr/bin/env python3
"""Check native analysis chart wiring and compile the actual tick formatter.
This is not a WPF build or a rendering test.
"""
from pathlib import Path
import argparse, json, re, subprocess, tempfile, xml.etree.ElementTree as ET
root=Path(__file__).resolve().parents[2]
p=argparse.ArgumentParser(description=__doc__)
for n in ('dotnet','csc','runtime-dir'): p.add_argument('--'+n,required=True,type=Path)
a=p.parse_args();refs=list(a.runtime_dir.glob('*.dll'))
if not refs: p.error('runtime not found')
views=root/'OcsFFT_Solution/src/OcsFFT.App/Views'
charts={'WelchPsd':['PsdChart'],'Eres':['EresChart'],'Dashboard':['Chart'],
        'Correlation':['CorrChart'],'FilterDesigner':['ResponseChart'],
        'AudioAnalyzer':['SweepChart','RbChart'], 'FraAnalyzer':['GainChart','PhaseChart'],
        'ImpedanceAnalyzer':['MagnitudeChart','PhaseChart']}
ns={'native':'clr-namespace:Enf.OcsFFT.App.Controls', 'x':'http://schemas.microsoft.com/winfx/2006/xaml'}
chart=(root/'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs').read_text(encoding='utf-8-sig')
for window,names in charts.items():
    tree=ET.parse(str(views/(window+'Window.xaml')))
    actual=[el.get('{%s}Name'%ns['x']) for el in tree.iter('{%s}NativeScopeChart'%ns['native'])]
    assert sorted(actual)==sorted(names), (window,actual)
    text=(views/(window+'Window.xaml.cs')).read_text(encoding='utf-8-sig')
    for name in names:
        assert name+'.SetAxisAutoRange(true, true)' in text, (window,name)
        methods=set(re.findall(r'\b'+name+r'\.([A-Za-z_]\w*)\s*\(',text))
        for method in methods:
            assert re.search(r'public\s+[\w<>\[\]]+\s+'+method+r'\s*\(',chart), (window,name,method)
    assert 'SimpleLineChart' not in (views/(window+'Window.xaml')).read_text(encoding='utf-8-sig')
assert chart.count('if ((_autoRangeX || _autoRangeY) && !(AutoStickyZoom && _userZoomed)) FitDataBounds(_autoRangeX, _autoRangeY);')==3
print('PASS native analysis XAML, API and autorange wiring (static only)')
def extract(signature):
    start=chart.index(signature);op=chart.index('{',start);depth=0
    for i in range(op,len(chart)):
        if chart[i]=='{': depth+=1
        elif chart[i]=='}':
            depth-=1
            if depth==0:return chart[start:i+1]
    raise ValueError(signature)
method=extract('private static string FormatTick(')
fit=extract('private void FitDataBounds(')
margin=extract('public void SetYMarginFraction(')
program='''using System;using System.Globalization;
namespace Enf.OcsFFT.Charting.Views {public enum AxisTickStyle {Plain,Si,LogDecade,Time}}
sealed class BoundsHarness {
private const int LineCount=1;
private enum LineKind {None,RollingEnvelope}
private sealed class LineRenderState {public bool Visible=true; public LineKind Kind; public bool[] BucketHas; public int BucketCount;public double[] BucketMin,BucketMax;}
private LineRenderState[] _renderLines={new LineRenderState()};
private bool[] _staticHasBounds={true};private double[] _staticMinY={10},_staticMaxY={20};
private bool _autoRangeY=true,_userZoomed;public bool AutoStickyZoom=true;
private double _yMarginMin=0.12,_yMarginMax=0.12,_xMin,_xMax,_yMin,_yMax;
private bool TryGetFullXSpan(out double a,out double b){a=0;b=1;return true;}
private void InvalidateTraces(){}
public double Min {get{return _yMin;}}public double Max {get{return _yMax;}}
public void Zoomed(bool v){_userZoomed=v;}
'''+fit+margin+'''
}
static class Probe {
''' + method + '''
static int Main(){
var s=Enf.OcsFFT.Charting.Views.AxisTickStyle.LogDecade;
bool ok=FormatTick(0,s)=="1" && FormatTick(2,s)=="100" && FormatTick(3,s)=="1 k" && FormatTick(-3,s)=="1 m" && FormatTick(4,s)=="10 k";
Console.WriteLine((ok?"PASS":"FAIL")+" native log-decade axis labels (actual formatter)");
var h=new BoundsHarness();h.SetYMarginFraction(.14,.2);
bool bounds=Math.Abs(h.Min-8.6)<1e-10 && Math.Abs(h.Max-22)<1e-10;
h.Zoomed(true);h.SetYMarginFraction(0.5,0.5);bounds &= Math.Abs(h.Min-8.6)<1e-10 && Math.Abs(h.Max-22)<1e-10;
h.Zoomed(false);h.SetYMarginFraction(double.NaN,-1);bounds &= Math.Abs(h.Min-9.999999)<1e-9 && Math.Abs(h.Max-20.000001)<1e-9;
Console.WriteLine((bounds?"PASS":"FAIL")+" native asymmetric Y margin and sticky zoom (extracted methods)");return ok&&bounds?0:1;}}
'''

with tempfile.TemporaryDirectory(prefix='native-analysis-') as d:
    d=Path(d);src=d/'program.cs';exe=d/'probe.dll';src.write_text(program)
    cmd=[str(a.dotnet),str(a.csc),'-nologo','-nostdlib+','-langversion:7.3','-target:exe','-out:'+str(exe)]
    cmd+=['-r:'+str(r) for r in refs if r.name!='mscorlib.dll']
    cmd += [str(src),str(root/'OcsFFT_Solution/src/OcsFFT.Core/Units/EngineeringFormat.cs')]
    subprocess.run(cmd,check=True)
    (d/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
    subprocess.run([str(a.dotnet),str(exe)],check=True)
