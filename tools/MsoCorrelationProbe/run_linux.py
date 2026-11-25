#!/usr/bin/env python3
"""Run synthetic MSO correlation vectors using an already-compiled real Core DLL.
Not Windows, WPF, physical synchronization, or a board test.
"""
import argparse
import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'out'):
        p.add_argument('--' + flag, required=True, type=Path)
    a = p.parse_args(); out = a.out.resolve()
    if out == ROOT or ROOT in out.parents:
        p.error('out must be outside the checkout')
    out.mkdir(parents=True, exist_ok=True)
    source = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs').read_text(encoding='utf-8-sig')
    start = source.index('        private void UpdateCorrelationBar()')
    end = source.index('\n        private void Render(', start)
    method = source[start:end]
    if 'Correlation unavailable for multi-burst data:' not in method:
        raise RuntimeError('Correlation guard not found in extracted UI block')
    generated = out / 'CorrelationUiBlock.cs'
    generated.write_text("""using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Units;
internal sealed class FakeText { public string Text; }
internal sealed class FakeCombo { public int SelectedIndex = 0; }
internal sealed class CorrelationUiBlock {
  public MixedCapture _capture;
  public int _captureSegmentLen;
  public FakeText CorrelationText = new FakeText();
  public FakeCombo CorrAnalogCombo = new FakeCombo();
  public FakeCombo CorrLaneCombo = new FakeCombo();
  public FakeCombo CorrEdgeCombo = new FakeCombo();
  public int ActiveDigitalLaneLimit() { return 16; }
  public DeviceCapabilities CurrentBoardCapabilities() { return null; }
  public string Render() { UpdateCorrelationBar(); return CorrelationText.Text; }
""" + method + '\n}\n', encoding='utf-8')
    dll = out / 'MsoCorrelationProbe.exe'
    if dll.exists():
        dll.unlink()
    cmd = [str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
           '-target:exe', '-warnaserror+', '-out:' + str(dll)]
    # A modern Roslyn targeting the Linux runtime needs System.Private.CoreLib
    # and the runtime facades, not just the three .NET Framework names.
    cmd += ['-r:' + str(x) for x in sorted(a.refs.glob('*.dll'))]
    cmd += ['-r:' + str(out / 'Enf.OcsFFT.Core.dll'), str(HERE / 'Program.cs'), str(generated)]
    subprocess.run(cmd, cwd=ROOT, check=True)
    (out / 'MsoCorrelationProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}))
    subprocess.run([str(a.dotnet), str(dll)], cwd=ROOT, check=True)


if __name__ == '__main__':
    main()
