#!/usr/bin/env python3
"""Keep the pair diagnostic census exception exact, narrow and exercised."""
import importlib.util
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
spec=importlib.util.spec_from_file_location('r282v',ROOT/'tools/mirrors/mirror_r282v.py')
m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)
path='OcsFFT_Solution/src/OcsFFT.Core/Signals/DualChannelSource.cs'
def main():
 names=('SnapshotPendingA','SnapshotPendingB')
 source=(ROOT/path).read_text(encoding='utf-8-sig')
 probe=(ROOT/'tools/SignalPairIntegrityProbe/Program.cs').read_text()
 for name in names:
  key=(path,name)
  if not m.PUBLIC_COMPAT_METHODS.get(key):raise RuntimeError('missing exact reason '+name)
  if source.count('public double[] '+name+'()')!=1:raise RuntimeError('diagnostic no longer public '+name)
  if not m.is_exempt('T',path,name):raise RuntimeError('API must be exempt '+name)
  if m.is_exempt('T','Other/Unused.cs',name) or m.is_exempt('C',path,name) or m.is_exempt('T',path,name+'X'):
   raise RuntimeError('exception leaked '+name)
  reason=m.PUBLIC_COMPAT_METHODS.pop(key)
  try:
   if m.is_exempt('T',path,name):raise RuntimeError('missing exception unnoticed '+name)
  finally:m.PUBLIC_COMPAT_METHODS[key]=reason
 if 'GetMethod("SnapshotPending"+side)' not in probe or 'Snapshot(p,"A")' not in probe or 'Snapshot(p,"B")' not in probe:
  raise RuntimeError('independent fixture no longer exercises both diagnostics')
 print('PAIR CENSUS EXEMPTIONS: 2 exact public methods / 8 negative controls; not a product test')
if __name__=='__main__':main()
