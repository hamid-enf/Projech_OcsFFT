#!/usr/bin/env python3
"""Compile isolated firmware stream mutations and require named probe failures.

The matching successful run_firmware.py control must include the same-source
manifest. Mutants/logs are outside the checkout, build errors are not catches.
"""
import argparse, json, subprocess, sys
from pathlib import Path
from run_firmware import ROOT, FW, HERE, NAMES, hashes
SOURCE=FW/'enf_stream.c'
MUTANTS=(
 ('bad-format','(ENF_FMT_PACKED_RAW << 1)','((ENF_FMT_PACKED_RAW - 1) << 1)',
  'matrix exact data/MTU/grid/one read'),
 ('bad-count','wr16(dev->dg + o + 2u, (uint16_t)count);','wr16(dev->dg + o + 2u, (uint16_t)(count + 1u));',
  'matrix exact data/MTU/grid/one read'),
 ('mixed-channel','dev->adc_packed_scratch + (uint32_t)ci * count;','dev->adc_packed_scratch;',
  'matrix exact data/MTU/grid/one read'),
 ('extra-ring-read','int16_t v = ENF_DeviceSample(dev, chans[ci], n + w, cfg->resolution);',
  'int16_t v = ENF_DeviceSample(dev, chans[ci], n + w, cfg->resolution);\n                (void)ENF_DeviceSample(dev, chans[ci], n + w, cfg->resolution);',
  'matrix exact data/MTU/grid/one read'),
 ('missing-flush','if (!flush && (uint32_t)nch * (7u + (count * cfg->resolution + 7u) / 8u) < threshold)',
  'if ((uint32_t)nch * (7u + (count * cfg->resolution + 7u) / 8u) < threshold)',
  'matrix exact data/MTU/grid/one read'),
 ('lost-fallback','if (failed) wire_bits = 16u;', 'if (failed) return;',
  'unexpected helper failure falls back without re-reading or losing bits'),
 ('dropped-on-backpressure','if (!flush && dev->port != NULL && (dev->port->engine_status != NULL || dev->port->engine_status64 != NULL))\n                break;',
  'if (0 && !flush && dev->port != NULL && (dev->port->engine_status != NULL || dev->port->engine_status64 != NULL))\n                break;',
  'live backpressure retains grid and sequence'),
 ('per-channel-drop','dev->dropped += count;           /* once per grid, not per channel */',
  'dev->dropped += count * nch;', 'flush failure counted once on the shared grid'),
 ('nonzero-tail','h = (uint16_t)(h + 3u + clen);\n            }\n            if (failed) wire_bits = 16u;',
  'if ((count * wire_bits) % 8u) dev->dg[o + 4u + (count * wire_bits) / 8u] |= 0x80u;\n                h = (uint16_t)(h + 3u + clen);\n            }\n            if (failed) wire_bits = 16u;',
  'matrix exact data/MTU/grid/one read'),
)
def main():
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--control',type=Path,required=True); ap.add_argument('--out',type=Path,required=True)
    ap.add_argument('--cc',default='gcc'); a=ap.parse_args(); out=a.out.resolve(); control=a.control.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents: ap.error('out must be NEW and outside checkout')
    if json.loads((control/'source-sha256.json').read_text()) != hashes():
        ap.error('control does not match current source snapshot')
    original=SOURCE.read_text(); out.mkdir(parents=True)
    for name,old,new,expected in MUTANTS:
        if original.count(old)!=1: raise RuntimeError(name+': bad mutation anchor')
        folder=out/name; folder.mkdir(); changed=folder/'enf_stream.c'; changed.write_text(original.replace(old,new,1))
        exe=folder/'firmware-wire'; sources=[changed if n=='enf_stream.c' else FW/n for n in NAMES]
        cmd=[a.cc,'-std=c99','-Wall','-Wextra','-Werror','-O2','-I'+str(FW)] + [str(x) for x in sources] \
            + [str(HERE/'firmware_wire.c'),'-Wl,--wrap=ENF_RawAdcPack','-o',str(exe)]
        built=subprocess.run(cmd,cwd=ROOT,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        (folder/'build.log').write_text(built.stdout)
        if built.returncode or not exe.is_file(): raise RuntimeError(name+': build failed; not counted')
        result=subprocess.run([str(exe)],cwd=ROOT,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        (folder/'result.log').write_text(result.stdout)
        if result.returncode!=1 or 'FAIL '+expected not in result.stdout:
            raise RuntimeError(name+': named assertion missing; see result.log')
        print('CAUGHT '+name,flush=True)
    print('Packed firmware mutations: {0}/{0} caught; synthetic'.format(len(MUTANTS)))
    return 0
if __name__=='__main__':
    try: sys.exit(main())
    except (OSError,ValueError,RuntimeError) as exc:
        print('SETUP/TEST ERROR: '+str(exc),file=sys.stderr); sys.exit(2)
