#!/usr/bin/env python3
"""Compile independent Transport mutants and require named behavioral failures."""
import argparse
import shutil
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
TRANSPORT = ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport'
CASES = (
    ('guard-bypass', 'EnfProtocol.cs',
     '!MatchesLegacyFormat(_legacyTransferMode, fmt)', 'false',
     'mode=0 unexpected-format=2 rejects entire packet, event and false axis'),
    ('raw-narrow-only', 'EnfProtocol.cs',
     'return fmt == EnfProtocol.FmtI8 || fmt == EnfProtocol.FmtI16;',
     'return fmt == EnfProtocol.FmtI8;',
     'RAW 8 keeps historical I8->I16 format switching'),
    ('skip-i8', 'EnfProtocol.cs',
     'case EnfProtocol.TmSkip: return fmt == EnfProtocol.FmtI16;',
     'case EnfProtocol.TmSkip: return fmt == EnfProtocol.FmtI16 || fmt == EnfProtocol.FmtI8;',
     'mode=3 unexpected-format=1 rejects entire packet, event and false axis'),
    ('avg-rms', 'EnfProtocol.cs',
     'case EnfProtocol.TmAvg: return fmt == EnfProtocol.FmtAvg16;',
     'case EnfProtocol.TmAvg: return fmt == EnfProtocol.FmtAvg16 || fmt == EnfProtocol.FmtRms16;',
     'mode=2 unexpected-format=5 rejects entire packet, event and false axis'),
    ('sum-raw', 'EnfProtocol.cs',
     'case EnfProtocol.TmSum: return fmt == EnfProtocol.FmtSum32;',
     'case EnfProtocol.TmSum: return fmt == EnfProtocol.FmtSum32 || fmt == EnfProtocol.FmtI16;',
     'mode=5 unexpected-format=0 rejects entire packet, event and false axis'),
    ('isolate-sid', 'EnfProtocol.cs',
     'if (_legacyFormatKnown && sid == _legacyGridSid\n                        && !MatchesLegacyFormat',
     'if (_legacyFormatKnown\n                        && !MatchesLegacyFormat',
     'unrelated SID does not poison active session'),
    ('mode-at-start', 'EnfDevice.cs',
     'ConfigureLegacySession(_sid, _config.ChannelsMask, _transferMode)',
     'ConfigureLegacySession(_sid, _config.ChannelsMask, EnfProtocol.TmRaw)',
     'new START replaces mode and clears old axis uncertainty'),
)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for x in ('dotnet','csc','refs','core-dir','out'):p.add_argument('--'+x,type=Path,required=True)
    a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve();rsp=core/'OcsFFT.Transport.rsp'
    dll=core/'Enf.OcsFFT.Transport.dll'
    if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
    if not rsp.is_file() or not dll.is_file() or not (core/'Enf.OcsFFT.Core.dll').is_file():p.error('fresh Core and Transport response files required')
    response=rsp.read_text();out.mkdir(parents=True)
    def run(case):
        name,file,old,new,witness=case;src=TRANSPORT/file;text=src.read_text(encoding='utf-8-sig')
        if text.count(old)!=1:raise RuntimeError(name+': ambiguous or missing anchor')
        sub=out/name;sub.mkdir();mutant=sub/file;mutant.write_text(text.replace(old,new,1),encoding='utf-8-sig')
        rs=sub/'transport.rsp';source='"'+str(src)+'"';target='"'+str(dll)+'"'
        if response.count(source)!=1 or response.count(target)!=1:raise RuntimeError(name+': stale response file')
        rs.write_text(response.replace(source,'"'+str(mutant)+'"',1).replace(target,'"'+str(sub/dll.name)+'"',1))
        r=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(rs)],cwd=ROOT,capture_output=True,text=True,timeout=120)
        (sub/'build.log').write_text(r.stdout+r.stderr)
        if r.returncode or not (sub/dll.name).is_file():raise RuntimeError(name+': mutant did not compile')
        shutil.copyfile(core/'Enf.OcsFFT.Core.dll',sub/'Enf.OcsFFT.Core.dll')
        cmd=[sys.executable,str(HERE/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),
             '--refs',str(a.refs),'--core-dir',str(sub),'--out',str(sub/'probe')]
        t=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=120)
        (sub/'test.log').write_text(t.stdout+t.stderr)
        if t.returncode!=1 or '[FAIL] '+witness not in t.stdout:
            raise RuntimeError(name+': missing behavioral witness\n'+t.stdout[-2500:]+t.stderr)
        return name
    with ThreadPoolExecutor(max_workers=2) as pool:found=list(pool.map(run,CASES))
    for name in found:print('CAUGHT: '+name)
    print('ADC SESSION FORMAT MUTATIONS: {0}/{0} caught (fake board)'.format(len(found)))

if __name__=='__main__':
    try:main()
    except (OSError,RuntimeError,subprocess.SubprocessError) as exc:
        print('MUTATION SETUP/TEST FAILURE: '+str(exc),file=sys.stderr);sys.exit(2)
