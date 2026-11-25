#!/usr/bin/env python3
"""Build and run the archived LEI and recorder *models*, never product code.

Only three known source files are copied from the hash-validated analog ZIP to
fresh scratch space. This reproduces the author's reference tests under the
pinned .NET 3.1 runtime; it is not integration, Windows, disk or board testing.
"""
import argparse
import hashlib
import io
import json
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
ANALOG_SHA = 'cba4fadedff06006dcf7053e9a9a28da62b0933b2eba3351380a8a3d92d40ea3'
PACKAGE = 'OcsFFT_Debug_Package/'
SOURCES = (
    PACKAGE + '02_LEI_Live_Envelope_Index/LiveEnvelopeIndex.cs',
    PACKAGE + '02_LEI_Live_Envelope_Index/LiveEnvelopeIndexTests.cs',
    PACKAGE + '05_Drain_Path_and_Recorder/RecPatchTest.cs',
)
HARNESS = '''using System;
namespace Enf.OcsFFT.Core {
internal static class SelfTest {
 public static int Passed, Failed;
 public static void Section(string name) { Console.WriteLine(name); }
 public static void Check(bool ok, string name, string detail = null) {
  Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + (detail == null ? "" : " " + detail));
  if (ok) Passed++; else Failed++;
 }
}
internal static class Program {
 public static int Main() { LiveEnvelopeIndexTests.Run();
  Console.WriteLine("LEI REFERENCE: " + SelfTest.Passed + " passed / " + SelfTest.Failed + " failed");
  return SelfTest.Failed == 0 ? 0 : 1;
 }
}
}
'''


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ('dotnet', 'csc', 'runtime-dir', 'work'):
        parser.add_argument('--' + arg, required=True, type=Path)
    args = parser.parse_args()
    dotnet, csc, rt, work = (p.resolve() for p in (args.dotnet, args.csc, args.runtime_dir, args.work))
    if work == ROOT or ROOT in work.parents or work.exists():
        parser.error('work must be a new directory outside the checkout')
    if not dotnet.is_file() or not csc.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file():
        parser.error('supply existing dotnet, Roslyn compiler and .NET 3.1 runtime')
    with zipfile.ZipFile(ROOT / 'Debugs_v0.11.zip') as outer:
        nested = outer.read('Debugs_v0.11/session_1_analog/OcsFFT_Debug_Package.zip')
    if hashlib.sha256(nested).hexdigest() != ANALOG_SHA:
        parser.error('analog v0.11 ZIP hash changed')
    with zipfile.ZipFile(io.BytesIO(nested)) as inner:
        files = {Path(name).name: inner.read(name) for name in SOURCES}
    work.mkdir(parents=True)
    for name, data in files.items():
        (work / name).write_bytes(data)
    (work / 'Harness.cs').write_text(HARNESS, encoding='utf-8')
    refs = ['-r:' + str(p) for p in sorted(rt.glob('*.dll'))]
    cases = (
        ('lei', ['LiveEnvelopeIndex.cs', 'LiveEnvelopeIndexTests.cs', 'Harness.cs'],
         'LEI REFERENCE: 25 passed / 0 failed', True),
        ('recorder', ['RecPatchTest.cs'], 'ALL byte-identical (stream, FNV hash, count)', False),
    )
    failed = 0
    for name, sources, marker, warnings_are_errors in cases:
        dll = work / (name + '.dll')
        cmd = [str(dotnet), str(csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
               '-target:exe', '-out:' + str(dll)]
        if warnings_are_errors:
            cmd += ['-warnaserror+']
        cmd += refs + [str(work / source) for source in sources]
        try:
            build = subprocess.run(cmd, cwd=work, text=True, stdout=subprocess.PIPE,
                                   stderr=subprocess.STDOUT, timeout=180)
            (work / (name + '.build.log')).write_text(build.stdout, encoding='utf-8')
            if build.returncode or not dll.is_file():
                raise RuntimeError('compiler exit ' + str(build.returncode))
            (work / (name + '.runtimeconfig.json')).write_text(json.dumps({'runtimeOptions': {
                'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}
            }}) + '\n', encoding='utf-8')
            test = subprocess.run([str(dotnet), str(dll)], cwd=work, text=True,
                                  stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=300)
            (work / (name + '.test.log')).write_text(test.stdout, encoding='utf-8')
            if test.returncode or marker not in test.stdout:
                raise RuntimeError('test exit {} or expected output missing'.format(test.returncode))
            print('[PASS] {}: {}'.format(name, test.stdout.splitlines()[-1]), flush=True)
            if build.stdout.strip():
                print('  compiler messages recorded in ' + str(work / (name + '.build.log')), flush=True)
        except (OSError, subprocess.TimeoutExpired, RuntimeError) as exc:
            failed += 1
            print('[FAIL] {}: {}; see {}'.format(name, exc, work), flush=True)
    print('PACKAGE MODELS: {}/{}; reference code only, no product/board/disk integration'.format(
        len(cases) - failed, len(cases)))
    return int(failed != 0)


if __name__ == '__main__':
    sys.exit(main())
