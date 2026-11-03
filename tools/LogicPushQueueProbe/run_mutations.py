#!/usr/bin/env python3
"""Build isolated bounded-queue Transport mutants and require specific probe failures.

Uses a fresh net472_compile_probe build and response file from this checkout.
The mutants and their logs stay outside the repository; setup failure is not
counted as a caught mutant. No Windows, firmware or real-board test is implied.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs'
MUTANTS = (
    ('discard-oldest',
     'EnfFaultCounters.Increment(ref _logicPushQueueRejectedEvents);\n                        continue;',
     'EnfFaultCounters.Increment(ref _logicPushQueueRejectedEvents);\n                        _logicPushQueue.Dequeue(); continue;',
     'overflow keeps the oldest queued event available before the error'),
    ('accept-suffix',
     'if (_logicPushQueueOverflowed || _logicPushQueue.Count >= LogicPushQueueCap)',
     'if (_logicPushQueue.Count >= LogicPushQueueCap)',
     'every rejected event is counted, not treated as a sample-loss count'),
    ('abort-before-prefix',
     'if (_logicPushQueue.Count > 0)\n                {\n                    ev = _logicPushQueue.Dequeue();',
     'if (_logicPushQueue.Count > 0 && !_logicPushQueueOverflowed)\n                {\n                    ev = _logicPushQueue.Dequeue();',
     'overflow keeps the oldest queued event available before the error'),
    ('wrap-count', 'EnfFaultCounters.Increment(ref _logicPushQueueRejectedEvents);',
     'Interlocked.Increment(ref _logicPushQueueRejectedEvents);',
     'rejected-event diagnostic saturates rather than wrapping'),
    ('stale-count', 'Interlocked.Exchange(ref _logicPushQueueRejectedEvents, 0);',
     '/* diagnostic not reset */',
     'new arm reset admits a new sequence and clears per-run overflow diagnostics'),
)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'refs', 'core-dir', 'out'):
        ap.add_argument('--' + name, type=Path, required=True)
    a = ap.parse_args(); out, core = a.out.resolve(), a.core_dir.resolve()
    if out == ROOT or ROOT in out.parents or out.exists():
        ap.error('out must be a new directory outside the checkout')
    rsp = core / 'OcsFFT.Transport.rsp'
    core_dll, transport_dll = core / 'Enf.OcsFFT.Core.dll', core / 'Enf.OcsFFT.Transport.dll'
    if not all(p.is_file() for p in (a.dotnet, a.csc, rsp, core_dll, transport_dll)):
        ap.error('fresh product DLLs, Transport response file, dotnet and compiler are required')
    original_rsp = rsp.read_text(encoding='utf-8')
    source_ref = '"' + str(SOURCE) + '"'
    output_ref = '-out:"' + str(transport_dll) + '"'
    if original_rsp.count(source_ref) != 1 or original_rsp.count(output_ref) != 1:
        ap.error('response file must be generated for this checkout and supplied build')
    out.mkdir(parents=True)

    def mutant(item):
        name, old, new, expected = item
        folder = out / name; folder.mkdir()
        source = SOURCE.read_text(encoding='utf-8-sig')
        if source.count(old) != 1:
            raise RuntimeError(name + ': mutation anchor absent or ambiguous')
        changed = folder / SOURCE.name
        changed.write_text(source.replace(old, new, 1), encoding='utf-8-sig')
        shutil.copy2(core_dll, folder / core_dll.name)
        product = folder / transport_dll.name
        replacement = original_rsp.replace(source_ref, '"' + str(changed) + '"', 1)
        replacement = replacement.replace(output_ref, '-out:"' + str(product) + '"', 1)
        response = folder / 'transport.rsp'; response.write_text(replacement, encoding='utf-8')
        result = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@' + str(response)],
                                cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=120)
        (folder / 'build.log').write_text(result.stdout, encoding='utf-8')
        if result.returncode != 0 or not product.is_file():
            raise RuntimeError(name + ': mutant failed to compile, not counted as caught')
        cmd = [sys.executable, str(HERE / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
               '--refs', str(a.refs), '--core-dir', str(folder), '--out', str(folder / 'test')]
        result = subprocess.run(cmd, cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=120)
        (folder / 'result.log').write_text(result.stdout, encoding='utf-8')
        if result.returncode != 1 or '[FAIL] ' + expected not in result.stdout:
            raise RuntimeError(name + ': expected probe assertion was not caught; see result.log')
        return name

    with ThreadPoolExecutor(max_workers=2) as pool:
        caught = list(pool.map(mutant, MUTANTS))
    for name in caught:
        print('CAUGHT: ' + name)
    print('LOGIC QUEUE MUTATIONS: {0}/{0} caught; isolated synthetic mutants, no board'.format(len(MUTANTS)))
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
