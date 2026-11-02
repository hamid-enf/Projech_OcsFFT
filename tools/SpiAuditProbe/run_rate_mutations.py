#!/usr/bin/env python3
"""Check SPI observed-rate diagnostics with compilable, named mutants.

Rebuilds a fresh control and each mutated Core from the given response file.
All scratch output stays outside the checkout; none is a board/WPF/throughput test.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import re
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core'
SOURCE = CORE / 'Signals/Decoders/SpiDecoder.cs'
MUTANTS = (
    ('wrong-factor', '(capture.SampleRateHz / samplesPerClock) * 8.0',
     '(capture.SampleRateHz / samplesPerClock) * 4.0',
     'SPI sparse rate target uses actual observed clock and never promises hardware support'),
    ('wrong-ratio', '(capture.SampleRateHz / samplesPerClock) * 8.0',
     '(capture.SampleRateHz * samplesPerClock) * 8.0',
     'SPI sparse rate target uses actual observed clock and never promises hardware support'),
    ('overflow-unreported', 'double.IsInfinity(rateTarget)', 'double.IsNaN(rateTarget)',
     'SPI sparse rate target uses actual observed clock and never promises hardware support'),
    ('missing-hardware-caveat', 'the target may exceed hardware limits and does not prove timing.',
     'the target guarantees physical timing.',
     'SPI sparse rate target uses actual observed clock and never promises hardware support'),
    ('cross-seam-period', 'seamIndex++;\n                    lastRise = -1;\n                    previous = capture.Level(sclk, i);',
     'seamIndex++;\n                    previous = capture.Level(sclk, i);',
     'SPI sample-rate target never measures a clock period across a seam'),
    ('insufficient-periods', 'return periodCount < 4 ? 0.0 : shortestPeriod;',
     'return periodCount < 3 ? 0.0 : shortestPeriod;',
     'SPI sparse target requires four observed full periods'),
)


def fingerprints():
    files = sorted(CORE.rglob('*.cs')) + [HERE / x for x in
        ('Program.cs', 'report_vectors.json', 'run_linux.py', 'run_rate_mutations.py')]
    return {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest()
            for p in files if not {'bin', 'obj'}.intersection(p.relative_to(ROOT).parts)}


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        ap.add_argument('--' + name, type=Path, required=True)
    a = ap.parse_args(); out = a.out.resolve(); core = a.core_dir.resolve()
    runtime = a.runtime_dir.resolve(); dll = core / 'Enf.OcsFFT.Core.dll'; rsp = core / 'OcsFFT.Core.rsp'
    if out.exists() or out == ROOT or ROOT in out.parents:
        ap.error('out must be new and outside the checkout')
    if not (a.dotnet.is_file() and a.csc.is_file() and dll.is_file() and rsp.is_file()
            and (runtime / 'System.Private.CoreLib.dll').is_file()):
        ap.error('fresh Core response file, compiler, dotnet and runtime are required')
    response = rsp.read_text(encoding='utf-8')
    source_ref = '"' + str(SOURCE) + '"'; output_ref = '-out:"' + str(dll) + '"'
    if response.count(source_ref) != 1 or response.count(output_ref) != 1:
        ap.error('response file must name this checkout and the supplied build')
    before = fingerprints(); original = SOURCE.read_text(encoding='utf-8-sig'); out.mkdir(parents=True)

    def run_one(item):
        name, old, new, expected = item
        folder = out / name; folder.mkdir(); product = folder / dll.name
        text = response.replace(output_ref, '-out:"' + str(product) + '"', 1)
        if old is not None:
            if original.count(old) != 1:
                raise RuntimeError(name + ': anchor absent or ambiguous')
            changed = folder / SOURCE.name
            changed.write_text(original.replace(old, new, 1), encoding='utf-8-sig')
            text = text.replace(source_ref, '"' + str(changed) + '"', 1)
        mutant_rsp = folder / 'core.rsp'; mutant_rsp.write_text(text, encoding='utf-8')
        build = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '-checked+', '@' + str(mutant_rsp)],
                               cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=120)
        (folder / 'build.log').write_text(build.stdout, encoding='utf-8')
        if build.returncode or not product.is_file():
            raise RuntimeError(name + ': build failure is not a caught mutation')
        cmd = [sys.executable, str(HERE / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
               '--runtime-dir', str(runtime), '--core-dir', str(folder), '--out', str(folder / 'test')]
        result = subprocess.run(cmd, cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=120)
        (folder / 'result.log').write_text(result.stdout, encoding='utf-8')
        if expected is None:
            summary = re.search(r'SPI AUDIT: ([0-9]+) passed / 0 failed', result.stdout)
            if result.returncode or summary is None or int(summary.group(1)) < 59:
                raise RuntimeError('fresh control failed or dropped assertions; see result.log')
        elif result.returncode != 1 or '[FAIL] ' + expected not in result.stdout:
            raise RuntimeError(name + ': named behavioral assertion missing; see result.log')
        return name

    run_one(('control', None, None, None))
    with ThreadPoolExecutor(max_workers=3) as pool:
        caught = list(pool.map(run_one, MUTANTS))
    if before != fingerprints():
        raise RuntimeError('source changed while testing')
    (out / 'source-sha256.json').write_text(json.dumps(before, indent=2, sort_keys=True) + '\n')
    for name in caught:
        print('CAUGHT: ' + name)
    print('SPI RATE MUTATIONS: {0}/{0} caught by named assertions; synthetic'.format(len(MUTANTS)))
    return 0


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exc:
        print('SETUP/TEST ERROR: ' + str(exc), file=sys.stderr)
        raise SystemExit(2)
