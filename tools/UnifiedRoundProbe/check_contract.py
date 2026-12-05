#!/usr/bin/env python3
"""Focused structural guards; behavioral tests remain the acceptance evidence."""
import importlib.util
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('round_extract_guard', str(ROOT / 'tools/CaptureGapProbe/check_scope_stub.py'))
extractor = importlib.util.module_from_spec(spec)
spec.loader.exec_module(extractor)

FILES = {
    'mso': 'OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs',
    'msox': 'OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml',
    'tel': 'OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoSnapshotTelemetry.cs',
    'scope': 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs',
    'engine': 'OcsFFT_Solution/src/OcsFFT.Core/Signals/MathEngine.cs',
    'expr': 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ExpressionEvaluator.cs',
    'file': 'OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureFile.cs',
    'welch': 'OcsFFT_Solution/src/OcsFFT.Core/Fft/WelchPsd.cs',
    'guard': 'OcsFFT_Solution/src/OcsFFT.Core/Power/PowerCaptureGuard.cs',
    'detector': 'OcsFFT_Solution/src/OcsFFT.Core/Power/SwitchingEventDetection.cs',
    'switch': 'OcsFFT_Solution/src/OcsFFT.Core/Power/SwitchingPowerAnalysis.cs',
    'powerui': 'OcsFFT_Solution/src/OcsFFT.App/Views/AcPowerAnalyzerView.xaml.cs',
    'powerx': 'OcsFFT_Solution/src/OcsFFT.App/Views/AcPowerAnalyzerView.xaml',
}


def load():
    return {key: (ROOT / value).read_text(encoding='utf-8-sig') for key, value in FILES.items()}


def ordered(body, *pieces):
    at = 0
    for piece in pieces:
        found = body.find(piece, at)
        if found < 0:
            return False
        at = found + len(piece)
    return True


