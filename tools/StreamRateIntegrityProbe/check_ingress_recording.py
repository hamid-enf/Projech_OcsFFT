#!/usr/bin/env python3
"""Static guards for deep-recorder ingress ownership and the STOP tail barrier.

Source-wiring only: this does not measure disk throughput or prove physical
UDP/ADC losslessness.
"""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method

DEVICE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceStreamSource.cs'
PUMP = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs'
SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
DEEP = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Storage/DeepRecordStream.cs'
ENF = ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs'


def check(device_text, pump_text, scope_text, deep_text, enf_text):
    try:
        tap_set = extract_method(device_text, 'public void SetRecordSink(')
        replay = extract_method(device_text, 'private void ReplayBufferedToRecordSinkLocked(')
        offer = extract_method(device_text, 'private void OfferRecordLocked(')
        on_frame = extract_method(device_text, 'private void OnFrame(')
        pump_set = extract_method(pump_text, 'public void SetRecordSink(')
        append = extract_method(deep_text, 'public bool Append(')
        precheck = extract_method(deep_text, 'private bool CanAcceptLockedPrecheck(')
        enqueue = extract_method(deep_text, 'private bool EnqueueChunk(')
        approximate = extract_method(device_text, 'public void SetApproximateRecordSink(')
        start = extract_method(scope_text, 'private void StartRolling(')
        attach = extract_method(scope_text, 'private void AttachPump(')
        pump_start = extract_method(scope_text, 'private bool TryAttachRollingPump(')
        prepare = extract_method(scope_text, 'private Enf.OcsFFT.Core.Storage.DeepRecordStream PrepareEarlyDeepRecord(')
        build = extract_method(scope_text, 'private bool TryBuildSources(')
        failed_retire = extract_method(scope_text, 'private void QueueFailedStartRecorderRetirement(')
        close = extract_method(scope_text, 'private void CloseRunRecorder(')
        teardown = extract_method(scope_text, 'private void TeardownDevice(')
        stop = extract_method(enf_text, 'private bool StopCore(')
    except (ValueError, IndexError):
        return False

    offer_at = on_frame.find('OfferRecordLocked(_recordSink, first, data.Analog, total);')
    ring_at = on_frame.find('int capacity = _ring.Length;')
    duplicate_at = on_frame.find('_duplicatesSkipped++;')
    stage_order = [teardown.find('TeardownChain.Stage("' + n + '"')
                   for n in ('drain', 'trigger', 'pump', 'previous', 'device', 'resources')]
    if any(p < 0 for p in stage_order) or stage_order != sorted(stage_order):
        return False

    device_stage = teardown[stage_order[4]:stage_order[5]]
    resources = teardown[stage_order[5]:]
    detach_at = resources.find('tap.SetRecordSink(null)')
    close_at = resources.find('CloseRunRecorder(recorder,')
    dispose_at = resources.find('tap.Dispose();')

    return all((
        'ReplayBufferedToRecordSinkLocked(sink);' in tap_set,
        tap_set.find('ReplayBufferedToRecordSinkLocked(sink);') < tap_set.find('_recordSink = sink;'),
        'if (_appended <= _drained) return;' in replay,
        'if (!_emitWireArmed || (!_recordAcceptsEstimated' in replay,
        '_estimatedIndexFrames > 0 || _estimatedIndexFramesSaturated' in replay,
        'AddRecordCount(ref _recordUnindexedSamples,' in replay,
        'OfferRecordLocked(sink, wire, slice, count);' in replay,
        'sink(wireStartIndex, samples, count);' in offer,
        offer_at >= 0 and duplicate_at >= 0 and duplicate_at < offer_at < ring_at,
        'AddRecordCount(ref _recordUnindexedSamples, total,' in on_frame,
        '_tap.SetRecordSink(sink);' in pump_set,
        'RecordOffered { get { return _tap.RecordOfferedSamples; } }' in pump_text,
        'EarlyRecordAttachment.AttachApproximate(taps, recorder);' in prepare,
        0 <= build.find('PrepareEarlyDeepRecord(startingTaps, boardEffGrid);') < build.find('board.Start(packedRawRequested);'),
        'if (!forTriggered)' in build,
        '_runDeepRecorder = startingRecorder;' in build,
        'QueueFailedStartRecorderRetirement(startingRecorder, startingTaps.ToArray());' in build,
        'tap.SetRecordSink(null);' in failed_retire and 'recorder.Close();' in failed_retire,
        failed_retire.find('tap.SetRecordSink(null);') < failed_retire.find('recorder.Close();'),
        'stage.SetApproximateRecordSink(' not in attach,
        'RecordOfferedSamples' in device_text,
        'RecordDeliveredSamples' not in device_text,
        'if (!CanAcceptLockedPrecheck(count, frameBytes)) return false;' in append,
        'if (_queuedSamples + count > _queueCapSamples)' in precheck,
        '_droppedSamples += count;' in precheck,
        'if (_queuedSamples + c.Count > _queueCapSamples)' in enqueue,
        '_droppedSamples += c.Count;' in enqueue,
        'if (!_recordAcceptsEstimated && (_estimatedIndexFrames > 0 || _estimatedIndexFramesSaturated' in on_frame,
        'if (!recorder.ApproximateIndices)' in approximate,
        'DefaultQueueSamples, true, true);' in prepare,
        'DeepRecordIngressRate(boardEffGrid, 1)' in prepare,
        'if (!TryAttachRollingPump()) return;' in start,
        '_runRecordStartIncomplete = true;' in pump_start,
        'INCOMPLETE (run start failed after recording began)' in close,
        'INCOMPLETE (estimated index observed in exact-format run)' in close,
        'recordOfferedSamples' in close,
        'INCOMPLETE (receive-side record sink fault)' in close,
        'INCOMPLETE (tap ring overflow before record sink attached)' in close,
        'INCOMPLETE (samples arrived without a valid device index)' in close,
        'INCOMPLETE (END_OF_SESSION marker not observed; physical tail unverified)' in close,
        'StopAndObserveTail(1500, out deviceStopConfirmed)' in device_stage,
        'tailMarkerRequired = device is Enf.OcsFFT.Transport.EnfDevice;' in teardown,
        'deviceStopConfirmed, tailMarkerRequired, tailMarkerObserved, recordStartIncomplete);' in resources,
        'RequireOk(response, "STOP");' in stop and 'stopAcknowledged = true;' in stop,
        0 <= resources.find('SummarizeStreamAccounting(stages, taps)')
            < resources.find('DisposePumpBundle(pump, stages)')
            < detach_at < close_at < dispose_at,
    ))


