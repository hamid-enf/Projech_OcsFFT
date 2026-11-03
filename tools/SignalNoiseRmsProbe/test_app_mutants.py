#!/usr/bin/env python3
"""Recompile the real App rate method with intentional wiring faults."""
import argparse,subprocess,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
APP=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'
cases=(
 ('clamp-white','''            if (r == null || !(fs > 0.0)) return;
            r.SampleRateHz = fs;''','''            if (r == null || !(fs > 0.0)) return;
            r.SampleRateHz = fs;
            if (r.Kind == SignalRecipeKind.NoiseBand && r.NoiseCutoffHz >= fs * 0.5)
                r.NoiseCutoffHz = fs * 0.45;''','Nyquist cutoff remains white'),
 ('skip-modulator','            if (r.Modulator != null) PropagateChannelSampleRate(r.Modulator, fs);',
  '            /* skip modulator */','nested noise cutoffs are preserved'),
)
p=argparse.ArgumentParser(description=__doc__)
for x in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+x,type=Path,required=True)
a=p.parse_args();out=a.out.resolve()
if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
out.mkdir(parents=True);text=APP.read_text(encoding='utf-8-sig')
for name,old,new,witness in cases:
 if text.count(old)!=1:raise RuntimeError(name+': mutation anchor changed or ambiguous')
 case=out/name;case.mkdir();mutant=case/'SignalLabWindow.xaml.cs';mutant.write_text(text.replace(old,new,1))
 cmd=[sys.executable,str(HERE/'run_app_rate.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
      '--runtime-dir',str(a.runtime_dir),'--core-dir',str(a.core_dir),'--app-source',str(mutant),'--out',str(case/'test')]
 r=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=120)
 (case/'result.log').write_text(r.stdout+r.stderr)
 if r.returncode!=1 or '[FAIL] '+witness not in r.stdout:raise RuntimeError(name+': required failure not caught\n'+r.stdout+r.stderr)
 print('CAUGHT: '+name)
print('NOISE RATE UI MUTATIONS: 2/2 caught (compiled extracted method, not WPF)')
