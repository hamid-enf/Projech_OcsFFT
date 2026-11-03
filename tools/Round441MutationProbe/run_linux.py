#!/usr/bin/env python3
"""Compile isolated regression mutants and require their named tests to fail.

All mutated sources, binaries, and outputs stay in a new external scratch
folder. Probes exercise synthetic fixtures only: no Windows/WPF/board claim.
"""
import argparse
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core'
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App'
CHART = ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs'

# name, file, before, after, runner, assertion text
CORE_CASES = [
    ('scope sample loses exact JSON formatter', 'Signals/ScopeExport.cs',
     'writer.Write(Json.FormatDouble(channels[c][channels[c].Length - rows + i]));',
     'writer.Write(channels[c][channels[c].Length - rows + i].ToString("R", CultureInfo.InvariantCulture));',
     'reported', 'R67 streaming JSON preserves exact double bits'),
    ('scope t0 loses exact JSON formatter', 'Signals/ScopeExport.cs',
     'writer.Write("\\\"t0_s\\\": "); writer.Write(Json.FormatDouble(t0Seconds));',
     'writer.Write("\\\"t0_s\\\": "); writer.Write(t0Seconds.ToString("R", CultureInfo.InvariantCulture));',
     'reported', 'R67 streaming JSON preserves exact double bits'),
    ('R184 tamper fixture changes no value', 'SelfTest/SelfTestCases.cs',
     'tamperedRoot["nominal_vref_v"] = 3.25;', 'tamperedRoot["nominal_vref_v"] = 3.3;',
     'reported', 'R184 calibration: changing the parsed nominal VREF'),
    ('R184 hash validation disabled', 'Calibration/HardwareCalibration.cs',
     'if (!string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase))',
     'if (expectedHash == null)', 'reported', 'R184 calibration: changing the parsed nominal VREF'),
    ('live SPI retains the first rather than latest guides', 'Signals/Decoders/SpiDecoder.cs',
     'return DecodeCore(capture, config, true);', 'return DecodeCore(capture, config, false);',
     'spi', 'bounded guides retain the first or latest observed cells'),
    ('SPI ignores sampled clock-data coincidence', 'Signals/Decoders/SpiDecoder.cs',
     'bool transitionAtSample = capture.Level(lane, i - 1) != bit;', 'bool transitionAtSample = false;',
     'spi', 'sample-coincident MOSI change marks affected word'),
    ('SPI ignores selected bit order', 'Signals/Decoders/SpiDecoder.cs',
     'if (msbFirst)\n                {\n                    value = (value << 1) | bit;',
     'if (wordBits > 0)\n                {\n                    value = (value << 1) | bit;',
     'spi', 'independent edge fixture: modes, bit orders'),
    ('sequence validation again permits non-finite duration', 'Signals/SignalRecipe.cs',
     'if (!TryDurationSamples(step.DurationSec, SampleRateHz, out stepSamples))',
     'if (step.DurationSec <= 0)', 'duration', 'sequence rejects NaN duration before factory conversion'),
    ('duration allows a sub-sample budget', 'Signals/SignalRecipe.cs',
     'if (!(count >= 1.0) || count >= 9223372036854775808.0) return false;',
     'if (count < 0.0 || count >= 9223372036854775808.0) return false;',
     'duration', 'sequence rejects less than one sample'),
    ('duration accepts the first unrepresentable Int64 count', 'Signals/SignalRecipe.cs',
     'count >= 9223372036854775808.0', 'count > 9223372036854775808.0',
     'duration', 'sequence rejects the first unrepresentable Int64 sample count'),
    ('duration rounds rather than preserving truncation', 'Signals/SignalRecipe.cs',
     'samples = (long)count;', 'samples = (long)Math.Round(count);',
     'duration', 'valid fractional sequence budgets retain previous truncation'),
    ('sample-rate validation permits NaN and infinity', 'Signals/SignalRecipe.cs',
     'if (!(SampleRateHz > 0) || double.IsInfinity(SampleRateHz)) return "Sample rate must be finite and positive.";',
     'if (SampleRateHz <= 0) return "Sample rate must be positive.";',
     'duration', 'zero, NaN and infinite sample rates are rejected across recipe kinds'),
    ('burst period bypasses finite sample-budget validation', 'Signals/SignalRecipe.cs',
     'if (!TryDurationSamples(BurstPeriodSec, SampleRateHz, out periodSamples))',
     'if (BurstPeriodSec < 0)', 'duration', 'burst rejects NaN period'),
]
STATS_CASES = [
    ('ignores tap population epoch', 'TapEpoch == other.TapEpoch', 'true', 'primary observed gap/frontend epoch starts a new population'),
    ('ignores subscriber epoch', 'Subscription == other.Subscription', 'true', 'a new subscriber epoch starts a new population'),
    ('ignores file identity', 'ReferenceEquals(File, other.File)', 'true', 'a different file identity starts a new population'),
    ('ignores sample count', 'SampleCount == other.SampleCount', 'true', 'a different sample count starts a new population'),
    ('ignores sample rate', 'Rate == other.Rate', 'true', 'a different sample rate starts a new population'),
    ('ignores threshold settings', 'Low == other.Low && Mid == other.Mid && High == other.High',
     'true', 'changed thresholds reanalyze the displayed capture as N=1'),
    ('ignores conditioning', 'Dsp == other.Dsp', 'true', 'changed conditioning reanalyzes the displayed capture as N=1'),
    ('ignores gate end', 'GateEnd == other.GateEnd', 'true', 'changed gate reanalyzes the displayed capture as N=1'),
]
HUB_CASES = [
    ('gap does not advance channel epoch',
     'ScopeTapHub.AdvanceMsoBoundaryEpoch();\n                unchecked { _measurementEpochVersion++; }\n                _wireGapSeq++;',
     'ScopeTapHub.AdvanceMsoBoundaryEpoch();\n                _wireGapSeq++;',
     'noted primary gap advances the population epoch'),
    ('unverified marker does not advance channel epoch',
     'ScopeTapHub.AdvanceMsoBoundaryEpoch();\n                unchecked { _measurementEpochVersion++; }\n                _msoEpochStart = _written;\n                // Keep the captured epoch',
     'ScopeTapHub.AdvanceMsoBoundaryEpoch();\n                _msoEpochStart = _written;\n                // Keep the captured epoch',
     'unverified front-end marker advances epoch'),
    ('snapshot loses copied population epoch', 'measurementEpoch = _measurementEpochVersion;', 'measurementEpoch = 0;',
     'front-end change advances the primary epoch'),
]
CHART_CASES = [
    ('clearing one named owner clears all families',
     'RemoveAnnotationGroup(group);\n                _namedPointMarkerAnnotations.Remove(owner);',
     'ClearMarkers();', 'clearing search leaves mask and unrelated annotation families'),
    ('global clear forgets named owners',
     'foreach (System.Collections.Generic.List<AnnotationBase> group in _namedPointMarkerAnnotations.Values)\n                RemoveAnnotationGroup(group);',
     'foreach (System.Collections.Generic.List<AnnotationBase> group in _namedPointMarkerAnnotations.Values)\n                if (group == null) RemoveAnnotationGroup(group);',
     'global clear removes every owned marker group'),
]


