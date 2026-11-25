#!/usr/bin/env python3
"""Run actual Measurement Suite methods with synthetic chart/hub/UI doubles.

Uses real Core metrics types and Welford code; not WPF or a physical board.
"""
import argparse
import json
import shutil
import subprocess
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]


def block(text, signature):
    start = text.index(signature); opening = text.index('{', start); depth = 0
    for i in range(opening, len(text)):
        if text[i] == '{': depth += 1
        elif text[i] == '}':
            depth -= 1
            if depth == 0: return text[start:i+1]
    raise ValueError('unclosed block: ' + signature)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'core-dir', 'out'): p.add_argument('--'+flag, type=Path, required=True)
    p.add_argument('--source', type=Path, help='isolated Measurement source for mutation testing')
    a = p.parse_args(); out = a.out.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file(): p.error('compile Core first')
    source = (a.source or ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs').read_text(encoding='utf-8-sig')
    signatures = ('private sealed class WelfordMetricAccumulator', 'private sealed class StatisticsContext',
                  'private void OnDspModeChanged(', 'private void OnRefChannelChanged(',
                  'private bool TryCaptureFromScopeTap(', 'private void RenderFullCapture(',
                  'private void RefreshMeasurementsOnly(',
                  'private bool ObserveStatisticsContext(', 'private void ResetAllStatAccumulators(',
                  'private void OnResetCaptureStats(', 'private void AccumulateCaptureStatistics(')
    methods = '\n'.join(block(source, s) for s in signatures)
    template = (Path(__file__).parent/'Harness.cs').read_text(encoding='utf-8')
    if template.count('// INSERT_METHODS') != 1: raise ValueError('expected one insertion point')
    capture_call = 'RenderFullCapture(false, true);' if 'bool countAsCapture' in source else 'RenderFullCapture(false);'
    template = template.replace('// INSERT_METHODS', methods).replace('// CAPTURE_CALL', capture_call)
    out.mkdir(parents=True); src = out/'ActualMeasurementStats.cs'; src.write_text(template, encoding='utf-8')
    exe = out/'MeasurementStatsProbe.exe'
    refs = ['-r:'+str(a.refs/(n+'.dll')) for n in ('mscorlib','System','System.Core')]
    subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3',
        '-warnaserror+','-target:exe','-out:'+str(exe),'-r:'+str(core),str(src)] + refs, cwd=ROOT,check=True)
    shutil.copyfile(core,out/core.name)
    (out/'MeasurementStatsProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{
        'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}})+'\n')
    return subprocess.run([str(a.dotnet),str(exe)],cwd=ROOT).returncode


if __name__ == '__main__': raise SystemExit(main())
