#!/usr/bin/env python3
"""Extracted Eye handler and unified I/O, fake dialog and partial Framework JSON model; not WPF."""
import argparse,json,os,subprocess,tempfile,sys,shutil
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for f in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+f,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/EyeJitterWindow.xaml.cs'
s=subprocess.check_output(['git','show','0892da5:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig');rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
if not a.baseline:
 ms=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs').read_text(encoding='utf-8-sig');assert ms.count('DirectAnalysisIntegrity.CopyVolts(aCh)')==2
with tempfile.TemporaryDirectory(prefix='scope-eye-file-volts-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'Handler.cs').write_text('using System;using System.Globalization;using Enf.OcsFFT.Core.Capture;partial class Harness {\n'+extract_method(s,'private void OnOpenCapture(')+'\n}')
 (out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 subprocess.run([a.dotnet,a.csc,'-nologo','-nostdlib+','-target:library','-out:'+str(out/'System.Web.Extensions.dll')]+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(ROOT/'tools/ReportedSelfTestProbe/FrameworkReaderModel.cs')],env=env,check=True)
 cmd=[a.dotnet,a.csc,'-nologo','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]
 if a.baseline:cmd.append('-define:BASELINE')
 cmd+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'Handler.cs'),str(ROOT/'tools/ScopeEyeFileVoltageProbe/Program.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll'),d],env=env,check=True)
