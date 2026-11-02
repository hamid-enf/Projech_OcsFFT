#!/usr/bin/env python3
"""Exercise SPI word width through product decode, event adapter and matcher."""
import argparse
import json
import shutil
import subprocess
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method  # noqa: E402


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--app-source', type=Path, help='isolated mutated Logic Analyzer source for offset/timeline testing')
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve(); core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide runtime')
    out.mkdir(parents=True); dll = out / 'SpiByteEligibility.dll'
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    compiler = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3', '-warnaserror+']
    source = (a.app_source or ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs').read_text(encoding='utf-8-sig')
    methods = {
        '// INSERT_OFFSET_METHOD': extract_method(source, 'private static DecoderResult OffsetDecoderResult('),
        '// INSERT_TIMELINE_METHOD': extract_method(source, 'private static void AddTimelineDecoderEvents('),
        '// INSERT_REBUILD_METHOD': extract_method(source, 'private void RebuildTimeline('),
    }
    template = (HERE / 'Program.cs').read_text(encoding='utf-8')
    for marker, method in methods.items():
        if template.count(marker) != 1: raise ValueError('missing or duplicate method insertion marker: ' + marker)
        template = template.replace(marker, method)
    harness = out / 'Program.cs'; harness.write_text(template)
    subprocess.run(compiler + ['-target:library', '-out:' + str(out / 'System.Web.Extensions.dll')] + refs
                   + [str(ROOT / 'tools/ReportedSelfTestProbe/FrameworkReaderModel.cs')], cwd=ROOT, check=True)
    subprocess.run(compiler + ['-target:exe', '-out:' + str(dll), '-r:' + str(core)] + refs
                   + [str(harness)], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'SpiByteEligibility.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll)], cwd=out, timeout=180).returncode


if __name__ == '__main__':
    raise SystemExit(main())
