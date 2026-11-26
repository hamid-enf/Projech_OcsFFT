#!/usr/bin/env python3
"""Compile STOP-lifecycle mutants; only named behavioral failures count.

A fresh same-source AdcWireProbe/run_firmware.py control supplies product
DLLs and Roslyn's response file. Each mutant lives outside the checkout.
No Windows, MCU, real UDP or WPF execution is implied.
"""
import argparse
import hashlib
import json
import shutil
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / 'AdcWireProbe'))
from run_firmware import ROOT, hashes

SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs'
MUTANTS = (
    ('duplicate-stop', 'if (_stopping || _closing)', 'if (_closing)',
     'overlapping STOP cannot issue an old command into a later epoch'),
    ('stop-after-close', 'if (_stopping || _closing)', 'if (_stopping)',
     'Close in flight rejects an extra STOP rather than queueing it after close'),
    ('no-stop-lease', '_stopping = true;', '/* intentionally omit the STOP lease */',
     'overlapping STOP cannot issue an old command into a later epoch'),
    ('start-overtakes-stop',
     'if (_state != DeviceState.Armed || _starting || _configuring || _closing || _stopping)',
     'if (_state != DeviceState.Armed || _starting || _configuring || _closing)',
     'STOP cleanup lease blocks new Open, Configure and START until released'),
    ('configure-overtakes-stop',
     'if (_starting || _configuring || _closing || _stopping)',
     'if (_starting || _configuring || _closing)',
     'STOP cleanup lease blocks new Open, Configure and START until released'),
    ('open-overtakes-stop',
     'if (_state != DeviceState.Disconnected || _closing || _configuring || _starting || _stopping)',
     'if (_state != DeviceState.Disconnected || _closing || _configuring || _starting)',
     'STOP cleanup lease blocks new Open, Configure and START until released'),
)


def probe_hashes():
    paths = [HERE / name for name in ('Program.cs', 'ScopeStagingTests.cs', 'ScopeStagingStandins.cs',
                                      'run_linux.py', 'run_stop_mutations.py')]
    paths.append(ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs')
    return {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in paths}


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for key in ('dotnet', 'csc', 'refs', 'control', 'out'):
        ap.add_argument('--' + key, type=Path, required=True)
    a = ap.parse_args()
    control, out = a.control.resolve(), a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        ap.error('out must be NEW and outside the checkout')
    if json.loads((control / 'source-sha256.json').read_text()) != hashes():
        ap.error('firmware/product control differs from current sources')
    product = control / 'product'
    dll, rsp = product / 'Enf.OcsFFT.Transport.dll', product / 'OcsFFT.Transport.rsp'
    response = rsp.read_text()
    old_src, old_out = '"' + str(SOURCE) + '"', '-out:"' + str(dll) + '"'
    if response.count(old_src) != 1 or response.count(old_out) != 1:
        ap.error('unexpected product response file')
    before = probe_hashes()
    original = SOURCE.read_text(encoding='utf-8-sig')
    out.mkdir(parents=True)
    # Build and run the actual START/STOP race fixture against the matching
    # product first. A failed control is never evidence for a mutant.
    control_run = subprocess.run([sys.executable, str(HERE / 'run_linux.py'),
                                  '--dotnet', str(a.dotnet), '--csc', str(a.csc),
                                  '--refs', str(a.refs), '--out', str(product)],
                                 cwd=ROOT, text=True, stdout=subprocess.PIPE,
                                 stderr=subprocess.STDOUT)
    (out / 'control.log').write_text(control_run.stdout)
    if control_run.returncode or 'failed (synthetic, not a board)' not in control_run.stdout \
            or ' / 0 failed (synthetic, not a board)' not in control_run.stdout:
        raise RuntimeError('race control failed; see control.log')
    if before != probe_hashes() or json.loads((control / 'source-sha256.json').read_text()) != hashes():
        raise RuntimeError('sources changed during control')
    (out / 'probe-sha256.json').write_text(json.dumps(before, sort_keys=True, indent=2) + '\n')
    for name, old, new, expected in MUTANTS:
        if original.count(old) != 1:
            raise RuntimeError(name + ': bad mutation anchor')
        folder = out / name
        folder.mkdir()
        changed = folder / SOURCE.name
        changed.write_text(original.replace(old, new, 1), encoding='utf-8-sig')
        mutant = folder / dll.name
        mrsp = folder / 'mutant.rsp'
        mrsp.write_text(response.replace(old_src, '"' + str(changed) + '"', 1)
                       .replace(old_out, '-out:"' + str(mutant) + '"', 1))
        build = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@' + str(mrsp)],
                               cwd=ROOT, text=True, stdout=subprocess.PIPE,
                               stderr=subprocess.STDOUT)
        (folder / 'build.log').write_text(build.stdout)
        if build.returncode or not mutant.is_file():
            raise RuntimeError(name + ': compile failure is not a catch')
        for file in ('Enf.OcsFFT.Core.dll', 'StartRaceProbe.exe', 'StartRaceProbe.runtimeconfig.json'):
            shutil.copyfile(product / file, folder / file)
        run = subprocess.run([str(a.dotnet), str(folder / 'StartRaceProbe.exe')],
                             cwd=ROOT, text=True, stdout=subprocess.PIPE,
                             stderr=subprocess.STDOUT, timeout=30)
        (folder / 'result.log').write_text(run.stdout)
        if run.returncode != 1 or '[FAIL] ' + expected not in run.stdout:
            raise RuntimeError(name + ': expected assertion missing; see result.log')
        print('CAUGHT ' + name, flush=True)
    if before != probe_hashes() or json.loads((control / 'source-sha256.json').read_text()) != hashes():
        raise RuntimeError('sources changed during mutations')
    print('STOP lifecycle mutations: {0}/{0} caught; synthetic'.format(len(MUTANTS)))


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as e:
        print('SETUP/TEST ERROR: ' + str(e), file=sys.stderr)
        sys.exit(2)
