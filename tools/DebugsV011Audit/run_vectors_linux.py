#!/usr/bin/env python3
"""Re-run v0.11 synthetic decoder probes with a byte-preserving ZIP alias.

The old runners expect a v0.1 *container path*. This creates a scratch-only
container with the unchanged digital v0.11 nested ZIP and validates both its
hash and vectors_all.json. All outputs/logs stay in a NEW directory outside
the checkout. Pass results are not standards, Windows, firmware or board tests;
the 12-vector assertions deliberately record two known discrepancies.
"""
import argparse
import hashlib
import io
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DIGITAL_SHA = '2e2304ca4fd52589a41b4042bfe7d8e2a7d1b28236985c3076364ad6c8211696'
VECTOR_SHA = '2d2458b2244fff3ba55b49765349940e2fec0d627b9ee28c2fcf77e47149ffc5'


def digest(data):
    return hashlib.sha256(data).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for option in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'work'):
        parser.add_argument('--' + option, required=True, type=Path)
    args = parser.parse_args()
    dotnet, csc = args.dotnet.resolve(), args.csc.resolve()
    runtime, core, work = args.runtime_dir.resolve(), args.core_dir.resolve(), args.work.resolve()
    if work == ROOT or ROOT in work.parents or work.exists():
        parser.error('work must be a new directory outside the checkout')
    if not dotnet.is_file() or not csc.is_file():
        parser.error('dotnet and csc must exist')
    if not (runtime / 'System.Private.CoreLib.dll').is_file() or not (core / 'Enf.OcsFFT.Core.dll').is_file():
        parser.error('supply the .NET 3.1 runtime and freshly compiled Core')
    with zipfile.ZipFile(ROOT / 'Debugs_v0.11.zip') as outer:
        digital = outer.read('Debugs_v0.11/session_3_logic/OcsFFT_Debug_Package.zip')
    if digest(digital) != DIGITAL_SHA:
        parser.error('digital v0.11 ZIP hash changed')
    with zipfile.ZipFile(io.BytesIO(digital)) as inner:
        vectors = inner.read('OcsFFT_Debug_Package/golden/vectors_all.json')
    if digest(vectors) != VECTOR_SHA:
        parser.error('v0.11 vector hash changed')
    work.mkdir(parents=True)
    alias = work / 'scratch-v01-container.zip'
    with zipfile.ZipFile(alias, 'w', zipfile.ZIP_STORED) as outer:
        outer.writestr('Debugs_v0.1/session_3/OcsFFT_Debug_Package.zip', digital)
    specs = (
        ('DigitalGoldenProbe', False, False),
        ('DigitalExternalProbe', False, False),
        ('SpiAuditProbe', True, False),
        ('Ps2SeamProbe', True, True),
        ('ParallelEnableProbe', True, True),
        ('I2sIntegrityProbe', True, True),
        ('JtagIntegrityProbe', True, True),
        ('ReportDecoderVectorsProbe', True, True),
    )
    failed = 0
    for name, use_core, use_alias in specs:
        cmd = [sys.executable, str(ROOT / 'tools' / name / 'run_linux.py'),
               '--dotnet', str(dotnet), '--csc', str(csc), '--runtime-dir', str(runtime),
               '--out', str(work / name)]
        if use_core:
            cmd += ['--core-dir', str(core)]
        if use_alias:
            cmd += ['--report', str(alias)]
        log = work / (name + '.log')
        with log.open('w', encoding='utf-8') as output:
            result = subprocess.run(cmd, cwd=ROOT, stdout=output, stderr=subprocess.STDOUT)
        lines = log.read_text(encoding='utf-8', errors='replace').splitlines()
        if result.returncode:
            failed += 1
            print('[FAIL] {} exit={} log={}'.format(name, result.returncode, log), flush=True)
            for line in lines[-5:]:
                print('  ' + line, flush=True)
        else:
            print('[PASS] {}: {}'.format(name, lines[-1] if lines else '(empty log)'), flush=True)
    print('VECTOR PROBES: {}/{} exited 0; synthetic only; see individual logs in {}'.format(
        len(specs) - failed, len(specs), work))
    print('The 12-vector runner records CAN-FD/Manchester mismatches; a pass does not establish conformance.')
    return int(failed != 0)


if __name__ == '__main__':
    sys.exit(main())