def replace(text, old, new, name):
    if text.count(old) != 1:
        raise RuntimeError(name + ': mutation anchor appears %d times' % text.count(old))
    return text.replace(old, new, 1)


def check(result, name, assertion, log):
    log.write_text(result.stdout + result.stderr, encoding='utf-8')
    if result.returncode == 0 or not any(line.lstrip().startswith('[FAIL]') and assertion in line for line in result.stdout.splitlines()):
        raise RuntimeError(name + ': expected named failure missing; exit ' + str(result.returncode) + '\n' + result.stdout + result.stderr)
    print('CAUGHT: ' + name, flush=True)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); core = a.core_dir.resolve(); rt = a.runtime_dir.resolve()
    rsp_path = core / 'OcsFFT.Core.rsp'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not rsp_path.is_file() or not (core / 'Enf.OcsFFT.Core.dll').is_file(): p.error('fresh Core DLL and response required')
    out.mkdir(parents=True); rsp = rsp_path.read_text(encoding='utf-8')
    common = ['--dotnet', str(a.dotnet), '--csc', str(a.csc), '--core-dir', str(core)]
    for i, (name, rel, old, new, runner, assertion) in enumerate(CORE_CASES):
        target = CORE / rel; case = out / ('core-%02d' % i); case.mkdir()
        mutated = case / 'Mutated.cs'; mutated.write_text(replace(target.read_text(encoding='utf-8-sig'), old, new, name), encoding='utf-8')
        dll = case / 'Enf.OcsFFT.Core.dll'; src = '"' + str(target) + '"'; dst = '"' + str(core / dll.name) + '"'
        if rsp.count(src) != 1 or rsp.count(dst) != 1: raise RuntimeError(name + ': response paths changed')
        response = case / 'Core.rsp'; response.write_text(rsp.replace(src, '"' + str(mutated) + '"').replace(dst, '"' + str(dll) + '"'))
        build = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@' + str(response)], cwd=ROOT, capture_output=True, text=True)
        if build.returncode or not dll.is_file(): raise RuntimeError(name + ': mutant failed to compile\n' + build.stdout + build.stderr)
        script = {'reported': 'ReportedSelfTestProbe', 'spi': 'SpiAuditProbe',
                  'duration': 'SignalDurationProbe'}[runner]
        cmd = [sys.executable, str(ROOT / 'tools' / script / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
               '--runtime-dir', str(rt), '--core-dir', str(case), '--out', str(case / 'run')]
        check(subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True), name, assertion, case / 'result.log')

    groups = [
        ('stats', APP / 'Views/MeasurementSuiteWindow.xaml.cs', STATS_CASES,
         ROOT / 'tools/MeasurementStatsProbe/run_linux.py', ['--refs', str(a.refs)]),
        ('hub', APP / 'Services/ScopeTapHub.cs', HUB_CASES,
         ROOT / 'tools/MeasurementStatsProbe/run_hub_linux.py', ['--runtime-dir', str(rt)]),
    ]
    for prefix, source, cases, runner, extra in groups:
        text = source.read_text(encoding='utf-8-sig')
        for i, (name, old, new, assertion) in enumerate(cases):
            case = out / ('%s-%02d' % (prefix, i)); case.mkdir()
            mutated = case / 'Mutated.cs'; mutated.write_text(replace(text, old, new, name), encoding='utf-8')
            cmd = [sys.executable, str(runner)] + common + extra + ['--source', str(mutated), '--out', str(case / 'run')]
            check(subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True), name, assertion, case / 'result.log')

    chart = CHART.read_text(encoding='utf-8-sig')
    for i, (name, old, new, assertion) in enumerate(CHART_CASES):
        case = out / ('chart-%02d' % i); case.mkdir()
        mutated = case / 'Mutated.cs'; mutated.write_text(replace(chart, old, new, name), encoding='utf-8')
        cmd = [sys.executable, str(ROOT / 'tools/ScopeMarkerProbe/run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
               '--runtime-dir', str(rt), '--chart-source', str(mutated), '--out', str(case / 'run')]
        check(subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True), name, assertion, case / 'result.log')
    total = len(CORE_CASES) + len(STATS_CASES) + len(HUB_CASES) + len(CHART_CASES)
    print('R441 MUTATIONS: %d/%d compiled mutants caught; checkout untouched' % (total, total))


if __name__ == '__main__':
    main()
