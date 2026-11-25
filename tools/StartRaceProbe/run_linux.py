#!/usr/bin/env python3
"""Run a synthetic START interleaving against real Framework-compiled product DLLs.

First compile with tools/net472_compile_probe.py or tools/EncoderSafetyProbe/run_linux.py.
The conservation assertions are the default pass/fail gate.
No Windows or hardware execution is implied.
"""
import argparse
import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'out'):
        p.add_argument('--'+flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve()
    if out == ROOT or ROOT in out.parents:
        p.error('--out must be outside the checkout')
    out.mkdir(parents=True, exist_ok=True)
    # Extract the real Scope staging block; surrounding window fields are
    # stand-ins, while EnfDevice and DeviceStreamSource remain product DLLs.
    scope = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    begin = scope.index('                                var startingTaps = new List<DeviceStreamSource>();')
    end = scope.index('\n                            }\n                        }\n                    }', begin)
    source = scope[begin:end]
    if 'tap.Dispose();' not in source or 'board.Start(packedRawRequested);' not in source:
        raise RuntimeError('Scope staging extraction omitted START or cleanup')
    hint_begin = scope.index('        private string ConfirmedPackedWireHint()')
    hint_end = scope.index('\n        /// <summary>R264', hint_begin)
    hint_method = scope[hint_begin:hint_end]
    generated = out / 'ScopeStagingBlock.cs'
    generated.write_text("""using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;
internal sealed class ScopeStagingBlock {
  public EnfDevice _runDevice;
  public bool packedRawRequested, SeenPacked, SeenRequested;
  public void OnPackedWireSelected(bool active, bool requested) { SeenPacked = active; SeenRequested = requested; }
  public readonly List<DeviceStreamSource> _runDeviceTaps = new List<DeviceStreamSource>();
  public DeviceStreamSource[] _runDeviceTapsFrozen = new DeviceStreamSource[0];
  public ISampleSource[] _sources = new ISampleSource[4];
  public void Execute(EnfDevice board, List<DeviceChannel> boardChannels, List<int> enfChannels, double boardEffGrid) {
""" + source + '\n  }\n' + hint_method +
        '\n  public string WireHint() { return ConfirmedPackedWireHint(); }\n'
        '  public string WireStatus(EnfPackedWireObservation observation) { return FormatPackedWireStatus(observation); }\n}\n', encoding='utf-8')
    exe = out/'StartRaceProbe.exe'
    cmd = [str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+', '-langversion:7.3', '-target:exe', '-out:'+str(exe)]
    cmd += ['-r:'+str(a.refs/(r+'.dll')) for r in ('mscorlib','System','System.Core')]
    cmd += ['-r:'+str(out/('Enf.OcsFFT.'+r+'.dll')) for r in ('Core','Transport')]
    cmd += [str(ROOT/'tools/StartRaceProbe/Program.cs'), str(ROOT/'tools/StartRaceProbe/ScopeStagingTests.cs'), str(generated)]
    subprocess.run(cmd, check=True, cwd=ROOT)
    (out/'StartRaceProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
    return subprocess.run([str(a.dotnet), str(exe)], cwd=ROOT).returncode

if __name__ == '__main__': sys.exit(main())
