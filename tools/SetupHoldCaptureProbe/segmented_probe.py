#!/usr/bin/env python3
"""Run exact setup/hold App code against real Core and stubbed surroundings.

The segmented method and trigger-loop method are extracted verbatim. The
setup/hold case is extracted verbatim from the real App factory; unrelated
trigger cases and WPF/history plumbing are stubbed. This is not a WPF or
hardware integration test.
"""
import argparse
import json
import shutil
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def block(text, start):
    opening = text.index('{', start)
    depth = 0
    # These three carefully scoped blocks do not have braces in strings or comments.
    for pos in range(opening, len(text)):
        if text[pos] == '{': depth += 1
        elif text[pos] == '}':
            depth -= 1
            if depth == 0: return text[start:pos + 1]
    raise ValueError('unclosed block')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'core-dir', 'out'):
        parser.add_argument('--' + flag, required=True, type=Path)
    parser.add_argument('--scope-source', type=Path, help='isolated product copy for mutation testing')
    args = parser.parse_args()
    out = args.out.resolve()
    if out == ROOT or ROOT in out.parents or out.exists():
        parser.error('out must be a new directory outside the checkout')
    core = args.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if not core.is_file(): parser.error('compile the current Core first')
    app = (args.scope_source or ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    loop = block(app, app.index('private void TriggerLoop(int generation, ScopeTapProducer producer)'))
    segmented = block(app, app.index('private bool RunSegmentedCapture(int generation, ScopeTapProducer producer)'))
    factory = block(app, app.index('private IStreamTrigger BuildAdvancedTrigger(double sampleRateHz, double rawLevel)'))
    case = block(factory, factory.index('case 11:'))
    oriented_level = block(app, app.index('private double OrientedLevel('))
    orient_trigger = block(app, app.index('private IStreamTrigger OrientTrigger('))
    edge_factory = block(app, app.index('private IStreamTrigger BuildEdgeStream('))
    setup_factory = ('private IStreamTrigger BuildAdvancedTrigger(double sampleRateHz, double rawLevel) { '
                     '_setupHoldFeed = null; switch (_trigType) { ' + case + ' default: return null; } }')
    harness = (ROOT / 'tools/SetupHoldCaptureProbe/SegmentedHarness.cs').read_text(encoding='utf-8')
    token = '// BEGIN_METHODS_INSERTED_HERE\n    // END_METHODS_INSERTED_HERE'
    if harness.count(token) != 1: raise ValueError('expected exactly one harness insertion point')
    out.mkdir(parents=True)
    source = out / 'ExtractedAppHarness.cs'
    source.write_text(harness.replace(token, loop + '\n' + segmented + '\n' + setup_factory + '\n' + oriented_level + '\n' + orient_trigger + '\n' + edge_factory), encoding='utf-8')
    exe = out / 'SegmentedProbe.exe'
    refs = ['-r:' + str(args.refs / (name + '.dll')) for name in ('mscorlib', 'System', 'System.Core')]
    subprocess.run([str(args.dotnet), str(args.csc), '-nologo', '-noconfig', '-nostdlib+',
                    '-langversion:7.3', '-warnaserror+', '-target:exe', '-out:' + str(exe),
                    '-r:' + str(core), str(source)] + refs, cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'SegmentedProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}) + '\n')
    subprocess.run([str(args.dotnet), str(exe)], cwd=ROOT, check=True)


if __name__ == '__main__': main()
