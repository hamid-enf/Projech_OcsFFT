#!/usr/bin/env python3
"""Compile isolated Core mutations and run UI mutants; require named failures."""
import argparse,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
CORE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Capture/ProtocolMatcher.cs'
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs'
PREFIX='''                    int after = i + 2;
                    if (after >= hex.Length || !IsHex(hex[after])
                        || (hex[after] == '0' && after + 1 < hex.Length
                            && (hex[after + 1] == 'x' || hex[after + 1] == 'X')))
                        throw new InvalidHexPrefixException();
                    i = after;'''
NESTED='''                        || (hex[after] == '0' && after + 1 < hex.Length
                            && (hex[after + 1] == 'x' || hex[after + 1] == 'X'))'''
END='if (value.HasValue && !HasUsableByteEnd(entry)) value = null;'
CORE_CASES=(
 ('bare-prefix',PREFIX,'                    i += 2;','malformed hex patterns never silently shorten or trigger',0),
 ('nested-prefix',NESTED,'','malformed hex patterns never silently shorten or trigger',0),
 ('legacy-invalid-end',END,'/* simulated regression */','NaN byte is not searchable legacy',0),
 ('scoped-invalid-end',END,'/* simulated regression */','NaN byte is not searchable scoped',1),
 ('open-infinite-end','!double.IsNaN(end) && !double.IsInfinity(end) && end >= entry.TimeSeconds',
  '!double.IsNaN(end) && end >= entry.TimeSeconds','+Infinity byte is not searchable legacy',0),
 ('backward-end','!double.IsNaN(end) && !double.IsInfinity(end) && end >= entry.TimeSeconds',
  '!double.IsNaN(end) && !double.IsInfinity(end)','end-before-start byte is not searchable legacy',0),
 ('reject-point','if (!entry.EndSeconds.HasValue) return true;','if (!entry.EndSeconds.HasValue) return false;',
  'point and finite zero-width events remain searchable legacy',0),
)
UI_CASES=(
 ('ui-stale-matches','''                    _patternMatches.Clear();
                    _patternMatchIndex = -1;
                    SearchStatus.Text = "bad hex pattern: "''','''                    _patternMatchIndex = -1;
                    SearchStatus.Text = "bad hex pattern: "''','dangling hex prefix reports bad hex and clears old matches'),
 ('ui-stale-index','''                    _patternMatches.Clear();
                    _patternMatchIndex = -1;
                    SearchStatus.Text = "bad hex pattern: "''','''                    _patternMatches.Clear();
                    SearchStatus.Text = "bad hex pattern: "''','dangling hex prefix reports bad hex and clears old matches'),
 ('ui-no-error','SearchStatus.Text = "bad hex pattern: " + parseError.Message;',
  'SearchStatus.Text = "0 matches";','dangling hex prefix reports bad hex and clears old matches'),
 ('ui-literal-regression','parseError is ProtocolPattern.InvalidHexPrefixException && IsHexLikeSearch(text)',
  'parseError is ProtocolPattern.InvalidHexPrefixException','historical printable non-hex literal fallback remains searchable'),
)
def replace_nth(s,old,new,n,name):
 chunks=s.split(old)
 if len(chunks)<=n+1 or (n==0 and len(chunks)!=2 and old!=END):raise RuntimeError(name+': missing/ambiguous anchor')
 return old.join(chunks[:n+1])+new+old.join(chunks[n+1:])
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for f in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+f,type=Path,required=True)
 a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve();rsp=core/'OcsFFT.Core.rsp';dll=core/'Enf.OcsFFT.Core.dll'
 if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
 if not rsp.is_file() or not dll.is_file():p.error('current Core response file required')
 response=rsp.read_text();text=CORE.read_text(encoding='utf-8-sig');ui=UI.read_text(encoding='utf-8-sig');out.mkdir(parents=True)
 def command(folder):return [sys.executable,str(HERE/folder),'--dotnet',str(a.dotnet),'--csc',str(a.csc),'--runtime-dir',str(a.runtime_dir)]
 def core_run(case):
  name,old,new,expected,n=case;mut=replace_nth(text,old,new,n,name);sub=out/name;sub.mkdir();src=sub/CORE.name;src.write_text(mut,encoding='utf-8-sig')
  srcanchor='"'+str(CORE)+'"';dstanchor='"'+str(dll)+'"';target=sub/dll.name
  if response.count(srcanchor)!=1 or response.count(dstanchor)!=1:raise RuntimeError(name+': stale response')
  (sub/'core.rsp').write_text(response.replace(srcanchor,'"'+str(src)+'"',1).replace(dstanchor,'"'+str(target)+'"',1))
  build=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(sub/'core.rsp')],cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'build.log').write_text(build.stdout+build.stderr)
  if build.returncode or not target.is_file():raise RuntimeError(name+': compile failed, not a killed mutant')
  test=subprocess.run(command('run_linux.py')+['--core-dir',str(sub),'--out',str(sub/'test')],cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'result.log').write_text(test.stdout+test.stderr)
  if test.returncode!=1 or '[FAIL] '+expected not in test.stdout:raise RuntimeError(name+': expected assertion not observed')
  return name
 def ui_run(case):
  name,old,new,expected=case;mut=replace_nth(ui,old,new,0,name);sub=out/name;sub.mkdir();src=sub/UI.name;src.write_text(mut,encoding='utf-8-sig')
  test=subprocess.run(command('run_ui.py')+['--core-dir',str(core),'--app-source',str(src),'--out',str(sub/'test')],cwd=ROOT,capture_output=True,text=True,timeout=120)
  (sub/'result.log').write_text(test.stdout+test.stderr)
  if test.returncode!=1 or '[FAIL] '+expected not in test.stdout:raise RuntimeError(name+': expected assertion not observed; compile failures do not count')
  return name
 with ThreadPoolExecutor(max_workers=2) as pool:
  jobs=[pool.submit(core_run,c) for c in CORE_CASES]+[pool.submit(ui_run,c) for c in UI_CASES]
  found=[j.result() for j in jobs]
 for n in found:print('CAUGHT: '+n)
 print('PATTERN SAFETY MUTATIONS: {0}/{0} caught (synthetic only)'.format(len(found)))
if __name__=='__main__':main()
