#!/usr/bin/env python3
"""Execute existing TriggerCouplingTests unchanged with actual trigger sources and simple test sink."""
import argparse,os,subprocess,tempfile,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');a=p.parse_args();base=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals';t=(ROOT/'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs').read_text(encoding='utf-8-sig');tests=extract_method(t,'internal static class TriggerCouplingTests');stream=extract_method((base/'AdvancedTrigger.cs').read_text(encoding='utf-8-sig'),'public sealed class EdgeStreamTrigger : IStreamTrigger');rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-existing-trigger-') as d:
 out=Path(d);(out/'Stream.cs').write_text('using System;namespace Enf.OcsFFT.Core.Signals { public interface IStreamTrigger {long Feed(long index,double sample);void Reset();} public static class ScopeChannel {public const double AcCornerHz=10;}\n'+stream+'\n}');(out/'Tests.cs').write_text('using System;using System.Globalization;using Enf.OcsFFT.Core.Signals;\nclass SelfTest {public static int failures; public static void Section(string s) {Console.WriteLine(s);} public static void Check(bool v,string s,string detail=null){Console.WriteLine((v?"PASS ":"FAIL ")+s+(detail==null?"":" "+detail));if(!v)failures++;}}\n'+tests+'\nclass Program {static int Main(){TriggerCouplingTests.Run();return SelfTest.failures==0?0:1;}}');(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(base/'EdgeTrigger.cs'),str(out/'Stream.cs'),str(out/'Tests.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
