#!/usr/bin/env python3
"""Sensitivity test of focused structural guards, not behavioral coverage."""
import importlib.util
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('round_contract', str(HERE / 'check_contract.py'))
c = importlib.util.module_from_spec(spec)
spec.loader.exec_module(c)


def mutate(source, signature, old, new, occurrence=0):
    body = c.extractor.extract_method(source, signature) if signature else source
    pieces = body.split(old)
    if occurrence < 0 or occurrence >= len(pieces) - 1:
        raise ValueError('mutation anchor missing: ' + old[:80])
    changed = old.join(pieces[:occurrence + 1]) + new + old.join(pieces[occurrence + 1:])
    if source.count(body) != 1:
        raise ValueError('mutation method ambiguous: ' + str(signature))
    return source.replace(body, changed, 1)


def main():
    baseline = c.load()
    errors = c.check(baseline)
    if errors:
        print('Baseline contract failed:', errors)
        return 1
    snap = 'private static bool TrySnapshotScopeTap('
    math = 'private void DrawMath('
    find = 'private static SwitchingDetectedEvent FindEvent('
    typed = 'public static int[] CheckedCaptureBoundaries(CaptureData capture, CancellationToken cancellationToken)'
    rawparse = ('internal static CaptureGap[] ParseGaps(Dictionary<string, object> sourceParams,\n'
                '            long sampleCount, out long totalMissing, out bool truncated, CancellationToken cancellationToken)')
    cases = [
        ('snapshot begin', 'mso', snap, 'MsoSnapshotTelemetry.Begin();', 'IgnoreBegin();', 0),
        ('snapshot exception', 'mso', snap, 'published && !threw', 'published', 0),
        ('accepted stamp', 'mso', snap, 'stamp.Set(header.RunId, firstEnd, header.Running)', 'IgnoreStamp()', 0),
        ('retry stamp', 'mso', 'private static bool TryRetryLiveScopeTap(', 'out refusal, stamp)', 'out refusal)', 0),
        ('repeated tail', 'tel', 'public void Applied(', '_endWritten != stamp.EndWritten', 'true', 0),
        ('source stopped label', 'tel', 'public string Describe(object currentView', 'source stopped', 'source active', 0),
        ('age disclaimer', 'tel', 'public string Describe(object currentView', 'not sample age', 'sample age', 0),
        ('age update', 'mso', 'private void OnBoardMonitorTick(', 'UpdateMsoObservation();', 'IgnoreObservation();', 0),
        ('math prevalidation', 'scope', math, 'ValidateFileMathWindow(fileOwner, fileWindow, fileSource, fileStart, fileRate, fileLazy)', 'IgnoreValidation()', 0),
        ('math postvalidation', 'scope', math, 'ValidateFileMathWindow(fileOwner, fileWindow, fileSource, fileStart, fileRate, fileLazy)', 'IgnoreValidation()', 1),
        ('math strict mode', 'scope', math, 'StaticWindowRateHz(), fileOwner != null)', 'StaticWindowRateHz(), false)', 0),
        ('live hold-last default', 'expr',
         'public static double[] SampleChannels(string expression, string[] channelNames,\n            double[][] channelData, double sampleRateHz, int count)',
         'sampleRateHz, count, false)', 'sampleRateHz, count, true)', 0),
        ('live hold-last fallback', 'expr',
         'public static double[] SampleChannelsAt(string expression, string[] channelNames,\n            double[][] channelData, double sampleRateHz, int count, bool rejectNonFinite,\n            long firstSampleIndex, double firstTimeSeconds)',
         'v = lastGood;', 'v = double.NaN;', 0),
        ('math finite input', 'scope', math, 'mathChannels.Count != 1 || CaptureTraceProjection.ContainsNonFinite(fileWindow)', 'false', 0),
        ('math seam', 'scope', 'private void ValidateFileMathWindow(', 'if (seams.Length != 0)', 'if (false)', 0),
        ('math notice', 'scope', 'private void UpdateTraceNotices(', '_mathTraceNote', '_lostNote', 0),
        ('empty formula notice', 'scope', 'private void OnMathApply(', '_mathTraceNote = null;', '_lostNote = null;', 0),
        ('zoom hide', 'scope', 'private void OnZoomToggle(', '_zoomScratch = null;', 'IgnoreScratch();', 0),
        ('zoom refuse', 'scope', 'private void RefuseFileZoom(', '_zoomScratch = null;', 'IgnoreScratch();', 0),
        ('zoom retire', 'scope', 'private void RetireFileViewJobs(', '_zoomScratch = null;', 'IgnoreScratch();', 0),
        ('zoom pyramid', 'scope', 'private bool TryDrawFileZoomPyramid(', '_zoomScratch = null;', 'IgnoreScratch();', 0),
        ('raw checkpoint', 'file', rawparse, '(visited++ & 255)', '(visited++ & 511)', 0),
        ('load ledger token', 'file', 'private static CaptureData LoadCore(',
         'out gapTotal, out gapTrunc, token)', 'out gapTotal, out gapTrunc)', 0),
        ('typed checkpoint', 'welch', typed, '(i & 255)', '(i & 511)', 0),
        ('raw comparison checkpoint', 'welch', 'private static void ValidateRawGapLedger(', '(i & 255)', '(i & 511)', 0),
        ('power token', 'guard', 'public static void ValidateCapture(CaptureData capture, CancellationToken cancellationToken)',
         'CheckedCaptureBoundaries(capture, cancellationToken)', 'CheckedCaptureBoundaries(capture)', 0),
        ('threshold ties', 'detector', find, 'vSide == 0 || iSide == 0', 'false', 0),
        ('repeat voltage', 'detector', find, 'if (vCross >= 0)', 'if (false)', 0),
        ('repeat current', 'detector', find, 'if (iCross >= 0)', 'if (false)', 0),
        ('ON order', 'detector', find, 'iCross >= vCross', 'iCross > vCross', 0),
        ('OFF order', 'detector', find, 'vCross >= iCross', 'vCross > iCross', 0),
        ('after guard', 'detector', find, 'secondCross >= search.LastIndex', 'secondCross > search.LastIndex', 0),
        ('bracket', 'detector', find, 'firstCross - 1, secondCross + 1', 'firstCross, secondCross', 0),
        ('scan cancellation', 'detector', find, '((i - search.FirstIndex) & 4095)', '((i - search.FirstIndex) & 8191)', 0),
        ('offset overflow', 'switch', 'internal static void ValidateShiftedWindow(', '(long)window.FirstIndex', '(int)window.FirstIndex', 0),
        ('offset direction', 'switch', 'private static SwitchingWindowResult IntegrateChecked(', 'i + currentOffsetSamples', 'i - currentOffsetSamples', 0),
        ('manual offset', 'powerui', 'private async Task AnalyzeSwitchingAsync(', 'currentOffset, cancellationToken)', '0, cancellationToken)', 0),
        ('automatic gate', 'powerui', 'private async Task AnalyzeAutoSwitchingAsync(', '_powerWorkGate.Wait(token);', 'SkipGate();', 0),
        ('automatic stale owner', 'powerui', 'private async Task AnalyzeAutoSwitchingAsync(',
         'if (_switchingClosed || !object.ReferenceEquals(_switchingJob, job)) return;', 'if (_switchingClosed) return;', 0),
        ('auto XAML handler', 'powerx', None, 'x:Name="AutoVoltageThresholdBox" Width="60" Margin="4,0,8,0" TextChanged="OnSwitchingInputChanged"',
         'x:Name="AutoVoltageThresholdBox" Width="60" Margin="4,0,8,0"', 0),
        ('manual action', 'powerx', None, 'Click="OnSwitchingAnalyze"', 'Click="OnRemoved"', 0),
    ]
    killed = invalid = 0
    for name, key, signature, old, new, n in cases:
        changed = dict(baseline)
        try:
            changed[key] = mutate(changed[key], signature, old, new, n)
            failures = c.check(changed)
            if failures and not any(item.startswith('guard extraction error:') for item in failures):
                killed += 1
            else:
                invalid += 1
                print('[FAIL]', name, 'not detected or invalid:', failures)
        except Exception as exc:
            invalid += 1
            print('[FAIL]', name, 'mutation invalid:', exc)
    print('UNIFIED STATIC GUARDS: %d/%d detected; %d invalid.' % (killed, len(cases), invalid))
    return 0 if killed == len(cases) and invalid == 0 else 1


if __name__ == '__main__':
    raise SystemExit(main())
