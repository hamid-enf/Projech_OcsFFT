#!/usr/bin/env python3
"""Compile extracted triggered front-end and real Core against synthetic capture; not WPF/device."""
import argparse,json,os,shutil,subprocess,sys,tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for flag in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+flag,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
src=subprocess.check_output(['git','show','710ba16:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
apply=extract_method(src,'private ChannelFrontEndState[] ApplyChannelFrontEnd(')
prime=extract_method(src,'private static double EstimateTriggeredAcPrimeBaseline(')
collect=extract_method(src,'private bool CollectTriggeredWindows(')
segment=extract_method(src,'private void PushSegmentHistory(')
if a.baseline:
    assert 'TriggeredDecimation.DecimateResult(result, capDecim)' in collect and 'ApplyChannelFrontEnd(captured, out capturedSubscriptionEpoch)' in collect
    call='ApplyChannelFrontEnd(result,out epoch)'
else:
    assert 'ApplyChannelFrontEnd(captured, capDecim, out capturedSubscriptionEpoch)' in collect
    assert 'ApplyChannelFrontEnd(new TriggeredCaptureResult { Windows = windows }, 1, out capturedSubscriptionEpoch)' in segment
    call='ApplyChannelFrontEnd(result,factor,out epoch)'
wrapper='''using System; using Enf.OcsFFT.Core.Signals;
public static class ScopeTapHub {public static bool HasSubscribers=true;public static long MsoSubscriptionEpoch=1;}
public class FrontEndHarness {
 private ScopeChannel[] _chanCfg; private ISampleSource[] _sources;
 public FrontEndHarness(ScopeChannel ch,ISampleSource source){_chanCfg=new[]{ch};_sources=new[]{source};}
 public ChannelFrontEndState[] Process(TriggeredCaptureResult result,int factor) {long epoch; return CALL;}
 public static double Baseline(double[] data){return EstimateTriggeredAcPrimeBaseline(data);}
APPLY
PRIME
}'''.replace('CALL',call).replace('APPLY',apply).replace('PRIME',prime)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-trigger-clock-') as d:
    out=Path(d);(out/'Harness.cs').write_text(wrapper);shutil.copyfile(core,out/core.name)
    (out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
    cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]
    if a.baseline:cmd.append('-define:BASELINE')
    cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Harness.cs'),str(ROOT/'tools/ScopeTriggeredClockProbe/Program.cs')]
    subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
