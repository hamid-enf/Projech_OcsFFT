#!/usr/bin/env python3
"""Compile isolated Core/App mutants and require named behavioral failures.

Uses a fresh net472_compile_probe response file. Mutants are compiled and run
in a new external scratch folder. No checkout files are changed. These negative
controls test fixture sensitivity, not Windows/WPF or physical hardware.
"""
import argparse, json, subprocess, sys, tempfile
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT/'OcsFFT_Solution/src/OcsFFT.Core'
APP = ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs'
CORE_CASES = [
 ('SPI ignores sampled clock/data coincidence', 'Signals/Decoders/SpiDecoder.cs',
  'bool transitionAtSample = capture.Level(lane, i - 1) != bit;', 'bool transitionAtSample = false;',
  'SpiAuditProbe', 'sample-coincident MOSI change marks affected word'),
 ('SPI assumes alignment at active initial CS', 'Signals/Decoders/SpiDecoder.cs',
  'bool alignmentUncertain = cs == null || (n > 0 && capture.Level(cs.Value, 0) == csActive);',
  'bool alignmentUncertain = false;', 'SpiAuditProbe', 'capture starting inside active CS marks uncertain alignment'),
 ('SPI ignores post-gap idle observation', 'Signals/Decoders/SpiDecoder.cs',
  'if (!waitForCsIdle) alignmentUncertain = false;', 'if (waitForCsIdle) alignmentUncertain = false;',
  'SpiAuditProbe', 'observed inactive CS at a gap allows'),
 ('SPI quality freezes before late fast burst', 'Signals/Decoders/SpiDecoder.cs',
  'if (period < shortestPeriod) shortestPeriod = period;',
  'if (i < 82000 && period < shortestPeriod) shortestPeriod = period;',
  'SpiAuditProbe', 'late sparse SCLK burst is warned'),
 ('uncertain SPI byte promoted by matcher', 'Capture/ProtocolMatcher.cs',
  'SpiDecoder.UncertaintyPrefix,\n                StringComparison.Ordinal) >= 0',
  'SpiDecoder.UncertaintyPrefix,\n                StringComparison.Ordinal) < -2',
  'SpiAuditProbe', 'uncertain event label breaks byte matching'),
 ('non-byte SPI word promoted by matcher', 'Capture/ProtocolMatcher.cs',
  'SpiDecoder.NonByteWordPrefix,\n                    StringComparison.Ordinal) >= 0',
  'SpiDecoder.NonByteWordPrefix,\n                    StringComparison.Ordinal) < -2',
  'SpiAuditProbe', 'non-byte SPI word label cannot satisfy a byte match'),
 ('glitch stream ignores selected polarity', 'Signals/TriggerCombo.cs',
  '(_rule.Kind == WaveformRuleKind.Glitch && !_rule.GlitchPolarityEnabled)',
  '(_rule.Kind == WaveformRuleKind.Glitch)',
  'GlitchPolarityProbe', 'Positive selection on negative pulse'),
 ('glitch search ignores selected polarity', 'Signals/WaveformRules.cs',
  'rule.Kind == WaveformRuleKind.Glitch && !rule.GlitchPolarityEnabled',
  'rule.Kind == WaveformRuleKind.Glitch',
  'GlitchPolarityProbe', 'Positive selection on negative pulse'),
 ('JSON plain decimal changes reader roundtrip', 'Json.cs',
  'return number + "E0";', 'return number;',
  'FftJsonPrecisionProbe', 'historical STFT fixture round-trips'),
]
APP_CASES = [
 ('recount every redraw', 'if (countAsCapture || restartWithCurrent) AccumulateCaptureStatistics();',
  'if (countAsCapture || restartWithCurrent || _rawSamples != null) AccumulateCaptureStatistics();',
  'MeasurementStatsProbe', 'one demo analysis is not recounted'),
 ('unchanged tap counted again', '|| _lastStatsTapChannel != ch || _lastStatsTapEnd != endWritten;',
  '|| _lastStatsTapChannel != ch || _lastStatsTapEnd == endWritten;',
  'MeasurementStatsProbe', 'unchanged tap snapshot is not counted twice'),
 ('demo paired with old live reference', '_tap == null || _measurementSource != MeasurementSourceTap',
  '_tap == null', 'MeasurementReferenceProbe', 'demo primary cannot pair with unrelated live reference'),
 ('rolling reference end not checked', 'referenceEnd != _measurementTapEnd', 'false',
  'MeasurementReferenceProbe', 'different rolling end positions refuse'),
 ('stale primary mutation not checked', '!primary.IsMsoSnapshotCurrent(_measurementTapVersion)', 'primary == null',
  'MeasurementReferenceProbe', 'primary channel changed after its copy refuses'),
 ('triggered reference key not checked', '!ReferenceEquals(referenceWindow, _measurementTapWindow)', 'false',
  'MeasurementReferenceProbe', 'different triggered window keys refuse'),
 ('file reference paired with demo', '_measurementSource != MeasurementSourceFile || _measurementFile == null',
  '_measurementFile == null', 'MeasurementReferenceProbe', 'demo primary cannot pair with a previously loaded file'),
 ('file reference rate not checked', 'aCh.SampleRateHz != _sampleRateHz', 'false',
  'MeasurementReferenceProbe', 'file reference with different rate is refused'),
 ('synthetic reference advances rather than delays',
  'int src = i - shiftSamples;\n                    if (src < 0) src += _samples.Length;',
  'int src = i + shiftSamples;\n                    if (src >= _samples.Length) src -= _samples.Length;',
  'MeasurementReferenceProbe', 'synthetic minus-45-degree reference delays'),
]

