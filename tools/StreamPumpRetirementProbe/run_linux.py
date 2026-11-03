#!/usr/bin/env python3
"""Run real Core pump/teardown with a fake tap; extracts Scope wait policy.

The legacy adapter is only a historical negative control for a Core without
StopAndWait. Neither mode is a Windows/WPF run or a hardware STOP test.
"""
import argparse
import json
import shutil
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def extract(source, marker):
    if source.count(marker) != 1:
        raise ValueError('Scope wait method missing or ambiguous')
    start = source.index(marker)
    opening = source.index('{', start)
    depth = 0
    for i in range(opening, len(source)):
        if source[i] == '{': depth += 1
        if source[i] == '}':
            depth -= 1
            if depth == 0: return source[start:i + 1]
    raise ValueError('unbalanced Scope wait method')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--scope-source', type=Path, default=ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs')
    p.add_argument('--legacy-adapter', action='store_true')
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve()
    core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out.exists() or out == ROOT or ROOT in out.parents:
        p.error('out must be new and outside the checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file():
        p.error('fresh Core and runtime required')
    out.mkdir(parents=True)
    scope = a.scope_source.read_text(encoding='utf-8-sig')
    policy = extract(scope, 'private static bool TryRetirePump(StreamPump pump, int millisecondsTimeout)')
    account = extract(scope, 'private static string SummarizeStreamAccounting(PumpedSampleSource[] stages, DeviceStreamSource[] taps)')
    sum_method = extract(scope, 'private static long AddIndexAccounting(long total, long amount, ref bool atLeast)')
    if a.legacy_adapter:
        old = 'pump.StopAndWait(millisecondsTimeout)'
        if policy.count(old) != 1: raise ValueError('legacy adapter anchor missing')
        policy = policy.replace(old, 'LegacyWait(pump, millisecondsTimeout)')
    program = ((HERE / 'Program.cs').read_text()
               .replace('// SCOPE_RETIRE_METHOD', policy)
               .replace('// SCOPE_ACCOUNT_METHOD', account)
               .replace('// SCOPE_SUM_METHOD', sum_method))
    generated = out / 'Program.cs'; generated.write_text(program)
    dll = out / 'StreamPumpRetirementProbe.dll'
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    cmd = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+',
           '-langversion:7.3', '-warnaserror+', '-target:exe', '-main:StreamPumpRetirementProbe',
           '-out:' + str(dll), '-r:' + str(core)]
    if a.legacy_adapter: cmd.append('-define:LEGACY_ADAPTER')
    subprocess.run(cmd + refs + [str(generated), str(ROOT / 'tools/StreamRateIntegrityProbe/Program.cs')], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'StreamPumpRetirementProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll)], cwd=out, timeout=45).returncode


if __name__ == '__main__':
    raise SystemExit(main())
