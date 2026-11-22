#!/usr/bin/env python3
"""Compile full Core ScopeAcquisition.cs and exercise pair modes; no WPF/device run."""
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
core = 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeAcquisition.cs'
app = 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
if a.baseline:
    source = subprocess.check_output(['git', 'show', '3e9fd7b:' + core], cwd=ROOT).decode('utf-8-sig')
    app_source = subprocess.check_output(['git', 'show', '3e9fd7b:' + app], cwd=ROOT).decode('utf-8-sig')
else:
    source = (ROOT / core).read_text(encoding='utf-8-sig')
    app_source = (ROOT / app).read_text(encoding='utf-8-sig')
drain = extract_method(app_source, 'private double[] ProcessAcquiredChunk(int ch, double[] chunk, bool holeCapped,')
if a.baseline:
    assert 'ScopeAcquisition.PeakDetect(chunk)' in drain and 'ScopeAcquisition.HighRes(chunk)' in drain
else:
    assert '_streamPairs[ch].Reset()' in drain
    assert '_streamPairs[ch].Process(chunk, geo.AcquireMode)' in drain
    assert drain.index('_streamPairs[ch].Reset()') < drain.index('_streamPairs[ch].Process(chunk, geo.AcquireMode)')
    assert 'for (int ch = 0; ch < _streamPairs.Length; ch++) _streamPairs[ch].Reset()' in app_source
settings = dict(os.environ, DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:
    settings['LD_LIBRARY_PATH'] = a.native_lib_dir + (':' + settings['LD_LIBRARY_PATH'] if settings.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-pairs-') as d:
    out = Path(d)
    (out / 'ScopeAcquisition.cs').write_text(source)
    (out / 'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"' + a.runtime_dir.name + '"}}}')
    args = [a.dotnet, a.csc, '-nologo', '-noconfig', '-nostdlib+', '-target:exe', '-out:' + str(out / 'probe.dll')]
    args += ['-r:' + str(x) for x in a.runtime_dir.glob('*.dll')]
    args += [str(out / 'ScopeAcquisition.cs'), str(ROOT / 'tools/ScopePairProbe' / ('Baseline.cs' if a.baseline else 'Program.cs'))]
    subprocess.run(args, env=settings, check=True)
    subprocess.run([a.dotnet, str(out / 'probe.dll')], env=settings, check=True)
