#!/usr/bin/env python3
"""Exercise actual battery numerical preflight without running its stages."""
import contextlib,importlib.util,io,sys,tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('battery',ROOT/'tools/Round464Battery/run_linux.py')
battery=importlib.util.module_from_spec(spec);spec.loader.exec_module(battery)

def main():
 orig_import=battery.importlib.import_module
 count=0
 try:
  for missing in ((),('numpy',),('scipy',),('numpy','scipy')):
   calls=[]
   def fake(name):
    calls.append(name)
    if name in missing:raise ModuleNotFoundError('missing '+name)
    return object()
   battery.importlib.import_module=fake
   try:
    battery.require_numerics();err=''
   except RuntimeError as exc:err=str(exc)
   if calls!=['numpy','scipy'] or bool(err)!=bool(missing) or any(x not in err for x in missing):raise RuntimeError('preflight failed '+repr(missing))
   if missing and 'PYTHONPATH' not in err:raise RuntimeError('no actionable PYTHONPATH hint')
   count+=1
  # Broken wheels are not treated as healthy merely because a spec exists.
  def bad_wheel(name):
   if name=='numpy':raise OSError('native load failure')
   return object()
  battery.importlib.import_module=bad_wheel
  try:battery.require_numerics();raise RuntimeError('broken wheel was accepted')
  except RuntimeError as exc:
   if 'native load failure' not in str(exc):raise
  count+=1
  # The CLI must abort BEFORE creating any output directory or starting a stage.
  with tempfile.TemporaryDirectory() as tmp:
   out=Path(tmp)/'must-not-be-created';argv=sys.argv;old_run=battery.subprocess.run
   battery.subprocess.run=lambda *a,**kw: (_ for _ in ()).throw(RuntimeError('stage executed'))
   battery.importlib.import_module=bad_wheel
   sys.argv=['run_linux.py']+sum((['--'+f,tmp] for f in ('dotnet','csc','refs','wpf-refs','runtime-dir')),[])+['--out',str(out)]
   try:
    with contextlib.redirect_stderr(io.StringIO()):
     try:battery.main();raise RuntimeError('missing dependency accepted')
     except SystemExit as exc:
      if exc.code!=2:raise
    if out.exists():raise RuntimeError('created output before preflight')
   finally:sys.argv=argv;battery.subprocess.run=old_run
   count+=1
 finally:battery.importlib.import_module=orig_import
 print('BATTERY NUMERIC PREFLIGHT: %d/%d controls passed; no stage executed'%(count,count))
if __name__=='__main__':main()
