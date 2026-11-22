#!/usr/bin/env python3
"""Compile actual meter + extracted scope decimator/seam helpers; not a WPF or board test."""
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
p.add_argument('--baseline-adapt', action='store_true', help='run the post-gap adaptation witness against commit 3e9fd7b')
a = p.parse_args()
source = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
parts = [extract_method(source, signature) for signature in (
    'internal sealed class AveragingDecimator',
    'internal static double[] ProcessDecimatorSegment(',
    'internal static bool CarryDrainSeam(')]
# Verify that the real drain feeds these helpers at the relevant boundaries.
drain = extract_method(source, 'private double[] ProcessAcquiredChunk(int ch, double[] chunk, bool holeCapped,')
assert 'ProcessDecimatorSegment(_decimators[ch], chunk,' in drain
assert 'CarryDrainSeam(ref _pendingDrainSeam[ch], seamR65, chunk.Length > 0)' in drain
assert drain.index('_measurements[ch].MarkDiscontinuity()') < drain.index('if (chunk.Length == 0)')
wrapper = 'using System; namespace Enf.OcsFFT.App.Views { public class OscilloscopeWindow {\n' + '\n'.join(parts) + '\n}}\n'
acq_source = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeAcquisition.cs').read_text(encoding='utf-8-sig')
acq = [extract_method(acq_source, signature) for signature in (
    'private static double BlendFinite(', 'public sealed class StreamAverager', 'public sealed class StreamEnvelope')]
assert drain.index('if (rawSeamBefore)') < drain.index('_avgers[ch].Process(chunk)')
assert '_avgers[ch].Reset()' in drain and '_envelopes[ch].Reset()' in drain
env = dict(os.environ, DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
if a.native_lib_dir:
    env['LD_LIBRARY_PATH'] = a.native_lib_dir + (':' + env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-continuity-') as d:
    out = Path(d)
    (out / 'Extracted.cs').write_text(wrapper)
    meter = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/RunningMeasurements.cs'
    if a.baseline_adapt:
        (out / 'Meter.cs').write_bytes(subprocess.check_output(['git', 'show', '3e9fd7b:OcsFFT_Solution/src/OcsFFT.Core/Signals/RunningMeasurements.cs'], cwd=ROOT))
        meter = out / 'Meter.cs'
    (out / 'Acquisition.cs').write_text('using System; namespace Enf.OcsFFT.Core.Signals { public static class ScopeAcquisition {\n' + '\n'.join(acq) + '\n}}\n')
    # The compiler's runtime is the supplied framework; no SDK/restore needed.
    version = a.runtime_dir.name
    (out / 'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"' + version + '"}}}')
    refs = ['-r:' + str(x) for x in a.runtime_dir.glob('*.dll')]
    args = [a.dotnet, a.csc, '-nologo', '-noconfig', '-nostdlib+', '-target:exe', '-out:' + str(out / 'probe.dll')]
    args += refs + [str(ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/NumericGuard.cs'),
                    str(meter), str(out / 'Extracted.cs'), str(out / 'Acquisition.cs'),
                    str(ROOT / 'tools/ScopeContinuityProbe' / ('AdaptBaseline.cs' if a.baseline_adapt else 'Program.cs'))]
    subprocess.run(args, env=env, check=True)
    subprocess.run([a.dotnet, str(out / 'probe.dll')], env=env, check=True)
