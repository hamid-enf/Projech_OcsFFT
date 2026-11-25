#!/usr/bin/env python3
"""Compile the actual App rate-propagation method in a small non-WPF harness."""
import argparse,json,shutil,subprocess,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]; HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for flag in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+flag,type=Path,required=True)
p.add_argument('--app-source',type=Path)
a=p.parse_args();out=a.out.resolve();rt=a.runtime_dir.resolve();core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll'
if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
if not core.is_file() or not (rt/'System.Private.CoreLib.dll').is_file():p.error('Core DLL and runtime required')
out.mkdir(parents=True)
source=(a.app_source or ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs').read_text(encoding='utf-8-sig')
method=extract_method(source,'private static void PropagateChannelSampleRate(')
template=(HERE/'AppRateProgram.cs').read_text();marker='// ACTUAL_APP_RATE_METHOD'
if template.count(marker)!=1:raise RuntimeError('missing template marker')
harness=out/'Program.cs';harness.write_text(template.replace(marker,method));dll=out/'AppNoiseRateProbe.dll'
refs=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]
subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-warnaserror+',
 '-target:exe','-out:'+str(dll),'-r:'+str(core)]+refs+[str(harness)],cwd=ROOT,check=True)
shutil.copyfile(core,out/core.name)
(out/'AppNoiseRateProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1',
 'framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
raise SystemExit(subprocess.run([str(a.dotnet),str(dll)],cwd=out,timeout=120).returncode)
