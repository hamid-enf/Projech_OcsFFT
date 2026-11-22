#!/usr/bin/env python3
"""Real ScopeTapHub synthetic feeds and Eye UI wiring checks; no WPF/device."""
import argparse,json,os,shutil,subprocess,tempfile,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
path='OcsFFT_Solution/src/OcsFFT.App/Views/EyeJitterWindow.xaml.cs'
s=subprocess.check_output(['git','show','4b9b61e:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
if a.baseline:
 assert 'ScopeTapHub.Subscribe()' not in s and '.SnapshotLatest(buf)' in s and 'Math.Min(ScopeTapHub.Channels.Length - 1, ChannelLaneCombo.SelectedIndex)' in s
 channel='public static class EyeChannel {}'
else:
 assert 'if (_liveTap == null) _liveTap = ScopeTapHub.Subscribe();' in s and 'else ReleaseLiveTap();' in s and 'Closed += delegate { ReleaseLiveTap(); };' in s
 assert '.SnapshotLatestForMeasurement(buf, hdr, out endWritten)' in s and 'ReferenceEquals(hdr, ScopeTapHub.Current)' in s and 'subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch' in s
 assert 'ch < ScopeTapHub.Channels.Length; ch++' in s and 'ResolveEyeTapChannel(ChannelLaneCombo == null ? -1' in s
 channel='public static class EyeChannel {public static int Resolve(int i,int n){return ResolveEyeTapChannel(i,n);}'+extract_method(s,'internal static int ResolveEyeTapChannel(')+'}'
scope=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig');assert 'requireRunning && producer != null && ScopeTapHub.HasSubscribers' in scope
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-eye-tap-') as d:
 out=Path(d);(out/'EyeChannel.cs').write_text(channel);shutil.copyfile(core,out/core.name);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs'),str(ROOT/'tools/ScopeEyeTapProbe/Program.cs'),str(out/'EyeChannel.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
