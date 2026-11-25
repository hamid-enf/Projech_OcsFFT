#!/usr/bin/env python3
"""Actual XyFrame.Build on triggered-style non-finite pairs (not WPF)."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','53c1270:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig');assert 'XyFrame.Build(xs, ys,' in extract_method(s,'private void RedrawTriggeredXy()')
code=r'''using System;using Enf.OcsFFT.Core.Signals;
class P{static int Main(){double[] x={0,1,2,double.NaN,4,5,6,7};double[] y={0,1,2,3,4,5,6,7},px,py;XyFrame.Build(x,y,4,out px,out py);Console.WriteLine("8 triggered pairs, gap at 3, stride 2: sampled x={0},{1},{2},{3}",px[0],px[1],px[2],px[3]);
#if BASELINE
 if(px[2]!=4||py[2]!=4)return 1;
#else
 if(!double.IsNaN(px[2])||!double.IsNaN(py[2])||px[3]!=6)return 1;
 XyFrame.Build(new[]{0.0,1,2,3},new[]{0.0,1,double.PositiveInfinity,3},4,out px,out py);if(!double.IsNaN(px[2])||px[3]!=3)return 2;
#endif
 return 0;}}'''
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-trigger-xy-gap-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
