#!/usr/bin/env python3
"""Remove labels in scratch files and require the actual guard to reject them."""
from pathlib import Path
import subprocess
import sys
import tempfile
ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
sources={
 'xaml':ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml',
 'code':ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs',
 'core':ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/IeeePulseMetrics.cs',
}
cases=[
 ('combo-content','xaml','ENOB (bits, input amplitude)','ENOB (bits)', 'StatsMetricCombo'),
 ('combo-tooltip','xaml','No full-scale correction is applied','No correction is applied','StatsMetricCombo'),
 ('spectrum-display','code','bits (input amplitude; not FS-corrected)','bits','spectral display'),
 ('sinefit-display','code','b input amplitude; not FS-corrected)','b)','sine-fit display'),
 ('export-label','code','ENOB (bits) [input amplitude; no FS correction]','ENOB (bits)','CSV/log metric'),
 ('core-doc','core','No full-scale amplitude correction','No correction','numeric report fields'),
]
with tempfile.TemporaryDirectory(prefix='ocsfft-enob-guard-') as tmp:
 d=Path(tmp)
 for name,which,old,new,witness in cases:
  original=sources[which].read_text(encoding='utf-8-sig')
  if old not in original:raise RuntimeError(name+': missing mutation anchor')
  # Replacing all copies also exercises both independent combo items/fields.
  changed=d/(name+sources[which].suffix);changed.write_text(original.replace(old,new),encoding='utf-8')
  run=subprocess.run([sys.executable,str(HERE/'check_labels.py'),'--'+which,str(changed)],capture_output=True,text=True)
  if run.returncode!=1 or '[FAIL] '+witness not in run.stdout:raise RuntimeError(name+': negative control not caught\n'+run.stdout+run.stderr)
  print('CAUGHT: '+name)
print('ENOB LABEL NEGATIVE CONTROLS: 6/6 caught (source/XAML only)')
