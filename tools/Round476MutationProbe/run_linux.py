#!/usr/bin/env python3
"""Compile isolated behavioral mutants and demand their named failure.

No repository source is modified. A compiler error, crash or unrelated failure
is NOT a caught mutant. Synthetic fixtures are not Windows/WPF, a board, or
proof of capture continuity; quick Peeler mutations skip the deep sweep.
"""
import argparse
import shutil
import subprocess
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core'
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
# name, file, original, mutant, occurrences, harness, required failing assertion, override
CASES = [
    ('SPI index truncates observed grid', CORE/'Signals/Decoders/ProtocolTrigger.cs',
     'return (int)Math.Floor(sample + 0.5);', 'return (int)sample;', 1,
     'SpiTriggerIndexProbe', 'real SPI first hit restores observed edge index', None),
    ('SPI includes invalid time rows', CORE/'Signals/Decoders/ProtocolTrigger.cs',
     'row == null || double.IsNaN(row.StartSeconds) || double.IsInfinity(row.StartSeconds)', 'row == null', 2,
     'SpiTriggerIndexProbe', 'First skips null and non-finite rows', None),
    ('digital-only monitor loses derived flag', CORE/'Signals/MixedCapture.cs',
     'new MixedCapture(monAnalog, dSlice, digitalSampleRateHz, dLanes, true, false)',
     'new MixedCapture(monAnalog, dSlice, digitalSampleRateHz, dLanes, false, false)', 1,
     'MsoRenderOriginProbe', 'digital-only view clears old analog data', None),
    ('analog-only comparator loses derived flag', CORE/'Signals/MixedCapture.cs',
     'new MixedCapture(trimmedAnalog, compWords, analogSampleRateHz, aCount, false, true)',
     'new MixedCapture(trimmedAnalog, compWords, analogSampleRateHz, aCount, false, false)', 1,
     'MsoRenderOriginProbe', 'analog-only view clears old digital data', None),
    ('correlation measures generated analog monitor', CORE/'Signals/MixedCapture.cs',
     '!capture.AnalogMonitorIsDerived && analogChannel >= 0', 'analogChannel >= 0', 1,
     'MsoMathWiringProbe', 'digital-only correlation keeps digital stats but refuses monitor measurements', None),
    ('correlation measures generated comparator', CORE/'Signals/MixedCapture.cs',
     '!capture.DigitalComparatorIsDerived && capture.Words != null', 'capture.Words != null', 1,
     'MsoMathWiringProbe', 'analog-only correlation keeps analog stats but refuses comparator measurements', None),
    ('math replaces invalid sample with zero', CORE/'Signals/MsoMathEngine.cs',
     'if (!IsFinite(a[i]))', 'if (!IsFinite(a[i]) && n < 0)', 1,
     'MsoMathWiringProbe', 'non-finite capture is unavailable and propagates', None),
    ('math accepts unknown operation', CORE/'Signals/MsoMathEngine.cs',
     'if (op < MsoMathOp.Add || op > MsoMathOp.IntegralSeconds)',
     'if (op < MsoMathOp.Add && op > MsoMathOp.IntegralSeconds)', 1,
     'MsoPeelerIntegrityProbe', 'unknown math operation is unavailable', None),
    ('tone lock no longer uses full-rate samples', CORE/'Signals/MsoSignalPeeler.cs',
     'xFullWin[i] = x[i] - mean;', 'xFullWin[i] = x[(i * 16) % n] - mean;', 1,
     'MsoPeelerIntegrityProbe', 'stride16 outside-band alias Core agrees with full-rate reference', None),
    ('Scope allows an uncommanded PA4 reference', APP/'OscilloscopeWindow.xaml.cs',
     'if (!_running || !_pa4CalRefRunning)', 'if (!_running && !_pa4CalRefRunning)', 1,
     'ScopeAutoTrimProbe', 'reference not commanded does not apply', '--source'),
    ('Scope accepts a faulted acquisition device', APP/'OscilloscopeWindow.xaml.cs',
     'else if (_runDevice.State != DeviceState.Streaming)',
     'else if (_runDevice.State != DeviceState.Streaming && _runDevice == null)', 1,
     'ScopeAutoTrimProbe', 'faulted acquisition device is refused', '--source'),
    ('Scope ignores replacement of the acquisition device', APP/'OscilloscopeWindow.xaml.cs',
     '!object.ReferenceEquals(device, _runDevice)', '!object.ReferenceEquals(device, device)', 1,
     'ScopeAutoTrimProbe', 'replacement acquisition device during window read is refused', '--source'),
    ('Scope accepts a triggered retained window', APP/'OscilloscopeWindow.xaml.cs',
     'else if (_triggerMode || _acquireMode != AcquireMode.Sample', 'else if (_acquireMode != AcquireMode.Sample', 1,
     'ScopeAutoTrimProbe', 'triggered window is not assumed live rolling', '--source'),
    ('Scope loses frontend ABA observation', APP/'OscilloscopeWindow.xaml.cs',
     'channel.TryCompleteFrontEndObservation(revisionBeforeRead, out observed)',
     'channel.TryCompleteFrontEndObservation(revisionBeforeRead >= 0 ? channel.BeginFrontEndObservation() : revisionBeforeRead, out observed)', 1,
     'ScopeAutoTrimProbe', 'front-end changed and changed back during read is refused', '--source'),
    ('Scope ignores a changed CH1 source', APP/'OscilloscopeWindow.xaml.cs',
     '!object.ReferenceEquals(source, _sources[0])', '!object.ReferenceEquals(source, source)', 1,
     'ScopeAutoTrimProbe', 'replacement CH1 source during window read is refused', '--source'),
    ('Scope ignores a replaced front end', APP/'OscilloscopeWindow.xaml.cs',
     '!object.ReferenceEquals(channel, _chanCfg[0])', '!object.ReferenceEquals(channel, channel)', 1,
     'ScopeAutoTrimProbe', 'replacement CH1 front end during window read is refused', '--source'),
    ('Scope accepts insufficient cycles', APP/'OscilloscopeWindow.xaml.cs',
     'win.Length / _activeSampleRate < 0.004', 'win.Length / _activeSampleRate < 0.001', 1,
     'ScopeAutoTrimProbe', 'fewer than four cycles is refused', '--source'),
    ('Scope confirmation defaults to Yes', APP/'OscilloscopeWindow.xaml.cs',
     'MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes',
     'MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.Yes) != MessageBoxResult.Yes', 1,
     'ScopeAutoTrimProbe', 'confirmation defaults to No', '--source'),
    ('Scope hides a partially applied calibration', APP/'OscilloscopeWindow.xaml.cs',
     'applyAttempted = true;', 'applyAttempted = false;', 1,
     'ScopeAutoTrimProbe', 'partial apply failure reports that calibration may have changed', '--source'),
    ('math treats monitor as physical CH1', APP/'MixedSignalWindow.xaml.cs',
     'return _capture.AnalogMonitorIsDerived || slot >= _capture.AnalogChannelCount',
     'return slot >= _capture.AnalogChannelCount', 1,
     'MsoMathWiringProbe', 'digital-only monitor is not offered as a measured analog input', '--app-source'),
    ('chart plots generated analog monitor', APP/'MixedSignalWindow.xaml.cs',
     '!_capture.AnalogMonitorIsDerived && c < _capture.AnalogChannelCount', 'c < _capture.AnalogChannelCount', 1,
     'MsoRenderOriginProbe', 'digital-only view clears old analog data', '--source'),
    ('chart plots generated comparator', APP/'MixedSignalWindow.xaml.cs',
     '_capture.DigitalComparatorIsDerived ? null : _capture.Words', '_capture.Words', 1,
     'MsoRenderOriginProbe', 'analog-only view clears old digital data', '--source'),
    ('native preview admits generated monitor', APP/'MixedSignalWindow.NativeTime.cs',
     'if (_capture.AnalogMonitorIsDerived)', 'if (_capture.AnalogMonitorIsDerived && _capture.SampleCount < 0)', 1,
     'MsoRenderOriginProbe', 'native analog preview refuses generated monitor', '--native-source'),
    ('native preview admits generated comparator', APP/'MixedSignalWindow.NativeTime.cs',
     'if (_capture.DigitalComparatorIsDerived)', 'if (_capture.DigitalComparatorIsDerived && _capture.SampleCount < 0)', 1,
     'MsoRenderOriginProbe', 'native digital preview refuses generated comparator', '--native-source'),
    ('file export includes generated monitor', APP/'MixedSignalWindow.xaml.cs',
     '!candidate.AnalogMonitorIsDerived && c < candidate.AnalogChannelCount', 'c < candidate.AnalogChannelCount', 1,
     'MsoIntegrityProbe', 'digital-only export omits generated analog monitor samples', '--source'),
    ('file export includes generated comparator', APP/'MixedSignalWindow.xaml.cs',
     '!candidate.DigitalComparatorIsDerived && candidate.Words != null', 'candidate.Words != null', 1,
     'MsoIntegrityProbe', 'analog-only export omits generated comparator words', '--source'),
    ('file reopen loses source label', APP/'MixedSignalWindow.xaml.cs',
     'unified.SourceParams["mso_view_source"] = candidateSourceNote;',
     'unified.SourceParams["mso_view_source"] = string.Empty;', 1,
     'MsoIntegrityProbe', 'reopening a demo keeps its synthetic identity', '--source'),
]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet','csc','runtime-dir','core-dir','out'): p.add_argument('--'+flag,type=Path,required=True)
    a = p.parse_args(); out=a.out.resolve(); core=a.core_dir.resolve(); rsp_path=core/'OcsFFT.Core.rsp'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not rsp_path.is_file() or not (core/'Enf.OcsFFT.Core.dll').is_file(): p.error('fresh Core and response file required')
    out.mkdir(parents=True); rsp=rsp_path.read_text(encoding='utf-8')
    for index,(name,source,before,after,count,probe,assertion,override) in enumerate(CASES,1):
        case=out/('case-%02d'%index);case.mkdir(); text=source.read_text(encoding='utf-8-sig')
        if text.count(before)!=count: raise RuntimeError(name+': mutation anchor count '+str(text.count(before)))
        changed=text.replace(before,after,count)
        cmd=[sys.executable,str(ROOT/'tools'/probe/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
             '--runtime-dir',str(a.runtime_dir)]
        if override:
            mutated=case/source.name;mutated.write_text(changed,encoding='utf-8')
            cmd+=['--core-dir',str(core),override,str(mutated)]
        else:
            mutated=case/source.name;mutated.write_text(changed,encoding='utf-8')
            source_token='"'+str(source)+'"';target='"'+str(core/'Enf.OcsFFT.Core.dll')+'"'
            if rsp.count(source_token)!=1 or rsp.count(target)!=1: raise RuntimeError('source/output missing in response')
            new_rsp=case/'Core.rsp';new_rsp.write_text(rsp.replace(source_token,'"'+str(mutated)+'"').replace(target,'"'+str(case/'Enf.OcsFFT.Core.dll')+'"'))
            built=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(new_rsp)],cwd=ROOT,capture_output=True,text=True)
            if built.returncode or not (case/'Enf.OcsFFT.Core.dll').is_file():
                raise RuntimeError(name+': mutant failed to compile; NOT caught\n'+built.stdout+built.stderr)
            cmd+=['--core-dir',str(case)]
        cmd+=['--out',str(case/'run')]
        if name=='Scope ignores replacement of the acquisition device':
            # The new same-device precondition also rejects this fixture.
            # Isolate the post-read identity guard so that it remains tested
            # rather than counting that independent guard as this mutation.
            cmd+=['--isolate-device-identity']
        if probe=='MsoPeelerIntegrityProbe': cmd+=['--quick']
        run=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=180)
        (case/'result.log').write_text(run.stdout+run.stderr,encoding='utf-8')
        failed_lines=[line for line in run.stdout.splitlines() if line.startswith('[FAIL]') or line.startswith('FAIL:')]
        if run.returncode==0 or not any(assertion in line for line in failed_lines):
            raise RuntimeError(name+': expected named assertion missing; exit '+str(run.returncode)+'\n'+run.stdout+run.stderr)
        print('CAUGHT: '+name,flush=True)
    print('R467-R476 MUTATIONS: %d/%d compiled mutants caught by named failures; synthetic only'%(len(CASES),len(CASES)))
    return 0


if __name__=='__main__': raise SystemExit(main())
