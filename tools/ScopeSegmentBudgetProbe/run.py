#!/usr/bin/env python3
"""Exercise real segmented collector and extracted App admission predicate; no WPF/device or large allocations."""
import argparse,json,os,shutil,subprocess,sys,tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
s=subprocess.check_output(['git','show','4b9b61e:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
run=extract_method(s,'private bool RunSegmentedCapture(');loop=extract_method(s,'private void TriggerLoop(')
assert 'new SegmentedCollector(trigger, pre, post, _segmentCount, 0, 0)' in run
if a.baseline:assert 'SegmentedPayloadRefusal(' not in run; wrapper='public static class Harness {}'
else:
 f=extract_method(s,'internal static string SegmentedPayloadRefusal(')
 assert run.index('RefreshTriggerWindow();')<run.index('SegmentedPayloadRefusal(')<run.index('new SegmentedCollector(')
 assert 'throw new InvalidOperationException(payloadRefusal);' in run and 'Triggered acquisition failed: ' in loop and 'TriggerLoopTail(generation, faulted);' in loop
 wrapper='using System; public static class Harness {public static string Refusal(int p,int q,int n,int c){return SegmentedPayloadRefusal(p,q,n,c);}'+f+'}'
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-segment-budget-') as d:
 out=Path(d);(out/'Harness.cs').write_text(wrapper);shutil.copyfile(core,out/core.name);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Harness.cs'),str(ROOT/'tools/ScopeSegmentBudgetProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
