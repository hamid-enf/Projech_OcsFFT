#!/usr/bin/env python3
"""Compile and execute exact Measurement Suite methods with real Core types.

No product source is modified; WPF and acquisition are not executed.
"""
import argparse
import json
import shutil
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def method(text, signature):
    start = text.index(signature)
    opening = text.index('{', start)
    depth = 0
    for pos in range(opening, len(text)):
        if text[pos] == '{': depth += 1
        elif text[pos] == '}':
            depth -= 1
            if depth == 0: return text[start:pos + 1]
    raise ValueError('unclosed method')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args()
    out = a.out.resolve()
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
    core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if not core.is_file(): p.error('compile Core first')
    product = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs').read_text(encoding='utf-8-sig')
    methods = '\n'.join(method(product, s) for s in (
        'private static double ExtractCycleMetric(IeeeCycleRecord c, string metric)',
        'private static string FormatSlewRate(double voltsPerSec)'))
    template = (ROOT / 'tools/MeasurementRegressionProbe/Harness.cs').read_text(encoding='utf-8')
    if template.count('// INSERT_PRODUCT_METHODS') != 1: raise ValueError('harness token must be unique')
    out.mkdir(parents=True)
    source = out / 'ExtractedMeasurementMethods.cs'
    source.write_text(template.replace('// INSERT_PRODUCT_METHODS', methods), encoding='utf-8')
    exe = out / 'MeasurementRegressionProbe.exe'
    refs = ['-r:' + str(a.refs / (name + '.dll')) for name in ('mscorlib', 'System', 'System.Core')]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
        '-warnaserror+', '-target:exe', '-out:' + str(exe), '-r:' + str(core), str(source)] + refs, cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'MeasurementRegressionProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}) + '\n')
    subprocess.run([str(a.dotnet), str(exe)], cwd=ROOT, check=True)


if __name__ == '__main__': main()
