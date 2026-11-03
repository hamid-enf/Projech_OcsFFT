#!/usr/bin/env python3
"""Compile isolated Transport mutations; require named behavioral failures."""
import argparse,shutil,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
DEV=ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs'
CASES=(
 ('drop-ack','RequireOk(response, "STOP");','/* simulated regression */','non-OK STOP 0x01 is not success'),
 ('ignore-busy','RequireOk(response, "STOP");','if (response == null || response.Status != EnfProtocol.StBusy) RequireOk(response, "STOP");','non-OK STOP 0x05 is not success'),
 ('stale-finals','LastFinals = default(EnfSessionFinals); // before STOP command','/* keep stale finals */','timeout invalidates stale finals and reports failure'),
 ('swallow-stop','''                        if (_state == DeviceState.Streaming || _state == DeviceState.Armed)
                            _state = DeviceState.Idle;
                    }
                    throw;
''','''                        if (_state == DeviceState.Streaming || _state == DeviceState.Armed)
                            _state = DeviceState.Idle;
                    }
                    return;
''','non-OK STOP 0x01 is not success'),
 ('skip-fault-stop','''                else if (_state != DeviceState.Streaming
                    && !(_state == DeviceState.Faulted && _sid != 0)) return;''','''                else if (_state != DeviceState.Streaming) return;''','faulted session also reports rejected STOP'),
)
def main():
    p=argparse.ArgumentParser(description=__doc__)
    for f in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+f,type=Path,required=True)
    a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve();rsp=core/'OcsFFT.Transport.rsp';dll=core/'Enf.OcsFFT.Transport.dll';corelib=core/'Enf.OcsFFT.Core.dll'
    if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
    if not rsp.is_file() or not dll.is_file() or not corelib.is_file():p.error('current Core/Transport response files required')
    response=rsp.read_text();text=DEV.read_text(encoding='utf-8-sig');out.mkdir(parents=True)
    def run(case):
        name,old,new,expected=case
        if text.count(old)!=1:raise RuntimeError(name+': missing/ambiguous mutation anchor')
        sub=out/name;sub.mkdir();mutant=sub/DEV.name;mutant.write_text(text.replace(old,new,1),encoding='utf-8-sig')
        src='"'+str(DEV)+'"';dst='"'+str(dll)+'"';target=sub/dll.name
        if response.count(src)!=1 or response.count(dst)!=1:raise RuntimeError(name+': stale response')
        (sub/'transport.rsp').write_text(response.replace(src,'"'+str(mutant)+'"',1).replace(dst,'"'+str(target)+'"',1))
        build=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(sub/'transport.rsp')],cwd=ROOT,capture_output=True,text=True,timeout=120)
        (sub/'build.log').write_text(build.stdout+build.stderr)
        if build.returncode or not target.is_file():raise RuntimeError(name+': compile failed, not a killed mutant')
        shutil.copyfile(corelib,sub/corelib.name)
        run=subprocess.run([sys.executable,str(HERE/'run_linux.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),'--runtime-dir',str(a.runtime_dir),
                            '--core-dir',str(sub),'--out',str(sub/'test')],cwd=ROOT,capture_output=True,text=True,timeout=120)
        (sub/'result.log').write_text(run.stdout+run.stderr)
        if run.returncode!=1 or '[FAIL] '+expected not in run.stdout:raise RuntimeError(name+': required assertion not caught')
        return name
    with ThreadPoolExecutor(max_workers=2) as pool:found=list(pool.map(run,CASES))
    for name in found:print('CAUGHT: '+name)
    print('STOP ACK MUTATIONS: {0}/{0} caught (synthetic only)'.format(len(found)))
if __name__=='__main__':main()
