#!/usr/bin/env python3
"""Structural Scope retirement/accounting checks plus broken controls.

C# is not executed here; the real extracted helper and Core chain run in the
separate threaded probe. No WPF, hardware, or physical STOP is established.
"""
import argparse
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method

SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def check(source):
    try:
        start = extract_method(source, 'private void StartRolling(')
        attach = extract_method(source, 'private void AttachPump(')
        pump_start = extract_method(source, 'private bool TryAttachRollingPump(')
        stop = extract_method(source, 'private string StopRunDevice(')
        teardown = extract_method(source, 'private void TeardownDevice(')
        helper = extract_method(source, 'private static bool TryRetirePump(')
    except (ValueError, IndexError):
        return False
    stage = lambda name: 'TeardownChain.Stage("' + name + '"'
    order = [teardown.find(stage(name)) for name in ('drain', 'trigger', 'pump', 'previous', 'device', 'resources')]
    if any(x < 0 for x in order) or order != sorted(order): return False
    pump = teardown[order[2]:order[3]]
    device = teardown[order[4]:order[5]]
    resources = teardown[order[5]:]
    required = [
        'if (!TryAttachRollingPump()) return;' in start,
        'if (!TryRetirePump(_runPump, 0))' in pump_start,
        0 <= pump_start.find('if (!TryRetirePump(_runPump, 0))') < pump_start.find('AttachPump();'),
        'StopRunDevice();' in pump_start[pump_start.find('if (!TryRetirePump(_runPump, 0))'):pump_start.find('AttachPump();')],
        'DetachPump();' in attach and source.count('AttachPump();') == 1,
        'delegate { return TryRetirePump(pump, 2000); }' in pump,
        'FaultTeardown("pump",' in pump,
        'else if (parked == "pump" && pump != null)' in teardown,
        'if (!TryRetirePump(pump, Timeout.Infinite)) Thread.Sleep(250);' in teardown,
        'try { return pump.StopAndWait(millisecondsTimeout); }' in helper,
        'catch (Exception ex)' in helper and 'return false;' in helper,
        'StopAndObserveTail(1500, out deviceStopConfirmed)' in device,
        'bool tailMarkerRequired = device is Enf.OcsFFT.Transport.EnfDevice;' in teardown,
        device.find('StopAndObserveTail(1500, out deviceStopConfirmed)') >= 0
            and resources.find('SummarizeStreamAccounting(stages, taps)') >= 0,
        0 <= resources.find('SummarizeStreamAccounting(stages, taps)') < resources.find('DisposePumpBundle(pump, stages);') < resources.find('tap.SetRecordSink(null)') < resources.find('CloseRunRecorder(recorder,') < resources.find('tap.Dispose();'),
        'if (!CanApplyTeardownHint(teardownGeneration)) return;' in resources,
        'ConfigHint.Text = CombineStopAccountingHint(ConfigHint.Text, streamAccount);' in resources,
        'Log.Warn(streamAccount);' in resources,
        'TeardownDevice(device, previous, stopTask, pump, stages, taps, rawArchive, recorder, planarShadow, drainExit, teardownGeneration, recordStartIncomplete);' in stop,
        'Task.Run(delegate' in stop,
        not any(x in stop for x in ('stage.PumpedSamples', 'stage.BufferedCount', 'stage.OverflowDroppedSamples', 'tap.GapCount', 'tap.OverflowDroppedSamples')),
    ]
    return all(required)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--baseline', type=Path, help='optional older Scope file; must fail this structural check')
    a = p.parse_args()
    src = SCOPE.read_text(encoding='utf-8-sig')
    if not check(src): raise RuntimeError('current Scope wiring is incomplete')
    print('PASS current Scope handoff, wait, parking, resources and accounting wiring')
    if a.baseline:
        if check(a.baseline.read_text(encoding='utf-8-sig')): raise RuntimeError('old Scope unexpectedly passes')
        print('PASS old Scope lacks real pump-retirement stage')
    mutations = [
        ('zero-wait restart guard', 'if (!TryRetirePump(_runPump, 0))', 'if (false)'),
        ('start transfers bundle', 'StopRunDevice();\n                ConfigHint.Text = "Run held:', 'NoStop();\n                ConfigHint.Text = "Run held:'),
        ('no inline unguarded attach', 'try { AttachPump(); }', 'try { AttachSomethingElse(); }'),
        ('bounded real wait', 'delegate { return TryRetirePump(pump, 2000); },', 'delegate { return true; },'),
        ('named pump timeout', 'FaultTeardown("pump",', 'FaultTeardown("unknown",'),
        ('parked pump arm', 'else if (parked == "pump" && pump != null)', 'else if (parked == "unknown" && pump != null)'),
        ('background real exit', 'if (!TryRetirePump(pump, Timeout.Infinite)) Thread.Sleep(250);', 'Thread.Sleep(250);'),
        ('checked exit verdict', 'try { return pump.StopAndWait(millisecondsTimeout); }', 'try { return true; }'),
        ('exception is not exit', 'Log.Error("Stream pump exit could not be verified.", ex);\n                return false;', 'Log.Error("Stream pump exit could not be verified.", ex);\n                return true;'),
        ('device EOS tail barrier', 'StopAndObserveTail(1500, out deviceStopConfirmed)', 'device.Stop()'),
        ('actual account path', 'streamAccount = SummarizeStreamAccounting(stages, taps);', 'streamAccount = string.Empty;'),
        ('before release', 'DisposePumpBundle(pump, stages);\n                         // R283: the device stage completed STOP', 'ReleaseOther();\n                         // R283: the device stage completed STOP'),
        ('stale-run hint guard', 'if (!CanApplyTeardownHint(teardownGeneration)) return;\n                                    // Preserve an existing stop/fault reason;', 'if (false) return;\n                                    // Preserve an existing stop/fault reason;'),
        ('existing reason retained', 'ConfigHint.Text = CombineStopAccountingHint(ConfigHint.Text, streamAccount);', 'ConfigHint.Text = streamAccount;'),
        ('account is logged', 'Log.Warn(streamAccount);', 'Log.Info("not the account");'),
        ('background handoff', 'TeardownDevice(device, previous, stopTask, pump, stages, taps, rawArchive, recorder, planarShadow, drainExit, teardownGeneration, recordStartIncomplete);', 'NoTeardown();'),
        ('no UI gated read', '_runPump = null;\n            PumpedSampleSource[] stages =', '_runPump = null;\n            long copy = stage.PumpedSamples;\n            PumpedSampleSource[] stages ='),
    ]
    for label, before, after in mutations:
        if src.count(before) != 1: raise RuntimeError('ambiguous control: ' + label + ' (' + str(src.count(before)) + ')')
        if check(src.replace(before, after, 1)): raise RuntimeError('missed control: ' + label)
        print('CAUGHT ' + label)
    print('SCOPE RETIREMENT WIRING: 1 current / %d negative controls; structural only' % len(mutations))
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
