#!/usr/bin/env python3
"""Verify the ARM ABI probe catches a compilable oversized-scratch mutant."""
import argparse
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path
from run_linux import ROOT, sha, source_hashes


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for key in ('zig', 'control', 'out'):
        p.add_argument('--' + key, type=Path, required=True)
    a = p.parse_args(); zig = a.zig.resolve(); control = a.control.resolve(); out = a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        p.error('out must be new and outside checkout')
    manifest = json.loads((control / 'manifest.json').read_text())
    before = source_hashes()
    if manifest['source_sha256'] != before:
        p.error('control sources differ from this checkout')
    digest = sha(zig)
    if manifest['zig_executable_sha256'] != digest:
        p.error('control used a different compiler executable')
    git_dir = subprocess.check_output(['git', 'rev-parse', '--absolute-git-dir'], cwd=ROOT, text=True).strip()
    out.mkdir(parents=True); mutant = out / 'mutant-source'
    for rel in before:
        dst = mutant / rel; dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / rel, dst)
    header = mutant / 'firmware/enf/enf.h'
    text = header.read_text(encoding='utf-8')
    old = 'adc_packed_scratch[ENF_MTU_PAYLOAD / 2]'
    new = 'adc_packed_scratch[ENF_MTU_PAYLOAD / 2 + 1]'
    if text.count(old) != 1: raise RuntimeError('scratch declaration is absent or ambiguous')
    header.write_text(text.replace(old, new, 1), encoding='utf-8')
    env = os.environ.copy(); env['GIT_DIR'] = git_dir; env['GIT_WORK_TREE'] = str(ROOT)
    cmd = [sys.executable, str(mutant / 'tools/AdcArmObjectProbe/run_linux.py'),
           '--zig', str(zig), '--out', str(out / 'mutant-build')]
    run = subprocess.run(cmd, cwd=mutant, env=env, text=True,
                         stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    (out / 'result.log').write_text(run.stdout, encoding='utf-8')
    # All ten objects must compile; a missing compiler or crash is not a catch.
    if (run.returncode != 2 or 'PASS Cortex-M7 object enf_logic' not in run.stdout
            or 'unexpected ARM scratch/structure delta:' not in run.stdout
            or "'scratch': 1474" not in run.stdout):
        raise RuntimeError('expected named scratch ABI assertion not observed; see result.log')
    if before != source_hashes(): raise RuntimeError('original sources changed during mutation')
    (out / 'mutation-source-sha256.json').write_text(json.dumps({
        'control_sources': before, 'runner': sha(Path(__file__).resolve()),
        'zig_executable': digest}, indent=2, sort_keys=True) + '\n')
    print('ARM SCRATCH ABI MUTATION: 1/1 caught by named assertion after compiling all ten objects')
    return 0


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (OSError, ValueError, RuntimeError, subprocess.CalledProcessError) as exc:
        print('SETUP/TEST ERROR: ' + str(exc), file=sys.stderr)
        raise SystemExit(2)
