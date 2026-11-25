#!/usr/bin/env python3
"""Run selected unexecuted report RLE vectors through the actual C# decoders.

The archived vectors are internal-roundtrip synthetic fixtures, not standards
certification or physical measurements. Their checksum prevents substitutions.
"""
import argparse
import hashlib
import io
import json
import shutil
import subprocess
import zipfile
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
VECTORS_SHA256 = '2d2458b2244fff3ba55b49765349940e2fec0d627b9ee28c2fcf77e47149ffc5'
NAMES = ('can_classic_id123', 'can_classic_id7FF', 'can_classic_id000', 'canfd_id123_12B_brs', 'nec_addr00_cmd16', 'manchester_ieee8023',
         'dmx512_start0_4slots', 'i2s_philips_16bit_stereo', 'jtag_ir_dr',
         'smbus_write_byte_pec', 'smbus_read_word_pec', 'modbus_ascii_9600_7E1')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--report', type=Path, default=ROOT / 'Debugs_v0.1.zip')
    p.add_argument('--inspect', action='store_true', help='print results without acceptance assertions')
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide a runtime first')
    with zipfile.ZipFile(a.report) as outer:
        with zipfile.ZipFile(io.BytesIO(outer.read('Debugs_v0.1/session_3/OcsFFT_Debug_Package.zip'))) as inner:
            data = inner.read('OcsFFT_Debug_Package/golden/vectors_all.json')
    if hashlib.sha256(data).hexdigest() != VECTORS_SHA256: p.error('report vector hash changed; inspect before updating')
    vectors = [v for v in json.loads(data) if v['name'] in NAMES]
    if len(vectors) != len(NAMES) or {v['name'] for v in vectors} != set(NAMES): p.error('missing or duplicate vector')
    out.mkdir(parents=True); (out / 'vectors.json').write_text(json.dumps(vectors), encoding='utf-8')
    dll = out / 'ReportVectors.dll'; refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
                    '-target:exe', '-warnaserror+', '-out:' + str(dll), '-r:' + str(core)] + refs
                   + [str(HERE / 'Program.cs')], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'ReportVectors.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    cmd = [str(a.dotnet), str(dll), str(out / 'vectors.json')]
    if a.inspect: cmd.append('--inspect')
    return subprocess.run(cmd, cwd=out, timeout=180).returncode


if __name__ == '__main__':
    raise SystemExit(main())
