#!/usr/bin/env python3
"""AUTO pull branch + real device/staging rings with a fake device, not WPF or board."""
import argparse, json, os, shutil, subprocess, sys, tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for flag in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+flag,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
src=subprocess.check_output(['git','show','6346345:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
sweep=extract_method(src,'private void AutoSweep()');helper=extract_method(src,'private static double[] PullAutoRawSegment(')
if a.baseline:
    assert 'else chunk = _sources[ch].Generate(n);' in sweep
    branch='return source.Generate(n);'
    wire_methods=''
    wire_observe=''
    assert '.MarkDiscontinuity()' not in sweep
else:
    assert 'double[] chunk = PullAutoRawSegment(_sources[ch],' in sweep
    assert '_decimFactor > 1 ? AutoRawRequestCount(n, _decimFactor) : n' in sweep
    branch='long wireStart; return PullAutoRawSegment(source,n,out wireStart);'
    wire_methods=extract_method(src,'private void ObserveAutoWireChunk(')+'\n'+extract_method(src,'internal static bool AutoWireCarryBreak(')
    wire_observe='ObserveAutoWireChunk(0,start,count);'
    assert sweep.index('ObserveAutoWireChunk(ch, wireStart, chunk.Length)') < sweep.index('chunk = _decimators[ch].Process(chunk, _decimFactor)')
    assert 'AppendDeepChunk(ch, chunk, _autoDeepSeamPending[ch]);' in sweep
wrapper='''using System; using Enf.OcsFFT.Core.Signals; using Enf.OcsFFT.Core.Devices;
public static class AutoHarness {
HELPER
public static double[] Read(ISampleSource source,int n) { BRANCH }
}
public class FakeDecimator {public int Clears; public void ClearCarry(){Clears++;}}
public class AutoWireHarness {
    private long[] _autoWireEnd={-1}; private bool[] _autoDeepSeamPending={false};
    private FakeDecimator[] _decimators={new FakeDecimator()};
    private RunningMeasurements[] _measurements={new RunningMeasurements()};
    public RunningMeasurements Meter {get{return _measurements[0];}}
    public bool Pending {get{return _autoDeepSeamPending[0];}}
    public int Clears {get{return _decimators[0].Clears;}}
    public void Observe(long start,int count) { WIRE_OBSERVE }
    public void Consume(){_autoDeepSeamPending[0]=false;}
WIRE_METHODS
}'''.replace('HELPER',helper).replace('BRANCH',branch).replace('WIRE_METHODS',wire_methods).replace('WIRE_OBSERVE',wire_observe)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-auto-segment-') as d:
    out=Path(d);(out/'Harness.cs').write_text(wrapper);shutil.copyfile(core,out/core.name)
    (out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
    cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]
    if a.baseline:cmd.append('-define:BASELINE')
    cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Harness.cs'),str(ROOT/'tools/ScopeAutoSegmentProbe/Program.cs')]
    subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
