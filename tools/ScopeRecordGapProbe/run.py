#!/usr/bin/env python3
"""Run actual RunningMeasurements with a slot-aware independent oracle; no WPF/board."""
import argparse
import os
from pathlib import Path
import subprocess
import tempfile
ROOT=Path(__file__).resolve().parents[2]
p=argparse.ArgumentParser(description=__doc__)
p.add_argument('--dotnet',required=True); p.add_argument('--csc',required=True)
p.add_argument('--runtime-dir',type=Path,required=True); p.add_argument('--native-lib-dir',default='')
p.add_argument('--baseline',action='store_true')
a=p.parse_args()
env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir: env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
core='OcsFFT_Solution/src/OcsFFT.Core/'
with tempfile.TemporaryDirectory(prefix='scope-record-gap-') as d:
    out=Path(d)
    meter=ROOT/core/'Signals/RunningMeasurements.cs'
    if a.baseline:
        meter=out/'Meter.cs'; meter.write_bytes(subprocess.check_output(['git','show','ea0df2d:'+core+'Signals/RunningMeasurements.cs'],cwd=ROOT))
    (out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+a.runtime_dir.name+'"}}}')
    args=[a.dotnet,a.csc,'-nologo','-noconfig','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
    args += ['-r:'+str(x) for x in a.runtime_dir.glob('*.dll')]
    args += [str(ROOT/core/'NumericGuard.cs'),str(meter),str(ROOT/'tools/ScopeRecordGapProbe'/('Baseline.cs' if a.baseline else 'Program.cs'))]
    subprocess.run(args,env=env,check=True); subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
