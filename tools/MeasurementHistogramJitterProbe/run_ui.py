#!/usr/bin/env python3
"""Compile real Measurement display methods with fake controls and fresh product Core."""
import argparse,json,shutil,subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
def extract(src,signature):
 start=src.index(signature);begin=src.index('{',start);depth=0
 for i in range(begin,len(src)):
  if src[i]=='{':depth+=1
  elif src[i]=='}':
   depth-=1
   if depth==0:return src[start:i+1]
 raise ValueError('unclosed '+signature)
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for k in ('dotnet','csc','refs','core-dir','out'):p.add_argument('--'+k,type=Path,required=True)
 p.add_argument('--source',type=Path)
 p.add_argument('--histogram-only',action='store_true',help='run old-version histogram baseline without new jitter method')
 a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll'
 if out==ROOT or ROOT in out.parents or out.exists():p.error('out must be new and outside checkout')
 if not core.is_file():p.error('compile current Core first')
 src=(a.source or ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs').read_text(encoding='utf-8-sig')
 signatures=('private void UpdateHistograms(', 'private static string FormatVolts(', 'private static string FormatSeconds(') + (() if a.histogram_only else ('private static string FormatJitterSummary(',))
 template=(Path(__file__).parent/'UiHarness.cs').read_text()
 if a.histogram_only:
  template=template.replace(' public static string Jitter(IeeePulseReport r){return FormatJitterSummary(r);}', '')
  start=template.index('  var r=new IeeePulseReport{TieRmsSeconds=');end=template.index('  Console.WriteLine(',start)
  template=template[:start]+template[end:]
 out.mkdir(parents=True)
 gen=out/'Handlers.cs';gen.write_text(template.replace('// INSERT_REAL_METHODS','\n'.join(extract(src,n) for n in signatures)))
 exe=out/'MeasurementHistogramUiProbe.dll';refs=['-r:'+str(a.refs/(n+'.dll')) for n in ('mscorlib','System','System.Core')]
 subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-warnaserror+','-target:exe','-out:'+str(exe),'-r:'+str(core),str(gen)]+refs,check=True,cwd=ROOT)
 shutil.copyfile(core,out/core.name);(out/'MeasurementHistogramUiProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}})+'\n')
 return subprocess.run([str(a.dotnet),str(exe)],cwd=ROOT).returncode
if __name__=='__main__':raise SystemExit(main())
