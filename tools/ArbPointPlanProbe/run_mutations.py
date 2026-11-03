#!/usr/bin/env python3
"""Compile isolated Core or UI mutants; require named behavioral failures."""
import argparse,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent; POINT=ROOT/'tools/PointWaveIntegrityProbe'
CORE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals';APP=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs'
CASES=(
 ('fallback-linear','PointWave.cs', 'case PointInterpolation.MonotoneCubic:', 'case (PointInterpolation)99:', 'uneven-spacing PCHIP agrees with independent exact fractions'),
 ('zero-start-slope','PointWave.cs', 'slopes[0] = EndpointSlope(h[0], h[1], d[0], d[1]);', 'slopes[0] = 0.0;', 'collinear nonzero slopes remain a straight line rather than flat anchors'),
 ('zero-interior-slopes','PointWave.cs', '                if (double.IsInfinity(slopes[i]))', '                slopes[i] = 0.0;\n                if (double.IsInfinity(slopes[i]))', 'collinear nonzero slopes remain a straight line rather than flat anchors'),
 ('wrong-spacing','PointWave.cs', 'double w1 = 2.0 * h[i] + h[i - 1], w2 = h[i] + 2.0 * h[i - 1];', 'double w1 = h[i] + 2.0 * h[i - 1], w2 = 2.0 * h[i] + h[i - 1];', 'uneven-spacing PCHIP agrees with independent exact fractions'),
 ('trust-nonfinite','PointWave.cs', 'if (double.IsNaN(points[i].Value) || double.IsInfinity(points[i].Value))', 'if (false)', 'nonfinite and overflowing derivatives are refused rather than invented'),
 ('slope-at-extremum','PointWave.cs', 'if (left == 0.0 || right == 0.0 || Math.Sign(left) != Math.Sign(right)) continue;', 'if (left == 0.0 || right == 0.0 || Math.Sign(left) != Math.Sign(right)) { slopes[i] = left; continue; }', 'extremum has a zero PCHIP tangent from both sides'),
)
UI=(
 ('no-calibration','private void OnHardwarePlan(', 'loop = activeCal.CompensateDacTable(_editingB ? 1 : 0, loop);', 'loop = activeCal.CompensateDacTable(7, loop);', 'A preview uses A calibration before encoding'),
 ('wrong-channel','private void OnHardwarePlan(', 'CompensateDacTable(_editingB ? 1 : 0, loop)', 'CompensateDacTable(0, loop)', 'B preview uses B calibration and 10-bit code oracle'),
 ('shift-claim','private void OnHardwarePlan(', 'bool dcShiftEnabled = DcShiftBox == null || DcShiftBox.IsChecked == true;', 'bool dcShiftEnabled = true;', 'shift OFF is not claimed to be centered'),
 ('wrong-interpolation','private PointInterpolation SelectedInterpolation(', 'case 3: return PointInterpolation.MonotoneCubic;', 'case 3: return PointInterpolation.Linear;', 'editor routes optional monotone cubic to actual builder'),
 ('no-seam-warning','private void OnBuildFromPoints(', 'Loop warning: unequal first/last samples produce a wrap jump when repeated;', 'Repeated samples;', 'unequal endpoints explicitly warn of loop wrap jump'),
 ('false-measurement','private void OnHardwarePlan(', 'plan preview, not a pin measurement:', 'the pin does EXACTLY this:', 'plan is clearly not a measured pin waveform'),
 ('hide-nonfinite-range','private static string BuildAuthoredRangeNote(', '{ nonfinite++; continue; }', '{ continue; }', 'authored range explicitly counts nonfinite samples'),
)
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for f in ('dotnet','csc','refs','core-dir','out'):p.add_argument('--'+f,type=Path,required=True)
 a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve();rsp=core/'OcsFFT.Core.rsp';dll=core/'Enf.OcsFFT.Core.dll'
 if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
 if not rsp.is_file() or not dll.is_file():p.error('current Core and response file required')
 response=rsp.read_text();out.mkdir(parents=True)
 def run(case):
  name,file,old,new,witness=case;text=(CORE/file).read_text(encoding='utf-8-sig')
  if text.count(old)!=1:raise RuntimeError(name+': ambiguous anchor')
  sub=out/name;sub.mkdir();mut=sub/file;mut.write_text(text.replace(old,new,1),encoding='utf-8-sig');target=sub/dll.name
  oldsrc='"'+str(CORE/file)+'"';oldout='"'+str(dll)+'"'
  if response.count(oldsrc)!=1 or response.count(oldout)!=1:raise RuntimeError(name+': stale response')
  r=sub/'core.rsp';r.write_text(response.replace(oldsrc,'"'+str(mut)+'"',1).replace(oldout,'"'+str(target)+'"',1))
  build=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(r)],cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'build.log').write_text(build.stdout+build.stderr)
  if build.returncode or not target.is_file():raise RuntimeError(name+': mutant did not compile')
  cmd=[sys.executable,str(POINT/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),'--refs',str(a.refs),'--core-dir',str(sub),'--out',str(sub/'test')]
  res=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=120);(sub/'result.log').write_text(res.stdout+res.stderr)
  if res.returncode!=1 or '[FAIL] '+witness not in res.stdout:raise RuntimeError(name+': missing named failure, exit '+str(res.returncode)+'\n'+res.stdout+res.stderr)
  return name
 with ThreadPoolExecutor(max_workers=2) as pool:found=list(pool.map(run,CASES))
 for name in found:print('CAUGHT CORE:',name,flush=True)
 text=APP.read_text(encoding='utf-8-sig')
 for name,marker,old,new,witness in UI:
  start=text.index(marker);end=text.find('\n        private ',start+len(marker));part=text[start:end if end!=-1 else len(text)]
  if part.count(old)!=1:raise RuntimeError(name+': ambiguous UI anchor')
  mutant=text[:start]+part.replace(old,new,1)+text[start+len(part):];sub=out/name;sub.mkdir();path=sub/'ui.cs';path.write_text(mutant)
  cmd=[sys.executable,str(HERE/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),'--refs',str(a.refs),'--core-dir',str(core),'--source',str(path),'--out',str(sub/'test')]
  res=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=120);(sub/'result.log').write_text(res.stdout+res.stderr)
  if res.returncode!=1 or '[FAIL] '+witness not in res.stdout:raise RuntimeError(name+': missing named UI failure, exit '+str(res.returncode)+'\n'+res.stdout+res.stderr)
  print('CAUGHT UI:',name,flush=True)
 print('POINT/PLAN MUTATIONS: %d/%d caught, compiled named failures (synthetic)'%(len(CASES)+len(UI),len(CASES)+len(UI)))
 return 0
if __name__=='__main__':
 try:raise SystemExit(main())
 except (OSError,RuntimeError,subprocess.SubprocessError) as e:print('ERROR:',e,file=sys.stderr);raise SystemExit(2)
