#!/usr/bin/env python3
"""Mutate isolated Scope/CAS product methods; require a specific behavioral failure.

Compiler failures, exceptions and unrelated test failures do not count. Fake UI,
certificate loader, and device: no physical sample freshness or Windows claim.
"""
import argparse
import subprocess
import sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
BOARD=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Services/BoardSession.cs'
SCOPE=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
# name, source, anchor, replacement, probe, named failing check
CASES=[
 ('CAS ignores publication identity', BOARD,
  '|| !object.ReferenceEquals(token, _calibrationToken)', '', 'BoardCalibrationCasProbe', 'one token cannot publish twice'),
 ('CAS accepts a replacement device', BOARD,
  '|| !object.ReferenceEquals(expectedDevice, _device)', '', 'BoardCalibrationCasProbe', 'shared device replacement cannot receive the old run'),
 ('CAS accepts a non-streaming device', BOARD,
  '|| _device.State != DeviceState.Streaming', '', 'BoardCalibrationCasProbe', 'non-streaming device is refused'),
 ('snapshot returns the live mutable table', BOARD,
  '_activeCal != null ? _activeCal.Clone() : CalTable.CreateNominal()',
  '_activeCal != null ? _activeCal : CalTable.CreateNominal()', 'BoardCalibrationCasProbe', 'snapshot is caller-owned'),
 ('ordinary publication keeps its old identity', BOARD,
  '_activeCal = next;\n                    _calibrationToken = new object();\n                    published = true;\n                    if (_device != null)',
  '_activeCal = next;\n                    published = true;\n                    if (_device != null)',
  'BoardCalibrationCasProbe', 'intervening PA5 update is retained'),
 ('conditional publication keeps its old identity', BOARD,
  '_activeCal = next;\n                    _calibrationToken = new object();\n                    published = true;\n                    _device.ApplyCalibration(next);',
  '_activeCal = next;\n                    published = true;\n                    _device.ApplyCalibration(next);',
  'BoardCalibrationCasProbe', 'one token cannot publish twice'),
 ('certificate sync keeps its old identity', BOARD,
  '_activeCal = current;\n                    _calibrationToken = new object();',
  '_activeCal = current;', 'BoardCalibrationCasProbe', 'actual certificate-sync branch invalidates older CAS token'),
 ('silicon sync keeps its old identity', BOARD,
  '_activeCal = current;\n                _calibrationToken = new object();',
  '_activeCal = current;', 'BoardCalibrationCasProbe', 'actual silicon-vref sync branch invalidates older CAS token'),
 ('partial conditional publication sends no notification', BOARD,
  '// must not keep believing the old table is still current.\n                if (published) RaiseCalibrationChanged();',
  '// must not keep believing the old table is still current.\n                if (published && _device == null) RaiseCalibrationChanged();',
  'BoardCalibrationCasProbe', 'partial device exception propagates and published table notifies observers'),
 ('partial ordinary publication sends no notification', BOARD,
  '// observers assume that the prior session table survived.\n                if (published) RaiseCalibrationChanged();',
  '// observers assume that the prior session table survived.\n                if (published && _device == null) RaiseCalibrationChanged();',
  'BoardCalibrationCasProbe', 'ordinary partial publication also propagates and notifies observers'),
 ('Scope accepts direct CH1 owned by another device', SCOPE,
  'direct.IsFromDevice(_runDevice)', 'direct.ChannelId != null',
  'ScopeAutoTrimProbe', 'CH1 source belonging to a different device is refused'),
 ('Scope accepts pumped CH1 owned by another device', SCOPE,
  'pumped.IsFromDevice(_runDevice)', 'pumped.ChannelId != null',
  'ScopeAutoTrimProbe', 'pumped CH1 source belonging to a different device is refused'),
 ('Scope skips conditional publication', SCOPE,
  'if (!Enf.OcsFFT.App.Services.BoardSession.TryApplyCalibrationIfCurrent(cal, calibrationToken, device))',
  'if (_activeSampleRate < 0.0 && !Enf.OcsFFT.App.Services.BoardSession.TryApplyCalibrationIfCurrent(cal, calibrationToken, device))',
  'ScopeAutoTrimProbe', 'concurrent PA5 calibration is preserved and stale PA4 trim is refused'),
]

def main():
 p=argparse.ArgumentParser(description=__doc__)
 for flag in ('dotnet','csc','runtime-dir','core-dir','out'): p.add_argument('--'+flag,type=Path,required=True)
 a=p.parse_args(); out=a.out.resolve()
 if out==ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
 out.mkdir(parents=True)
 for i,(name,path,before,after,probe,expected) in enumerate(CASES,1):
  case=out/('case-%02d'%i);case.mkdir();text=path.read_text(encoding='utf-8-sig')
  if text.count(before)!=1: raise RuntimeError(name+': expected exactly one mutation anchor, got '+str(text.count(before)))
  mutated=case/path.name; mutated.write_text(text.replace(before,after,1),encoding='utf-8')
  cmd=[sys.executable,str(ROOT/'tools'/probe/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
       '--runtime-dir',str(a.runtime_dir),'--core-dir',str(a.core_dir),'--source',str(mutated),'--out',str(case/'run')]
  run=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=180)
  (case/'result.log').write_text(run.stdout+run.stderr,encoding='utf-8')
  failures=[line for line in run.stdout.splitlines() if line.startswith('[FAIL]')]
  if run.returncode != 1 or not any(expected in line for line in failures):
   raise RuntimeError(name+': missing named failure; exit '+str(run.returncode)+'\n'+run.stdout+run.stderr)
  print('CAUGHT: '+name,flush=True)
 print('R477 MUTATIONS: %d/%d isolated compiled mutants caught by named failures; synthetic only'%(len(CASES),len(CASES)))
 return 0
if __name__=='__main__': raise SystemExit(main())
