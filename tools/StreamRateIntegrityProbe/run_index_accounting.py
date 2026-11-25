#!/usr/bin/env python3
"""Exercise the actual Scope counter-summing helper, extracted into a tiny harness.

This tests the arithmetic only: no WPF window, real device or board runs.
"""
import argparse
import json
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method  # noqa: E402


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'runtime-dir', 'out'):
        ap.add_argument('--' + name, type=Path, required=True)
    args = ap.parse_args()
    out, rt = args.out.resolve(), args.runtime_dir.resolve()
    if out == ROOT or ROOT in out.parents or out.exists():
        ap.error('out must be a new directory outside the checkout')
    if not args.dotnet.is_file() or not args.csc.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file():
        ap.error('dotnet, compiler and runtime are required')
    scope = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    helper = extract_method(scope, 'private static long AddIndexAccounting(')
    out.mkdir(parents=True)
    src = out / 'ScopeIndexAccounting.cs'
    src.write_text('''using System;
internal static class ScopeIndexAccounting {
''' + helper + '''
    private static int ok, bad;
    private static void Check(bool good, string name) {
        Console.WriteLine("[" + (good ? "PASS" : "FAIL") + "] " + name);
        if (good) ok++; else bad++;
    }
    public static int Main() {
        bool flag = false;
        Check(AddIndexAccounting(2, 3, ref flag) == 5 && !flag, "normal channel totals stay exact");
        Check(AddIndexAccounting(long.MaxValue - 1, 1, ref flag) == long.MaxValue && !flag,
              "exact maximum is not called saturated");
        Check(AddIndexAccounting(long.MaxValue - 1, 2, ref flag) == long.MaxValue && flag,
              "over-maximum sum is capped and marked inexact");
        Check(AddIndexAccounting(0, 1, ref flag) == 1 && flag, "existing inexact flag is never laundered");
        Console.WriteLine("SCOPE INDEX ACCOUNTING: " + ok + " passed / " + bad + " failed (extracted helper only)");
        return bad == 0 ? 0 : 1;
    }
}
''', encoding='utf-8')
    dll = out / 'ScopeIndexAccounting.dll'
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(args.dotnet), str(args.csc), '-nologo', '-noconfig', '-nostdlib+',
                    '-langversion:7.3', '-warnaserror+', '-target:exe', '-out:' + str(dll)]
                   + refs + [str(src)], cwd=ROOT, check=True)
    (out / 'ScopeIndexAccounting.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}
    }}) + '\n', encoding='utf-8')
    return subprocess.run([str(args.dotnet), str(dll)], cwd=out, timeout=60).returncode


if __name__ == '__main__':
    raise SystemExit(main())