def main():
    sources = [p.read_text(encoding='utf-8-sig')
               for p in (DEVICE, PUMP, SCOPE, DEEP, ENF)]
    if not check(*sources):
        raise RuntimeError('deep-record ingress/STOP wiring is incomplete')
    print('PASS deep recorder attaches at DeviceStreamSource ingress')
    print('PASS buffered prefix replay preserves wire indices and accounts unindexed data')
    print('PASS disk queue refusal remains visible as dropped samples')
    print('PASS STOP ACK and END_OF_SESSION are independent; resources retire afterward')

    cases = (
        ('pump-only attachment', PUMP,
         sources[1].replace('_tap.SetRecordSink(sink);', 'return;', 1)),
        ('omit startup replay', DEVICE,
         sources[0].replace('ReplayBufferedToRecordSinkLocked(sink);', '/* omitted */', 1)),
        ('omit unindexed prefix account', DEVICE,
         sources[0].replace(
             'AddRecordCount(ref _recordUnindexedSamples,\n                    _appended - _drained, ref _recordUnindexedSaturated);',
             '/* omitted */', 1)),
        ('record after display ring', DEVICE,
         sources[0].replace(
             'OfferRecordLocked(_recordSink, first, data.Analog, total);',
             '/* after ring */', 1)),
        ('dispose before STOP', SCOPE,
         sources[2].replace(
             'new Enf.OcsFFT.Core.Streams.TeardownChain.Stage("resources",',
             '/* resources stage removed */', 1)),
        ('conflate EOS with ACK', ENF,
         sources[4].replace('stopAcknowledged = true;', '/* no ACK output */', 1)),
        ('legacy estimated frames sent as exact', DEVICE,
         sources[0].replace('if (!_recordAcceptsEstimated && (_estimatedIndexFrames > 0 || _estimatedIndexFramesSaturated',
                            'if (!_recordAcceptsEstimated && (false', 1)),
        ('legacy estimated replay sent as exact', DEVICE,
         sources[0].replace('_estimatedIndexFrames > 0 || _estimatedIndexFramesSaturated\n                    || (_planarSession',
                            'false\n                    || (_planarSession', 1)),
        ('ENF recording starts as exact', SCOPE,
         sources[2].replace('DefaultQueueSamples, true, true);',
                            'DefaultQueueSamples, false, true);', 1)),
        ('early attachment omitted', SCOPE,
         sources[2].replace('PrepareEarlyDeepRecord(startingTaps, boardEffGrid);', 'null;', 1)),
        ('failed START retirement omitted', SCOPE,
         sources[2].replace('QueueFailedStartRecorderRetirement(startingRecorder, startingTaps.ToArray());', '/* omitted */', 1)),
        ('uncertain recorder accepts exact file', DEVICE,
         sources[0].replace('if (!recorder.ApproximateIndices)', 'if (false)', 1)),
        ('missing queue second check', DEEP,
         sources[3].replace('if (_queuedSamples + c.Count > _queueCapSamples)', 'if (false)', 1)),
    )
    indexes = {DEVICE: 0, PUMP: 1, SCOPE: 2, DEEP: 3, ENF: 4}
    for label, path, mutant in cases:
        altered = list(sources)
        altered[indexes[path]] = mutant
        if check(*altered):
            raise RuntimeError('negative control missed: ' + label)
        print('CAUGHT ' + label)
    print('INGRESS RECORDING WIRING: current path and %d negative controls; structural only'
          % len(cases))
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
