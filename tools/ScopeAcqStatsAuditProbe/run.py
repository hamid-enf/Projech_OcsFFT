#!/usr/bin/env python3
"""Extracted acquisition strip reset/update methods, fake meters and UI."""
import argparse,json,os,subprocess,sys,tempfile
from pathlib import Path
R=Path(__file__).resolve().parents[2];sys.path.insert(0,str(R/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser();[p.add_argument('--'+x,required=True) for x in ('dotnet','csc','runtime-dir')];p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','7dfe0a5:'+path],cwd=R).decode('utf-8-sig') if a.baseline else (R/path).read_text(encoding='utf-8-sig');methods='\n'.join(extract_method(s,k) for k in ('private void ResetAcquisitionMeters(', 'private void UpdateAnalysisOverlays('))
code=r'''using System;using System.Text;using System.Globalization;
class Label{public string Text="old run n=999";}class AcquisitionStats{public long Count;public double Mean,Min,Max;public double Sigma(){return 0;}}class Ring{public int Count;public void Clear(){Count=0;}public double[] ToArray(){return new double[0];}}static class Histogram1D{public static int[] Build(double[] x,int n){return null;}public static string BarsText(int[] x){return "";}}
class Chart {public void ClearAll(){}} class H {public Chart ScopeTrendChart=new Chart(); public int DisplayMode; public bool _displayHold; public Label StatsReadoutText=new Label();public AcquisitionStats[] _acqStats={new AcquisitionStats()};public Ring[] _trendRing={new Ring()};public object[] _sources={new object()};public bool _running=true,_triggerMode=true,_hideChartRender,IsChartRenderMuted=true,_trendOn,_zoomOn;public int _refAState;public void Reset(){ResetAcquisitionMeters();}public void Update(){UpdateAnalysisOverlays();}void UpdateChartRenderPausedBanner(){}void DrawTrend(){}void DrawRefA(){}void DrawZoom(){}/*METHODS*/}
class P{static int Main(){var h=new H();h.Reset();string afterReset=h.StatsReadoutText.Text;h.StatsReadoutText.Text="another stale strip";h.Update();string afterUpdate=h.StatsReadoutText.Text;Console.WriteLine("reset={0}; empty update={1}",afterReset,afterUpdate);
#if BASELINE
if(afterReset!="old run n=999"||afterUpdate!="another stale strip")return 1;
#else
if(afterReset!="No acquisition statistics yet."||afterUpdate!="No acquisition statistics yet.")return 1;
#endif
return 0;}}
'''.replace('/*METHODS*/',methods);rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-acq-stats-') as d:
 o=Path(d);(o/'P.cs').write_text(code);(o/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}));cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(o/'probe.dll')]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(f) for f in rt.glob('*.dll')]+[str(o/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(o/'probe.dll')],env=env,check=True)
