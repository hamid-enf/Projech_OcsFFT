#!/usr/bin/env python3
"""Validate session owner transition from extracted helper and actual load order; fake UI."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';s=subprocess.check_output(['git','show','53c1270:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig');on=extract_method(s,'private void OnOpenSession(')
assert 'if (mostRecent != null)' in on and 'LoadHistoryEntry(mostRecent);' in on
if a.baseline:
 assert 'PrepareSessionOwner();' not in on
 method='';prepare=''
else:
 assert on.index('sessionMaps.Add(MapSessionChannels(capture));') < on.index('PrepareSessionOwner();') < on.index('ApplySessionConfig(document.Config);')
 method=extract_method(s,'private void PrepareSessionOwner()');prepare='PrepareSessionOwner();'
code=r'''using System;class Meter{public int Count=10;public void Reset(){Count=0;}}class Chart{public bool line=true;public void ClearAll(){line=false;}}class H{public string _maskOverlaySignature="";public object _loadedCapture=new object();public Chart ScopeChart=new Chart();public Meter[] _measurements={new Meter()};public double[][] _deepWindow={new[]{1.0,2}};public double _lastWindowT0=-1,_lastWindowSpanSeconds=2;public string _lastTriggerStatus="FILE";void BeginLiveView(){_loadedCapture=null;}void ResetDisplayBuffers(){_deepWindow[0]=null;}public void OpenEmpty(){/*PREPARE*/}/*METHOD*/}
class P{static int Main(){var h=new H();h.OpenEmpty();Console.WriteLine("open empty session over file: file owner={0}, old trace={1}, meter count={2}",h._loadedCapture!=null,h.ScopeChart.line,h._measurements[0].Count);
#if BASELINE
 if(h._loadedCapture==null||!h.ScopeChart.line||h._measurements[0].Count!=10)return 1;
#else
 if(h._loadedCapture!=null||h.ScopeChart.line||h._measurements[0].Count!=0||h._deepWindow[0]!=null||h._lastWindowSpanSeconds!=0)return 1;
#endif
 return 0;}}
'''.replace('/*METHOD*/',method).replace('/*PREPARE*/',prepare)
rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-session-owner-') as d:
 out=Path(d);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
