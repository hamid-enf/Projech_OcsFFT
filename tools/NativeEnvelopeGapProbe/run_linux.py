#!/usr/bin/env python3
"""Compile the native chart's actual gap drawing method with fake geometry."""
from pathlib import Path
import argparse,json,subprocess,tempfile
root=Path(__file__).resolve().parents[2]
p=argparse.ArgumentParser(description=__doc__)
for n in ('dotnet','csc','runtime-dir'):p.add_argument('--'+n,required=True,type=Path)
a=p.parse_args(); refs=list(a.runtime_dir.glob('*.dll'))
if not refs:p.error('runtime not found')
chart=(root/'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs').read_text(encoding='utf-8-sig')
start=chart.index('private void DrawEnvelopeLine('); op=chart.index('{',start); depth=0
for i in range(op,len(chart)):
    if chart[i]=='{':depth+=1
    elif chart[i]=='}':
        depth-=1
        if depth==0:method=chart[start:i+1];break
fixture=(root/'tools/NativeEnvelopeGapProbe/Program.cs').read_text()
with tempfile.TemporaryDirectory(prefix='native-gap-') as d:
    d=Path(d); file=d/'program.cs'; exe=d/'probe.dll'; file.write_text(fixture.replace('// INSERT_METHOD',method))
    cmd=[str(a.dotnet),str(a.csc),'-nologo','-nostdlib+','-langversion:7.3','-target:exe','-out:'+str(exe)]
    cmd+=['-r:'+str(r) for r in refs if r.name!='mscorlib.dll']
    subprocess.run(cmd+[str(file)],check=True)
    (d/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
    subprocess.run([str(a.dotnet),str(exe)],check=True)
# Reusing the same arrays for exact points must clear old internal-gap flags.
point=chart[chart.index('if (totalWindowSamples <= maxBuckets && totalWindowSamples >= 2)'):chart.index('// Long windows: exact extrema')]
assert 'lr.BucketGap[outCount] = false;' in point
print('PASS exact point mode clears stale internal gap flags (static check)')
