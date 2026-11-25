#!/usr/bin/env python3
"""Run real C firmware and real Core compaction/parse across u16 boundaries."""
import argparse,json,shutil,subprocess,sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]; HERE=Path(__file__).resolve().parent;FW=ROOT/'firmware/enf'
p=argparse.ArgumentParser(description=__doc__)
for x in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+x,type=Path,required=True)
p.add_argument('--cc',default='gcc');p.add_argument('--fw-source',type=Path)
a=p.parse_args();out=a.out.resolve();rt=a.runtime_dir.resolve();core=a.core_dir.resolve()/'Enf.OcsFFT.Core.dll'
if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
if not core.is_file() or not (rt/'System.Private.CoreLib.dll').is_file():p.error('current Core and runtime required')
out.mkdir(parents=True); source=a.fw_source or FW/'enf_logic.c';results=[]
for mode in ('normal','sanitized'):
 exe=out/('fw-'+mode); data=out/(mode+'.bin')
 flags=['-O2'] if mode=='normal' else ['-O1','-g','-fsanitize=address,undefined','-fno-pie','-no-pie']
 cmd=[a.cc,'-std=c99','-Wall','-Wextra','-Werror','-ffunction-sections','-fdata-sections']+flags+['-I'+str(FW),
  str(HERE/'compact_probe.c'),str(source),'-Wl,--gc-sections','-o',str(exe)]
 built=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True);(out/(mode+'-build.log')).write_text(built.stdout+built.stderr)
 if built.returncode:raise RuntimeError(mode+' C compilation failed; see build log')
 run=subprocess.run([str(exe),str(data)],cwd=ROOT,capture_output=True,text=True,timeout=120)
 (out/(mode+'.log')).write_text(run.stdout+run.stderr);print(mode+'\n'+run.stdout,flush=True);results.append(run.returncode)
 if run.returncode not in (0,1) or not data.exists(): raise RuntimeError(mode+' harness failed unexpectedly; see log')
refs=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]; exe=out/'LogicLongRunCompactProbe.dll'
subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-target:exe','-warnaserror+',
 '-out:'+str(exe),'-r:'+str(core)]+refs+[str(HERE/'Program.cs')],cwd=ROOT,check=True)
shutil.copyfile(core,out/core.name)
(out/'LogicLongRunCompactProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1',
 'framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
r=subprocess.run([str(a.dotnet),str(exe),str(out/'normal.bin')],cwd=out,capture_output=True,text=True,timeout=120)
(out/'host.log').write_text(r.stdout+r.stderr);print(r.stdout,flush=True);results.append(r.returncode)
if r.returncode not in (0,1):raise RuntimeError('host harness failed unexpectedly')
raise SystemExit(1 if any(results) else 0)
