#!/usr/bin/env python3
"""Compile isolated Core mutants; require the named synthetic probe failures.

The input Core response file must have been produced from this source root.
Compiler errors, crashes and unrelated failures do not count as caught mutants.
"""
import argparse
import subprocess
import sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
CORE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core'
RATE=CORE/'Devices/DeviceStreamSource.cs'
PUMP=CORE/'Devices/StreamPump.cs'
PEELER=CORE/'Signals/MsoSignalPeeler.cs'
HELPER='''        private static double[] MutationFold(double[] input, int stride)
        {
            var held = new double[input.Length];
            for (int i = 0; i < held.Length; i++) held[i] = input[(i / stride) * stride];
            return held;
        }

'''
CASES=[
 ('duplicate changes rate', RATE, '_duplicatesSkipped++;\n                        return;',
  '_duplicatesSkipped++;\n                        _sampleRateHz = frame.SampleRateHz;\n                        return;',
  'StreamRateIntegrityProbe', 'discarded duplicate cannot alter accepted-frame rate', False),
 ('infinite metadata accepted', RATE, 'rate > 0.0 && !double.IsInfinity(rate)', 'rate > 0.0',
  'StreamRateIntegrityProbe', 'non-finite metadata cannot replace the last valid rate', False),
 ('invalid metadata not counted', RATE, 'else _invalidRateMetadataFrames++;', 'else _invalidRateMetadataFrames += 0;',
  'StreamRateIntegrityProbe', 'invalid accepted rate is counted through tap and pump', False),
 ('changed metadata not counted', RATE, 'if (_hasFrameRate && rate != _lastFrameRateHz) _observedRateChanges++;',
  'if (_hasFrameRate && rate == _lastFrameRateHz) _observedRateChanges++;',
  'StreamRateIntegrityProbe', 'stable repeated rate does not create a transition', False),
 ('pumped metadata hides invalid rate', PUMP, 'return _tap.InvalidRateMetadataFrames;', 'return 0;',
  'StreamRateIntegrityProbe', 'invalid accepted rate is counted through tap and pump', False),
 ('interferer scan aliases stride-15 input', PEELER,
  'double[] spectrum = ComputeHannWelchSpectrum(xAc, true, out fftLen, out segLen);',
  'double[] spectrum = ComputeHannWelchSpectrum(MutationFold(xAc, 15), true, out fftLen, out segLen);',
  'MsoSidebandIntegrityProbe', 'out-of-band tone does not cause a fictitious single-side interferer', True),
 ('symmetric scan aliases stride-8 input', PEELER,
  'double[] spectrum = ComputeHannWelchSpectrum(residual, true, out fftLen, out segLen);',
  'double[] spectrum = ComputeHannWelchSpectrum(MutationFold(residual, 8), true, out fftLen, out segLen);',
  'MsoSidebandIntegrityProbe', 'out-of-band interferers do not create a fake symmetric modulation', True),
 ('near-carrier sideband resolution omitted', PEELER,
  'double nearHi = Math.Min(fmMax, fmLo);', 'double nearHi = nearLo;',
  'MsoSidebandIntegrityProbe', 'long-window close sidebands retain full-record resolution without aliasing', False),
 ('near-carrier interferer resolution omitted', PEELER,
  'double nearEnd = Math.Min(bwNom, dfStart);', 'double nearEnd = nearStart;',
  'MsoSidebandIntegrityProbe', 'full-record close one-sided interferer is not hidden by the Welch resolution cap', False),
]

def main():
 p=argparse.ArgumentParser(description=__doc__)
 for flag in ('dotnet','csc','runtime-dir','core-dir','out'): p.add_argument('--'+flag,type=Path,required=True)
 a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve();rsp_path=core/'OcsFFT.Core.rsp'
 if out==ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
 if not rsp_path.is_file() or not (core/'Enf.OcsFFT.Core.dll').is_file(): p.error('fresh Core/response file required')
 out.mkdir(parents=True);rsp=rsp_path.read_text(encoding='utf-8')
 for index,(name,path,before,after,probe,expected,helper) in enumerate(CASES,1):
  case=out/('case-%02d'%index);case.mkdir();text=path.read_text(encoding='utf-8-sig')
  if text.count(before)!=1: raise RuntimeError(name+': mutation anchor not unique: '+str(text.count(before)))
  text=text.replace(before,after,1)
  if helper:
   marker='        private static double SpectrumPowerAt('
   if text.count(marker)!=1: raise RuntimeError('helper insertion not unique')
   text=text.replace(marker,HELPER+marker,1)
  mutant=case/path.name;mutant.write_text(text,encoding='utf-8')
  source='"'+str(path)+'"';target='"'+str(core/'Enf.OcsFFT.Core.dll')+'"'
  if rsp.count(source)!=1 or rsp.count(target)!=1: raise RuntimeError('source/output missing from response')
  mutated_rsp=case/'Core.rsp';mutated_rsp.write_text(rsp.replace(source,'"'+str(mutant)+'"').replace(target,'"'+str(case/'Enf.OcsFFT.Core.dll')+'"'))
  built=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(mutated_rsp)],cwd=ROOT,capture_output=True,text=True)
  if built.returncode or not (case/'Enf.OcsFFT.Core.dll').is_file():
   raise RuntimeError(name+': mutant did not compile; NOT caught\n'+built.stdout+built.stderr)
  cmd=[sys.executable,str(ROOT/'tools'/probe/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
       '--runtime-dir',str(a.runtime_dir),'--core-dir',str(case),'--out',str(case/'run')]
  run=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=240)
  (case/'result.log').write_text(run.stdout+run.stderr,encoding='utf-8')
  failures=[line for line in run.stdout.splitlines() if line.startswith('[FAIL]')]
  if run.returncode != 1 or not any(expected in line for line in failures):
   raise RuntimeError(name+': expected named failure missing; exit '+str(run.returncode)+'\n'+run.stdout+run.stderr)
  print('CAUGHT: '+name,flush=True)
 print('R483 MUTATIONS: %d/%d isolated compiled mutants caught by named failures; synthetic only'%(len(CASES),len(CASES)))
 return 0
if __name__=='__main__': raise SystemExit(main())