def verify(result, name, assertion):
    if result.returncode == 0 or not any(line.startswith('[FAIL]') and assertion in line for line in result.stdout.splitlines()):
        raise RuntimeError(name+': named failure missing (exit '+str(result.returncode)+')\n'+result.stdout+result.stderr)
    print('CAUGHT:',name,flush=True)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet','csc','refs','runtime-dir','core-dir','out'):p.add_argument('--'+flag,type=Path,required=True)
    a=p.parse_args(); out=a.out.resolve(); rt=a.runtime_dir.resolve(); original=a.core_dir.resolve()
    if out==ROOT or ROOT in out.parents or out.exists():p.error('out must be new and outside the checkout')
    if not (original/'OcsFFT.Core.rsp').is_file() or not (original/'Enf.OcsFFT.Core.dll').is_file():p.error('fresh Core DLL/response required')
    rsp=(original/'OcsFFT.Core.rsp').read_text(); refs=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]
    out.mkdir(parents=True)
    with tempfile.TemporaryDirectory(prefix='mutants-',dir=str(out)) as tmp:
        temp=Path(tmp)
        for i,(name,rel,before,after,probe,assertion) in enumerate(CORE_CASES):
            target=CORE/rel; text=target.read_text(encoding='utf-8-sig')
            if text.count(before)!=1:raise RuntimeError(name+': mutation anchor changed')
            case=temp/('core-'+str(i));case.mkdir(); mutated=case/'Mutated.cs';mutated.write_text(text.replace(before,after,1))
            dll=case/'Enf.OcsFFT.Core.dll'; src='"'+str(target)+'"'; dest='"'+str(original/dll.name)+'"'
            if rsp.count(src)!=1 or rsp.count(dest)!=1:raise RuntimeError(name+': response file paths changed')
            response=case/'Core.rsp';response.write_text(rsp.replace(src,'"'+str(mutated)+'"').replace(dest,'"'+str(dll)+'"'))
            build=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(response)],cwd=ROOT,capture_output=True,text=True)
            if build.returncode or not dll.is_file():raise RuntimeError(name+': mutant did not compile\n'+build.stdout+build.stderr)
            exe=case/'Probe.dll'; source=ROOT/'tools'/probe/'Program.cs'
            build=subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+',
                '-langversion:7.3','-target:exe','-warnaserror+','-out:'+str(exe),'-r:'+str(dll)]
                +refs+[str(source)],cwd=ROOT,capture_output=True,text=True)
            if build.returncode:raise RuntimeError(name+': fixture did not compile\n'+build.stdout+build.stderr)
            (case/'Probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1',
                'framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
            args=[str(ROOT/'tools/SpiAuditProbe/report_vectors.json')] if probe=='SpiAuditProbe' else []
            result=subprocess.run([str(a.dotnet),str(exe)]+args,cwd=ROOT,capture_output=True,text=True)
            verify(result,name,assertion)
        app=APP.read_text(encoding='utf-8-sig')
        for i,(name,before,after,probe,assertion) in enumerate(APP_CASES):
            count=2 if name=='stale primary mutation not checked' else 1
            if app.count(before)!=count:raise RuntimeError(name+': mutation anchor changed')
            case=temp/('app-'+str(i));case.mkdir(); mutated=case/'Measurement.cs';mutated.write_text(app.replace(before,after))
            cmd=[sys.executable,str(ROOT/'tools'/probe/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
                 '--core-dir',str(original),'--out',str(case/'run'),'--source',str(mutated)]
            cmd+=['--refs',str(a.refs)] if probe=='MeasurementStatsProbe' else ['--runtime-dir',str(rt)]
            result=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True)
            verify(result,name,assertion)
    print('R440 MUTATIONS: %d/%d compiled mutants caught; checkout untouched' % (len(CORE_CASES)+len(APP_CASES),len(CORE_CASES)+len(APP_CASES)))
if __name__=='__main__':main()