def check(s):
    errors = []
    def need(value, message):
        if not value:
            errors.append(message)
    try:
        x = extractor.extract_method
        snap = x(s['mso'], 'private static bool TrySnapshotScopeTap(')
        need(ordered(snap, 'MsoSnapshotTelemetry.Begin();', 'if (maxSamples <= 0)',
                     'stamp.Set(header.RunId, firstEnd, header.Running)', 'published = true;',
                     'catch { threw = true; throw; }', 'MsoSnapshotTelemetry.Complete(published && !threw, refusal, threw)'),
             'snapshot accounting covers all returns/exceptions and carries the accepted logical end')
        retry = x(s['mso'], 'private static bool TryRetryLiveScopeTap(')
        need('TrySnapshotScopeTap(maxSamples, out analog, out sampleRateHz, out refusal, stamp)' in retry,
             'retry keeps its own accepted snapshot stamp')
        capture = x(s['mso'], 'private void RunCapturePass(')
        for token in ('out onlyRefusal, onlyStamp)', 'ref onlyRefusal, onlyStamp)', 'ApplyNewCapture(!isLiveTick, onlyStamp)',
                      'out freshTapRefusal, freshStamp)', 'ApplyNewCapture(!isLiveTick, hasTap ? freshStamp : null)'):
            need(token in capture, 'each published Scope Tap view uses its own snapshot stamp: ' + token)
        applied = x(s['tel'], 'public void Applied(')
        need(ordered(applied, 'if (!_hasTapIdentity || _runId != stamp.RunId || _endWritten != stamp.EndWritten)',
                     '_tapChangedAt = now;', '_hasTapIdentity = true;'), 'a repeated tail must not reset the freshness clock')
        freshness = x(s['tel'], 'public string Describe(object currentView')
        for token in ('source stopped', 'source run changed', 'not sample age', 'current view update incomplete', 'Live stopped'):
            need(token in freshness, 'freshness limitation missing: ' + token)
        need('MsoFreshnessText' in s['msox'] and 'MsoSnapshotTelemetryText' in s['msox']
             and 'UpdateMsoObservation();' in x(s['mso'], 'private void OnBoardMonitorTick('), 'separate live-age and counters remain visible')
        math = x(s['scope'], 'private void DrawMath(')
        need(math.count('ValidateFileMathWindow(fileOwner, fileWindow, fileSource, fileStart, fileRate, fileLazy)') == 2
             and ordered(math, 'ValidateFileMathWindow(fileOwner', 'MathEngine.Evaluate(', 'ValidateFileMathWindow(fileOwner',
                         'CaptureTraceProjection.ContainsNonFinite(mathView)', 'ScopeChart.SetLineData(5'),
             'file Math validates before/after evaluation and before chart delivery')
        need('MathEngine.Evaluate(_mathFormula, mathChannels, StaticWindowRateHz(), fileOwner != null)' in math
             and 'mathChannels.Count != 1 || CaptureTraceProjection.ContainsNonFinite(fileWindow)' in math,
             'file Math uses strict numeric behavior and a single finite file channel')
        guard = x(s['scope'], 'private void ValidateFileMathWindow(')
        need('CaptureGapBoundaries.ForWindow(owner, count, start, window.Length)' in guard
             and 'if (seams.Length != 0)' in guard and '!object.ReferenceEquals(owner, _loadedCapture)' in guard,
             'file Math rejects internal seams and changing owner')
        notice = x(s['scope'], 'private void UpdateTraceNotices(')
        need('if (_mathTraceNote != null)' in notice and '+ _mathTraceNote;' in notice
             and 'CaptureTraceHint.Text = text' in notice, 'Math warning is not just transient ConfigHint')
        apply_math = x(s['scope'], 'private void OnMathApply(')
        need(ordered(apply_math, 'if (formula.Length == 0)', 'ScopeChart.ClearLine(5);',
                     '_mathTraceNote = null;', 'UpdateTraceNotices();', 'MATH: empty formula'),
             'empty Math input clears the durable warning as well as the trace')
        for signature in ('private void OnZoomToggle(', 'private void RefuseFileZoom(', 'private void RetireFileViewJobs('):
            need('_zoomScratch = null;' in x(s['scope'], signature), 'idle direct Zoom scratch is released: ' + signature)
        need(ordered(x(s['scope'], 'private bool TryDrawFileZoomPyramid('), 'ScopeZoomChart.SetCaptureSparseData(0, x, y);',
                     '_zoomScratch = null;'), 'ready pyramid retires the fallback scratch')
        expr_legacy = x(s['expr'], 'public static double[] SampleChannels(string expression, string[] channelNames,\n            double[][] channelData, double sampleRateHz, int count)')
        expr_strict = x(s['expr'], 'public static double[] SampleChannels(string expression, string[] channelNames,\n            double[][] channelData, double sampleRateHz, int count, bool rejectNonFinite)')
        expr_at = x(s['expr'], 'public static double[] SampleChannelsAt(string expression, string[] channelNames,\n            double[][] channelData, double sampleRateHz, int count, bool rejectNonFinite,\n            long firstSampleIndex, double firstTimeSeconds)')
        need('sampleRateHz, count, false)' in expr_legacy
             and 'count, rejectNonFinite, 0, 0.0)' in expr_strict
             and ordered(expr_at, 'double.IsNaN(v) || double.IsInfinity(v)', 'if (rejectNonFinite)',
                         'throw new ArgumentException(', 'v = lastGood;', 'lastGood = v;')
             and 'sampleRateHz, length, rejectNonFinite' in s['engine'],
             'file Math strict mode reaches the evaluator and legacy live holds the last finite value')
        parser = x(s['file'], 'internal static CaptureGap[] ParseGaps(Dictionary<string, object> sourceParams,\n            long sampleCount, out long totalMissing, out bool truncated, CancellationToken cancellationToken)')
        need('if ((visited++ & 255) == 0) cancellationToken.ThrowIfCancellationRequested();' in parser, 'raw ledger is cancellable')
        load = x(s['file'], 'private static CaptureData LoadCore(')
        need('ParseGaps(loaded.SourceParams, storedCount, out gapTotal, out gapTrunc, token)' in load,
             'cancellable file load passes the token into raw ledger parsing')
        typed = x(s['welch'], 'public static int[] CheckedCaptureBoundaries(CaptureData capture, CancellationToken cancellationToken)')
        raw = x(s['welch'], 'private static void ValidateRawGapLedger(')
        need('if ((i & 255) == 0) cancellationToken.ThrowIfCancellationRequested();' in typed
             and 'if ((i & 255) == 0) cancellationToken.ThrowIfCancellationRequested();' in raw
             and 'out truncated, cancellationToken)' in raw, 'typed walk and raw comparison propagate cancellation')
        need('WelchPsd.CheckedCaptureBoundaries(capture, cancellationToken)' in s['guard'], 'power validation uses the same token')
        scan = x(s['detector'], 'private static SwitchingDetectedEvent FindEvent(')
        for token in ('vSide == 0 || iSide == 0', 'if (vCross >= 0)', 'if (iCross >= 0)',
                      'iDirection != 1 || vDirection != -1 || iCross >= vCross',
                      'vDirection != 1 || iDirection != -1 || vCross >= iCross',
                      'secondCross >= search.LastIndex', 'new SwitchingSampleWindow(firstCross - 1, secondCross + 1)',
                      'if (((i - search.FirstIndex) & 4095) == 0) token.ThrowIfCancellationRequested();'):
            need(token in scan, 'detector ambiguity, bracket and cancellation guard: ' + token)
        bounds = x(s['switch'], 'internal static void ValidateShiftedWindow(')
        need('(long)window.FirstIndex + currentOffsetSamples' in bounds and '(long)window.LastIndex + currentOffsetSamples' in bounds
             and 'first < 0 || last >= currentLength' in bounds, 'offset bounds are widened before addition')
        integrate = x(s['switch'], 'private static SwitchingWindowResult IntegrateChecked(')
        need('current[(int)((long)i + currentOffsetSamples)]' in integrate, 'integration uses the specified offset direction')
        manual = x(s['powerui'], 'private async Task AnalyzeSwitchingAsync(')
        auto = x(s['powerui'], 'private async Task AnalyzeAutoSwitchingAsync(')
        need('ParseSampleOffset(SwitchDeskewBox.Text)' in manual and 'currentOffset, cancellationToken)' in manual,
             'manual analysis uses offset')
        need(ordered(auto, 'ParseSampleOffset(SwitchDeskewBox.Text)', '_switchingJob = job;', '_powerWorkGate.Wait(token);',
                     'DetectAndAnalyzeCapturesAssumingAligned(', 'if (_switchingClosed || !object.ReferenceEquals(_switchingJob, job)) return;',
                     'SwitchingResultText.Text = text.ToString();'), 'auto worker is gated and publication is identity-guarded')
        elements = list(ET.fromstring(s['powerx']).iter())
        xname = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
        for name in ('AutoOnFirstBox', 'AutoOnLastBox', 'AutoOffFirstBox', 'AutoOffLastBox',
                     'AutoVoltageThresholdBox', 'AutoCurrentThresholdBox', 'SwitchDeskewBox'):
            matches = [element for element in elements if element.get(xname) == name]
            need(len(matches) == 1 and matches[0].get('TextChanged') == 'OnSwitchingInputChanged',
                 'auto/offset controls invalidate results: ' + name)
        need('Click="OnAutoSwitchingAnalyze"' in s['powerx'] and 'Click="OnSwitchingAnalyze"' in s['powerx'],
             'manual and automatic actions both remain available')
    except Exception as exc:
        errors.append('guard extraction error: ' + str(exc))
    return errors


def main():
    errors = check(load())
    if errors:
        for message in errors:
            print('[FAIL]', message)
        return 1
    print('Unified round static contract PASS (structural only).')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
