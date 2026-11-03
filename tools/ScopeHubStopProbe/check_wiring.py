#!/usr/bin/env python3
"""Scope hub stop and successor-gate structural checks, with negative controls."""
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
HUB = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs'
SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def check(hub, scope):
    try:
        stop = extract_method(hub, 'private static bool StopCore(')
        report = extract_method(hub, 'internal bool TryLockReportForRun(')
        queue = extract_method(hub, 'private static void QueueStopLockReports(')
        gate = extract_method(scope, 'private bool TryBuildSources(')
        bundle = extract_method(scope, 'private static bool HasDetachedRunBundle(')
        hint = extract_method(scope, 'private static string CombineStopAccountingHint(')
        teardown = extract_method(scope, 'private void TeardownDevice(')
    except (IndexError, ValueError):
        return False
    ordered = ['bool liveDevice = _runDevice != null;',
               'liveDevice = HasDetachedRunBundle(liveDevice, _runPump, _runPumpStages.Count, _runDeviceTaps.Count);',
               'StopRunDevice();', 'Task gate = liveDevice ? _deviceTeardown : boardCloser;', 'if (gate != null && !gate.IsCompleted)']
    positions = [gate.find(x) for x in ordered]
    requirements = [
        'Interlocked.CompareExchange(ref _header, updated, now)' in stop,
        'if (now.RunId != 0) QueueStopLockReports(now.RunId);' in stop,
        'LockReport()' not in stop and 'Log.Info(' not in stop,
        'if (!Monitor.TryEnter(_gate)) return false;' in report,
        'if (_msoRingRunId != runId) { stale = true; return true; }' in report,
        'finally { Monitor.Exit(_gate); }' in report,
        'MaxPendingStopReports = 8;' in hub,
        'SkippedStopLockReports' in hub and 'old == int.MaxValue' in hub,
        'if (Interlocked.Increment(ref _pendingStopReports) > MaxPendingStopReports)' in queue,
        'ThreadPool.QueueUserWorkItem(delegate' in queue,
        0 <= queue.find('TryLockReportForRun(runId, out reports[ch], out stale)') < queue.find('ThreadPool.QueueUserWorkItem(delegate'),
        'unavailable: channel gate busy.' in queue and 'unavailable: a newer run already reset the channel.' in queue,
        'this is not a count of lost samples.' in queue,
        'finally { Interlocked.Decrement(ref _pendingStopReports); }' in queue,
        all(x >= 0 for x in positions) and positions == sorted(positions),
        'return liveDevice || pump != null || stageCount > 0 || tapCount > 0;' in bundle,
        'return string.IsNullOrEmpty(current) ? account : current + " " + account;' in hint,
        'if (!CanApplyTeardownHint(teardownGeneration)) return;' in teardown,
        'ConfigHint.Text = CombineStopAccountingHint(ConfigHint.Text, streamAccount);' in teardown,
    ]
    return all(requirements)


def main():
    hub = HUB.read_text(encoding='utf-8-sig'); scope = SCOPE.read_text(encoding='utf-8-sig')
    if not check(hub, scope): raise RuntimeError('current wiring incomplete')
    controls = [
        ('stop CAS', hub, 'Interlocked.CompareExchange(ref _header, updated, now) != now);\n            // Snapshot without waiting', 'now != now);\n            // Snapshot without waiting'),
        ('stop reports live', hub, 'if (now.RunId != 0) QueueStopLockReports(now.RunId);', 'if (now.RunId == 0) QueueStopLockReports(now.RunId);'),
        ('nonblocking gate', hub, 'if (!Monitor.TryEnter(_gate)) return false;', 'Monitor.Enter(_gate);'),
        ('run identity', hub, 'if (_msoRingRunId != runId) { stale = true; return true; }', 'if (false) { stale = true; return true; }'),
        ('release gate', hub, 'finally { Monitor.Exit(_gate); }', 'finally { }'),
        ('bounded queue', hub, 'MaxPendingStopReports = 8', 'MaxPendingStopReports = 80'),
        ('saturating missed count', hub, 'if (old == int.MaxValue) return;', 'if (false) return;'),
        ('threadpool dispatch', hub, 'ThreadPool.QueueUserWorkItem(delegate', 'RunOnCaller(delegate'),
        ('busy diagnostic', hub, 'unavailable: channel gate busy.', 'silent'),
        ('stale diagnostic', hub, 'unavailable: a newer run already reset the channel.', 'silent'),
        ('diagnostic not loss', hub, 'this is not a count of lost samples.', 'sample loss'),
        ('pending released', hub, 'finally { Interlocked.Decrement(ref _pendingStopReports); }', 'finally { }'),
        ('live bundle passed', scope, 'liveDevice = HasDetachedRunBundle(liveDevice, _runPump, _runPumpStages.Count, _runDeviceTaps.Count);', 'liveDevice = liveDevice;'),
        ('device-less pump', scope, 'liveDevice || pump != null || stageCount > 0 || tapCount > 0', 'liveDevice || stageCount > 0 || tapCount > 0'),
        ('preserve stop reason', scope, 'return string.IsNullOrEmpty(current) ? account : current + " " + account;', 'return account;'),
        ('apply combined reason', scope, 'ConfigHint.Text = CombineStopAccountingHint(ConfigHint.Text, streamAccount);', 'ConfigHint.Text = streamAccount;'),
    ]
    for name, source, before, after in controls:
        if source.count(before) != 1: raise RuntimeError('ambiguous control ' + name)
        changed = source.replace(before, after, 1)
        if check(changed if source is hub else hub, changed if source is scope else scope):
            raise RuntimeError('missed control ' + name)
        print('CAUGHT ' + name)
    print('SCOPE HUB WIRING: 1 current / %d negative controls; structural only' % len(controls))
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
