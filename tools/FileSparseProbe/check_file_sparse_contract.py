#!/usr/bin/env python3
"""Structural sparse file-display guard. Does not exercise WPF or SciChart."""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools' / 'CaptureGapProbe'))
from check_scope_stub import extract_method

FILES = {
    'capture': 'OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureFile.cs',
    'chart': 'OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs',
    'scope': 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs',
    'tests': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/CaptureSparseEnvelopeTests.cs',
    'registry': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs',
    'scope_fixture': 'tools/LazyCaptureProbe/ScopeChecks.template',
    'chart_fixture': 'tools/FileSeamRenderProbe/ChartChecks.template',
    'runner': 'tools/FileSparseProbe/Program.cs',
    'project': 'tools/FileSparseProbe/FileSparseProbe.csproj',
    'oracle': 'tools/FileSparseProbe/check_sparse_oracle.py',
}


def read_sources(root=ROOT):
    return {key: (root / rel).read_text(encoding='utf-8-sig') for key, rel in FILES.items()}


def ordered(text, *parts):
    at = 0
    for part in parts:
        at = text.find(part, at)
        if at < 0:
            return False
        at += len(part)
    return True


def check(source):
    problems = []
    def need(ok, why):
        if not ok:
            problems.append(why)
    try:
        capture = source['capture']
        api = extract_method(capture, 'public static double[] LoadGapAwareDecimatedChecked(')
        need(ordered(api, 'maxBuckets < 1 || maxBuckets > CaptureTraceProjection.MaxBuckets',
                     'if (expected == null)', 'new SparseProtection()', 'LoadDecimatedSnapshot(',
                     'expected, token,', 'protection.HiddenBuckets', 'protection.EdgeBreakBuckets', 'return result;'),
             'protected API must bound, pin owner/token and expose only completed statistics')
        scan = extract_method(capture, 'internal static double[] LoadDecimatedSnapshot(')
        need(ordered(scan, 'using (Stream stream = open())', 'info = ReadHeaderStream(stream);',
                     'RequireExpectedHeader(expected, info)', 'Gaps = info.Gaps',
                     'GapsTruncated = info.GapsTruncated', 'CaptureGapBoundaries.ForWindow(ledger, count, 0, (int)count)',
                     'var values = new double[capacity]', 'ReadFill(stream, chunk, 0, take, token)',
                     'hash.ToString(', 'Array.Resize(ref values, written)', 'return values;'),
             'single checked stream must validate its own complete ledger before bounded scan and checksum')
        for token in ('protection == null ? drawn : drawn * 2', 'declaredSeams[seamAt] == g',
                      'else bucketInside = true', 'double.IsNaN(doubles[k]) || double.IsInfinity(doubles[k])',
                      'bucketNonFinite = true', 'AppendProtectedBucket(values, indices, ref written'):
            need(token in scan, 'streaming bucket safety: ' + token)
        append = extract_method(capture, 'private static void AppendProtectedBucket(')
        for token in ('if (inside || nonFinite)', 'values[written] = double.NaN',
                      'indices[written++] = first', 'protection.HiddenBuckets++',
                      'if (edge)', 'protection.EdgeBreakBuckets++', 'indices[written++] = bestIndex'):
            need(token in append, 'protected bucket: ' + token)
        chart = source['chart']
        budget = extract_method(chart, 'public int CaptureSparseBucketBudget(')
        need(ordered(budget, 'requested < 1', 'CaptureTraceProjection.MaxBuckets',
                     'MaxAppendPoints / 2', 'buckets < 1', 'return buckets;'),
             'bucket budget must reserve two points before reading')
        set_sparse = extract_method(chart, 'public void SetCaptureSparseData(')
        need(ordered(set_sparse, 'xs.Length != ys.Length', 'xs.Length > maximum',
                     'xs.Length > MaxAppendPoints', 'xs[i] < previous', 'double.IsInfinity(ys[i])',
                     'safeY[i] = double.NaN', 'ApplyStreamDistributionLaw(series)',
                     'AppendCapped(series, xs, safeY, false', 'ArmCaptureTraceMode(line)',
                     '_lines[line].DataSeries = series', 'InvalidateMirror(line)'),
             'chart must validate, preserve breaks within the cap, arm gaps and invalidate uniform mirror')
        arm = extract_method(chart, 'private void ArmCaptureTraceMode(')
        need('ResamplingMode.None' in arm and 'DrawNaNAs = LineDrawMode.Gaps' in arm,
             'native resampling must not erase sparse gaps')
        scope = source['scope']
        worker = extract_method(scope, 'private void StartDeepEnvelope(')
        need(ordered(worker, 'ScopeChart.CaptureSparseBucketBudget(maxPoints)',
                     'CaptureFile.CaptureHeaderInfo expectedHeader = _loadedBigHeader', 'Task.Run(',
                     'CaptureFile.LoadGapAwareDecimatedChecked(path, maxBuckets, expectedHeader',
                     'if (generation != _deepEnvGeneration || !IsLoaded)',
                     '_deepEnvValues = landedValues', '_deepEnvHiddenBuckets = hiddenBuckets',
                     '_deepEnvEdgeBreakBuckets = edgeBreakBuckets'),
             'main worker must pre-budget, pin header and gate publication of protection statistics')
        display = extract_method(scope, 'private void DisplayLazyCapture()')
        need(ordered(display, '_deepEnvValues != null && _deepEnvIndices != null',
                     '_deepEnvValues.Length == _deepEnvIndices.Length',
                     'CaptureFile.LoadDecimatedStridedChecked(', 'ScopeChart.SetCaptureSparseData(0, xs, Transform(0, view))',
                     'catch (Exception ex)', 'SetFileMeasurementWindow(null, -1)',
                     'ScopeChart.SetParametricData(0, xs, Transform(0, view))',
                     'Sparse preview may bridge declared gaps'),
             'protected and unverified tiers must remain distinct, with refusal cleanup and preview warning')
        for token in ('Verified sparse display:', 'mixed buckets hidden', 'Unreported gaps remain unknown',
                      'double.IsInfinity(xEnd)', '_deepGeneration++'):
            need(token in display, 'main sparse disclosure/cleanup: ' + token)
        ref = extract_method(scope, 'private void OnReferenceFile(')
        need(ordered(ref, 'ScopeChart.CaptureSparseBucketBudget(maxPoints)', 'Task.Run(',
                     'CaptureFile.ReadHeader(refPath)',
                     'CaptureFile.LoadGapAwareDecimatedChecked(refPath, maxBuckets, header, token',
                     'if (generation != _refReadGeneration)', '_refIndices = indices',
                     '_refSparseProtected = true', '_refFs = envelopeHeader.SampleRateHz'),
             'reference must use its own checked header, budget and guarded protection flag')
        draw = extract_method(scope, 'private void DrawReference()')
        sparse = extract_method(draw, 'if (_refIndices != null)')
        need(ordered(sparse, 'xs[i] = _refIndices[i] / _refFs', 'if (_refSparseProtected)',
                     'ScopeChart.SetCaptureSparseData(4, xs, ys)', 'ScopeChart.ClearLine(4)',
                     'Unreported gaps remain unknown', 'ScopeChart.SetParametricData(4, xs, ys)',
                     'Sparse reference may bridge declared gaps'),
             'reference must draw its protected points at source times; the fallback must warn')
        need('BuildFileTrigger' not in sparse and 'SegmentedTrigger' not in sparse,
             'sparse reference must not enter full-rate trigger logic')
        clear = extract_method(scope, 'private void OnClear(')
        retire = extract_method(scope, 'private void RetireFileViewJobs()')
        need('_refSparseProtected = false' in clear and '_refSparseHiddenBuckets = _refSparseEdgeBreakBuckets = 0' in clear
             and '_deepEnvHiddenBuckets = _deepEnvEdgeBreakBuckets = 0' in retire,
             'clear and retirement must discard their protection state')
        need('CaptureSparseEnvelopeTests.Run' in source['registry'], 'Core checks must be registered')
        for i in range(78, 81):
            need('CAP-D%d:' % i in source['tests'], 'missing Core group D%d' % i)
        need('CAP-D81:' in source['chart_fixture'], 'missing fake chart group D81')
        for i in range(82, 85):
            need('CAP-D%d:' % i in source['scope_fixture'], 'missing fake Scope group D%d' % i)
        for pin in ('coreMinimum = { 6, 6, 11 }', 'chartPassed >= 13', 'fakeMinimum = { 6, 7, 7 }',
                    'result.Failed == 0', 'oracleResult == 0', 'CAP-D78..D85 PASS'):
            need(pin in source['runner'], 'runner minimum/gate: ' + pin)
        for pin in ('../LazyCaptureProbe/ScopeChecks.generated.cs', '../FileSeamRenderProbe/ChartChecks.generated.cs',
                    'GoldenCaptures'):
            need(pin in source['project'], 'probe project wiring: ' + pin)
        for pin in ('def direct(', 'math.isfinite', 'declared seam bridged', 'count < 3000'):
            need(pin in source['oracle'], 'independent Python oracle: ' + pin)
    except Exception as ex:
        problems.append('guard could not examine source: %r' % (ex,))
    return problems


def main():
    problems = check(read_sources())
    if problems:
        for problem in problems:
            print('FAIL:', problem)
        return 1
    print('FILE SPARSE CONTRACT PASS (structural, not WPF)')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
