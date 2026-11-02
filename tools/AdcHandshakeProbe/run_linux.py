#!/usr/bin/env python3
"""Run real EnfDevice against a synthetic command plane and C firmware fixture.

Requires run_firmware.py output from the SAME checkout snapshot; no real board,
Windows, ARM or network. All output is written to the existing control folder.
"""
import argparse, hashlib, json, subprocess, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'AdcWireProbe'))
from run_firmware import ROOT, hashes

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for key in ('dotnet', 'csc', 'refs', 'control'): p.add_argument('--'+key, type=Path, required=True)
    a=p.parse_args(); root=a.control.resolve(); product=root/'product'; fixture=root/'normal.bin'
    if json.loads((root/'source-sha256.json').read_text()) != hashes(): p.error('control differs from current sources')
    if hashlib.sha256(fixture.read_bytes()).hexdigest() != (root/'fixture.sha256').read_text().strip(): p.error('fixture hash differs')
    exe=product/'AdcHandshakeProbe.exe'; config=product/'AdcHandshakeProbe.runtimeconfig.json'
    src=ROOT/'tools/AdcHandshakeProbe/Program.cs'; board=ROOT/'tools/AdcHandshakeProbe/Board.cs'
    refs=['-r:'+str(a.refs/(n+'.dll')) for n in ('mscorlib','System','System.Core')]
    refs+=['-r:'+str(product/('Enf.OcsFFT.'+n+'.dll')) for n in ('Core','Transport')]
    subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-nostdlib+','-langversion:7.3','-target:exe',
                    '-out:'+str(exe)] + refs + [str(src),str(board)],check=True,cwd=ROOT)
    config.write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1',
        'framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
    tested = [ROOT/'tools/AdcHandshakeProbe/Program.cs', ROOT/'tools/AdcHandshakeProbe/Board.cs',
              ROOT/'tools/AdcHandshakeProbe/run_linux.py', ROOT/'tools/AdcHandshakeProbe/run_mutations.py']
    probe_hash = {str(x.relative_to(ROOT)):hashlib.sha256(x.read_bytes()).hexdigest() for x in tested}
    subprocess.run([str(a.dotnet),str(exe),str(fixture)],check=True,cwd=ROOT)
    if json.loads((root/'source-sha256.json').read_text()) != hashes(): raise RuntimeError('sources changed during test')
    if probe_hash != {str(x.relative_to(ROOT)):hashlib.sha256(x.read_bytes()).hexdigest() for x in tested}:
        raise RuntimeError('handshake probe changed during test')
    (product/'handshake-source-sha256.json').write_text(json.dumps(probe_hash,indent=2,sort_keys=True)+'\n')
    print('same-source firmware/transport control and fixture hash verified')
if __name__ == '__main__':
    try: main()
    except (OSError,RuntimeError,subprocess.CalledProcessError) as e:
        print('SETUP/TEST ERROR: '+str(e),file=sys.stderr); sys.exit(2)
