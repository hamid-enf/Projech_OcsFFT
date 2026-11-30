#!/usr/bin/env python3
"""Real ScopeTapHub stop with deterministic held locks and fake producers.

Includes Scope's actual extracted bundle and hint helpers. The legacy adapters
model R530's inline policies, not methods that existed then. No WPF/board.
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
        raise ValueError('Scope policy method missing or ambiguous: ' + marker)
    start = source.index(marker)
    opening = source.index('{', start)
    depth = 0
    for i in range(opening, len(source)):
        if source[i] == '{': depth += 1
        if source[i] == '}':
            depth -= 1
            if depth == 0: return source[start:i + 1]
    raise ValueError('unbalanced Scope policy method: ' + marker)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--hub-source', type=Path, default=ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs')
    p.add_argument('--scope-source', type=Path, default=ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs')
    p.add_argument('--legacy-adapter', action='store_true')
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve()
    assemblies = [core / 'Enf.OcsFFT.Core.dll', core / 'Enf.OcsFFT.Transport.dll']
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    if any(not x.is_file() for x in assemblies) or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('Core, Transport and runtime required')
    out.mkdir(parents=True)
    scope = a.scope_source.read_text(encoding='utf-8-sig')
    if a.legacy_adapter:
        # R530 gated only on _runDevice and directly replaced the hint.
        bundle = 'private static bool HasDetachedRunBundle(bool liveDevice, Enf.OcsFFT.Core.Acquisition.PlanarLiveSession planar, int planarSourceCount) { return liveDevice; }'
        hint = 'private static string CombineStopAccountingHint(string current, string account) { return account; }'
    else:
        bundle = extract(scope, 'private static bool HasDetachedRunBundle(bool liveDevice, Enf.OcsFFT.Core.Acquisition.PlanarLiveSession planar, int planarSourceCount)')
        hint = extract(scope, 'private static string CombineStopAccountingHint(string current, string account)')
    src = (HERE / 'Program.cs').read_text().replace('// INJECT_BUNDLE_POLICY', bundle).replace('// INJECT_HINT_POLICY', hint)
    generated = out / 'Program.cs'; generated.write_text(src)
    dll = out / 'ScopeHubStopProbe.dll'
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))] + ['-r:' + str(x) for x in assemblies]
    cmd = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3', '-warnaserror+',
           '-target:exe', '-out:' + str(dll)]
    subprocess.run(cmd + refs + [str(generated), str(a.hub_source.resolve())], cwd=ROOT, check=True)
    for path in assemblies: shutil.copyfile(path, out / path.name)
    (out / 'ScopeHubStopProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll), str(out / 'logs')], cwd=out, timeout=60).returncode


if __name__ == '__main__':
    raise SystemExit(main())
