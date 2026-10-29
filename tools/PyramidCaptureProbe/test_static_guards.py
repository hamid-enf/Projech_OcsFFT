#!/usr/bin/env python3
"""Mutate source strings in memory to test the pyramid structural guard."""
from pathlib import Path
import sys
from check_contract import read_sources, check
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'CaptureGapProbe'))
from check_scope_stub import extract_method


def changed(source, key, old, new, method=None, all_matches=False):
    data = dict(source)
    text = data[key]
    target = extract_method(text, method) if method else text
    count = target.count(old)
    if count < 1 or (not all_matches and count != 1):
        raise ValueError('missing or ambiguous mutation anchor: %s / %s (%d)' % (key, old, count))
    altered = target.replace(old, new) if all_matches else target.replace(old, new, 1)
    data[key] = text.replace(target, altered, 1) if method else altered
    return data


def main():
    source = read_sources()
    faults = check(source)
    if faults:
        print('Baseline guard failed:', faults)
        return 1
    estimate = 'public static long EstimateSummaryPayloadBytes('
    snapshot = 'public static EnvelopePyramid BuildSnapshotBounded('
    borrow = 'public static EnvelopePyramid BuildBorrowedBounded('
    copy = 'internal static double[] CopySnapshot('
    find = 'internal int FindFirstExtremum('
    builder = 'public static CapturePyramidView BuildOwned('
    ledger = 'private static int CountSeams('
    budget = 'public static int LimitBucketsForPoints('
    fill = 'public int FillTrace('
    lower = 'private int FirstSeamAfter('
    cases = [
        ('summary budget math', 'pyramid', 'checked(nodes * 17L)', 'nodes * 16L', estimate, False),
        ('snapshot budget', 'pyramid', 'EstimateSnapshotPayloadBytes(samples.Length) > maxPayloadBytes', 'false', snapshot, False),
        ('borrowed budget', 'pyramid', 'EstimateSummaryPayloadBytes(samples.Length) > maxPayloadBytes', 'false', borrow, False),
        ('copy chunk size', 'pyramid', 'Math.Min(65536, samples.Length - offset)', 'samples.Length - offset', copy, False),
        ('copy cancellation', 'pyramid', 'cancellationToken.ThrowIfCancellationRequested()', 'CancelWasIgnored()', copy, True),
        ('tree pruning', 'pyramid', 'summaries[level][slot] == target', 'true', find, False),
        ('tree left-first', 'pyramid', 'summaries[childLevel][left] == target', 'false', find, False),
        ('tie first', 'pyramid', 'for (int i = tail; i < endExclusive; i++)', 'for (int i = endExclusive - 1; i >= tail; i--)', find, False),
        ('recovered capture', 'capture', 'capture.Recovered', 'false', builder, False),
        ('truncated capture', 'capture', 'capture.GapsTruncated', 'false', builder, False),
        ('interrupted prefix', 'capture', 'capture.Interrupted', 'false', builder, False),
        ('capture ledger', 'capture', 'CountSeams(', 'FakeCount(', builder, False),
        ('seam payload budget', 'capture', '4L * seamCount', '0', builder, False),
        ('combined budget', 'capture', 'payload > maxAdditionalPayloadBytes', 'false', builder, False),
        ('snapshot ownership', 'capture', 'EnvelopePyramid.BuildSnapshotBounded(samples,', 'EnvelopePyramid.BuildBorrowedBounded(samples,', builder, False),
        ('null gap', 'capture', 'gap == null', 'false', ledger, False),
        ('out of range gap', 'capture', 'gap.Index > sampleCount', 'false', ledger, False),
        ('out of order gap', 'capture', 'gap.Index < previous', 'false', ledger, False),
        ('gap count', 'capture', 'gap.Missing <= 0', 'false', ledger, False),
        ('gap overflow', 'capture', 'long.MaxValue - total', 'long.MaxValue', ledger, False),
        ('gap total', 'capture', 'total != expectedMissing', 'false', ledger, False),
        ('four point budget', 'capture', 'pointCap / CaptureTraceProjection.PointsPerBucket', 'pointCap / 2', budget, False),
        ('budget ceiling', 'capture', 'maxBuckets > CaptureTraceProjection.MaxBuckets', 'false', fill, False),
        ('rate finite', 'capture', 'double.IsInfinity(sampleRateHz)', 'false', fill, False),
        ('positive scale', 'capture', 'scale <= 0', 'false', fill, False),
        ('distinct buffers', 'capture', 'object.ReferenceEquals(x, y)', 'false', fill, False),
        ('buffer capacity', 'capture', 'bucketBuffer.Length < maxBuckets', 'false', fill, False),
        ('finite time', 'capture', 'double.IsInfinity(lastTime)', 'false', fill, False),
        ('query cancellation', 'capture', 'cancellationToken.ThrowIfCancellationRequested()', 'CancelWasIgnored()', fill, True),
        ('viewport start seam', 'capture', '_seams[middle] <= index', '_seams[middle] < index', lower, False),
        ('edge seam', 'capture', '_seams[seamAt] == item.StartIndex) edge = true', '_seams[seamAt] == item.StartIndex) edge = false', fill, False),
        ('interior seam', 'capture', '_seams[seamAt] > item.StartIndex) inside = true', '_seams[seamAt] > item.StartIndex) inside = false', fill, False),
        ('nonfinite source', 'capture', 'inside || item.HasGap', 'inside', fill, False),
        ('minimum position', 'capture', 'FindFirstExtremum(first, item.EndExclusive, item.Minimum, true)', 'FakeMinimum()', fill, False),
        ('maximum position', 'capture', 'FindFirstExtremum(first, item.EndExclusive, item.Maximum, false)', 'FakeMaximum()', fill, False),
        ('extrema ordering', 'capture', 'a = Math.Min(minAt, maxAt); z = Math.Max(minAt, maxAt)', 'a = minAt; z = maxAt', fill, False),
        ('transform overflow', 'capture', 'hide = !Finite(y0) || !Finite(y1) || !Finite(y2) || !Finite(y3)', 'hide = false', fill, False),
        ('viewport time', 'capture', '(first - startIndex) / sampleRateHz', 'first / sampleRateHz', fill, False),
        ('hidden marker', 'capture', 'y[written] = y[written + 1] = y[written + 2] = y[written + 3] = double.NaN',
         'y[written] = y[written + 1] = y[written + 2] = y[written + 3] = 0', fill, False),
        ('edge marker', 'capture', 'y[written] = edge ? double.NaN : y0', 'y[written] = y0', fill, False),
        ('Core registry', 'registry', 'PyramidCaptureTests.Run', 'AbsentTests.Run', None, False),
        ('Core group', 'tests', 'PYR-C7:', 'REMOVED:', None, True),
        ('runner minimum', 'runner', 'coreMinimum = { 5, 4, 4, 10, 8, 8, 5, 1 }', 'coreMinimum = { 0, 0, 0, 0, 0, 0, 0, 0 }', None, False),
        ('runner section failure', 'runner', 'result.Failed == 0', 'true', None, False),
        ('runner oracle gate', 'runner', 'oracle == 12000 && chart == 3', 'true', None, False),
        ('independent oracle minimum', 'oracle', 'cleanBuckets < 10000', 'cleanBuckets < 0', None, False),
        ('independent seam proof', 'oracle', 'declared seam was bridged', 'unused message', None, False),
        ('exhaustive count', 'exhaustive', 'views != 1603712', 'false', None, False),
        ('fake chart fixture', 'project', '../FileSeamRenderProbe/ChartChecks.generated.cs', '../Absent.generated.cs', None, False),
    ]
    killed = 0; invalid = 0
    for label, key, old, new, method, all_matches in cases:
        try:
            if check(changed(source, key, old, new, method, all_matches)):
                killed += 1
            else:
                print('SURVIVED:', label)
        except Exception as ex:
            invalid += 1
            print('INVALID:', label, repr(ex))
    total = len(cases)
    print('PYRAMID CAPTURE STATIC GUARD PROBES %s: %d/%d (%d invalid)'
          % ('PASS' if killed == total and invalid == 0 else 'FAIL', killed, total, invalid))
    return 0 if killed == total and invalid == 0 else 1


if __name__ == '__main__':
    raise SystemExit(main())
