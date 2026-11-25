#!/usr/bin/env python3
"""Build four fresh non-WPF DLLs and run the packed ENF parser probe.

Requires Linux/reference setup in the playbook. Output must be a NEW directory
outside the checkout. This is synthetic; it is not ARM, WPF or a board test.
"""
import argparse, hashlib, json, subprocess, sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]

def source_hashes():
    paths = [ROOT/'tools/net472_compile_probe.py', ROOT/'tools/AdcWireProbe/Program.cs',
             ROOT/'tools/AdcWireProbe/run_linux.py', ROOT/'tools/AdcWireProbe/run_mutations.py']
    for name in ('OcsFFT.Core', 'OcsFFT.Transport', 'OcsFFT.Licensing'):
        root = ROOT/'OcsFFT_Solution/src'/name
        paths.extend(p for p in root.rglob('*.cs') if not {'bin','obj'}.intersection(p.relative_to(root).parts))
    paths.extend((ROOT/'OcsFFT_Solution/tests/OcsFFT.Core.Tests').glob('*.cs'))
    return {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(paths)}

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--fixture', type=Path, help='optional firmware-produced EWF1 fixture')
    a = p.parse_args(); out = a.out.resolve()
    if out == ROOT or ROOT in out.parents or out.exists():
        p.error('--out must be a NEW directory outside the checkout')
    before = source_hashes()
    fixture = a.fixture.resolve() if a.fixture else None
    fixture_hash = hashlib.sha256(fixture.read_bytes()).hexdigest() if fixture else None
    subprocess.run([sys.executable, ROOT/'tools/net472_compile_probe.py', '--dotnet', a.dotnet,
                    '--csc', a.csc, '--refs', a.refs, '--out', out], cwd=ROOT, check=True)
    exe = out/'AdcWireProbe.exe'
    cmd = [str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+', '-langversion:7.3',
           '-target:exe', '-out:' + str(exe)]
    cmd += ['-r:' + str(a.refs / (r + '.dll')) for r in ('mscorlib','System','System.Core')]
    cmd += ['-r:' + str(out / ('Enf.OcsFFT.' + r + '.dll')) for r in ('Core','Transport')]
    cmd += [str(ROOT/'tools/AdcWireProbe/Program.cs')]
    subprocess.run(cmd, cwd=ROOT, check=True)
    (out/'AdcWireProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
    result = subprocess.run([str(a.dotnet), str(exe)] + ([str(fixture)] if fixture else []), cwd=ROOT)
    if result.returncode: return result.returncode
    if before != source_hashes(): raise RuntimeError('source changed during wire probe')
    if fixture and fixture_hash != hashlib.sha256(fixture.read_bytes()).hexdigest():
        raise RuntimeError('firmware fixture changed during wire probe')
    (out/'source-sha256.json').write_text(json.dumps(before, indent=2, sort_keys=True) + '\n')
    print('Same-source pre/post hashes recorded')
    return 0
if __name__ == '__main__': sys.exit(main())
