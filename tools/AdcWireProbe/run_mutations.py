#!/usr/bin/env python3
"""Compile isolated Transport mutants; require specific wire assertion failures.

Inputs must be a successful same-source AdcWireProbe control. No mutant is
written into the checkout; compilation errors are NOT counted as detections.
"""
import argparse, json, shutil, subprocess, sys
from pathlib import Path
from run_linux import ROOT, source_hashes
SOURCE = ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs'
MUTANTS = (
 ('length-past-buffer', 'if (dgram == null || length < 12 || length > dgram.Length)',
  'if (dgram == null || length < 12)',
  'received length beyond buffer rejected without exception'),
 ('wrong-sid', 'sid != _packedSid || _packedSid == 0', 'false || _packedSid == 0',
  'packed SID must match negotiated session'),
 ('wrong-width', '(wireBits != _packedBits && wireBits != 16)',
  '(wireBits != _packedBits && wireBits != 16 && wireBits == 99)', 'width mismatch'),
 ('duplicate-channel', '|| (_packedMask & (1 << ch)) == 0 || (stPackedMask & (1 << ch)) != 0',
  '|| (_packedMask & (1 << ch)) == 0', 'duplicate channel'),
 ('unequal-count', 'count == 0 || (stPackedCount != 0 && count != stPackedCount)',
  'count == 0', 'unequal channel counts'),
 ('empty-count', 'count == 0 || (stPackedCount != 0 && count != stPackedCount)',
  '(stPackedCount != 0 && count != stPackedCount)', 'zero samples'),
 ('mixed-escape-width', '(stPackedWireBits != 0 && wireBits != stPackedWireBits)',
  '(stPackedWireBits != 0 && wireBits != stPackedWireBits && wireBits == 99)', 'inconsistent escape width'),
 ('missing-channel', 'stPackedMask != _packedMask)', 'false)', 'missing channel'),
 ('allow-downgrade', 'if (_packedSid != 0 && sid == _packedSid)', 'if (false)',
  'legacy data during packed session'),
 ('sticky-permission', '_packedSid = _packedMask = _packedBits = 0;', '/* forgotten reset */',
  'reset removes permission'),
 ('bad-grid-count', 'PackedSampleCount = stPackedCount,', 'PackedSampleCount = stPackedCount + 1,',
  'independent wire vector'),
)
def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for key in ('dotnet','csc','control','out'):
        ap.add_argument('--'+key, type=Path, required=True)
    a = ap.parse_args(); control, out = a.control.resolve(), a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        ap.error('out must be a NEW directory outside the checkout')
    if json.loads((control/'source-sha256.json').read_text()) != source_hashes():
        ap.error('control does not match the current source snapshot')
    dll = control/'Enf.OcsFFT.Transport.dll'; rsp = control/'OcsFFT.Transport.rsp'
    for f in (dll, rsp, control/'Enf.OcsFFT.Core.dll', control/'AdcWireProbe.exe',
              control/'AdcWireProbe.runtimeconfig.json'):
        if not f.is_file(): ap.error('missing control file ' + str(f))
    response = rsp.read_text(); old_src = '"' + str(SOURCE) + '"'; old_out = '-out:"' + str(dll) + '"'
    if response.count(old_src) != 1 or response.count(old_out) != 1:
        ap.error('unexpected response file; not from this checkout/control')
    original = SOURCE.read_text(encoding='utf-8-sig'); out.mkdir(parents=True)
    for name, old, new, expected in MUTANTS:
        if original.count(old) != 1: raise RuntimeError(name + ': bad mutation anchor')
        folder = out/name; folder.mkdir()
        changed = folder/SOURCE.name; changed.write_text(original.replace(old,new,1),encoding='utf-8-sig')
        product = folder/dll.name
        data = response.replace(old_src, '"' + str(changed) + '"', 1).replace(old_out, '-out:"' + str(product) + '"',1)
        mrsp = folder/'mutant.rsp'; mrsp.write_text(data)
        build = subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(mrsp)],
                               cwd=ROOT,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        (folder/'build.log').write_text(build.stdout)
        if build.returncode or not product.is_file(): raise RuntimeError(name + ': build failed; not caught')
        for file in ('Enf.OcsFFT.Core.dll','AdcWireProbe.exe','AdcWireProbe.runtimeconfig.json'):
            shutil.copyfile(control/file, folder/file)
        result = subprocess.run([str(a.dotnet),str(folder/'AdcWireProbe.exe')],cwd=ROOT,
                                text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        (folder/'result.log').write_text(result.stdout)
        if result.returncode != 1 or 'FAIL ' + expected not in result.stdout:
            raise RuntimeError(name + ': required assertion missing; see result.log')
        print('CAUGHT ' + name, flush=True)
    print('Packed ENF parser mutations: {0}/{0} caught; synthetic'.format(len(MUTANTS)))
    return 0
if __name__ == '__main__':
    try: sys.exit(main())
    except (OSError,ValueError,RuntimeError) as exc:
        print('SETUP/TEST ERROR: '+str(exc),file=sys.stderr); sys.exit(2)
