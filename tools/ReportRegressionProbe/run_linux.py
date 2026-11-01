#!/usr/bin/env python3
"""Compile real signal source files with Roslyn on a supplied .NET Core 3.1.

The executable and runtimeconfig are created only in a caller-selected scratch
folder outside the checkout. This is not a Windows, WPF, firmware or board test.
"""
import argparse
import json
import re
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core'
HERE = Path(__file__).resolve().parent


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--dotnet', required=True)
    ap.add_argument('--csc', required=True)
    ap.add_argument('--runtime-dir', required=True)
    ap.add_argument('--out', required=True)
    ap.add_argument('--group', default='')
    args = ap.parse_args()
    rt = Path(args.runtime_dir).resolve()
    if not rt.name.startswith('3.1.') or not (rt / 'System.Private.CoreLib.dll').is_file():
        ap.error('runtime-dir must contain .NET Core 3.1')
    out = Path(args.out).resolve()
    if out == ROOT or ROOT in out.parents:
        ap.error('output must be outside the checkout')
    out.mkdir(parents=True, exist_ok=True)
    dll = out / 'ReportRegressionProbe.dll'
    if dll.exists():
        dll.unlink()
    # The isolated probe's enum shim must not diverge from the real recipe.
    recipe = (CORE / 'Signals/SignalRecipe.cs').read_text(encoding='utf-8-sig')
    enum = re.search(r'public\s+enum\s+SequenceAdvanceMode\s*\{([^}]*)\}', recipe, re.S)
    if not enum or re.sub(r'\s+', '', enum.group(1)) != 'Auto,Trigger':
        raise RuntimeError('SequenceAdvanceMode shim differs from production')
    sources = [HERE / 'Program.cs', HERE / 'SequenceSupport.cs', CORE / 'NumericGuard.cs'] + [CORE / 'Signals' / name
        for name in ['SignalGenerator.cs', 'PrbsGenerator.cs', 'ModulationMath.cs', 'IqSignal.cs', 'FaultInjection.cs', 'ArbEditStack.cs', 'SequenceSource.cs', 'ExpressionEvaluator.cs', 'SignalTableParser.cs']]
    refs = ['-r:' + str(path) for path in sorted(rt.glob('*.dll'))]
    command = [args.dotnet, args.csc, '-nologo', '-noconfig', '-nostdlib+',
               '-langversion:7.3', '-target:exe', '-warnaserror+', '-out:' + str(dll)]
    subprocess.run(command + refs + [str(x) for x in sources], check=True, cwd=ROOT)
    if not dll.is_file():
        raise RuntimeError('compiler returned success without the executable')
    (out / 'ReportRegressionProbe.runtimeconfig.json').write_text(json.dumps({
        'runtimeOptions': {'tfm': 'netcoreapp3.1', 'framework': {
            'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    command = [args.dotnet, str(dll)]
    if args.group:
        command.append(args.group)
    subprocess.run(command, check=True, cwd=ROOT)


if __name__ == '__main__':
    main()
