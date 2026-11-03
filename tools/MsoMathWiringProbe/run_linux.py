#!/usr/bin/env python3
"""Execute actual MSO window methods in fake chart/control stubs; not WPF."""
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
    p.add_argument('--app-source', type=Path, help='optional isolated App source to test mutants')
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve()
    core = a.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('compile Core and provide runtime')
    out.mkdir(parents=True)
    source = (a.app_source or ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs').read_text(encoding='utf-8-sig')
    methods = {
        '// INSERT_OPTIONS': 'private List<KeyValuePair<int, string>> BuildOperandOptions(',
        '// INSERT_LANE_LIMIT': 'private int ActiveDigitalLaneLimit(',
        '// INSERT_DIGITAL': 'private bool IsUnavailableDigitalSlot(',
        '// INSERT_AVAILABLE': 'private bool IsUnavailableMathInput(',
        '// INSERT_EXTRACT': 'private double[] ExtractSlotVoltageVector(',
        '// INSERT_EVALUATE': 'private void ReevaluateAllMathCards(',
        '// INSERT_AUTO': 'private void AutoDetectCardPeelerParameters(',
    }
    template = (HERE / 'Program.cs').read_text(encoding='utf-8')
    for marker, signature in methods.items():
        if template.count(marker) != 1: raise ValueError('missing or duplicate marker: ' + marker)
        template = template.replace(marker, extract_method(source, signature))
    harness = out / 'Program.cs'; harness.write_text(template)
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    dll = out / 'MsoMathWiringProbe.dll'
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+',
                    '-langversion:7.3', '-warnaserror+', '-target:exe', '-out:' + str(dll),
                    '-r:' + str(core)] + refs + [str(harness)], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'MsoMathWiringProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    return subprocess.run([str(a.dotnet), str(dll)], cwd=out, timeout=180).returncode


if __name__ == '__main__':
    raise SystemExit(main())
