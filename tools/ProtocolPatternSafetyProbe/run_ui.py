#!/usr/bin/env python3
"""Run extracted LA FindPattern with fake controls and real Core matcher."""
import argparse,json,shutil,subprocess,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for f in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+f,type=Path,required=True)
 p.add_argument('--app-source',type=Path,help='isolated old or mutated UI source')
 a=p.parse_args();out=a.out.resolve();rt=a.runtime_dir.resolve();core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll'
 if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
 if not core.is_file() or not (rt/'System.Private.CoreLib.dll').is_file():p.error('compile Core and provide runtime')
 source=(a.app_source or ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs').read_text(encoding='utf-8-sig')
 method=extract_method(source,'private void FindPattern()')
 helper=extract_method(source,'private static bool IsHexLikeSearch(') if 'private static bool IsHexLikeSearch(' in source else 'private static bool IsHexLikeSearch(string text) { return false; }'
 template=(HERE/'UiHarness.cs').read_text()
 if template.count('// INSERT_METHOD')!=1 or template.count('// INSERT_HELPER')!=1:raise ValueError('missing insertion marker')
 out.mkdir(parents=True);src=out/'ActualSearch.cs';src.write_text(template.replace('// INSERT_METHOD',method).replace('// INSERT_HELPER',helper));dll=out/'SearchUi.dll'
 refs=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]
 subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-warnaserror+',
                 '-target:exe','-out:'+str(dll),'-r:'+str(core)]+refs+[str(src)],cwd=ROOT,check=True)
 shutil.copyfile(core,out/core.name)
 (out/'SearchUi.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
 return subprocess.run([str(a.dotnet),str(dll)],cwd=out,timeout=60).returncode
if __name__=='__main__':raise SystemExit(main())
