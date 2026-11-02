#!/usr/bin/env python3
"""Compile isolated RLE validation mutants and require named behavioral failures.

The response file must come from the current checkout. The probe runs product
Core/Transport against synthetic data and a fake board, not Windows/hardware.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicBlock.cs'
MUTANTS = (
    ('unknown-flags', 'if (!Header.IsRunLength || (Header.Flags & ~FlagRunLength) != 0)',
     'if (!Header.IsRunLength)',
     'unsupported flag combinations are rejected rather than interpreted as RLE'),
    ('missing-rle-flag', 'if (!Header.IsRunLength || (Header.Flags & ~FlagRunLength) != 0)',
     'if ((Header.Flags & ~FlagRunLength) != 0)',
     'unsupported flag combinations are rejected rather than interpreted as RLE'),
    ('missing-first-value',
     'Header.Samples == 0 || Pairs.Count == 0 || Pairs[0].Key != 0',
     'Header.Samples == 0 || (Pairs.Count > 0 && Pairs[0].Key != 0)',
     'a nonempty block without a first value cannot fabricate zeros'),
    ('first-offset', 'Pairs[0].Key != 0', 'Pairs[0].Key == ushort.MaxValue',
     'a first transition offset other than zero is rejected'),
    ('duplicate-offset', 'offset <= previous', 'offset < previous',
     'duplicate transition offsets are rejected'),
    ('exclusive-end', '(uint)offset >= Header.Samples', '(uint)offset > Header.Samples',
     'transitions at or beyond the exclusive end are rejected'),
    ('skip-parse-validation', 'block.ValidateRle();', '/* mutant skips pre-commit validation */',
     'malformed push block is rejected by the real transport before claiming data'),
    ('skip-expand-validation', '            ValidateRle();', '            /* mutant skips mutable state validation */',
     'mutable parsed headers/pairs are revalidated before expansion and oversized count is explicit'),
    ('expansion-length', 'Header.Samples > int.MaxValue', 'Header.Samples == int.MaxValue',
     'mutable parsed headers/pairs are revalidated before expansion and oversized count is explicit'),
)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'refs', 'core-dir', 'out'):
        ap.add_argument('--' + name, type=Path, required=True)
    a = ap.parse_args(); out, core = a.out.resolve(), a.core_dir.resolve()
    if out == ROOT or ROOT in out.parents or out.exists():
        ap.error('out must be a new directory outside the checkout')
    rsp = core / 'OcsFFT.Core.rsp'
    core_dll, transport_dll = core / 'Enf.OcsFFT.Core.dll', core / 'Enf.OcsFFT.Transport.dll'
    if not all(p.is_file() for p in (a.dotnet, a.csc, rsp, core_dll, transport_dll)):
        ap.error('fresh product DLLs, Core response file, dotnet and compiler are required')
    response = rsp.read_text(encoding='utf-8')
    source_ref = '"' + str(SOURCE) + '"'; output_ref = '-out:"' + str(core_dll) + '"'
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
        shutil.copy2(transport_dll, folder / transport_dll.name)
        product = folder / core_dll.name
        rsp_text = response.replace(source_ref, '"' + str(changed) + '"', 1)
        rsp_text = rsp_text.replace(output_ref, '-out:"' + str(product) + '"', 1)
        mutant_rsp = folder / 'core.rsp'; mutant_rsp.write_text(rsp_text, encoding='utf-8')
        result = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@' + str(mutant_rsp)],
                                cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=120)
        (folder / 'build.log').write_text(result.stdout, encoding='utf-8')
        if result.returncode != 0 or not product.is_file():
            raise RuntimeError(name + ': mutant did not compile; not counted as caught')
        cmd = [sys.executable, str(HERE / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
               '--refs', str(a.refs), '--core-dir', str(folder), '--out', str(folder / 'test')]
        result = subprocess.run(cmd, cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=120)
        (folder / 'result.log').write_text(result.stdout, encoding='utf-8')
        if result.returncode != 1 or '[FAIL] ' + expected not in result.stdout:
            raise RuntimeError(name + ': required assertion was not caught; see result.log')
        return name

    with ThreadPoolExecutor(max_workers=3) as pool:
        caught = list(pool.map(mutant, MUTANTS))
    for name in caught:
        print('CAUGHT: ' + name)
    print('LOGIC BLOCK MUTATIONS: {0}/{0} caught; isolated synthetic mutants, no board'.format(len(MUTANTS)))
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
