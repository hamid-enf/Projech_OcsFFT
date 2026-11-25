#!/usr/bin/env python3
"""Mutation-test index guards on isolated product copies, not a board or WPF.

Requires a current net472_compile_probe Core output and its response file from
this exact source root. Each mutant is freshly compiled outside the checkout;
setup errors cannot count as caught mutations.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceStreamSource.cs'
PUMP = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs'
SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
MUTANTS = (
    ('index-boundary', CORE,
     'if (first < 0 || first > long.MaxValue - total)',
     'if (first < 0 && first > long.MaxValue - total)',
     'unrepresentable exclusive end rejects and counts the entire frame'),
    ('local-rebase', CORE, 'RebaseLocalIndicesIfNeeded(total);',
     '/* mutant: no local rebase */',
     'local ring coordinates rebase and keep accepting samples after the limit'),
    ('gap-samples', CORE, 'if (_gapSamples > long.MaxValue - gap)',
     'if (_gapSamples < 0)',
     'unrepresentable cumulative gap saturates and explicitly marks uncertainty'),
    ('gap-events', CORE, 'if (_gapCount < int.MaxValue) _gapCount++;',
     'if (_gapCount <= int.MaxValue) _gapCount++;',
     'gap-event count cannot wrap silently'),
    ('pump-propagation', PUMP, 'return _tap.IndexIntegrityAnomaly;', 'return false;',
     'direct and pumped consumers can see the rejected index immediately'),
)


def run(command, cwd, log):
    result = subprocess.run(command, cwd=cwd, text=True, stdout=subprocess.PIPE,
                            stderr=subprocess.STDOUT, timeout=180)
    log.write_text(result.stdout, encoding='utf-8')
    return result


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        ap.add_argument('--' + name, type=Path, required=True)
    a = ap.parse_args(); out, core = a.out.resolve(), a.core_dir.resolve()
    dotnet, csc, runtime = a.dotnet.resolve(), a.csc.resolve(), a.runtime_dir.resolve()
    if out == ROOT or ROOT in out.parents or out.exists():
        ap.error('out must be a new directory outside the checkout')
    rsp_path = core / 'OcsFFT.Core.rsp'
    if not (dotnet.is_file() and csc.is_file() and (runtime / 'System.Private.CoreLib.dll').is_file()
            and (core / 'Enf.OcsFFT.Core.dll').is_file() and rsp_path.is_file()):
        ap.error('current Core output, response file, dotnet, compiler and runtime are required')
    rsp = rsp_path.read_text(encoding='utf-8')
    old_output = '-out:"' + str(core / 'Enf.OcsFFT.Core.dll') + '"'
    if rsp.count(old_output) != 1:
        ap.error('response file output is not this Core directory')
    for source in (CORE, PUMP):
        if rsp.count('"' + str(source) + '"') != 1:
            ap.error('response file must reference each source from this checkout exactly once')
    out.mkdir(parents=True)
    base = [str(dotnet), str(csc)]
    probe = [sys.executable, str(HERE / 'run_linux.py'), '--dotnet', str(dotnet), '--csc', str(csc),
             '--runtime-dir', str(runtime)]

    def core_mutant(item):
        name, source, old, new, expected = item
        folder = out / name; folder.mkdir()
        original = source.read_text(encoding='utf-8-sig')
        if original.count(old) != 1:
            raise RuntimeError(name + ': mutation anchor missing or ambiguous')
        changed = folder / source.name
        changed.write_text(original.replace(old, new, 1), encoding='utf-8-sig')
        product = folder / 'Enf.OcsFFT.Core.dll'
        mutant_rsp = rsp.replace(old_output, '-out:"' + str(product) + '"', 1)
        mutant_rsp = mutant_rsp.replace('"' + str(source) + '"', '"' + str(changed) + '"', 1)
        response = folder / 'Core.rsp'; response.write_text(mutant_rsp, encoding='utf-8')
        build = run(base + ['-noconfig', '@' + str(response)], ROOT, folder / 'build.log')
        if build.returncode or not product.is_file():
            raise RuntimeError(name + ': mutant compilation failed; see build.log')
        result = run(probe + ['--core-dir', str(folder), '--out', str(folder / 'test'),
                              '--index-overflow-diagnostic'], ROOT, folder / 'result.log')
        if result.returncode != 1 or '[FAIL] ' + expected not in result.stdout:
            raise RuntimeError(name + ': expected assertion was not caught; see result.log')
        return name

    with ThreadPoolExecutor(max_workers=3) as pool:
        caught = list(pool.map(core_mutant, MUTANTS))
    for name in caught:
        print('CAUGHT: ' + name)

    folder = out / 'trim-guard'; folder.mkdir()
    scope = SCOPE.read_text(encoding='utf-8-sig')
    old = 'else if (indexAnomaly)'
    if scope.count(old) != 1:
        raise RuntimeError('trim mutation anchor missing or ambiguous')
    changed = folder / SCOPE.name
    changed.write_text(scope.replace(old, 'else if (indexAnomaly && _activeSampleRate < 0)', 1), encoding='utf-8-sig')
    command = [sys.executable, str(ROOT / 'tools/ScopeAutoTrimProbe/run_linux.py'),
               '--dotnet', str(dotnet), '--csc', str(csc), '--runtime-dir', str(runtime),
               '--core-dir', str(core), '--source', str(changed), '--out', str(folder / 'test')]
    result = run(command, ROOT, folder / 'result.log')
    if result.returncode != 1 or '[FAIL] invalid CH1 index makes auto-trim unavailable' not in result.stdout:
        raise RuntimeError('trim-guard: expected assertion was not caught; see result.log')
    print('CAUGHT: trim-guard')
    print('INDEX MUTATIONS: 6/6 caught; isolated synthetic mutants, no board/WPF')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
