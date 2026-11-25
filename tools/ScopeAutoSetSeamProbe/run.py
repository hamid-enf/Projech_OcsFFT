#!/usr/bin/env python3
"""Real extracted App ring scan + Core planner in synthetic state; not WPF/device."""
import argparse, os, subprocess, sys, tempfile
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
for arg in ('dotnet','csc','runtime-dir'): p.add_argument('--'+arg,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
app='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs';core='OcsFFT_Solution/src/OcsFFT.Core/Signals/'
def load(path):
    return subprocess.check_output(['git','show','6346345:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
src=load(app); scan=extract_method(src,'private bool ReadAutoSetScan(')
if a.baseline:
    assert 'ReadAutoSetRingTail' not in scan
    helpers=''; feed='_deepBuffer[0].AddRange(data); if(seam)_deepSeamsR65[0].Enqueue(_deepFedTotalR65[0]); _deepFedTotalR65[0]+=data.Length;'
else:
    helpers='\n'.join(extract_method(src,s) for s in ('private bool ReadAutoSetRingTail(', 'private bool ReadAutoSetFileTail(', 'private void AppendDeepChunk('))
    feed='AppendDeepChunk(0,data,seam);'
    assert 'ReadAutoSetRingTail(ch, baseRateHz' in scan
stub='''using System; using System.IO; using System.Collections.Generic; using Enf.OcsFFT.Core.Signals; using Enf.OcsFFT.Core.Capture;
public class ScanHarness {
    private ScopeAcquisition.DeepRing[] _deepBuffer; private double[][] _deepWindow=new double[1][];
    private double[] _autoSetScanScratch; private bool _running=true; private CaptureData _loadedCapture;
    private bool _deepWindowFullRate; private long _deepWindowFileStart,_loadedBigCount; private double[] _deepWindowFileSamples; private double _deepWindowFileRate;
    private bool IsLazyFileCapture {get{return _loadedCapture.Samples==null;}}
    private readonly object _deepContinuityGate=new object(); private long[] _deepFedTotalR65=new long[1],_deepDroppedSeamR65={-1};
    private Queue<long>[] _deepSeamsR65={new Queue<long>()};
    public ScanHarness(int capacity) { _deepBuffer=new[]{new ScopeAcquisition.DeepRing(capacity)}; }
    public void Feed(double[] data,bool seam) { FEED }
    public void Window(double[] data) { _deepWindow[0]=data; }
    public void File(CaptureData owner,double[] window,long start,long count) {
        _running=false; _loadedCapture=owner; _deepWindow[0]=window; _deepWindowFullRate=true;
        _deepWindowFileStart=start; _loadedBigCount=count; _deepWindowFileSamples=owner.Samples; _deepWindowFileRate=owner.SampleRateHz;
    }
    public bool Read(bool prefer,out double[] data,out int start,out int end,out double rate)
    { return ReadAutoSetScan(0,prefer,1000,true,out data,out start,out end,out rate); }
HELPERS
SCAN
}'''.replace('FEED',feed).replace('HELPERS',helpers).replace('SCAN',scan)
rt=Path(a.runtime_dir);env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-autoset-seam-') as d:
    out=Path(d); files=[]
    for f in ('ScopeAcquisition.cs','MeasurementMath.cs','AutoSetPlan.cs'):
        path=out/f;path.write_text(load(core+f));files.append(str(path))
    (out/'Harness.cs').write_text(stub);(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
    args=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
    if a.baseline:args.append('-define:BASELINE')
    args+=['-r:'+str(x) for x in rt.glob('*.dll')]+[str(ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureGapBoundaries.cs')]+files+[str(out/'Harness.cs'),str(ROOT/'tools/ScopeAutoSetProbe/CaptureStub.cs'),str(ROOT/'tools/ScopeAutoSetSeamProbe/Program.cs')]
    subprocess.run(args,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
