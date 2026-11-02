#!/usr/bin/env python3
"""Run actual Measurement rainflow UI logic against product Core, fake UI only."""
import argparse
import json
import re
import shutil
import subprocess
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method  # noqa: E402


def verify_limits(source, harness):
    """Fail closed if the fake UI's resource caps drift from the product."""
    for name in ('MaxRainflowSamples', 'MaxRainflowScanSamples'):
        pattern = r'^\s*private\s+const\s+int\s+' + re.escape(name) + r'\s*=\s*(\d+)\s*;'
        real = re.findall(pattern, source, flags=re.MULTILINE)
        fake = re.findall(pattern, harness, flags=re.MULTILINE)
        if len(real) != 1 or len(fake) != 1 or real[0] != fake[0]:
            raise ValueError('Rainflow product/harness limit drift or ambiguous declaration: ' + name)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--source', type=Path, help='isolated mutated Measurement source')
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide runtime')
    source = (a.source or ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs').read_text(encoding='utf-8-sig')
    method = extract_method(source, 'private void UpdateRainflow(')
    template = (HERE / 'Harness.cs').read_text(encoding='utf8')
    verify_limits(source, template)
    if template.count('// INSERT_METHOD') != 1: raise ValueError('missing insertion marker')
    out.mkdir(parents=True); harness = out / 'ActualRainflow.cs'; harness.write_text(template.replace('// INSERT_METHOD', method))
    dll = out / 'RainflowIntegrity.dll'; refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
                    '-target:exe', '-warnaserror+', '-nowarn:0414', '-out:' + str(dll), '-r:' + str(core)] + refs
                   + [str(harness)], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'RainflowIntegrity.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll)], cwd=out, timeout=180).returncode


if __name__ == '__main__':
    raise SystemExit(main())
