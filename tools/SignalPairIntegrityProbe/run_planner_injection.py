#!/usr/bin/env python3
"""Build real planner plus an injected short source; scratch only."""
import argparse,json,shutil,subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];HERE=Path(__file__).resolve().parent
FACTORY=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalRecipe.cs'
PLANNER=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalLabDacPlanner.cs'
def main():
    p=argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet','csc','runtime-dir','core-dir','out'):p.add_argument('--'+flag,type=Path,required=True)
    p.add_argument('--planner-baseline',type=Path,help='optional old planner source, for a red control')
    a=p.parse_args();out=a.out.resolve();core=a.core_dir.resolve();rt=a.runtime_dir.resolve()
    rsp=core/'OcsFFT.Core.rsp';dll=core/'Enf.OcsFFT.Core.dll'
    if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
    if not rsp.is_file() or not dll.is_file():p.error('current Core and response file required')
    out.mkdir(parents=True);factory=FACTORY.read_text(encoding='utf-8-sig');anchor='''        public static ISampleSource Create(SignalRecipe recipe)
        {
'''
    if factory.count(anchor)!=1:raise RuntimeError('factory injection anchor changed')
    injected=out/'SignalRecipe.cs';injected.write_text(factory.replace(anchor,anchor+'''            if (recipe != null && recipe.Seed == 987654)
                return new ArbitrarySignal(new double[] { 1.0, 2.0, 3.0 }, recipe.SampleRateHz, false);
''',1),encoding='utf-8-sig')
    response=rsp.read_text();old='"'+str(FACTORY)+'"';output='"'+str(dll)+'"'
    if response.count(old)!=1 or response.count(output)!=1:raise RuntimeError('stale compile response')
    response=response.replace(old,'"'+str(injected)+'"',1).replace(output,'"'+str(out/dll.name)+'"',1)
    if a.planner_baseline:
        old='"'+str(PLANNER)+'"'
        if response.count(old)!=1:raise RuntimeError('planner source missing in response')
        response=response.replace(old,'"'+str(a.planner_baseline.resolve())+'"',1)
    (out/'core.rsp').write_text(response)
    subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(out/'core.rsp')],cwd=ROOT,check=True,stdout=subprocess.DEVNULL)
    exe=out/'PlannerInjection.dll';refs=['-r:'+str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-target:exe','-warnaserror+',
                    '-out:'+str(exe),'-r:'+str(out/dll.name)]+refs+[str(HERE/'PlannerInjection.cs')],cwd=ROOT,check=True)
    (out/'PlannerInjection.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
    return subprocess.run([str(a.dotnet),str(exe)],cwd=out).returncode
if __name__=='__main__':raise SystemExit(main())
