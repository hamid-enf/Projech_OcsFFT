#!/usr/bin/env python3
"""Compile targeted UI handler mutants; setup/compiler errors do not count."""
import argparse,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'
CASES=(
 ('no-stop','''                StopPlay();
                UpdateStatus("source stopped: "''','''                /* no stop */
                UpdateStatus("source stopped: "''','partial exception stops without returning output'),
 ('partial-output-exposed','''            catch (Exception ex)
            {
                chunk = null;
                StopPlay();
                UpdateStatus("source stopped: "''','''            catch (Exception ex)
            {
                chunk = new double[1];
                StopPlay();
                UpdateStatus("source stopped: "''','partial exception stops without returning output'),
 ('null-allowed','if (chunk == null || chunk.Length > requested)','if (chunk != null && chunk.Length > requested)','null block stops without returning output'),
 ('oversize-allowed','if (chunk == null || chunk.Length > requested)','if (chunk == null)','oversized block stops without returning output'),
 ('false-certainty','Output from the failed call was not returned; the unseen source tail is unknown.','Output from the failed call was not returned; all source samples were preserved.','partial exception stops without returning output'),
)
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for flag in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+flag,type=Path,required=True)
 a=p.parse_args();out=a.out.resolve();text=UI.read_text(encoding='utf-8-sig')
 if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
 out.mkdir(parents=True)
 def run(case):
  name,old,new,expected=case
  if text.count(old)!=1:raise RuntimeError(name+': missing/ambiguous anchor')
  sub=out/name;sub.mkdir();src=sub/UI.name;src.write_text(text.replace(old,new,1))
  proc=subprocess.run([sys.executable,str(HERE/'run_ui.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
     '--runtime-dir',str(a.runtime_dir),'--core-dir',str(a.core_dir),'--out',str(sub/'test'),'--ui-source',str(src)],
     cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'result.log').write_text(proc.stdout+proc.stderr)
  if proc.returncode!=1 or '[FAIL] '+expected not in proc.stdout:raise RuntimeError(name+': expected behavioral failure missing (setup is not a kill)')
  return name
 with ThreadPoolExecutor(max_workers=2) as pool:found=list(pool.map(run,CASES))
 for name in found:print('CAUGHT: '+name)
 print('SEQUENCE UI MUTATIONS: {0}/{0} caught (fake controls)'.format(len(found)))
if __name__=='__main__':main()
