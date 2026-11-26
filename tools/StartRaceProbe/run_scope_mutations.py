#!/usr/bin/env python3
"""Compile and run isolated START staging mutants against CoreCLR product DLLs.

Control and mutants use the real extracted Scope staging block, fake board and
WPF/archive/retirement stand-ins. This does not run Windows or hardware.
"""
import argparse
import hashlib
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]
SCOPE = 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
FILES = ['tools/StartRaceProbe/run_linux.py', 'tools/StartRaceProbe/Program.cs',
         'tools/StartRaceProbe/ScopeStagingTests.cs', 'tools/StartRaceProbe/ScopeStagingStandins.cs',
         'tools/CaptureGapProbe/check_scope_stub.py', SCOPE]
MUTANTS = (
    ('automatic-deep-recording',
     'if (deepRecordRequested)\n                                            startingRecorder = PrepareEarlyDeepRecord(startingTaps, boardEffGrid);',
     'if (true)\n                                            startingRecorder = PrepareEarlyDeepRecord(startingTaps, boardEffGrid);',
     ('default off retains START samples without any deep file planar=False',
      'default off retains START samples without any deep file planar=True')),
    ('lost-planar-retirement',
     'try { if (startingPlanar != null) QueueFailedStartPlanarRetirement(startingPlanar); }',
     'try { if (startingPlanar != null) GC.KeepAlive(startingPlanar); }',
     ('Scope planar staging transfers failed-START subscriber to retirement',)),
    ('display-rate-in-record-header',
     'startingRecorder = PrepareEarlyDeepRecord(startingTaps, boardEffGrid);',
     'startingRecorder = PrepareEarlyDeepRecord(startingTaps, boardEffGrid / _decimFactor);',
     ('Scope recorder header uses board grid before host decimation',)),
    ('missing-early-recorder',
     'Enf.OcsFFT.Core.Devices.EarlyRecordAttachment.AttachApproximate(taps, recorder);',
     'GC.KeepAlive(taps);',
     ('Scope legacy early recorder writes the complete START prefix',
      'Scope planar early recorder writes the complete START prefix',
      'Scope early recorder survives START display-ring eviction planar=False',
      'Scope early recorder survives START display-ring eviction planar=True')),
    ('premature-retirement-gate',
     'Task retire = Task.Run(delegate',
     'gate.TrySetResult(true); Task retire = Task.Run(delegate',
     ('failed publication holds restart gate until actual writer close',)),
    ('failed-start-verdict-ignored',
     'if (startIncomplete) verdict = "INCOMPLETE (run start failed after recording began)";',
     'if (false) verdict = "INCOMPLETE (run start failed after recording began)";',
     ('failed pump cannot produce a complete or unverified-success record verdict',)),
    ('pump-failure-claims-complete',
     'catch (Exception ex)\n            {\n                _runRecordStartIncomplete = true;\n                StopRunDevice();\n                ConfigHint.Text = "Run could not start its display pump;',
     'catch (Exception ex)\n            {\n                _runRecordStartIncomplete = false;\n                StopRunDevice();\n                ConfigHint.Text = "Run could not start its display pump;',
     ('pump attach failure retires the started record as incomplete',)),
)


def hashes():
    return {name: hashlib.sha256((ROOT / name).read_bytes()).hexdigest() for name in FILES}


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for key in ('dotnet', 'csc', 'runtime-dir', 'product-dir', 'out'):
        ap.add_argument('--' + key, type=Path, required=True)
    args = ap.parse_args()
    out = args.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        ap.error('out must be a new directory outside the checkout')
    before = hashes()
    out.mkdir(parents=True)
    original = (ROOT / SCOPE).read_text(encoding='utf-8-sig')
    start = '                                    board.Start(packedRawRequested);\n                                    started = true;'
    anchor = '                                    bool livePlanar = string.Equals(Environment.GetEnvironmentVariable("OCSFFT_PLANAR_LIVE"), "1", StringComparison.Ordinal);'
    if original.count(start) != 1 or original.count(anchor) != 1:
        raise RuntimeError('late START mutation anchor changed')
    late = original.replace(start, '                                    // intentionally start before taps', 1)
    late = late.replace(anchor, start + '\n' + anchor, 1)
    cases = [('control', original, ())]
    for name, old, new, expected in MUTANTS:
        if original.count(old) != 1:
            raise RuntimeError('mutation anchor changed: ' + name)
        cases.append((name, original.replace(old, new, 1), expected))
    cases.append(('late-taps', late, ('Scope actual staging block subscribes before START and transfers ownership',
                                     'Scope planar staging replays START data and transfers the tap')))
    for name, text, expected in cases:
        tree = out / (name + '-source')
        for rel in FILES:
            target = tree / rel
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(ROOT / rel, target)
        (tree / SCOPE).write_text(text, encoding='utf-8')
        product = out / (name + '-product')
        product.mkdir()
        for dll in ('Enf.OcsFFT.Core.dll', 'Enf.OcsFFT.Transport.dll', 'Stub.dll', 'System.IO.Ports.dll'):
            source = args.product_dir / dll
            if source.exists():
                shutil.copy2(source, product / dll)
        command = ['python3', str(tree / 'tools/StartRaceProbe/run_linux.py'),
                   '--dotnet', str(args.dotnet), '--csc', str(args.csc),
                   '--runtime-dir', str(args.runtime_dir), '--out', str(product)]
        result = subprocess.run(command, cwd=tree, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        (out / (name + '.log')).write_text(result.stdout, encoding='utf-8')
        if name == 'control':
            if result.returncode != 0 or ' / 0 failed (synthetic, not a board)' not in result.stdout:
                raise RuntimeError('control failed; see control.log')
        elif result.returncode != 1 or any('[FAIL] ' + item not in result.stdout for item in expected):
            raise RuntimeError(name + ' did not compile and fail the named assertions; see log')
        print('PASS ' + name + (' (named assertion failures caught)' if expected else ''))
    if hashes() != before:
        raise RuntimeError('sources changed during mutation runs')
    print('Scope staging mutation checks passed; no WPF or hardware was exercised.')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
