#!/usr/bin/env python3
"""Compile targeted handshake mutants; build failures never count as catches."""
import argparse, hashlib, json, shutil, subprocess, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1]/'AdcWireProbe'))
from run_firmware import ROOT, hashes
SOURCE=ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs'
HERE=ROOT/'tools/AdcHandshakeProbe'
MUTANTS=(
 ('faulted-packed-state','return _packedRawActive && _state == DeviceState.Streaming;',
  'return _packedRawActive;', 'packed state is false immediately on a faulted session'),
 ('no-capability-gate','(_packedRawWidths & widthFlag) != 0','widthFlag != -1',
  'old firmware without capability uses legacy START'),
 ('duplicate-capability','if (found != null) return 0;','if (found != null && found.Length == -1) return 0;',
  'duplicate capability uses legacy START'),
 ('wrong-width-capability','return (byte)(found[1] & 0x07);','return 7;',
  'unsupported advertised width uses legacy START'),
 ('wrong-12-width-bit', ': _config.ResolutionBits == 12 ? 2 : _config.ResolutionBits == 14 ? 4 : 0;',
  ': _config.ResolutionBits == 12 ? 4 : _config.ResolutionBits == 14 ? 4 : 0;',
  'single-width capability negotiates the matching START'),
 ('wrong-14-width-bit', ': _config.ResolutionBits == 12 ? 2 : _config.ResolutionBits == 14 ? 4 : 0;',
  ': _config.ResolutionBits == 12 ? 2 : _config.ResolutionBits == 14 ? 2 : 0;',
  'single-width capability negotiates the matching START'),
 ('aggregate-opt-in','_config.Transfer == EnfProtocol.TmRaw','_config.Transfer >= EnfProtocol.TmRaw',
  'aggregate remains legacy mode=1'),
 ('bad-ack-width','response.Body[4] != packedBits','response.Body[4] == 255',
  'invalid packed ACK never publishes buffered data and attempts STOP'),
 ('unsafe-param-fallback','response.Status == EnfProtocol.StUnsupported))',
  'response.Status == EnfProtocol.StUnsupported || response.Status == EnfProtocol.StParam))',
  'ADC parameter failure never retries legacy or conceals cause'),
 ('parser-not-armed','if (packed) _parser.ConfigurePackedRaw(_sid, packedMask, packedBits);',
  'if (packed && packedBits == 99) _parser.ConfigurePackedRaw(_sid, packedMask, packedBits);',
  'firmware C packets survive real START, early replay and volts conversion'),
 ('wrong-channel-mask','_parser.ConfigurePackedRaw(_sid, packedMask, packedBits);',
  '_parser.ConfigurePackedRaw(_sid, 1, packedBits);',
  'firmware C packets survive real START, early replay and volts conversion'),
 ('sticky-next-start','public void Start() { Start(false); }','public void Start() { Start(true); }',
  'packed permission is per-START; next normal START is legacy'),
 ('ignore-narrow-evidence',
  '_packedNarrowSamples = AddPackedSamples(_packedNarrowSamples, info.PackedSampleCount);',
  '_packedNarrowSamples = 0;', 'actual committed packet widths distinguish negotiated bits and escape'),
 ('ignore-escape-evidence',
  '_packedEscape16Samples = AddPackedSamples(_packedEscape16Samples, info.PackedSampleCount);',
  '_packedEscape16Samples = 0;', 'actual committed packet widths distinguish negotiated bits and escape'),
 ('sticky-observation', '_packedNarrowSamples = _packedEscape16Samples = 0;',
  '_packedNarrowSamples += 0;', 'packed permission is per-START; next normal START is legacy'),
 ('unsafe-final-wrap', 'if (transferMode != EnfProtocol.TmRaw || !finals.Valid || emitted < 0 || observedGap < 0 || emitted >= modulus',
  'if (emitted >= modulus) { unaccounted = 0; return true; }\n            if (transferMode != EnfProtocol.TmRaw || !finals.Valid || emitted < 0 || observedGap < 0 || emitted >= modulus',
  'u32 finals do not invent zero when observed samples crossed wrap'),
 ('aggregate-final-units', 'if (transferMode != EnfProtocol.TmRaw || !finals.Valid',
  'if (transferMode == 255 || !finals.Valid',
  'aggregate finals never mix axis points with ADC grid units'),
 ('inconsistent-final-counts', 'if (finals.Sent != expected || emitted > expected\n                || observedGap > (long)finals.Produced - emitted)',
  'if (emitted > expected)', 'u32 finals reject inconsistent sent or visible gap totals'),
 ('stale-start-finals', 'LastFinals = default(EnfSessionFinals); // START epoch',
  '/* intentionally keep an older START epoch */', 'new START invalidates the previous session\'s STOP finals'),
 ('stale-stop-finals', 'LastFinals = default(EnfSessionFinals); // before STOP command',
  '/* intentionally keep stale finals on timeout */', 'STOP timeout leaves finals unavailable rather than stale'),
)
def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ('dotnet','csc','control','out'): p.add_argument('--'+key,type=Path,required=True)
    a=p.parse_args(); control=a.control.resolve(); product=control/'product'; out=a.out.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents: p.error('out must be NEW and outside checkout')
    if json.loads((control/'source-sha256.json').read_text()) != hashes(): p.error('firmware control differs from current source')
    tested=[HERE/'Program.cs',HERE/'Board.cs',HERE/'run_linux.py',HERE/'run_mutations.py']
    probe_hash={str(x.relative_to(ROOT)):hashlib.sha256(x.read_bytes()).hexdigest() for x in tested}
    if json.loads((product/'handshake-source-sha256.json').read_text()) != probe_hash: p.error('handshake control differs from current probe')
    fixture=control/'normal.bin'
    if hashlib.sha256(fixture.read_bytes()).hexdigest() != (control/'fixture.sha256').read_text().strip(): p.error('fixture hash differs')
    rsp=(product/'OcsFFT.Transport.rsp').read_text(); dll=product/'Enf.OcsFFT.Transport.dll'
    oldsrc='"'+str(SOURCE)+'"'; oldout='-out:"'+str(dll)+'"'
    if rsp.count(oldsrc)!=1 or rsp.count(oldout)!=1: p.error('unexpected control response file')
    original=SOURCE.read_text(encoding='utf-8-sig'); out.mkdir(parents=True)
    for name,old,new,expected in MUTANTS:
        if original.count(old)!=1: raise RuntimeError(name+': bad anchor')
        folder=out/name; folder.mkdir(); changed=folder/SOURCE.name
        changed.write_text(original.replace(old,new,1),encoding='utf-8-sig')
        mutant=folder/dll.name; mrsp=folder/'mutant.rsp'
        mrsp.write_text(rsp.replace(oldsrc,'"'+str(changed)+'"',1).replace(oldout,'-out:"'+str(mutant)+'"',1))
        build=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(mrsp)],cwd=ROOT,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        (folder/'build.log').write_text(build.stdout)
        if build.returncode or not mutant.is_file(): raise RuntimeError(name+': build error is not a catch')
        for file in ('Enf.OcsFFT.Core.dll','AdcHandshakeProbe.exe','AdcHandshakeProbe.runtimeconfig.json'):
            shutil.copyfile(product/file,folder/file)
        run=subprocess.run([str(a.dotnet),str(folder/'AdcHandshakeProbe.exe'),str(fixture)],cwd=ROOT,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        (folder/'result.log').write_text(run.stdout)
        if run.returncode!=1 or 'FAIL '+expected not in run.stdout: raise RuntimeError(name+': expected assertion missing; see result.log')
        print('CAUGHT '+name,flush=True)
    print('Negotiation host mutations: {0}/{0} caught; synthetic'.format(len(MUTANTS)))
if __name__=='__main__':
    try: main()
    except (OSError,ValueError,RuntimeError) as e:
        print('SETUP/TEST ERROR: '+str(e),file=sys.stderr); sys.exit(2)
