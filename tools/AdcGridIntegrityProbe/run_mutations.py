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
    ('start-grid', 'EnfDevice.cs',
     'else _parser.ConfigureLegacySession(_sid, _config.ChannelsMask, _transferMode);', 'else { }',
     'RAW16: unequal active chunks reject whole'),
    ('length', 'EnfProtocol.cs',
     '|| (stLegacyLength >= 0 && len != stLegacyLength)', '|| false',
     'RAW16: unequal active chunks reject whole'),
    ('duplicate', 'EnfProtocol.cs',
     '(stLegacyMask & (1 << ch)) != 0 || len == 0', 'false || len == 0',
     'first duplicate-channel packet rejects atomically'),
    ('zero-length', 'EnfProtocol.cs',
     '(stLegacyMask & (1 << ch)) != 0 || len == 0', '(stLegacyMask & (1 << ch)) != 0 || false',
     'first empty-channel packet rejects atomically'),
    ('missing', 'EnfProtocol.cs',
     '&& fmt != EnfProtocol.FmtPackedRaw && stLegacyMask != _legacyGridMask)',
     '&& fmt != EnfProtocol.FmtPackedRaw && false)',
     'first missing-channel packet rejects atomically'),
    ('mark-axis', 'EnfDevice.cs',
     '&& _parser.MalformedDatagrams != malformedBefore)\n                        _wireAxisEstimated = true;',
     '&& _parser.MalformedDatagrams != malformedBefore)\n                        _wireAxisEstimated = false;',
     'first missing-channel packet rejects atomically and marks unknown origin'),
    ('sid-isolation', 'EnfDevice.cs',
     'if (!accepted && live && dgram != null && length >= 6 && length <= dgram.Length && dgram[5] == _sid\n                        && _parser.MalformedDatagrams != malformedBefore)',
     'if (!accepted && live && dgram != null && length >= 6 && length <= dgram.Length\n                        && _parser.MalformedDatagrams != malformedBefore)',
     'malformed other-SID packet cannot taint this session axis'),
    ('selected-grid-origin', 'EnfProtocol.cs',
     'if (stLegacyMask == 0) stFirstChunkLen = len;', 'if (false) stFirstChunkLen = len;',
     'extra unselected first chunk is ignored without corrupting selected grid advance'),
    ('buffer-length', 'EnfDevice.cs',
     'length >= 6 && length <= dgram.Length && dgram[5] == _sid',
     'length >= 6 && dgram[5] == _sid',
     'declared length larger than receive buffer is safely rejected'),
    ('reset', 'EnfProtocol.cs',
     '_legacyGridSid = _legacyGridMask = _legacyTransferMode = 0;', '_legacyGridSid = _legacyGridSid; _legacyGridMask = _legacyGridMask; _legacyTransferMode = _legacyTransferMode;',
     'parser reset removes legacy-session restrictions'),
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
    print('ADC GRID MUTATIONS: {0}/{0} caught (fake board)'.format(len(found)))

if __name__=='__main__':
    try:main()
    except (OSError,RuntimeError,subprocess.SubprocessError) as exc:
        print('MUTATION SETUP/TEST FAILURE: '+str(exc),file=sys.stderr);sys.exit(2)
