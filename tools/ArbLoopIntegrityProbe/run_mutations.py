#!/usr/bin/env python3
"""Compile isolated Core or UI mutants; require named behavioral failures."""
import argparse,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
CORE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals';APP=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs'
CASES=(
 ('wrong-resample','ArbTableOps.cs','return LoopSeam.ResampleLoop(table, newLength);','return Resample(table, newLength);','periodic resample flows across the seam'),
 ('wrong-constant','ArbTableOps.cs','constant[i] = table[0];','constant[i] = 0;','periodic single sample is constant'),
 ('no-wrap-smooth','ArbTableOps.cs','return MathEngine.MovingAveragePeriodic(table, windowSamples);','return MathEngine.MovingAverage(table, windowSamples);','circular smoothing averages both sides of seam'),
 ('even-window','MathEngine.cs','int left = windowSamples / 2, right = windowSamples - 1 - left;','int left = (windowSamples - 1) / 2, right = windowSamples - 1 - left;','periodic even window has explicit left-half-sample convention'),
 ('lost-nan','MathEngine.cs','if (double.IsNaN(value)) { _nan += direction; return; }','if (double.IsNaN(value)) { return; }','NaN and +/- infinity contaminate only the actual nonperiodic windows'),
 ('no-compensation','MathEngine.cs','return (_sum + _correction) / count;','return _sum / count;','compensation recovers small values after a dominant value leaves'),
 ('extreme-overflow','MathEngine.cs','&& Math.Abs(samples[i]) > safeMagnitude)','&& Math.Abs(samples[i]) > double.PositiveInfinity)','finite overflow behavior recovers once large values leave'),
 ('shift-wrap','MathEngine.cs','int leaving = (int)(((long)i - left + n) % n);','int leaving = (int)(((long)i - left + n + 1) % n);','circular smoothing averages both sides of seam'),
)
UI=(
 ('ui-resample','private void OnOpResample(', 'bool periodic = BoundaryModeCombo == null || BoundaryModeCombo.SelectedIndex == 0;','bool periodic = false;','UI periodic resample selects wrap interpolation'),
 ('ui-smooth','private void OnSmooth(', 'bool periodic = BoundaryModeCombo == null || BoundaryModeCombo.SelectedIndex == 0;','bool periodic = false;','UI periodic smoothing wraps across seam'),
 ('ui-warning','private void OnOpResample(', 'At fixed sample rate, changing length changes the output period.','It changes a length.','UI warns loop length changes period at fixed sample rate'),
 ('ui-length','private void OnOpResample(', 'LengthBox.Text = Active.LengthText;', 'LengthBox.Text = "stale";', 'UI refreshes length and enables undo after resample'),
 ('ui-undo','private void OnOpResample(', '                bool periodic = BoundaryModeCombo', '                PushUndo("early");\n                bool periodic = BoundaryModeCombo','invalid length does not mutate table or undo history'),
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
  cmd=[sys.executable,str(HERE/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),'--refs',str(a.refs),'--core-dir',str(sub),'--out',str(sub/'test')]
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
  cmd=[sys.executable,str(HERE/'run_ui.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),'--refs',str(a.refs),'--core-dir',str(core),'--source',str(path),'--out',str(sub/'test')]
  res=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=120);(sub/'result.log').write_text(res.stdout+res.stderr)
  if res.returncode!=1 or '[FAIL] '+witness not in res.stdout:raise RuntimeError(name+': missing named UI failure, exit '+str(res.returncode)+'\n'+res.stdout+res.stderr)
  print('CAUGHT UI:',name,flush=True)
 print('ARB MUTATIONS: %d/%d caught, compiled named failures (synthetic)'%(len(CASES)+len(UI),len(CASES)+len(UI)))
 return 0
if __name__=='__main__':
 try:raise SystemExit(main())
 except (OSError,RuntimeError,subprocess.SubprocessError) as e:print('ERROR:',e,file=sys.stderr);raise SystemExit(2)
