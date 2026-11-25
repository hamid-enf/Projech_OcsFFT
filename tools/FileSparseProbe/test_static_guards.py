#!/usr/bin/env python3
"""Mutate source strings in memory only to exercise the sparse contract guard."""
from check_file_sparse_contract import read_sources, check
from pathlib import Path
import sys
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'CaptureGapProbe'))
from check_scope_stub import extract_method


def changed(source, key, old, new, method=None, all_matches=False):
    data = dict(source)
    text = data[key]
    target = extract_method(text, method) if method else text
    if old not in target or (not all_matches and target.count(old) != 1):
        raise ValueError('mutation anchor missing/ambiguous: ' + key + ' / ' + old)
    altered = target.replace(old, new) if all_matches else target.replace(old, new, 1)
    data[key] = text.replace(target, altered, 1) if method else altered
    return data


def main():
    baseline = read_sources()
    faults = check(baseline)
    if faults:
        print('Baseline guard failed:', faults)
        return 1
    api = 'public static double[] LoadGapAwareDecimatedChecked('
    scan = 'internal static double[] LoadDecimatedSnapshot('
    append = 'private static void AppendProtectedBucket('
    budget = 'public int CaptureSparseBucketBudget('
    chart = 'public void SetCaptureSparseData('
    arm = 'private void ArmCaptureTraceMode('
    worker = 'private void StartDeepEnvelope('
    display = 'private void DisplayLazyCapture()'
    reference = 'private void OnReferenceFile('
    draw = 'private void DrawReference()'
    clear = 'private void OnClear('
    retire = 'private void RetireFileViewJobs()'
    cases = [
        ('API owner', 'capture', 'if (expected == null)', 'if (false)', api, False),
        ('API ceiling', 'capture', 'maxBuckets > CaptureTraceProjection.MaxBuckets', 'false', api, False),
        ('API token', 'capture', 'expected, token,', 'expected, CancellationToken.None,', api, False),
        ('actual ledger', 'capture', 'Gaps = info.Gaps', 'Gaps = null', scan, False),
        ('truncated ledger', 'capture', 'GapsTruncated = info.GapsTruncated', 'GapsTruncated = false', scan, False),
        ('ledger validation', 'capture', 'CaptureGapBoundaries.ForWindow(ledger, count, 0, (int)count)', 'new int[0]', scan, False),
        ('owner validation', 'capture', 'RequireExpectedHeader(expected, info)', 'FakeExpectedHeader(expected, info)', scan, False),
        ('payload cancellation', 'capture', 'ReadFill(stream, chunk, 0, take, token)', 'ReadFill(stream, chunk, 0, take)', scan, False),
        ('checksum', 'capture', 'hash.ToString(', 'FakeHash(', scan, False),
        ('two point reserve', 'capture', 'protection == null ? drawn : drawn * 2', 'drawn', scan, False),
        ('edge detection', 'capture', 'declaredSeams[seamAt] == g', 'false', scan, False),
        ('inner detection', 'capture', 'else bucketInside = true', 'else bucketInside = false', scan, False),
        ('nonfinite detection', 'capture', 'bucketNonFinite = true', 'bucketNonFinite = false', scan, False),
        ('internal hide', 'capture', 'if (inside || nonFinite)', 'if (false)', append, False),
        ('break marker', 'capture', 'values[written] = double.NaN', 'values[written] = 0', append, True),
        ('real index', 'capture', 'indices[written++] = bestIndex', 'indices[written++] = first', append, False),
        ('chart budget', 'chart', 'MaxAppendPoints / 2', 'MaxAppendPoints', budget, False),
        ('chart overflow cap', 'chart', 'xs.Length > MaxAppendPoints', 'false', chart, False),
        ('chart sort validation', 'chart', 'xs[i] < previous', 'false', chart, False),
        ('chart infinity', 'chart', 'safeY[i] = double.NaN', 'safeY[i] = 0', chart, False),
        ('chart arm', 'chart', 'ArmCaptureTraceMode(line)', 'CheckLine(line)', chart, False),
        ('chart mirror', 'chart', 'InvalidateMirror(line)', 'CheckLine(line)', chart, False),
        ('native resampling', 'chart', 'ResamplingMode.None', 'ResamplingMode.Auto', arm, False),
        ('native NaN mode', 'chart', 'DrawNaNAs = LineDrawMode.Gaps', 'DrawNaNAs = LineDrawMode.ClosedLines', arm, False),
        ('main source', 'scope', 'CaptureFile.LoadGapAwareDecimatedChecked(path, maxBuckets, expectedHeader',
         'CaptureFile.LoadDecimated(path, maxBuckets, expectedHeader', worker, False),
        ('worker budget', 'scope', 'ScopeChart.CaptureSparseBucketBudget(maxPoints)', 'maxPoints', worker, False),
        ('main generation', 'scope', 'if (generation != _deepEnvGeneration || !IsLoaded)', 'if (false)', worker, False),
        ('hidden stats', 'scope', '_deepEnvHiddenBuckets = hiddenBuckets', '_deepEnvHiddenBuckets = 0', worker, False),
        ('cached shape', 'scope', '_deepEnvValues.Length == _deepEnvIndices.Length', 'true', display, False),
        ('main gap handoff', 'scope', 'ScopeChart.SetCaptureSparseData(0, xs, Transform(0, view))',
         'ScopeChart.SetParametricData(0, xs, Transform(0, view))', display, False),
        ('preview warning', 'scope', 'Sparse preview may bridge declared gaps', 'Sparse preview', display, False),
        ('main unknown caveat', 'scope', 'Unreported gaps remain unknown', 'Everything is continuous', display, False),
        ('reference source', 'scope', 'CaptureFile.LoadGapAwareDecimatedChecked(refPath, maxBuckets, header, token',
         'CaptureFile.LoadDecimated(refPath, maxBuckets, header, token', reference, False),
        ('reference owner', 'scope', 'if (generation != _refReadGeneration)', 'if (false)', reference, False),
        ('reference flag', 'scope', '_refSparseProtected = true', '_refSparseProtected = false', reference, False),
        ('reference handoff', 'scope', 'ScopeChart.SetCaptureSparseData(4, xs, ys)',
         'ScopeChart.SetParametricData(4, xs, ys)', draw, False),
        ('reference warning', 'scope', 'Sparse reference may bridge declared gaps', 'Sparse reference', draw, False),
        ('reference clear', 'scope', '_refSparseProtected = false', '_refSparseProtected = true', clear, False),
        ('main retirement', 'scope', '_deepEnvHiddenBuckets = _deepEnvEdgeBreakBuckets = 0',
         '_deepEnvHiddenBuckets = _deepEnvEdgeBreakBuckets = 1', retire, False),
        ('Core registry', 'registry', 'CaptureSparseEnvelopeTests.Run', 'MissingTests.Run', None, False),
        ('Core group', 'tests', 'CAP-D80:', 'REMOVED:', None, True),
        ('fake chart group', 'chart_fixture', 'CAP-D81:', 'REMOVED:', None, True),
        ('fake Scope group', 'scope_fixture', 'CAP-D84:', 'REMOVED:', None, True),
        ('section gate', 'runner', 'result.Failed == 0', 'true', None, True),
        ('oracle gate', 'runner', 'oracleResult == 0', 'true', None, True),
        ('runner minimum', 'runner', 'coreMinimum = { 6, 6, 11 }', 'coreMinimum = { 0, 0, 0 }', None, False),
        ('independent oracle', 'oracle', 'declared seam bridged', 'none', None, False),
    ]
    killed = 0
    for label, key, old, new, method, all_matches in cases:
        try:
            altered = changed(baseline, key, old, new, method, all_matches)
            if not check(altered):
                print('SURVIVED:', label)
                continue
            killed += 1
        except Exception as ex:
            print('INVALID:', label, repr(ex))
    total = len(cases)
    print('FILE SPARSE STATIC GUARD PROBES %s: %d/%d' % ('PASS' if killed == total else 'FAIL', killed, total))
    return 0 if killed == total else 1


if __name__ == '__main__':
    raise SystemExit(main())
