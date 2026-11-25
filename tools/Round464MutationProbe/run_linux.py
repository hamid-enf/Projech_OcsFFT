#!/usr/bin/env python3
"""Compiled named behavioral mutations plus deterministic window-copy hooks.

Works entirely in new scratch directories. No compiler error or unrelated
assertion counts as a caught mutant; no Windows, WPF, board or physical signal.
"""
import argparse
import json
import shutil
import subprocess
import sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
CORE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core'
APP=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
CHART=ROOT/'OcsFFT_Solution/src/OcsFFT.Charting.Native'
# name, source, before, after, probe, required failing assertion, override type
CASES=[
 ('matcher loses independent scoped frames',CORE/'Capture/ProtocolMatcher.cs',
  'new FrameKey(stream, entry.FrameGroup)','new FrameKey(stream, "same-frame")',
  'ScopedMatcherProbe','different frames cannot combine',None),
 ('matcher drops start-time navigation order',CORE/'Capture/ProtocolMatcher.cs',
  'if (outOfOrder)','if (outOfOrder && matches.Count < 0)',
  'ScopedMatcherProbe','navigation and FindNext order by first-byte',None),
 ('matcher ignores ambiguous unscoped barrier',CORE/'Capture/ProtocolMatcher.cs',
  'barrier > run.LastIndex','barrier < run.LastIndex',
  'ScopedMatcherProbe','unscoped same-source same-lane content',None),
 ('Scope inverse forgets invert',CORE/'Signals/ScopeChannel.cs',
  'double beforeInvert = _invert ? -v : v;','double beforeInvert = v;',
  'ScopeInvertProbe','inverted DC front-end recovers',None),
 ('Scope inverse loses the overflowed scale product',CORE/'Signals/ScopeChannel.cs',
  'if (double.IsInfinity(k)) return (value / scale) / probe;',
  'if (double.IsNaN(k)) return (value / scale) / probe;',
  'ScopeInvertProbe','extreme scale recovers a finite displayed value',None),
 ('Scope inverse subtracts opposite endpoints before division',CORE/'Signals/ScopeChannel.cs',
  'if (double.IsInfinity(delta) && !double.IsInfinity(beforeInvert) && !double.IsNaN(beforeInvert))',
  'if (double.IsNaN(delta) && !double.IsInfinity(beforeInvert) && !double.IsNaN(beforeInvert))',
  'ScopeInvertProbe','opposite finite offset and level avoid overflow',None),
 ('Scope trigger band loses the overflow-safe scale',CORE/'Signals/ScopeChannel.cs',
  'return DivideByFrontEnd(v, _probe, _scale);','return v / (_probe * _scale);',
  'ScopeInvertProbe','extreme band is scaled without product overflow',None),
 ('Scope single-input orientation forgotten',CORE/'Signals/ScopeTriggerInput.cs',
  'return _inner.Feed(index, -clock);','return _inner.Feed(index, clock);',
  'ScopeInvertProbe','inverted edge trigger equals',None),
 ('Scope paired data orientation forgotten',CORE/'Signals/ScopeTriggerInput.cs',
  '_inner.SetData(_invertData ? -data : data);','_inner.SetData(_invertData ? data : data);',
  'ScopeInvertProbe','inverted setup/hold trigger equals',None),
 ('Scope factory bypasses orientation wrapper',APP,
  'return ScopeTriggerInput.Orient(trigger, _chanCfg[ch].Invert, dataInvert);','return trigger;',
  'ScopeInvertProbe','inverted edge trigger equals','--source'),
 ('Scope front-end hides the armed trigger snapshot',APP,
  ' — the armed capture keeps its trigger settings until it finishes; re-arm if it remains waiting on the old condition.',
  ' — front-end settings immediately affect the armed trigger.',
  'ScopeTriggerLiveNoticeProbe','normal front-end warns the current armed capture', '--source'),
 ('Scope segmented front-end hides the armed snapshot',APP,
  ' — this segmented run keeps its armed trigger settings; re-arm to use the changed front end for triggering.',
  ' — front-end settings immediately affect this segmented trigger.',
  'ScopeTriggerLiveNoticeProbe','segmented front-end warns the collector', '--source'),
 ('Scope live trigger options promise an immediate adoption',APP,
  ' — staged for the next arm: the currently armed capture keeps its previous settings. If it remains waiting, stop and re-arm to apply now.',
  ' — the next capture fires on it (no restart needed).',
  'ScopeTriggerLiveNoticeProbe','normal trigger options warn the current armed capture', '--source'),
 ('Scope segmented trigger options hide the staged state',APP,
  ' — staged for the next segmented run; this collector keeps its armed settings.',
  ' — this segmented collector immediately uses the new settings.',
  'ScopeTriggerLiveNoticeProbe','segmented trigger options remain staged', '--source'),
 ('Scope calibration accepts AC coupling',APP,
  'if (observed.Coupling != ChannelCoupling.DC || observed.BwLimit)',
  'if (observed.Coupling != ChannelCoupling.DC && observed.BwLimit)',
  'ScopeCalibrationProbe','AC has no claimed static raw inverse','--source'),
 ('calibration treats stopped history as live',APP,
  'if (!_running)\n            {\n                error = "Live calibration needs a running acquisition;',
  'if (!_running && channelId == "")\n            {\n                error = "Live calibration needs a running acquisition;',
  'ScopeCalibrationProbe','stopped or retained window is not presented','--source'),
 ('calibration low point hides unverified history',APP,
  ' V. Window history is unverified; reacquire after setting changes and verify independently. Enter DMM Low V on right.',
  ' V. Enter DMM Low V on right.',
  'ScopeCalibrationProbe','low-point UI warns that window history','--source'),
 ('calibration high point hides unverified history',APP,
  ' V. Window history is unverified; reacquire after setting changes and verify independently. Enter DMM High V on right.',
  ' V. Enter DMM High V on right.',
  'ScopeCalibrationProbe','high-point UI warns that window history','--source'),
 ('calibration publishes a nonfinite ADC inverse',APP,
  'if (double.IsNaN(rawPinVolts) || double.IsInfinity(rawPinVolts))',
  'if (double.IsNaN(rawPinVolts) && double.IsInfinity(rawPinVolts))',
  'ScopeCalibrationProbe','unrepresentable ADC inverse is refused','--source'),
 ('setup/hold bridges unknown samples',CORE/'Signals/SetupHoldTrigger.cs',
  'if (double.IsNaN(clock) || double.IsInfinity(clock) || double.IsNaN(data) || double.IsInfinity(data))',
  'if (double.IsNaN(clock) && double.IsInfinity(clock) && double.IsNaN(data) && double.IsInfinity(data))',
  'SetupHoldIntegrityProbe','unknown data cannot fabricate',None),
 ('setup/hold bridges index gaps',CORE/'Signals/SetupHoldTrigger.cs',
  'if (_haveLastIndex && (_lastIndex == long.MaxValue || index != _lastIndex + 1)) Reset();',
  'if (_haveLastIndex && (_lastIndex == long.MaxValue || index != _lastIndex + 1) && index < 0) Reset();',
  'SetupHoldIntegrityProbe','a missing sample index cannot carry setup',None),
 ('setup/hold reuses stale paired sample',CORE/'Signals/SetupHoldTrigger.cs',
  'if (!_hasData)','if (!_hasData && index < 0)',
  'SetupHoldIntegrityProbe','paired adapter refuses a clock sample without fresh data',None),
 ('setup/hold deadline overflows',CORE/'Signals/SetupHoldTrigger.cs',
  'index > long.MaxValue - _holdSamples ? long.MaxValue : index + _holdSamples','index + _holdSamples',
  'SetupHoldIntegrityProbe','hold deadline saturates rather than overflowing',None),
 ('setup/hold accepts invalid threshold',CORE/'Signals/SetupHoldTrigger.cs',
  'if (double.IsNaN(clockLevel) || double.IsInfinity(clockLevel))',
  'if (double.IsNaN(clockLevel) && double.IsInfinity(clockLevel))',
  'SetupHoldIntegrityProbe','constructor refuses non-finite thresholds',None),
 ('batch lacks descriptive short custom window refusal',CORE/'Fft/StftAnalyzer.cs',
  'if (customWindow.Length < n)','if (customWindow.Length == 0)',
  'StftCustomWindowProbe','batch rejects a short custom window',None),
 ('stream lacks descriptive short custom window refusal',CORE/'Fft/StftStreamer.cs',
  'if (customWindow.Length < fftSize)','if (customWindow.Length == 0)',
  'StftCustomWindowProbe','streamer rejects a short custom window',None),
 ('native snap loses rounded boundary',CHART/'NativeDigitalEdges.cs',
  'if (x < visibleMin || (x < time && Math.Abs(x - time) > maxDistance)) lo = mid + 1;',
  'if (x < visibleMin || x < time - maxDistance) lo = mid + 1;',
  'NativeEdgeSearchProbe','large floating-point radius boundary','chart'),
]

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+flag,type=Path,required=True)
    a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve();rsp_path=core/'OcsFFT.Core.rsp'
    if out==ROOT or ROOT in out.parents or out.exists():p.error('out must be new and outside checkout')
    if not rsp_path.is_file() or not (core/'Enf.OcsFFT.Core.dll').is_file():p.error('fresh compiled Core and response required')
    out.mkdir(parents=True);rsp=rsp_path.read_text(encoding='utf-8')
    def compile_core(case, replacements):
        text=rsp
        for source, content in replacements.items():
            token='"'+str(source)+'"';dest=case/(source.stem+'-mutated.cs')
            if text.count(token)!=1:raise RuntimeError('response source missing: '+str(source))
            dest.write_text(content,encoding='utf-8');text=text.replace(token,'"'+str(dest)+'"')
        dll=case/'Enf.OcsFFT.Core.dll';target='"'+str(core/dll.name)+'"'
        if text.count(target)!=1:raise RuntimeError('response output missing')
        response=case/'Core.rsp';response.write_text(text.replace(target,'"'+str(dll)+'"'))
        built=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(response)],cwd=ROOT,capture_output=True,text=True)
        if built.returncode or not dll.is_file():raise RuntimeError('mutant failed to compile\n'+built.stdout+built.stderr)
        return dll
    for i,(name,source,before,after,probe,assertion,override) in enumerate(CASES):
        case=out/('case-%02d'%i);case.mkdir();text=source.read_text(encoding='utf-8-sig')
        if text.count(before)!=1:raise RuntimeError(name+': mutation anchor count '+str(text.count(before)))
        modified=text.replace(before,after,1);chosen=core
        cmd=[sys.executable,str(ROOT/'tools'/probe/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
             '--runtime-dir',str(a.runtime_dir)]
        if override=='--source':
            mutated=case/'Scope.cs';mutated.write_text(modified,encoding='utf-8');cmd += ['--core-dir',str(core),'--source',str(mutated)]
        elif override=='chart':
            chart=case/'chart';chart.mkdir();shutil.copyfile(CHART/'NativeTrace.cs',chart/'NativeTrace.cs')
            (chart/'NativeDigitalEdges.cs').write_text(modified,encoding='utf-8');cmd += ['--source-dir',str(chart)]
        else:
            compile_core(case,{source:modified});cmd += ['--core-dir',str(case)]
        cmd+=['--out',str(case/'run')]
        run=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=180)
        (case/'result.log').write_text(run.stdout+run.stderr,encoding='utf-8')
        if run.returncode==0 or not any(line.startswith('[FAIL]') and assertion in line for line in run.stdout.splitlines()):
            raise RuntimeError(name+': named failure missing; exit '+str(run.returncode)+'\n'+run.stdout+run.stderr)
        print('CAUGHT: '+name,flush=True)
    # Instrument exactly after the Array.Copy; this is not product code and not
    # a timing-dependent race. The two mutants incorrectly validate the caller
    # array instead of the copied coefficients and must fail their own check.
    analyzer=CORE/'Fft/StftAnalyzer.cs';streamer=CORE/'Fft/StftStreamer.cs'
    original={analyzer:analyzer.read_text(encoding='utf-8-sig'),streamer:streamer.read_text(encoding='utf-8-sig')}
    injected={}
    for source,anchor in ((analyzer,'Array.Copy(customWindow, w, n);'),(streamer,'Array.Copy(customWindow, custom, fftSize);')):
        if original[source].count(anchor)!=1:raise RuntimeError('snapshot hook anchor changed')
        injected[source]=original[source].replace(anchor,anchor+' customWindow[0] = double.NaN;',1)
    for mode in ('control','batch-mutant','stream-mutant'):
        case=out/('instrument-'+mode);case.mkdir();texts=dict(injected)
        if mode=='batch-mutant':
            texts[analyzer]=texts[analyzer].replace('ValidateCustomWindow(w, n)','ValidateCustomWindow(customWindow, n)',1)
        if mode=='stream-mutant':
            texts[streamer]=texts[streamer].replace('ValidateCustomWindow(custom, fftSize)','ValidateCustomWindow(customWindow, fftSize)',1)
        dll=compile_core(case,texts);exe=case/'SnapshotInstrumentation.dll'
        refs=['-r:'+str(x) for x in sorted(a.runtime_dir.glob('*.dll'))]
        built=subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3',
             '-warnaserror+','-target:exe','-out:'+str(exe),'-r:'+str(dll)]+refs+
             [str(Path(__file__).with_name('WindowSnapshotInstrumentation.cs'))],capture_output=True,text=True)
        if built.returncode:raise RuntimeError('instrumentation harness failed to compile\n'+built.stdout+built.stderr)
        (case/'SnapshotInstrumentation.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1',
            'framework':{'name':'Microsoft.NETCore.App','version':a.runtime_dir.name}}}))
        run=subprocess.run([str(a.dotnet),str(exe)],cwd=case,capture_output=True,text=True,timeout=60)
        (case/'result.log').write_text(run.stdout+run.stderr)
        expected='batch validates the copied' if mode=='batch-mutant' else 'streamer validates the copied'
        if mode=='control':
            if run.returncode or run.stdout.count('[PASS]')!=2:raise RuntimeError('hook control failed\n'+run.stdout+run.stderr)
            print('PASS: deterministic copy-then-source-mutate hook, both owned windows',flush=True)
        else:
            if run.returncode==0 or not any(line.startswith('[FAIL]') and expected in line for line in run.stdout.splitlines()):
                raise RuntimeError(mode+': named failure missing\n'+run.stdout+run.stderr)
            print('CAUGHT: '+mode+' validates caller instead of owned copy',flush=True)
    print('R458-R466 MUTATIONS: %d/%d compiled mutants caught by named assertions; instrument control PASS; synthetic only'%
          (len(CASES)+2,len(CASES)+2))

if __name__=='__main__':main()
