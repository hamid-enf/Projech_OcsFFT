#!/usr/bin/env python3
"""Compile isolated product mutants and require named behavioral failures.

Uses a fresh net472_compile_probe response file from the SAME source snapshot.
No source checkout is edited. Loopback/fake/synthetic: not Windows or a board.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core'
TRANSPORT = ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport'
SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
MEASURE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs'
CASES = (
    ('pulse-seam', 'Core', CORE/'Signals/IeeePulseMetrics.cs',
     'if (report.NonFiniteSamples != 0 || !(highV > midV && midV > lowV) || n < 2)',
     'if (!(highV > midV && midV > lowV) || n < 2)', 'PulseNonFiniteProbe',
     'non-finite single edge: no exception or fabricated timing'),
    ('sine-fit-gap', 'Core', CORE/'Signals/IeeePulseMetrics.cs',
     'if (double.IsNaN(samples[i]) || double.IsInfinity(samples[i])) return empty;',
     'if (i < 0 && (double.IsNaN(samples[i]) || double.IsInfinity(samples[i]))) return empty;', 'PulseNonFiniteProbe',
     'sine fit rejects a gap even when subsampling would skip it'),
    ('dual-input-gap', 'Core', CORE/'Signals/IeeePulseMetrics.cs',
     'if (double.IsNaN(primary[i]) || double.IsInfinity(primary[i])\n                    || double.IsNaN(reference[i]) || double.IsInfinity(reference[i])) return empty;',
     'if (i < 0 && (double.IsNaN(primary[i]) || double.IsInfinity(primary[i])\n                    || double.IsNaN(reference[i]) || double.IsInfinity(reference[i]))) return empty;',
     'PulseNonFiniteProbe', 'dual-channel report rejects non-finite values in either input'),
    ('deep-nonfinite', 'Core', CORE/'Signals/DeepMeasure.cs',
     'return result.NonFiniteSamples == 0;', 'return true;', 'PulseNonFiniteProbe',
     'DeepMeasure refuses cycles over invalid samples'),
    ('manchester-gap', 'Core', CORE/'Signals/Decoders/ManchesterDecoder.cs',
     'int firstSeam = seams.Length == 0 ? capture.SampleCount : seams[0];',
     'int firstSeam = capture.SampleCount;', 'ManchesterSeamProbe',
     'eleven seam positions within first byte never join across gap'),
    ('manchester-complete', 'Core', CORE/'Signals/Decoders/ManchesterDecoder.cs',
     'if (requireCompleteSpan && (startSeconds < 0.0 || expectedEnd > captureEnd)) continue;',
     'if (requireCompleteSpan && startSeconds < 0.0) continue;', 'ManchesterSeamProbe',
     'eleven seam positions within first byte never join across gap'),
    ('period-neighbour', 'Core', CORE/'Signals/LoopSeam.cs',
     'for (int lag = 2; lag <= maxLag + 1; lag++)', 'for (int lag = 2; lag <= maxLag; lag++)',
     'LoopPeriodEdgeProbe', 'last search lag uses real next autocorrelation'),
    ('udp-handler-counter', 'Transport', TRANSPORT/'EnfDevice.cs',
     'catch (Exception ex) { NoteHandlerFault(ex, handlers[i], received); }',
     'catch (Exception) { }', 'UdpFaultProbe', 'handler fault counted once and names sid/dseq'),
    ('udp-fault-backoff', 'Transport', TRANSPORT/'EnfDevice.cs',
     'Thread.Sleep(10);\n            return !_stopRequested;', 'Thread.Sleep(0);\n            return !_stopRequested;',
     'UdpFaultProbe', 'persistent non-socket receive failures back off and terminate exactly at 100'),
    ('udp-pump-overlap', 'Transport', TRANSPORT/'EnfDevice.cs',
     'if (_thread != null && _thread.IsAlive)\n                    throw new InvalidOperationException',
     'if (_thread != null && _thread.IsAlive && _listenPort < 0)\n                    throw new InvalidOperationException',
     'UdpFaultProbe', 'bounded Stop refuses overlapping restart'),
    ('udp-parser-uncertainty', 'Transport', TRANSPORT/'EnfDevice.cs',
     'if (_closing || _state == DeviceState.Disconnected) return;\n                _wireAxisEstimated = true;\n            }\n            FireError("UDP parser callback failed',
     'if (_closing || _state == DeviceState.Disconnected) return;\n            }\n            FireError("UDP parser callback failed',
     'UdpFaultProbe', 'parser callback fault marks axis unknown and signals a device error'),
    ('data-multicast', 'Transport', TRANSPORT/'EnfDevice.cs',
     'if (first == null) first = ex;', 'if (first == null) { first = ex; break; }',
     'UdpFaultProbe', 'all data subscribers see frame before existing fault policy fires'),
    ('wire-multicast', 'Transport', TRANSPORT/'EnfDevice.cs',
     'try { wireTap[i](line); }', 'try { wireTap[0](line); }',
     'UdpFaultProbe', 'trace subscriber failure does not suppress later trace subscribers'),
    ('fault-stop', 'Transport', TRANSPORT/'EnfDevice.cs',
     '&& !(_state == DeviceState.Faulted && _sid != 0)) return;',
     '&& !(_state == DeviceState.Faulted && _sid == 0)) return;',
     'UdpFaultProbe', 'faulted active acquisition still sends STOP and preserves faulted state'),
    ('frontend-snapshot-lock', 'Core', CORE/'Signals/ScopeChannel.cs',
     'lock (_frontEndConfigGate)\n            {\n                probe = _probe;',
     'if (true)\n            {\n                probe = _probe;', 'ScopeFrontEndAtomicProbe',
     'chunk snapshot waits for an in-progress configuration'),
    ('frontend-coupling', 'Core', CORE/'Signals/ScopeChannel.cs',
     'if (coupling == ChannelCoupling.DC)', 'if (_coupling == ChannelCoupling.DC)',
     'ScopeFrontEndAtomicProbe', 'coupling and scale remain the initial configuration'),
    ('frontend-bandwidth', 'Core', CORE/'Signals/ScopeChannel.cs',
     'if (bwLimit)\n                {\n                    _lpfY += lpfA',
     'if (_bwLimit)\n                {\n                    _lpfY += lpfA', 'ScopeFrontEndAtomicProbe',
     'bandwidth switch cannot split one chunk'),
    ('frontend-rate', 'Core', CORE/'Signals/ScopeChannel.cs',
     '_lpfY += lpfA * (coupled - _lpfY);', '_lpfY += _lpfA * (coupled - _lpfY);',
     'ScopeFrontEndAtomicProbe', 'sample-rate coefficient is constant throughout the running chunk'),
    ('frontend-ac-rate', 'Core', CORE/'Signals/ScopeChannel.cs',
     '_hpfY = hpfA * (_hpfY + v - _hpfPrevX);', '_hpfY = _hpfA * (_hpfY + v - _hpfPrevX);',
     'ScopeFrontEndAtomicProbe', 'AC high-pass coefficient is constant throughout the running chunk'),
    ('udp-diagnostic-multicast', 'Transport', TRANSPORT/'EnfDevice.cs',
     'observer in diagnostic.GetInvocationList())', 'observer in new Delegate[] { diagnostic })',
     'UdpFaultProbe', 'handler fault counted once and names sid/dseq'),
    ('udp-receive-multicast', 'Transport', TRANSPORT/'EnfDevice.cs',
     'observer in failed.GetInvocationList())', 'observer in new Delegate[] { failed })',
     'UdpFaultProbe', 'persistent non-socket receive failures back off and terminate exactly at 100'),
    ('device-error-multicast', 'Transport', TRANSPORT/'EnfDevice.cs',
     'observer in handler.GetInvocationList())', 'observer in new Delegate[] { handler })',
     'UdpFaultProbe', 'bad Error observer cannot suppress later observers or escape the fault path'),
    ('foreign-sender', 'Transport', TRANSPORT/'EnfDevice.cs',
     '_foreignDatagrams++;   // counted and named, never silent\n                    continue;',
     '_foreignDatagrams++;   // deliberately removed drop',
     'UdpFaultProbe', 'foreign loopback sender is counted and never dispatched'),
)
UI = (
    ('scope-generation', SCOPE,
     'if (faultGeneration != Volatile.Read(ref _boardFaultGeneration)) return;',
     'if (faultGeneration < int.MinValue + 1 && faultGeneration != Volatile.Read(ref _boardFaultGeneration)) return;',
     'ScopeFaultStopProbe', 'queued old-generation fault cannot stop a new run'),
    ('scope-source', SCOPE,
     'if (object.ReferenceEquals(sender, _runDevice)) Stop(reason);',
     'if (_runDevice != null) Stop(reason);', 'ScopeFaultStopProbe',
     'unrelated board cannot stop or overwrite active run'),
    ('scope-stops', SCOPE,
     'if (object.ReferenceEquals(sender, _runDevice)) Stop(reason);',
     'if (object.ReferenceEquals(sender, _runDevice)) ConfigHint.Text = reason;', 'ScopeFaultStopProbe',
     'current board fault stops active run and shows reason'),
    ('measurement-partial-population', MEASURE,
     'if (_ieee == null || _ieee.NonFiniteSamples != 0) return;',
     'if (_ieee == null) return;', 'MeasurementStatsProbe',
     'partial gate does not enter complete-window statistics'),
)

def call(cmd, log):
    r = subprocess.run(cmd, cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                       text=True, timeout=180)
    log.write_text(r.stdout, encoding='utf-8')
    return r

def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'refs', 'core-dir', 'out'):
        ap.add_argument('--' + flag, type=Path, required=True)
    a = ap.parse_args(); out = a.out.resolve(); product = a.core_dir.resolve()
    dotnet = a.dotnet.resolve(); csc = a.csc.resolve(); runtime = a.runtime_dir.resolve(); refs = a.refs.resolve()
    if out == ROOT or ROOT in out.parents or out.exists(): ap.error('out must be new and outside checkout')
    for name in ('Core', 'Transport'):
        if not (product / ('Enf.OcsFFT.' + name + '.dll')).is_file() or not (product / ('OcsFFT.' + name + '.rsp')).is_file():
            ap.error('need freshly compiled Core/Transport and response files')
    out.mkdir(parents=True)

    def build_and_test(item):
        name, project, source, old, new, probe, assertion = item
        text = source.read_text(encoding='utf-8-sig')
        if text.count(old) != 1: raise RuntimeError(name + ': mutation anchor changed or ambiguous')
        case = out / name; case.mkdir()
        changed = case / source.name; changed.write_text(text.replace(old, new, 1), encoding='utf-8-sig')
        rsp = (product / ('OcsFFT.' + project + '.rsp')).read_text(encoding='utf-8')
        oldsrc = '"' + str(source) + '"'; oldout = '"' + str(product / ('Enf.OcsFFT.' + project + '.dll')) + '"'
        if rsp.count(oldsrc) != 1 or rsp.count(oldout) != 1: raise RuntimeError(name + ': response paths do not match snapshot')
        output = case / ('Enf.OcsFFT.' + project + '.dll')
        response = case / 'mutant.rsp'; response.write_text(rsp.replace(oldsrc, '"' + str(changed) + '"', 1)
            .replace(oldout, '"' + str(output) + '"', 1), encoding='utf-8')
        b = call([str(dotnet), str(csc), '-noconfig', '@' + str(response)], case/'build.log')
        if b.returncode or not output.is_file(): raise RuntimeError(name + ': mutant compilation failed; see build.log')
        if project == 'Transport': shutil.copyfile(product/'Enf.OcsFFT.Core.dll', case/'Enf.OcsFFT.Core.dll')
        cmd = [sys.executable, str(ROOT/'tools'/probe/'run_linux.py'), '--dotnet', str(dotnet), '--csc', str(csc),
               '--runtime-dir', str(runtime), '--core-dir', str(case), '--out', str(case/'test')]
        result = call(cmd, case/'result.log')
        if result.returncode != 1 or '[FAIL] ' + assertion not in result.stdout:
            raise RuntimeError(name + ': expected behavioral assertion was not caught; see result.log')
        return name

    def ui_test(item):
        name, source, old, new, probe, assertion = item
        text = source.read_text(encoding='utf-8-sig')
        if text.count(old) != 1: raise RuntimeError(name + ': UI mutation anchor missing/ambiguous')
        case = out/name; case.mkdir(); changed = case/source.name
        changed.write_text(text.replace(old, new, 1), encoding='utf-8-sig')
        cmd = [sys.executable, str(ROOT/'tools'/probe/'run_linux.py'), '--dotnet', str(dotnet), '--csc', str(csc),
               '--core-dir', str(product), '--source', str(changed), '--out', str(case/'test')]
        cmd += ['--refs', str(refs)] if probe == 'MeasurementStatsProbe' else ['--runtime-dir', str(runtime)]
        result = call(cmd, case/'result.log')
        if result.returncode != 1 or '[FAIL] ' + assertion not in result.stdout:
            raise RuntimeError(name + ': expected UI assertion was not caught; see result.log')
        return name

    with ThreadPoolExecutor(max_workers=3) as pool:
        caught = list(pool.map(build_and_test, CASES))
    with ThreadPoolExecutor(max_workers=3) as pool:
        caught += list(pool.map(ui_test, UI))
    for name in caught: print('CAUGHT: ' + name, flush=True)
    print('ROUND 489 MUTATIONS: ' + str(len(caught)) + '/' + str(len(CASES)+len(UI)) + ' caught (synthetic/loopback; no board/WPF)')
    return 0

if __name__ == '__main__':
    raise SystemExit(main())
