#!/usr/bin/env python3
"""Compile isolated Core or UI mutants; require named behavioral failures."""
import argparse,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
CORE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Capture'
APP=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs'
CASES=(
 ('csv-missing-metadata','LogicCsvExport.cs','if (seams.Length > 0)','if (false)','CSV records sorted unique seam indices and unknown duration'),
 ('csv-no-seam-row','LogicCsvExport.cs','if (here == previous && !isSeam) continue;','if (here == previous) continue;','CSV emits segment start even when selected value is unchanged'),
 ('csv-nanosecond-rounding','LogicCsvExport.cs','capture.SampleRateHz > 1e9 ? "R" : "0.#########"','"0.#########"','high-rate CSV timestamps remain distinct and precise'),
 ('vcd-missing-metadata','VcdExport.cs','if (seams.Length > 0)','if (false)','VCD records seams and unknown duration in comments'),
 ('vcd-fabricate-level','VcdExport.cs',"writer.Write('x');","writer.Write('0');",'VCD displays unknown between segments, restores actual sample states'),
 ('vcd-overwrite-last-sample','VcdExport.cs','long unknownAt = Timestamp(s - 1, timing) + 1;','long unknownAt = Timestamp(s - 1, timing);','VCD displays unknown between segments, restores actual sample states'),
 ('vcd-allow-subtick','VcdExport.cs','period < (hasSeams ? 2e-12 : 1e-12)','period < (hasSeams ? 2e-12 : 0.0)','unrepresentable or sub-picosecond timelines are explicitly refused'),
 ('vcd-cumulative-drift','VcdExport.cs','&& deviation < 1e-6 && deviation * (capture.SampleCount - 1) <= 0.25)','&& deviation < 1e-6)','near-integer timescale avoids cumulative drift beyond half a tick'),
 ('vcd-hide-approximation','VcdExport.cs','if (timing.ApproximateStep)','if (false)','short near-integer approximation is explicitly disclosed'),
 ('vcd-truncate-before-validation','VcdExport.cs','''            VcdTiming timing = TimingFor(capture, seams.Length > 0);
            ValidateGapIntervals(seams, timing);
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false), 64 * 1024))
            {
                WriteVcd(writer, capture, laneMask, seams, timing);
            }''','''            using (var writer = new StreamWriter(path, false, new UTF8Encoding(false), 64 * 1024))
            {
                VcdTiming timing = TimingFor(capture, seams.Length > 0);
                WriteVcd(writer, capture, laneMask, seams, timing);
            }''','timing refusal does not truncate an existing VCD file'),
 )
UI=(
 ('csv-lane-mask','private void OnExportRecordCsv(', 'bool[] csvMask = LaneVisibility();', 'bool[] csvMask = new bool[] { true, true };', 'CSV handler saves selected displayed lanes and gap indices'),
 ('csv-lose-disclosure','private void OnExportRecordCsv(', 'Known boundaries are comment indices', 'No boundaries in comments', 'CSV handler saves selected displayed lanes and gap indices'),
 ('vcd-lose-disclosure','private void OnExportVcd(', 'X marks unknown intervals', 'Every interval is known', 'VCD handler saves unknown intervals and warns compressed time'),
 ('vcd-hide-refusal','private void OnExportVcd(', 'MessageBox.Show(this, ex.Message, "Cannot save the VCD",\n                    MessageBoxButton.OK, MessageBoxImage.Warning);', 'System.Console.WriteLine(ex.Message);', 'VCD handler exposes a timing refusal without truncating the file'),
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
 print('LOGIC GAP EXPORT MUTATIONS: %d/%d caught, compiled named failures (synthetic)'%(len(CASES)+len(UI),len(CASES)+len(UI)))
 return 0
if __name__=='__main__':
 try:raise SystemExit(main())
 except (OSError,RuntimeError,subprocess.SubprocessError) as e:print('ERROR:',e,file=sys.stderr);raise SystemExit(2)
