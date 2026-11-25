#!/usr/bin/env python3
"""Compile real AutoSet and MeasurementMath; capture events stubbed, no WPF/device run."""
import argparse
import os
from pathlib import Path
import subprocess
import sys
import tempfile
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
p = argparse.ArgumentParser(description=__doc__)
p.add_argument('--dotnet', required=True)
p.add_argument('--csc', required=True)
p.add_argument('--runtime-dir', type=Path, required=True)
p.add_argument('--native-lib-dir', default='')
p.add_argument('--baseline', action='store_true')
a = p.parse_args()
core = 'OcsFFT_Solution/src/OcsFFT.Core/Signals/'
app = 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
def load(path):
    if a.baseline:
        return subprocess.check_output(['git','show','3e9fd7b:' + path], cwd=ROOT).decode('utf-8-sig')
    return (ROOT / path).read_text(encoding='utf-8-sig')
app_source = load(app)
method = extract_method(app_source, 'private void OnFullAutoSet(')
if a.baseline:
    assert 'double fs = _activeSampleRate > 0 ? _activeSampleRate : _sources[ch].SampleRateHz;' in method
    assert 'the interval rate halves; the time axis follows honestly' in app_source
else:
    assert 'double fs = MeasurementRateHz();' in method
    assert 'two points per pair preserve the full point rate' in app_source
scan_method = extract_method(app_source, 'private bool ReadAutoSetScan(')
call = ('ReadAutoSetScan(0, prefer, 1000, out data, out first, out last, out rate)' if a.baseline
        else 'ReadAutoSetScan(0, prefer, 1000, true, out data, out first, out last, out rate)')
scan_stub = ('using System; using Enf.OcsFFT.Core.Signals; public class ScanStub {\n'
             'public ScopeAcquisition.DeepRing[] _deepBuffer; public double[][] _deepWindow; '
             'private double[] _autoSetScanScratch; private bool _running = true; private object _loadedCapture;\n'
             + scan_method + '\npublic bool Read(bool prefer, out double[] data, out int first, out int last, out double rate) { return '
             + call + '; } }\n')
if not a.baseline:
    ring_helper = extract_method(app_source, 'private bool ReadAutoSetRingTail(')
    file_helper = extract_method(app_source, 'private bool ReadAutoSetFileTail(')
    # These legacy tests directly construct a ring (not via App's producer).
    # Seed its synthetic ledger when assigning the fixture.
    scan_stub = scan_stub.replace('public ScopeAcquisition.DeepRing[] _deepBuffer;',
        'public ScopeAcquisition.DeepRing[] _ring; public ScopeAcquisition.DeepRing[] _deepBuffer { get { return _ring; } set { _ring=value; _deepFedTotalR65[0]=value == null ? 0 : value[0].Count; } } '
        'private readonly object _deepContinuityGate = new object(); private long[] _deepFedTotalR65 = new long[1], _deepDroppedSeamR65 = {-1}; '
        'private System.Collections.Generic.Queue<long>[] _deepSeamsR65 = {new System.Collections.Generic.Queue<long>()};')
    scan_stub = scan_stub.replace('private object _loadedCapture;', 'private Enf.OcsFFT.Core.Capture.CaptureData _loadedCapture; private bool _deepWindowFullRate; private long _deepWindowFileStart,_loadedBigCount; private double[] _deepWindowFileSamples; private double _deepWindowFileRate; private bool IsLazyFileCapture {get{return _loadedCapture.Samples==null;}}')
    scan_stub = 'using System.IO; using Enf.OcsFFT.Core.Capture;\n' + scan_stub.replace(scan_method, ring_helper + '\n' + file_helper + '\n' + scan_method)
    assert 'ReadAutoSetScan(ch, preferRing, fs, true, out scan' in method
settings = dict(os.environ, DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:
    settings['LD_LIBRARY_PATH'] = a.native_lib_dir + (':' + settings['LD_LIBRARY_PATH'] if settings.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-autoset-') as d:
    out = Path(d)
    for filename in ('MeasurementMath.cs','AutoSetPlan.cs','ScopeAcquisition.cs'):
        (out / filename).write_text(load(core + filename))
    (out / 'ScanStub.cs').write_text(scan_stub)
    (out / 'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"' + a.runtime_dir.name + '"}}}')
    args = [a.dotnet, a.csc, '-nologo', '-noconfig', '-nostdlib+', '-target:exe', '-out:' + str(out / 'probe.dll')]
    args += ['-r:' + str(x) for x in a.runtime_dir.glob('*.dll')]
    args += [str(ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureGapBoundaries.cs'),str(out/'MeasurementMath.cs'),str(out/'AutoSetPlan.cs'),str(out/'ScopeAcquisition.cs'),str(out/'ScanStub.cs'), str(ROOT/'tools/ScopeAutoSetProbe/CaptureStub.cs'),str(ROOT/'tools/ScopeAutoSetProbe'/('Baseline.cs' if a.baseline else 'Program.cs'))]
    subprocess.run(args, env=settings, check=True)
    subprocess.run([a.dotnet, str(out / 'probe.dll')], env=settings, check=True)
