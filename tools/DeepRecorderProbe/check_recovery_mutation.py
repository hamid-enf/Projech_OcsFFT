#!/usr/bin/env python3
"""Exercise the actual R82 self-test with a simulated cross-open length change.

Build Core and an Oscilloscope-section runner first. This compiles scratch-only
Core variants from that build's compiler response file. The fixture shortens
only the *copied* bytes and flushes the open FileStream through reflection;
it does not claim to reproduce the reported Windows runtime's cause. One
variant restores the invalid cross-open count comparison and must fail R82.
No Windows, WPF, hardware, or crash-durability claim is made.
"""
import argparse
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs'


def replace_once(text, old, new):
    if text.count(old) != 1:
        raise RuntimeError('expected one mutation anchor: ' + old)
    return text.replace(old, new, 1)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'core-rsp', 'runner-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args()
    out = a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        p.error('out must be a new scratch directory outside the checkout')
    runner = a.runner_dir.resolve()
    rsp = a.core_rsp.read_text(encoding='utf-8')
    product = runner / 'Enf.OcsFFT.Core.dll'
    if not product.is_file():
        p.error('runner-dir must contain current Core and the self-test runner')
    text = SOURCE.read_text(encoding='utf-8-sig')
    anchor = '                    byte[] r82raw = CaptureFile.ReadAllBytesShared(r82kill);'
    injected = anchor + '''
                    int simulatedLength = CaptureFile.Magic.Length + 4 + DeepRecorder.ReservedHeaderBytes + 5630 * 8;
                    if (r82raw.Length <= simulatedLength) throw new Exception("fixture needs a longer live file");
                    Array.Resize(ref r82raw, simulatedLength);
                    var streamField = typeof(DeepRecorder).GetField("_stream", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    ((FileStream)streamField.GetValue(r82rec)).Flush();'''
    text = replace_once(text, anchor, injected)
    guard = '&& r82liveValues && r82snapshotValues'
    mutant = replace_once(text, guard, guard + ' && r82recovered.Samples.Length == r82expect')
    out.mkdir(parents=True)
    for name, source, should_pass in (('control', text, True), ('cross-open-mutant', mutant, False)):
        case = out / name
        case.mkdir()
        scratch_source = case / 'SelfTestCases.cs'
        scratch_source.write_text(source, encoding='utf-8')
        response = replace_once(rsp, str(SOURCE), str(scratch_source))
        response = replace_once(response, '-out:' + str(product), '-out:' + str(case / product.name))
        response_path = case / 'core.rsp'
        response_path.write_text(response, encoding='utf-8')
        subprocess.run([str(a.dotnet.resolve()), str(a.csc.resolve()), '@' + str(response_path)], cwd=ROOT, check=True)
        for filename in ('Run.dll', 'Run.runtimeconfig.json', 'Enf.OcsFFT.Transport.dll', 'Stub.dll'):
            shutil.copy2(runner / filename, case / filename)
        result = subprocess.run([str(a.dotnet.resolve()), str(case / 'Run.dll')], cwd=ROOT,
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=120)
        (case / 'run.log').write_text(result.stdout, encoding='utf-8')
        marker = ('[PASS]' if should_pass else '[FAIL]') + ' R82 recovery:'
        if marker not in result.stdout or (result.returncode == 0) != should_pass:
            raise RuntimeError(name + ' had unexpected result; see ' + str(case / 'run.log'))
        print('PASS ' + name + ' (named R82 assertion ' + ('passed' if should_pass else 'failed as intended') + ')')
    print('Controlled cross-open simulation only; the Windows report cause is not proven.')


if __name__ == '__main__':
    main()
