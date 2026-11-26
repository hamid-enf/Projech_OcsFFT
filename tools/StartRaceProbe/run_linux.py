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
    for flag in ('dotnet', 'csc', 'out'):
        p.add_argument('--'+flag, type=Path, required=True)
    group = p.add_mutually_exclusive_group(required=True)
    group.add_argument('--refs', type=Path, help='Framework reference assemblies')
    group.add_argument('--runtime-dir', type=Path, help='CoreCLR runtime references (non-Windows probe)')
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
    # Only this capacity expression is injected, allowing an overflow-sized
    # prefix without a million-sample fake burst. Default is the real value.
    if source.count('DeviceStreamSource.DefaultCapacity, livePlanar ? startingPlanar : null') != 1:
        raise RuntimeError('tap capacity injection anchor changed')
    source = source.replace('DeviceStreamSource.DefaultCapacity, livePlanar ? startingPlanar : null',
                            'FixtureTapCapacity, livePlanar ? startingPlanar : null', 1)
    if 'tap.Dispose();' not in source or 'board.Start(packedRawRequested);' not in source:
        raise RuntimeError('Scope staging extraction omitted START or cleanup')
    sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
    from check_scope_stub import extract_method
    prepare = extract_method(scope, 'private Enf.OcsFFT.Core.Storage.DeepRecordStream PrepareEarlyDeepRecord(')
    original_root = 'Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)'
    if prepare.count(original_root) != 1:
        raise RuntimeError('record directory injection anchor changed')
    prepare = prepare.replace(original_root, 'TestLocalApplicationData')
    if prepare.count('return recorder;') != 1:
        raise RuntimeError('record ownership probe anchor changed')
    prepare = prepare.replace('return recorder;', 'LastPrepared = recorder; return recorder;')
    retire = extract_method(scope, 'private void QueueFailedStartRecorderRetirement(')
    rate = extract_method(scope, 'private static double DeepRecordIngressRate(')
    pump_start = extract_method(scope, 'private bool TryAttachRollingPump(')
    close_recorder = extract_method(scope, 'private void CloseRunRecorder(')
    hint_begin = scope.index('        private string ConfirmedPackedWireHint()')
    hint_end = scope.index('\n        /// <summary>R264', hint_begin)
    hint_method = scope[hint_begin:hint_end]
    generated = out / 'ScopeStagingBlock.cs'
    generated.write_text("""using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;
internal sealed partial class ScopeStagingBlock {
  public EnfDevice _runDevice;
  public bool packedRawRequested, SeenPacked, SeenRequested;
  public void OnPackedWireSelected(bool active, bool requested) { SeenPacked = active; SeenRequested = requested; }
  public readonly List<DeviceStreamSource> _runDeviceTaps = new List<DeviceStreamSource>();
  public DeviceStreamSource[] _runDeviceTapsFrozen = new DeviceStreamSource[0];
  public ISampleSource[] _sources = new ISampleSource[4];
  public void Execute(EnfDevice board, List<DeviceChannel> boardChannels, List<int> enfChannels, double boardEffGrid) {
""" + source + '\n  }\n' + prepare + '\n' + retire + '\n' + rate + '\n' + pump_start + '\n' + close_recorder + '\n' + hint_method +
        '\n  public string WireHint() { return ConfirmedPackedWireHint(); }\n'
        '  public string WireStatus(EnfPackedWireObservation observation) { return FormatPackedWireStatus(observation); }\n}\n', encoding='utf-8')
    exe = out/'StartRaceProbe.exe'
    cmd = [str(a.dotnet), str(a.csc), '-nologo', '-nostdlib+', '-langversion:7.3', '-target:exe', '-out:'+str(exe)]
    if a.runtime_dir:
        refs = sorted(a.runtime_dir.glob('*.dll'))
        if not refs:
            p.error('runtime directory has no references')
        cmd += ['-r:'+str(r) for r in refs if r.name != 'mscorlib.dll']
    else:
        cmd += ['-r:'+str(a.refs/(r+'.dll')) for r in ('mscorlib','System','System.Core')]
    cmd += ['-r:'+str(out/('Enf.OcsFFT.'+r+'.dll')) for r in ('Core','Transport')]
    cmd += [str(ROOT/'tools/StartRaceProbe/Program.cs'), str(ROOT/'tools/StartRaceProbe/ScopeStagingTests.cs'),
            str(ROOT/'tools/StartRaceProbe/ScopeStagingStandins.cs'), str(generated)]
    subprocess.run(cmd, check=True, cwd=ROOT)
    (out/'StartRaceProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
    return subprocess.run([str(a.dotnet), str(exe)], cwd=ROOT).returncode

if __name__ == '__main__': sys.exit(main())
