#!/usr/bin/env python3
"""Run actual DeepMeasure result/row formatters with simulated UI; no WPF."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','53aee46:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
methods='\n'.join(extract_method(s,x) for x in ('private sealed class DeepRow', 'private void ShowDeepResult(', 'private static string FormatFrequency(', 'private static string FormatCursorSeconds('))
on=extract_method(s,'private void OnDeepMeasure(')
if not a.baseline:assert 'string unit = !_running && _loadedCapture != null ? "V" : ChannelUnit(ch);' in on and 'ShowDeepResult(result, channel, label, snapshot.Length, unit)' in on
call='ShowDeepResult(r,0,"test current",4);' if a.baseline else 'ShowDeepResult(r,0,"test current",4,"A");'
code=r'''using System;using System.Collections;using System.Collections.Generic;using System.Globalization;using Enf.OcsFFT.Core.Signals;
class Text{public string Value;public string TextValue{get{return Value;}set{Value=value;}}}class TB{public string Text;}class ListBox{public object ItemsSource;}
class H{public TB DeepMeasureSummary=new TB();public ListBox DeepMeasureList=new ListBox();public void Run(){var c=new DeepCycle{FrequencyHz=1,PeriodSeconds=1,Vpp=.1,Mean=.05};var r=new DeepMeasureResult{CycleCount=1,Cycles=new List<DeepCycle>{c}};/*CALL*/}public string Row(){var list=(IList)DeepMeasureList.ItemsSource;return ((DeepRow)list[0]).Vpp;}/*METHODS*/}
class P{static int Main(){var h=new H();h.Run();Console.WriteLine("current-channel DeepMeasure summary: {0}; row Vpp: {1}",h.DeepMeasureSummary.Text,h.Row());
#if BASELINE
 if(!h.DeepMeasureSummary.Text.Contains("0.100 V")||!h.Row().Contains("V"))return 1;
#else
 if(!h.DeepMeasureSummary.Text.Contains("A")||!h.Row().Contains("A")||h.Row().Contains(" V"))return 1;
#endif
 return 0;}}
'''.replace('/*CALL*/',call).replace('/*METHODS*/',methods)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-deep-unit-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
