#!/usr/bin/env python3
"""R230 wording guard must reject restoring the old unmeasured-pin claim."""
from pathlib import Path
import sys
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'tools'))
import static_checks as checks
old=checks.read_text
needle=b'plan preview, not a pin measurement'
editor=str(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs')
def main():
 actual=checks.check_r230_h7_clock_truth()
 if actual:raise RuntimeError('valid R230 policy failed: '+repr(actual))
 def altered(path):
  data=old(path)
  if str(path)==editor:
   if data.count(needle)!=1:raise RuntimeError('guard anchor missing or ambiguous')
   return data.replace(needle,b'the pin does EXACTLY this',1)
  return data
 try:
  checks.read_text=altered
  bad=checks.check_r230_h7_clock_truth()
  if not any('plan preview, not a pin measurement' in x for x in bad):raise RuntimeError('old claim was not rejected: '+repr(bad))
 finally:checks.read_text=old
 print('R230 POLICY: 1/1 current, 1/1 old-claim negative control (static only)')
if __name__=='__main__':main()
