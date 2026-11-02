#!/usr/bin/env python3
"""Compile isolated seam-phase Core mutants and require named SPI probe failures.

Requires Core DLL and response file from a fresh build of this checkout. Both
mutants and logs stay in a new directory outside it. This synthetic quality
check is not an independent hardware or Windows test.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicFilter.cs'
MUTANTS = (
    ('overflowing-normalization',
     'int segOff = segmentOffset % segmentLength;\n            if (segOff < 0) segOff += segmentLength;',
     'int segOff = ((segmentOffset % segmentLength) + segmentLength) % segmentLength;',
     'large uniform phase preserves observed SPI seam for all modes and guide policies'),
    ('negative-phase', 'if (segOff < 0) segOff += segmentLength;',
     'if (segOff == int.MinValue) segOff += segmentLength;',
     'uniform seam phase handles full Int32 offsets without overflow'),
    ('off-by-one', 'segOff == 0 ? segmentLength : (segmentLength - segOff)',
     'segOff == 0 ? segmentLength : (segmentLength - segOff + 1)',
     'uniform seam phase matches independent Int64 oracle'),
    ('overflow-final-step',
     'int seam = firstSeam;\n            for (int idx = 0; idx < count; idx++)\n            {\n                seams[idx] = seam;\n                // Do not increment past the last representable seam, even in\n                // checked builds. A next seam, when present, is < totalSamples.\n                if (idx + 1 < count) seam += segmentLength;\n            }',
     'int idx = 0;\n            for (int seam = firstSeam; seam < totalSamples && idx < count; seam += segmentLength)\n            {\n                seams[idx++] = seam;\n            }',
     'uniform seam phase handles full Int32 offsets without overflow'),
)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        ap.add_argument('--' + name, type=Path, required=True)
    a = ap.parse_args(); out, core = a.out.resolve(), a.core_dir.resolve()
    runtime = a.runtime_dir.resolve()
    if out == ROOT or ROOT in out.parents or out.exists():
        ap.error('out must be a new directory outside the checkout')
    dll, rsp = core / 'Enf.OcsFFT.Core.dll', core / 'OcsFFT.Core.rsp'
    if not (a.dotnet.is_file() and a.csc.is_file() and dll.is_file() and rsp.is_file()
            and (runtime / 'System.Private.CoreLib.dll').is_file()):
        ap.error('fresh Core DLL/response file, dotnet, compiler and runtime are required')
    response = rsp.read_text(encoding='utf-8')
    source_ref = '"' + str(SOURCE) + '"'; output_ref = '-out:"' + str(dll) + '"'
    if response.count(source_ref) != 1 or response.count(output_ref) != 1:
        ap.error('response file must be generated for this checkout and supplied build')
    out.mkdir(parents=True)

    def mutant(item):
        name, old, new, expected = item
        folder = out / name; folder.mkdir()
        text = SOURCE.read_text(encoding='utf-8-sig')
        if text.count(old) != 1:
            raise RuntimeError(name + ': mutation anchor absent or ambiguous')
        changed = folder / SOURCE.name
        changed.write_text(text.replace(old, new, 1), encoding='utf-8-sig')
        product = folder / dll.name
        rsp_text = response.replace(source_ref, '"' + str(changed) + '"', 1)
        rsp_text = rsp_text.replace(output_ref, '-out:"' + str(product) + '"', 1)
        mutant_rsp = folder / 'core.rsp'; mutant_rsp.write_text(rsp_text, encoding='utf-8')
        result = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '-checked+', '@' + str(mutant_rsp)],
                                cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=120)
        (folder / 'build.log').write_text(result.stdout, encoding='utf-8')
        if result.returncode != 0 or not product.is_file():
            raise RuntimeError(name + ': mutant did not compile; not counted as caught')
        cmd = [sys.executable, str(HERE / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
               '--runtime-dir', str(runtime), '--core-dir', str(folder), '--out', str(folder / 'test')]
        result = subprocess.run(cmd, cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=120)
        (folder / 'result.log').write_text(result.stdout, encoding='utf-8')
        if result.returncode != 1 or '[FAIL] ' + expected not in result.stdout:
            raise RuntimeError(name + ': required assertion was not caught; see result.log')
        return name

    with ThreadPoolExecutor(max_workers=3) as pool:
        caught = list(pool.map(mutant, MUTANTS))
    for name in caught:
        print('CAUGHT: ' + name)
    print('SPI SEAM MUTATIONS: 4/4 caught in checked Core builds; synthetic, no hardware')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
