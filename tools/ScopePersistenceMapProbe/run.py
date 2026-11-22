#!/usr/bin/env python3
"""Real persistence map/front-end over synthetic overflow and unequal windows."""
import argparse,json,os,subprocess,tempfile,shutil,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();ui='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
s=subprocess.check_output(['git','show','53aee46:'+ui],cwd=ROOT).decode('utf8') if a.baseline else (ROOT/ui).read_text(encoding='utf8')
assert ('map.AddWindow(persistWindows[i]);' if a.baseline else 'map.AddWindow(persistWindows[i], maxWindowLength);') in s
code=r'''using System;using Enf.OcsFFT.Core.Signals;
class P{static int Main(){var map=new PersistenceMap(4,4,-1,1);var shortWindow=new double[]{0,0};
#if BASELINE
 map.AddWindow(shortWindow);
#else
 map.AddWindow(shortWindow,4);
#endif
 Console.WriteLine("short 2-sample channel across 4-sample persistence window: x bins {0},{1},{2},{3}",map.Grid[2,0],map.Grid[2,1],map.Grid[2,2],map.Grid[2,3]);
#if BASELINE
 if(map.Grid[2,0]!=1||map.Grid[2,2]!=1)return 1;
#else
 if(map.Grid[2,0]!=1||map.Grid[2,1]!=1||map.Grid[2,2]!=0)return 1;
#endif
 var ch=new ScopeChannel();ch.Configure(10,ChannelCoupling.DC,false,false,1e308,0);var samples=ch.Process(new[]{1.0});if(!double.IsNaN(samples[0]))return 2;var invalid=new PersistenceMap(4,4,-1,1);bool threw=false;try{invalid.AddWindow(samples);}catch(IndexOutOfRangeException){threw=true;}Console.WriteLine("finite allowed scale and probe overflow => NaN; persistence throws={0}, dropped={1}",threw,invalid.DroppedSamples);
#if BASELINE
 if(!threw)return 3;
#else
 if(threw||invalid.DroppedSamples!=1||invalid.TotalHits!=0)return 3;var m=new PersistenceMap(4,4,-1,1);m.AddWindow(new[]{double.PositiveInfinity,0.0,-1.0,1.0});if(m.DroppedSamples!=1||m.TotalHits!=3)return 4;try{m.AddWindow(new[]{0.0,0.0},1);return 5;}catch(ArgumentOutOfRangeException){}
#endif
 return 0;}}
'''
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-persistence-map-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
