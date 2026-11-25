#!/usr/bin/env python3
"""Compile firmware START/GET_INFO mutants with named assertion requirements."""
import argparse, json, subprocess, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1]/'AdcWireProbe'))
from run_firmware import ROOT, FW, HERE, NAMES, hashes
SOURCE=FW/'enf_ctl.c'
MUTANTS=(
 ('no-capability','if (packed_raw_available(dev)) {','if (0 && packed_raw_available(dev)) {',
  'GET_INFO advertises version and supported widths'),
 ('legacy-packing','dev->packed_raw = wants_packed;','dev->packed_raw = 1u;',
  'legacy START has only SID and never enables packing'),
 ('bad-ack','b[o++] = ENF_PACKED_RAW_VERSION; b[o++] = dev->cfg.resolution;',
  'b[o++] = ENF_PACKED_RAW_VERSION; b[o++] = 16u;',
  'packed START verifies explicit request and echoes selection'),
 ('wrong-request-width','payload[3] != dev->cfg.resolution','payload[3] == 255u',
  'START width must match echoed config'),
 ('aggregate-opt-in','if (dev->cfg.transfer != ENF_TM_RAW || payload[3] != dev->cfg.resolution',
  'if (dev->cfg.transfer == 255u || payload[3] != dev->cfg.resolution',
  'aggregate modes cannot opt into RAW packing'),
 ('bad-version','payload[2] != ENF_PACKED_RAW_VERSION','payload[2] == 255u',
  'unknown START version refuses before engine'),
 ('unsupported-engine','if (!packed_raw_available(dev)) return ENF_ST_UNSUPPORTED;',
  'if (!packed_raw_available(dev) && payload[3] == 255u) return ENF_ST_UNSUPPORTED;',
  'unsupported engine refuses opt-in'),
 ('unpaired-wide-engine',
  '(dev->port->engine_status64 != NULL && dev->port->engine_sample64 != NULL)',
  '(dev->port->engine_sample64 != NULL)',
  'status32 plus sample64 without status64 is not advertised'),
 ('unpaired-legacy-fallback',
  'if ((dev->port->engine_status64 != NULL || dev->port->engine_sample64 != NULL)\n            && dev->port->engine_sample == NULL',
  'if (0 && (dev->port->engine_status64 != NULL || dev->port->engine_sample64 != NULL)\n            && dev->port->engine_sample == NULL',
  'unpaired sample64 refuses legacy START rather than emitting P0'),
 ('stop-retains-permission','dev->packed_raw = 0u;          /* only after the packed tail flush */',
  'dev->packed_raw = dev->packed_raw; /* incorrect */',
  'idempotent STOP clears an artificially stale packed flag'),
 ('maxperf-retains-permission','    dev->packed_raw = 0u;\n    dev->eos_pending = 1u;',
  '    dev->packed_raw = dev->packed_raw;\n    dev->eos_pending = 1u;',
  ('explicit MAXPERF clears packed session permission', 'inline MAXPERF clears packed session permission')),
 ('clear-before-packed-tail','    } else {\n        flush_session_tail(dev);\n        dev->streaming = 0u;',
  '    } else {\n        dev->packed_raw = 0u;\n        flush_session_tail(dev);\n        dev->streaming = 0u;',
  ('negotiated STOP delivers every packed sample before ACK and EOS',
   'explicit MAXPERF preserves negotiated packed tail', 'inline MAXPERF preserves negotiated packed tail')),
)
def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--control',type=Path,required=True); p.add_argument('--out',type=Path,required=True)
    p.add_argument('--cc',default='gcc'); a=p.parse_args(); out=a.out.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents: p.error('out must be NEW and outside checkout')
    if json.loads((a.control/'source-sha256.json').read_text()) != hashes(): p.error('control differs from current source')
    original=SOURCE.read_text(); out.mkdir(parents=True)
    for name,old,new,expected in MUTANTS:
        if original.count(old)!=1: raise RuntimeError(name+': bad anchor')
        folder=out/name; folder.mkdir(); changed=folder/'enf_ctl.c'; changed.write_text(original.replace(old,new,1))
        exe=folder/'probe'; src=[changed if n=='enf_ctl.c' else FW/n for n in NAMES]
        cmd=[a.cc,'-std=c99','-Wall','-Wextra','-Werror','-O2','-I'+str(FW)] + [str(x) for x in src] \
            + [str(HERE/'firmware_wire.c'),'-Wl,--wrap=ENF_RawAdcPack','-o',str(exe)]
        build=subprocess.run(cmd,cwd=ROOT,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        (folder/'build.log').write_text(build.stdout)
        if build.returncode or not exe.is_file(): raise RuntimeError(name+': build error is not a catch')
        run=subprocess.run([str(exe)],cwd=ROOT,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        (folder/'result.log').write_text(run.stdout)
        required = (expected,) if isinstance(expected, str) else expected
        missing = [witness for witness in required if 'FAIL '+witness not in run.stdout]
        if run.returncode != 1 or missing:
            raise RuntimeError(name+': named assertion missing: '+', '.join(missing))
        print('CAUGHT '+name,flush=True)
    print('Negotiation firmware mutations: {0}/{0} caught; synthetic'.format(len(MUTANTS)))
if __name__=='__main__':
    try: main()
    except (OSError,ValueError,RuntimeError) as e:
        print('SETUP/TEST ERROR: '+str(e),file=sys.stderr); sys.exit(2)
