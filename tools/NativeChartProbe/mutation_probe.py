#!/usr/bin/env python3
"""Mutation-check the pure and fake-WPF chart probes using scratch copies.

Each mutant must COMPILE and then FAIL a probe assertion. Product files are
never modified. This is a limited test-quality check, not a WPF bench test.
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
NATIVE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting.Native'
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Workbench.cs'
PURE = ROOT / 'tools/NativeChartProbe/Program.cs'
STUB = ROOT / 'tools/NativeChartWpfStubProbe'
MODEL = [NATIVE / 'NativeTrace.cs', NATIVE / 'NativeViewport.cs', NATIVE / 'NativeProjection.cs']
COMMON = MODEL + [APP / 'ChartLabSamples.cs']
CASES = [
    ('break marker ignored', False, NATIVE / 'NativeProjection.cs', 'trace.BreakBefore(i) || ', ''),
    ('nonfinite values not gaps', False, NATIVE / 'NativeProjection.cs',
     ' || !NativeTrace.IsFinite(y0) || !NativeTrace.IsFinite(y1)', ''),
    ('digital incorrectly rendered as analog', False, NATIVE / 'NativeProjection.cs',
     'if (trace.Mode == NativeTraceMode.DigitalStep)', 'if (trace.Mode == NativeTraceMode.Analog)'),
    ('pointer anchor ignored', False, NATIVE / 'NativeViewport.cs',
     'double anchor = view.XMin + anchorFraction * view.XSpan;', 'double anchor = view.XMin + 0.5 * view.XSpan;'),
    ('pan not clamped', False, NATIVE / 'NativeViewport.cs',
     'Math.Max(dataMin, Math.Min(dataMax - view.XSpan, view.XMin + shift))', 'view.XMin + shift'),
    ('precision guard removed', False, NATIVE / 'NativeProjection.cs',
     'const double maxNormalized = 1048576.0;', 'const double maxNormalized = double.MaxValue;'),
    ('lab mislabeled SIM', False, CORE, 'return WorkbenchInstrumentTier.DevelopmentLab;',
     'return WorkbenchInstrumentTier.SimulationDemo;'),
    ('lab not after audio', False, CORE,
     'new Instrument(AudioAnalyzer, "Audio Analyzer"),\n            new Instrument(NativeChartLab, "ENF Chart Lab"),',
     'new Instrument(NativeChartLab, "ENF Chart Lab"),\n            new Instrument(AudioAnalyzer, "Audio Analyzer"),'),
    ('demo gap filled', False, APP / 'ChartLabSamples.cs',
     'for (int i = 460; i <= 500; i++) y[i] = double.NaN;', 'for (int i = 460; i <= 500; i++) y[i] = 0;'),
    ('digital button disconnected', True, APP / 'NativeChartLabWindow.cs',
     'digital.Click += delegate { LoadDigital(); };', ''),
    ('synthetic label removed', True, APP / 'NativeChartLabWindow.cs',
     'EXPERIMENTAL · SYNTHETIC DATA ONLY · NO BOARD INPUT', 'EXPERIMENTAL · LIVE DATA'),
    ('wheel direction reversed', True, NATIVE / 'NativeChartSurface.cs',
     'e.Delta > 0 ? 0.8 : 1.25', 'e.Delta > 0 ? 1.25 : 0.8'),
    ('fit button disconnected', True, APP / 'NativeChartLabWindow.cs',
     'fit.Click += delegate { _chart.Fit(); };', 'fit.Click += delegate { _chart.InvalidateVisual(); };'),
    ('failed projection publishes stale trace', True, NATIVE / 'NativeChartSurface.cs',
     'List<NativeSegment> next = NativeProjection.Build(trace, fit);\n            _trace = trace;\n            _fit = fit;',
     '_trace = trace;\n            _fit = fit;\n            List<NativeSegment> next = NativeProjection.Build(trace, fit);'),
    ('lost capture still drags', True, NATIVE / 'NativeChartSurface.cs',
     'protected override void OnLostMouseCapture(MouseEventArgs e)\n        {\n            _dragging = false;',
     'protected override void OnLostMouseCapture(MouseEventArgs e)\n        {\n            _dragging = true;'),
]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--dotnet', required=True)
    p.add_argument('--csc', required=True)
    p.add_argument('--runtime-dir', required=True)
    p.add_argument('--out', required=True)
    args = p.parse_args()
    rt = Path(args.runtime_dir).resolve()
    out = Path(args.out).resolve()
    if out == ROOT or ROOT in out.parents or not rt.name.startswith('3.1.') or not (rt / 'System.Private.CoreLib.dll').is_file():
        p.error('use a scratch --out and a valid .NET Core 3.1 --runtime-dir')
    out.mkdir(parents=True, exist_ok=True)
    references = ['-r:' + str(f) for f in sorted(rt.glob('*.dll'))]
    base = [args.dotnet, args.csc, '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
            '-target:exe', '-warnaserror+'] + references
    killed = 0
    with tempfile.TemporaryDirectory(prefix='native-chart-mutants-', dir=str(out)) as tmp:
        temp = Path(tmp)
        for i, (name, fake, target, old, new) in enumerate(CASES):
            text = target.read_text(encoding='utf-8-sig')
            if text.count(old) != 1:
                raise RuntimeError(name + ': mutation anchor not unique')
            mutant = temp / ('mutant_' + str(i) + '.cs')
            mutant.write_text(text.replace(old, new, 1), encoding='utf-8')
            sources = list(COMMON)
            if fake:
                sources += [NATIVE / 'NativeChartSurface.cs', APP / 'NativeChartLabWindow.cs',
                            STUB / 'FakeWpf.cs', STUB / 'Program.cs']
            else:
                sources += [CORE, PURE]
            sources = [mutant if f == target else f for f in sources]
            dll = temp / ('Mutant' + str(i) + '.dll')
            config = temp / ('Mutant' + str(i) + '.runtimeconfig.json')
            config.write_text(json.dumps({'runtimeOptions': {'tfm': 'netcoreapp3.1',
                'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}))
            compile_result = subprocess.run(base + ['-out:' + str(dll)] + list(map(str, sources)),
                                            cwd=str(ROOT), capture_output=True, text=True)
            if compile_result.returncode or not dll.is_file():
                raise RuntimeError(name + ': mutant did not compile; invalid mutation\n' + compile_result.stdout + compile_result.stderr)
            result = subprocess.run([args.dotnet, str(dll)], cwd=str(ROOT), capture_output=True, text=True)
            if result.returncode == 0 or 'FAIL:' not in result.stdout:
                raise RuntimeError(name + ': mutant was not rejected by a named assertion\n' + result.stdout + result.stderr)
            killed += 1
            print('CAUGHT:', name, flush=True)
    print('MUTATION PROBE: {}/{} compilable mutants caught by named assertions'.format(killed, len(CASES)))
    print('No product files changed; this does not validate real WPF or hardware.')


if __name__ == '__main__':
    main()
