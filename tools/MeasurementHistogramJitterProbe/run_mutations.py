#!/usr/bin/env python3
"""Compile isolated mutants and require named behavioral failures."""
import argparse,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
CORE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals'
APP=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs'
CASES=(
 ('bin-instead-of-sample-mean','MeasurementSuite.cs','histogram.SampleMean = low + sampleMean * span;', 'histogram.SampleMean = histogram.Mean;', 'sample moments use actual values, not bin centers'),
 ('bin-instead-of-sample-sigma','MeasurementSuite.cs','histogram.SamplePopulationStdDev = Math.Sqrt(Math.Max(0.0, sampleM2 / total)) * span;', 'histogram.SamplePopulationStdDev = histogram.StdDev;', 'sample moments use actual values, not bin centers'),
 ('sample-denominator','MeasurementSuite.cs','sampleM2 / total','sampleM2 / (total - 1)','sample moments use actual values, not bin centers'),
 ('flat-overflow','MeasurementSuite.cs','histogram.Mean = histogram.SampleMean = low;', 'histogram.Mean = low * total / total; histogram.SampleMean = low;', 'large flat values have finite bin and sample moments'),
 ('allow-overflow-span','MeasurementSuite.cs','double.IsInfinity(span) || width <= 0.0','width <= 0.0','unrepresentable bin ranges are explicitly refused'),
 ('allow-zero-bin-width','MeasurementSuite.cs','double.IsInfinity(span) || width <= 0.0','double.IsInfinity(span)','unrepresentable bin ranges are explicitly refused'),
 ('tie-residual-dof','IeeePulseMetrics.cs','Math.Sqrt(tieSq / (edgeK - 2))','Math.Sqrt(tieSq / edgeK)','OLS residual standard error uses K minus two degrees'),
 ('tie-rms-denominator','IeeePulseMetrics.cs','report.TieRmsSeconds = Math.Sqrt(tieSq / edgeK);','report.TieRmsSeconds = Math.Sqrt(tieSq / (edgeK - 1));','TIE RMS is OLS residual population over K edges'),
 ('period-denominator','IeeePulseMetrics.cs','Math.Sqrt(pVar / cycN)','Math.Sqrt(pVar / (cycN - 1))','period population and C2C difference RMS use their own counts'),
 ('c2c-denominator','IeeePulseMetrics.cs','Math.Sqrt(c2cSq / (cycN - 1))','Math.Sqrt(c2cSq / cycN)','period population and C2C difference RMS use their own counts'),
 ('undefined-ols-as-zero','IeeePulseMetrics.cs','TieResidualStdErrorSeconds = double.NaN,','TieResidualStdErrorSeconds = 0.0,','no OLS residual error for fewer than three edges'),
)
UI=(
 ('ui-bin-mean','_cachedVertHist.SampleMean','_cachedVertHist.Mean','vertical text uses sample population statistics and labels bin summaries','run_ui.py'),
 ('ui-bin-sigma','_cachedHorizHist.SamplePopulationStdDev','_cachedHorizHist.StdDev','horizontal text uses individual period population statistics','run_ui.py'),
 ('ui-jitter-label','OLS s (K-2 dof)','OLS s (K dof)','jitter summary distinguishes RMS, OLS degrees and period population','run_ui.py'),
 ('ui-jitter-value','FormatSeconds(r.TieResidualStdErrorSeconds)','FormatSeconds(r.TieRmsSeconds)','jitter summary distinguishes RMS, OLS degrees and period population','run_ui.py'),
 ('ui-wasted-deep','_refSamples = ResolveReferenceWave();','_refSamples = ResolveReferenceWave();\n            DeepMeasure.Analyze(_samples, _sampleRateHz);','render and DSP refresh use IEEE without unused DeepMeasure','../MeasurementStatsProbe/run_linux.py'),
)
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for f in ('dotnet','csc','refs','core-dir','out'):p.add_argument('--'+f,type=Path,required=True)
 a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve();rsp=core/'OcsFFT.Core.rsp';dll=core/'Enf.OcsFFT.Core.dll'
 if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
 if not rsp.is_file() or not dll.is_file():p.error('fresh Core and response file required')
 response=rsp.read_text();out.mkdir(parents=True)
 def run(case):
  name,file,old,new,witness=case;text=(CORE/file).read_text(encoding='utf-8-sig')
  if text.count(old)!=1:raise RuntimeError(name+': ambiguous anchor')
  sub=out/name;sub.mkdir();mut=sub/file;mut.write_text(text.replace(old,new,1),encoding='utf-8-sig');target=sub/dll.name
  src='"'+str(CORE/file)+'"';dest='"'+str(dll)+'"'
  if response.count(src)!=1 or response.count(dest)!=1:raise RuntimeError(name+': stale response')
  r=sub/'core.rsp';r.write_text(response.replace(src,'"'+str(mut)+'"',1).replace(dest,'"'+str(target)+'"',1))
  build=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(r)],cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'build.log').write_text(build.stdout+build.stderr)
  if build.returncode or not target.is_file():raise RuntimeError(name+': mutant did not compile\n'+build.stdout+build.stderr)
  cmd=[sys.executable,str(HERE/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),'--refs',str(a.refs),'--core-dir',str(sub),'--out',str(sub/'test')]
  res=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=120);(sub/'result.log').write_text(res.stdout+res.stderr)
  if res.returncode!=1 or '[FAIL] '+witness not in res.stdout:raise RuntimeError(name+': named failure missing; exit '+str(res.returncode)+'\n'+res.stdout+res.stderr)
  return name
 with ThreadPoolExecutor(max_workers=2) as pool:found=list(pool.map(run,CASES))
 for name in found:print('CAUGHT CORE:',name,flush=True)
 text=APP.read_text(encoding='utf-8-sig')
 for name,old,new,witness,script in UI:
  if text.count(old)!=1:raise RuntimeError(name+': ambiguous UI anchor')
  sub=out/name;sub.mkdir();mut=sub/'ui.cs';mut.write_text(text.replace(old,new,1),encoding='utf-8-sig')
  cmd=[sys.executable,str(HERE/script),'--dotnet',str(a.dotnet),'--csc',str(a.csc),'--refs',str(a.refs),'--core-dir',str(core),'--source',str(mut),'--out',str(sub/'test')]
  res=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=120);(sub/'result.log').write_text(res.stdout+res.stderr)
  if res.returncode!=1 or '[FAIL] '+witness not in res.stdout:raise RuntimeError(name+': named UI failure missing; exit '+str(res.returncode)+'\n'+res.stdout+res.stderr)
  print('CAUGHT UI:',name,flush=True)
 print('MEASUREMENT HISTOGRAM/JITTER MUTATIONS: %d/%d caught (compiled synthetic)'%(len(CASES)+len(UI),len(CASES)+len(UI)))
 return 0
if __name__=='__main__':
 try:raise SystemExit(main())
 except (OSError,RuntimeError,subprocess.SubprocessError) as e:print('ERROR:',e,file=sys.stderr);raise SystemExit(2)
