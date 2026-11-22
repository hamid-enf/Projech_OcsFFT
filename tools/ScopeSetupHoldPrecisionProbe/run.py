#!/usr/bin/env python3
"""Real paired setup/hold engine, finite synthetic clocks; no WPF or hardware."""
import argparse,os,subprocess,tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');p.add_argument('--baseline-last',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.Core/Signals/SetupHoldTrigger.cs';s=subprocess.check_output(['git','show',('f75cdc1' if a.baseline else 'f000442')+':'+path],cwd=ROOT).decode('utf-8-sig') if (a.baseline or a.baseline_last) else (ROOT/path).read_text(encoding='utf-8-sig');rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
ui=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
assert 'new SetupHoldTrigger(fs, setup, hold, clkLevel, dataLevel, hyst, hyst, clkEdge)' in ui
assert '_setupHoldFeed = new SetupHoldFeed(new SetupHoldTrigger(' in ui
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-setup-hold-') as d:
 out=Path(d);(out/'Setup.cs').write_text(s);(out/'Stub.cs').write_text('namespace Enf.OcsFFT.Core.Signals {public enum TriggerEdge {Rising,Falling,Both} public interface IStreamTrigger {long Feed(long index,double sample);void Reset();}}');(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
 if a.baseline:cmd.append('-define:BASELINE')
 if a.baseline_last:cmd.append('-define:BASELINE_PREVIOUS')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Setup.cs'),str(out/'Stub.cs'),str(ROOT/'OcsFFT_Solution/src/OcsFFT.Core/NumericGuard.cs'),str(ROOT/'tools/ScopeSetupHoldPrecisionProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
