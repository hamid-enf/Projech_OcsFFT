#!/usr/bin/env python3
"""Run extracted App deep-ring ledger methods with real Core ring; not WPF or device integration."""
import argparse
import os
from pathlib import Path
import subprocess
import sys
import tempfile
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
p=argparse.ArgumentParser(description=__doc__)
p.add_argument('--dotnet',required=True);p.add_argument('--csc',required=True)
p.add_argument('--runtime-dir',type=Path,required=True);p.add_argument('--native-lib-dir',default='')
p.add_argument('--baseline',action='store_true');a=p.parse_args()
app='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
core='OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeAcquisition.cs'
def load(path):
    return subprocess.check_output(['git','show','ea0df2d:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
src=load(app); export=extract_method(src,'private double[][] CollectExportChannels('); measure=extract_method(src,'private void OnDeepMeasure(')
if a.baseline:
    assert '_deepBuffer[ch].ToArray()' in measure and '_deepFedTotalR65[ch] - data.Length' in measure
    assert 'foreach (long s in seamsQ)' in measure
    assert 'channels.Add(_deepBuffer[ch].ToArray())' in export and '_deepSeamsR65' not in export
    baseline_drain=extract_method(src,'private double[] ProcessAcquiredChunk(int ch, double[] chunk, bool holeCapped,')
    assert 'while (seamsQ.Count > 4096) seamsQ.Dequeue();' in baseline_drain
    assert 'while (pruneQ.Count > 0 && pruneQ.Peek() <= windowFloorR65) pruneQ.Dequeue();' in baseline_drain
    wrapper=''
else:
    methods=[extract_method(src,x) for x in ('private void AppendDeepChunk(', 'private bool TrySnapshotDeep(')]
    wrapper='''using System; using System.Collections.Generic; using Enf.OcsFFT.Core.Signals;
public class LedgerHarness {
    private readonly object _deepContinuityGate=new object();
    private ScopeAcquisition.DeepRing[] _deepBuffer;
    private long[] _deepFedTotalR65=new long[1]; private Queue<long>[] _deepSeamsR65={new Queue<long>()};
    private long[] _deepDroppedSeamR65={-1};
    public LedgerHarness(int capacity) { _deepBuffer=new[]{new ScopeAcquisition.DeepRing(capacity)}; }
    public void Feed(double[] data,bool seam) { AppendDeepChunk(0,data,seam); }
    public bool Snapshot(out double[] data,out int[] breaks) { return TrySnapshotDeep(0,out data,out breaks); }
'''+'\n'.join(methods)+'\n}\n'
    assert 'TrySnapshotDeep(ch, out data, out epochBreaksR65)' in measure
    assert 'TrySnapshotDeep(ch, out deepSnapshot, out deepBreaks)' in export and 'deepBreaks.Length != 0' in export
    assert 'lock (_deepContinuityGate)' in export
    drain=extract_method(src,'private double[] ProcessAcquiredChunk(int ch, double[] chunk, bool holeCapped,')
    assert 'AppendDeepChunk(ch, chunk, seamR65)' in drain
# The export harness executes the actual selection method. Its hook forces
# a producer interleaving immediately after the real populated-count loop.
trigger = 'if (RollingExportPairNeedsIndexProof(populated))'
assert export.count(trigger) == 1
instrumented = export.replace(trigger, 'if (ExportHook != null) ExportHook();\n                    ' + trigger)
predicates = [extract_method(src, x) for x in ('internal static bool AutoExportPairIsUnverified(',
    'internal static bool TriggeredExportPairNeedsIndexProof(', 'internal static bool RollingExportPairNeedsIndexProof(',
    'internal static double RetainedTriggeredGridRate(')]
feed = ('_deepBuffer[ch].AddRange(data); if(seam) _deepSeamsR65[ch].Enqueue(_deepFedTotalR65[ch]); _deepFedTotalR65[ch]+=data.Length;'
        if a.baseline else 'AppendDeepChunk(ch,data,seam);')
ledger_methods = '' if a.baseline else '\n'.join(methods)
export_wrapper = r"""using System; using System.Collections.Generic; using Enf.OcsFFT.Core.Signals;
public class CaptureData { public double[] Samples; public double SampleRateHz; public bool Interrupted; }
public class ExportPane {
    private double _activeSampleRate=1000,_lastWindowT0,_frozenRecordRateHz;
    private bool _running=true,_stopHoldRefreshPending,_triggerMode,_deepWindowFullRate,_quickPhaseVerifiedWirePair;
    private CaptureData _loadedCapture; private string _loadedFileName="fixture", _lastTriggerStatus="";
    private long _loadedBigCount,_deepWindowFileStart; private int[] _frozenPre={0,0},_frozenDrawnStart={0,0};
    private double[][] _deepWindow=new double[2][];
    private readonly object _deepContinuityGate=new object(); public object Gate {get{return _deepContinuityGate;}}
    private ScopeAcquisition.DeepRing[] _deepBuffer={new ScopeAcquisition.DeepRing(6000),new ScopeAcquisition.DeepRing(6000)};
    private long[] _deepFedTotalR65=new long[2],_deepDroppedSeamR65={-1,-1};
    private Queue<long>[] _deepSeamsR65={new Queue<long>(),new Queue<long>()};
    private bool IsLazyFileCapture {get{return false;}} private string FileExportRefusal(long n,long s,int c){return null;}
    private double MeasurementRateHz(){return 1000;} public Action ExportHook;
    public void Feed(int ch,double[] data,bool seam) { /*FEED*/ }
    public double[][] Collect(out string[] names,out string refusal) { double fs,t0;string source;return CollectExportChannels(out names,out fs,out t0,out source,out refusal); }
/*LEDGER*/
/*PREDICATES*/
/*EXPORT*/
}
""".replace('/*FEED*/',feed).replace('/*LEDGER*/',ledger_methods).replace('/*PREDICATES*/','\n'.join(predicates)).replace('/*EXPORT*/',instrumented)
settings=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:settings['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+settings['LD_LIBRARY_PATH'] if settings.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-deep-ledger-') as d:
    out=Path(d);(out/'ScopeAcquisition.cs').write_text(load(core));(out/'Harness.cs').write_text(wrapper)
    (out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+a.runtime_dir.name+'"}}}')
    args=[a.dotnet,a.csc,'-nologo','-noconfig','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll')]
    args+=['-r:'+str(x) for x in a.runtime_dir.glob('*.dll')]
    args += [str(out/'ScopeAcquisition.cs'),str(out/'Harness.cs'),str(ROOT/'tools/ScopeDeepLedgerProbe'/('Baseline.cs' if a.baseline else 'Program.cs'))]
    subprocess.run(args,env=settings,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=settings,check=True)
    (out/'ExportHarness.cs').write_text(export_wrapper)
    exportargs=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-noconfig','-nostdlib+','-target:exe','-out:'+str(out/'export.dll')]
    if a.baseline: exportargs.append('-define:BASELINE')
    exportargs+=['-r:'+str(x) for x in a.runtime_dir.glob('*.dll')]
    exportargs += [str(out/'ScopeAcquisition.cs'),str(out/'ExportHarness.cs'),str(ROOT/'tools/ScopeDeepLedgerProbe/ExportProgram.cs')]
    (out/'export.runtimeconfig.json').write_text((out/'probe.runtimeconfig.json').read_text())
    subprocess.run(exportargs,env=settings,check=True);subprocess.run([a.dotnet,str(out/'export.dll')],env=settings,check=True)
