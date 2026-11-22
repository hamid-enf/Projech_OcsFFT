#!/usr/bin/env python3
"""Run minimal witnesses against pre-fix sources at a6972b4; not a WPF/device test."""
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
a = p.parse_args()
def original(path):
    return subprocess.check_output(['git', 'show', 'a6972b4:' + path], cwd=ROOT).decode('utf-8-sig')
core = 'OcsFFT_Solution/src/OcsFFT.Core/'
app = original('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs')
acq = original(core + 'Signals/ScopeAcquisition.cs')
settings = dict(os.environ, DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:
    settings['LD_LIBRARY_PATH'] = a.native_lib_dir + (':' + settings['LD_LIBRARY_PATH'] if settings.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-baseline-') as d:
    out = Path(d)
    (out / 'Meter.cs').write_text(original(core + 'Signals/RunningMeasurements.cs'))
    (out / 'Decimator.cs').write_text('using System; namespace Enf.OcsFFT.App.Views { public class OscilloscopeWindow {\n' + extract_method(app, 'internal sealed class AveragingDecimator') + '\n}}\n')
    (out / 'Acquisition.cs').write_text('using System; namespace Enf.OcsFFT.Core.Signals { public static class ScopeAcquisition {\n' + '\n'.join(extract_method(acq, x) for x in ['public sealed class StreamAverager', 'public sealed class StreamEnvelope']) + '\n}}\n')
    (out / 'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"' + a.runtime_dir.name + '"}}}')
    args = [a.dotnet, a.csc, '-nologo', '-noconfig', '-nostdlib+', '-target:exe', '-out:' + str(out / 'probe.dll')]
    args += ['-r:' + str(x) for x in a.runtime_dir.glob('*.dll')]
    args += [str(ROOT / core / 'NumericGuard.cs'), str(out / 'Meter.cs'), str(out / 'Decimator.cs'), str(out / 'Acquisition.cs'), str(ROOT / 'tools/ScopeContinuityProbe/Baseline.cs')]
    subprocess.run(args, env=settings, check=True)
    subprocess.run([a.dotnet, str(out / 'probe.dll')], env=settings, check=True)
