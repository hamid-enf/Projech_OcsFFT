#!/usr/bin/env python3
"""Run extracted Core cases against compiled real Core (not the full suite)."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');a=p.parse_args();rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
s=(ROOT/'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs').read_text(encoding='utf-8-sig')
cases='\n'.join(extract_method(s,'internal static class '+n) for n in ('S1CompletionTests','JitterAnalysisTests','SetupHoldTests','DisplayModeTests','DeepMeasureTests','MaskLibraryTests','MaskActionTests'))
header='using System;using System.Collections.Generic;using System.Globalization;using System.Linq;using System.Threading;using Enf.OcsFFT.Core;using Enf.OcsFFT.Core.Signals;using Enf.OcsFFT.Core.Capture;'
stub='''class SelfTest {public static int fail,pass;public static void Section(string s){Console.WriteLine(s);} public static void Check(bool ok,string name,string detail=null){if(ok)pass++;else{fail++;Console.WriteLine("FAIL "+name+" "+detail);}}public static void CheckThrows<T>(Action a,string name) where T:Exception{try{a();Check(false,name);}catch(T){Check(true,name);}}}'''
main='class Program{static int Main(){S1CompletionTests.Run();JitterAnalysisTests.Run();SetupHoldTests.Run();DisplayModeTests.Run();DeepMeasureTests.Run();MaskLibraryTests.Run();MaskActionTests.Run();Console.WriteLine("Existing cases: {0} passed, {1} failed",SelfTest.pass,SelfTest.fail);return SelfTest.fail==0?0:1;}}'
with tempfile.TemporaryDirectory(prefix='scope-existing-cases-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'Tests.cs').write_text(header+'\n'+stub+'\n'+cases+'\n'+main);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Tests.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
