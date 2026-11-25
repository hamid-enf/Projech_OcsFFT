#!/usr/bin/env python3
"""Reproduce the known-open fractional timeline case, NOT a passing repair test."""
import argparse
import hashlib
import json
import subprocess
import sys
from pathlib import Path
import importlib.util

# Use a unique module name so AdcWireProbe's own run_linux import remains
# independent; the similarly named timeline runner must not shadow it.
_spec = importlib.util.spec_from_file_location('adc_timeline_control', Path(__file__).with_name('run_linux.py'))
_control = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_control)
ROOT, HERE, hashes = _control.ROOT, _control.HERE, _control.hashes

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'refs', 'control'):
        p.add_argument('--'+name, type=Path, required=True)
    a = p.parse_args(); control = a.control.resolve(); product = control/'product'
    before = hashes()
    if json.loads((control/'source-sha256.json').read_text()) != before:
        p.error('control sources differ')
    fixture = control/'normal.bin'
    if hashlib.sha256(fixture.read_bytes()).hexdigest() != (control/'fixture.sha256').read_text().strip():
        p.error('fixture hash differs')
    exe = product/'AdcTimelineDiagnostic.exe'
    refs = ['-r:'+str(a.refs/(r+'.dll')) for r in ('mscorlib', 'System', 'System.Core')]
    refs += ['-r:'+str(product/('Enf.OcsFFT.'+r+'.dll')) for r in ('Core', 'Transport')]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+', '-langversion:7.3', '-target:exe',
                    '-out:'+str(exe)] + refs + [str(HERE/'Diagnostic.cs'), str(ROOT/'tools/AdcHandshakeProbe/Board.cs')],
                   check=True, cwd=ROOT)
    (product/'AdcTimelineDiagnostic.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm':'netcoreapp3.1', 'framework':{'name':'Microsoft.NETCore.App', 'version':'3.1.2'}}})+'\n')
    result = subprocess.run([str(a.dotnet), str(exe), str(fixture)], cwd=ROOT, text=True,
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    (control/'diagnostic.log').write_text(result.stdout)
    print(result.stdout, end='')
    if result.returncode or result.stdout.count('OPEN ') != 1 or not result.stdout.startswith('OPEN '):
        raise RuntimeError('known failure reproduction changed; inspect diagnostic.log')
    if before != hashes(): raise RuntimeError('source changed during diagnostic')

if __name__ == '__main__':
    try: main()
    except (OSError, RuntimeError, subprocess.SubprocessError) as exc:
        print('SETUP/TEST ERROR: '+str(exc), file=sys.stderr); sys.exit(2)
