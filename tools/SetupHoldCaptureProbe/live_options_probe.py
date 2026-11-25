#!/usr/bin/env python3
"""Execute the actual App trigger-options reader against synthetic controls."""
import argparse
import json
import shutil
import subprocess
from pathlib import Path
from segmented_probe import block
ROOT = Path(__file__).resolve().parents[2]
def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'core-dir', 'out'): p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--scope-source', type=Path, help='isolated product copy for mutation testing')
    a = p.parse_args(); out = a.out.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
    if not core.is_file(): p.error('compile current Core first')
    app = (a.scope_source or ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    signatures = ('private bool TryReadTriggerOptions(out string error)',
        'private static double Parse(string text, double fallback, ref string error, string field)',
        'private static int ParseInt(string text, int fallback, int min, int max, ref string error, string field)',
        'private static WaveformRule NthEdgeRule(double level, TriggerEdge edge, int nth)',
        'private static WaveformRule GlitchRule(double level, WaveformPolarity polarity, double maxSeconds)',
        'private static int RestoreGlitchPolarityIndex(Dictionary<string, object> config)',
        'private static double CfgDouble(Dictionary<string, object> config, string key, double fallback)',
        'private string SearchEmptyWhy(double fs, double[] view, int ch)',
        'private static int CountDirectedCrossings(double[] view, double level, bool rising)',
        'private static int LongestBRunAfterArm(double[] view,',
        'private static bool FirstTransitionSpanMs(double[] view, double fs,',
        'private static string OrdinalWord(int n)')
    methods = [block(app, app.index(s)) for s in signatures]
    harness = Path(__file__).with_name('LiveOptionsHarness.cs').read_text(encoding='utf-8')
    token = '// BEGIN_METHODS_INSERTED_HERE\n    // END_METHODS_INSERTED_HERE'
    if harness.count(token) != 1: raise ValueError('expected one harness insertion point')
    out.mkdir(parents=True); src = out / 'ActualOptions.cs'; src.write_text(harness.replace(token, '\n'.join(methods)))
    exe = out / 'LiveOptionsProbe.exe'; refs = ['-r:' + str(a.refs / (n + '.dll')) for n in ('mscorlib', 'System', 'System.Core')]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
        '-warnaserror+', '-target:exe', '-out:' + str(exe), '-r:' + str(core), str(src)] + refs, cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'LiveOptionsProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}))
    subprocess.run([str(a.dotnet), str(exe)], cwd=ROOT, check=True)
if __name__ == '__main__': main()
