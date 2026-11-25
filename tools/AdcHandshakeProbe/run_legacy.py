#!/usr/bin/env python3
"""Compile legacy Transport sources from 4965fd1 without changing checkout.

Against a synthetic additive capability, assert legacy GET_INFO/START/data.
Requires matching fresh run_firmware.py control; writes in its scratch folder.
"""
import argparse, json, shutil, subprocess, sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1]/'AdcWireProbe'))
from run_firmware import ROOT, hashes

LEGACY='4965fd1'
TRANSPORT=ROOT/'OcsFFT_Solution/src/OcsFFT.Transport'
def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ('dotnet','csc','refs','control'): p.add_argument('--'+key,type=Path,required=True)
    a=p.parse_args(); control=a.control.resolve(); product=control/'product'; out=control/'legacy'
    if out.exists(): p.error('legacy output already exists; use a fresh control')
    if json.loads((control/'source-sha256.json').read_text()) != hashes(): p.error('control differs from current sources')
    out.mkdir()
    response=(product/'OcsFFT.Transport.rsp').read_text(); dst=out/'Enf.OcsFFT.Transport.dll'
    current=product/'Enf.OcsFFT.Transport.dll'
    oldout='-out:"'+str(current)+'"'; newout='-out:"'+str(dst)+'"'
    if response.count(oldout)!=1: p.error('unexpected control response file')
    response=response.replace(oldout,newout,1)
    for name in ('EnfDevice.cs','EnfProtocol.cs','EnfPackedAdc.cs'):
        original=TRANSPORT/name; target=out/name
        target.write_bytes(subprocess.check_output(['git','show',LEGACY+':'+str(original.relative_to(ROOT))],cwd=ROOT))
        old='"'+str(original)+'"'; new='"'+str(target)+'"'
        if response.count(old)!=1: p.error('unexpected source path '+name)
        response=response.replace(old,new,1)
    rsp=out/'legacy.rsp'; rsp.write_text(response)
    subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(rsp)],cwd=ROOT,check=True)
    shutil.copyfile(product/'Enf.OcsFFT.Core.dll',out/'Enf.OcsFFT.Core.dll')
    exe=out/'LegacyHost.exe'
    refs=['-r:'+str(a.refs/(n+'.dll')) for n in ('mscorlib','System','System.Core')]
    refs+=['-r:'+str(out/('Enf.OcsFFT.'+n+'.dll')) for n in ('Core','Transport')]
    subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-nostdlib+','-langversion:7.3','-target:exe',
                    '-out:'+str(exe)] + refs + [str(ROOT/'tools/AdcHandshakeProbe/Board.cs'),
                                               str(ROOT/'tools/AdcHandshakeProbe/LegacyHostProgram.cs')],cwd=ROOT,check=True)
    (out/'LegacyHost.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{
        'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
    subprocess.run([str(a.dotnet),str(exe)],cwd=ROOT,check=True)
    if json.loads((control/'source-sha256.json').read_text()) != hashes(): raise RuntimeError('sources changed during test')
    print('Legacy source revision '+LEGACY+' and current source control verified')
if __name__=='__main__':
    try: main()
    except (OSError,RuntimeError,subprocess.CalledProcessError) as e:
        print('SETUP/TEST ERROR: '+str(e),file=sys.stderr); sys.exit(2)
