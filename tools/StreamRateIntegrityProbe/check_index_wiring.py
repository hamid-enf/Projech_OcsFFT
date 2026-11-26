#!/usr/bin/env python3
"""Index-integrity UI wiring and deliberately broken controls; lexical only.

This is not WPF execution, firmware or a board test. Behavioral ring tests run
separately through run_linux.py --index-overflow-diagnostic.
"""
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method  # noqa: E402

SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceStreamSource.cs'
PUMP = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs'


def check(scope, core, pump):
    stop = extract_method(scope, 'private static string SummarizeStreamAccounting(')
    handoff = extract_method(scope, 'private string StopRunDevice(')
    teardown = extract_method(scope, 'private void TeardownDevice(')
    pre = extract_method(scope, 'private bool TryAutoTrimPa4Preconditions(')
    status = extract_method(scope, 'private void UpdateStatusInner(')
    live = extract_method(scope, 'private bool HasDeviceIndexIntegrityAnomaly(')
    frame = extract_method(core, 'private void OnFrame(')
    required_stop = ('tap.GapCountSaturated', 'tap.GapSamplesSaturated',
                     'tap.InvalidIndexFrames', 'tap.InvalidIndexSamples',
                     'tap.InvalidIndexCountersSaturated', 'ref invalidIndexAtLeast',
                     'tap.EstimatedIndexFrames,', 'tap.EstimatedIndexFramesSaturated',
                     'estimatedIndexFrames == 0', 'not a loss count',
                     'invalidIndexFrames == 0', 'invalidIndexSamples == 0',
                     'gapSamples == 0', 'may overlap gap counts')
    return (all(x in stop for x in required_stop)
            and 'TeardownDevice(device, previous, stopTask, pump, stages, taps, rawArchive, recorder, planarShadow, drainExit, teardownGeneration, recordStartIncomplete);' in handoff
            and 'SummarizeStreamAccounting(stages, taps)' in teardown
            and 'direct.IndexIntegrityAnomaly' in pre
            and 'pumped.IndexIntegrityAnomaly' in pre
            and 'else if (indexAnomaly)' in pre
            and 'DeviceStreamSource[] taps = _runDeviceTapsFrozen;' in live
            and 'tap.IndexIntegrityAnomaly' in live
            and '_running && HasDeviceIndexIntegrityAnomaly()' in status
            and 'DATA INDEX ERROR' in status
            and 'IndexIntegrityAnomaly { get { return _tap.IndexIntegrityAnomaly; } }' in pump
            and 'if (frame.SampleIndexEstimated)' in frame
            and '_invalidIndexCountersSaturated\n                || _estimatedIndexFrames > 0 || _estimatedIndexFramesSaturated' in core
            and frame.index('first < 0 || first > long.MaxValue - total')
                < frame.index('RebaseLocalIndicesIfNeeded(total)')
                < frame.index('double rate = frame.SampleRateHz;'))


def main():
    scope = SCOPE.read_text(encoding='utf-8-sig')
    core = CORE.read_text(encoding='utf-8-sig')
    pump = PUMP.read_text(encoding='utf-8-sig')
    if not check(scope, core, pump):
        raise RuntimeError('current index-integrity wiring incomplete')
    print('PASS: estimated/rejected/saturated indices reach status, accounting and trim refusal')
    controls = [
        ('live warning', scope, '_running && HasDeviceIndexIntegrityAnomaly()'),
        ('live tap check', scope, 'tap.IndexIntegrityAnomaly'),
        ('frozen live tap snapshot', scope, 'DeviceStreamSource[] taps = _runDeviceTapsFrozen;'),
        ('direct trim guard', scope, 'direct.IndexIntegrityAnomaly'),
        ('pumped trim guard', scope, 'pumped.IndexIntegrityAnomaly'),
        ('trim refusal', scope, 'else if (indexAnomaly)'),
        ('rejected frames', scope, 'tap.InvalidIndexFrames'),
        ('rejected samples', scope, 'tap.InvalidIndexSamples'),
        ('rejected-sample clean guard', scope, 'invalidIndexSamples == 0'),
        ('gap-sample clean guard', scope, 'gapSamples == 0'),
        ('gap saturation', scope, 'tap.GapSamplesSaturated'),
        ('count saturation', scope, 'tap.GapCountSaturated'),
        ('estimated index frames', scope, 'tap.EstimatedIndexFrames,'),
        ('estimated index saturation', scope, 'tap.EstimatedIndexFramesSaturated'),
        ('estimated clean guard', scope, 'estimatedIndexFrames == 0'),
        ('estimated is not loss count', scope, 'not a loss count'),
        ('estimated frame propagated', core, 'if (frame.SampleIndexEstimated)'),
        ('estimated frames make anomaly', core, '_invalidIndexCountersSaturated\n                || _estimatedIndexFrames > 0 || _estimatedIndexFramesSaturated'),
        ('no double-count claim', scope, 'may overlap gap counts'),
        ('background summary is live', scope, 'SummarizeStreamAccounting(stages, taps)'),
        ('stop hands off to teardown', scope, 'TeardownDevice(device, previous, stopTask, pump, stages, taps, rawArchive, recorder, planarShadow, drainExit, teardownGeneration, recordStartIncomplete);'),
        ('pump propagation', pump, 'IndexIntegrityAnomaly { get { return _tap.IndexIntegrityAnomaly; } }'),
    ]
    # Several counters are also consumed by deep-record accounting. Mutate
    # the stop summary specifically, rather than a similarly named use in a
    # different method. Every control must still target exactly one token.
    summary_controls = {'rejected samples', 'gap saturation', 'estimated index frames',
                        'estimated index saturation'}
    for label, text, anchor in controls:
        target = (extract_method(scope, 'private static string SummarizeStreamAccounting(')
                  if label in summary_controls else text)
        if target.count(anchor) != 1 or text.count(target) != 1:
            raise RuntimeError('ambiguous negative control: ' + label)
        mutated = text.replace(target, target.replace(anchor, '/* removed */', 1), 1)
        args = (mutated if text is scope else scope,
                mutated if text is core else core,
                mutated if text is pump else pump)
        if check(*args):
            raise RuntimeError('negative control missed: ' + label)
        print('CAUGHT: ' + label)
    print('INDEX WIRING: 1/1 current and %d/%d negative controls; lexical only' % (len(controls), len(controls)))
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
