#!/usr/bin/env python3
"""Structural guard for the bounded capture pyramid; does not exercise WPF."""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools' / 'CaptureGapProbe'))
from check_scope_stub import extract_method

FILES = {
    'pyramid': 'OcsFFT_Solution/src/OcsFFT.Core/Streams/EnvelopePyramid.cs',
    'capture': 'OcsFFT_Solution/src/OcsFFT.Core/Capture/CapturePyramidView.cs',
    'tests': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PyramidCaptureTests.cs',
    'registry': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs',
    'runner': 'tools/PyramidCaptureProbe/Program.cs',
    'oracle': 'tools/PyramidCaptureProbe/ProjectionOracle.cs',
    'exhaustive': 'tools/PyramidCaptureProbe/ExhaustiveOracle.cs',
    'project': 'tools/PyramidCaptureProbe/PyramidCaptureProbe.csproj',
}


def read_sources(root=ROOT):
    return {name: (root / rel).read_text(encoding='utf-8-sig') for name, rel in FILES.items()}


def ordered(body, *parts):
    pos = 0
    for part in parts:
        pos = body.find(part, pos)
        if pos < 0:
            return False
        pos += len(part)
    return True


def check(source):
    problems = []
    def need(ok, message):
        if not ok:
            problems.append(message)
    try:
        pyr = source['pyramid']
        estimate = extract_method(pyr, 'public static long EstimateSummaryPayloadBytes(')
        need(ordered(estimate, 'sampleCount < 0', '(long)sampleCount', 'nodes += n', 'checked(nodes * 17L)'),
             'summary admission must count all levels with 64-bit arithmetic')
        snapshot = extract_method(pyr, 'public static EnvelopePyramid BuildSnapshotBounded(')
        need(ordered(snapshot, 'maxPayloadBytes < 0', 'cancellationToken.ThrowIfCancellationRequested()',
                     'EstimateSnapshotPayloadBytes(samples.Length) > maxPayloadBytes',
                     'CopySnapshot(samples, cancellationToken, null)'),
             'owned snapshot must reject its budget before copying or building summaries')
        borrowed = extract_method(pyr, 'public static EnvelopePyramid BuildBorrowedBounded(')
        need(ordered(borrowed, 'EstimateSummaryPayloadBytes(samples.Length) > maxPayloadBytes',
                     'new EnvelopePyramid(samples, false, cancellationToken)'),
             'borrowed build must reject above-budget summaries before allocating')
        copy = extract_method(pyr, 'internal static double[] CopySnapshot(')
        need(ordered(copy, 'cancellationToken.ThrowIfCancellationRequested()', 'new double[samples.Length]',
                     'while (offset < samples.Length)', 'cancellationToken.ThrowIfCancellationRequested()',
                     'Math.Min(65536, samples.Length - offset)', 'Array.Copy(',
                     'cancellationToken.ThrowIfCancellationRequested()', 'return copy;'),
             'owned sample copy must cancel between bounded chunks and before publication')
        find = extract_method(pyr, 'internal int FindFirstExtremum(')
        for token in ('summaries[level][slot] == target', 'summaries[childLevel][left] == target',
                      'summaries[childLevel][left + 1] == target', 'for (int i = tail; i < endExclusive; i++)',
                      'if (_samples[i] == target) return i;'):
            need(token in find, 'first real extremum search: ' + token)
        cap = source['capture']
        builder = extract_method(cap, 'public static CapturePyramidView BuildOwned(')
        need(ordered(builder, 'capture.Recovered', 'capture.GapsTruncated', 'CountSeams(',
                     '4L * seamCount', 'EstimateSnapshotPayloadBytes(samples.Length) + seamBytes',
                     'payload > maxAdditionalPayloadBytes', 'new int[seamCount]',
                     'EnvelopePyramid.BuildSnapshotBounded(samples,', 'cancellationToken.ThrowIfCancellationRequested()',
                     'new CapturePyramidView(indexSnapshot, seams, payload, capture.Interrupted)'),
             'capture snapshot must validate and budget samples, summaries and seams before allocating')
        need('Interrupted = interrupted;' in cap and 'public bool Interrupted { get; private set; }' in cap,
             'interruption provenance must survive the owned snapshot')
        ledger = extract_method(cap, 'private static int CountSeams(')
        for token in ('expectedMissing < 0', 'gap == null', 'gap.Index > sampleCount', 'gap.Index < previous',
                      'gap.Missing <= 0', 'long.MaxValue - total', 'gap.Index != previous',
                      'total != expectedMissing', 'cancellationToken.ThrowIfCancellationRequested()'):
            need(token in ledger, 'complete typed ledger validation: ' + token)
        budget = extract_method(cap, 'public static int LimitBucketsForPoints(')
        need(ordered(budget, 'requested < 1', 'pointCap < CaptureTraceProjection.PointsPerBucket',
                     'CaptureTraceProjection.MaxBuckets', 'pointCap / CaptureTraceProjection.PointsPerBucket'),
             'chart budget must reserve four points per bucket')
        wrapper = extract_method(cap, 'public int FillTrace(')
        need(ordered(wrapper, 'FillTraceControlled(', 'cancellationToken, null, null'),
             'public projection must pass cancellation to the same engine without test hooks')
        fill = extract_method(cap, 'internal int FillTraceControlled(')
        need(ordered(fill, 'maxBuckets > CaptureTraceProjection.MaxBuckets', 'double.IsInfinity(sampleRateHz)',
                     'scale <= 0', 'object.ReferenceEquals(x, y)', 'bucketBuffer.Length < maxBuckets',
                     'double.IsInfinity(lastTime)', 'cancellationToken.ThrowIfCancellationRequested()',
                     '_index.FillBucketsControlled(', 'cancellationToken, bucketFilled', 'FirstSeamAfter(startIndex)',
                     'cancellationToken.ThrowIfCancellationRequested()', '_seams[seamAt] == item.StartIndex',
                     'edge = true', '_seams[seamAt] < item.EndExclusive', 'inside = true',
                     'FirstSeamAtOrAfter(item.EndExclusive, seamAt)', 'inside || item.HasGap',
                     'FindFirstExtremum(first, item.EndExclusive, item.Minimum, true)',
                     'FindFirstExtremum(first, item.EndExclusive, item.Maximum, false)',
                     'a = Math.Min(minAt, maxAt); z = Math.Max(minAt, maxAt)',
                     'hide = !Finite(y0) || !Finite(y1) || !Finite(y2) || !Finite(y3)',
                     '(first - startIndex) / sampleRateHz',
                     'y[written] = y[written + 1] = y[written + 2] = y[written + 3] = double.NaN',
                     'y[written] = edge ? double.NaN : y0',
                     'cancellationToken.ThrowIfCancellationRequested()',
                     'hiddenBuckets = hidden; edgeBreakBuckets = edgeBreaks', 'return written;'),
             'viewport projector must preserve source order, seams, nonfinites, time and cancellation')
        lower = extract_method(cap, 'private int FirstSeamAfter(')
        need('_seams[middle] <= index' in lower, 'a seam at the viewport start must be excluded')
        bound = extract_method(cap, 'private int FirstSeamAtOrAfter(')
        need(ordered(bound, 'while (low < high)', '_seams[middle] < index', 'return low'),
             'binary seam skip must preserve a seam on the next bucket edge')
        need('PyramidCaptureTests.Run' in source['registry'], 'Core safety tests must be registered')
        for i in range(1, 9):
            need('PYR-C%d:' % i in source['tests'], 'missing Core group PYR-C%d' % i)
        for pin in ('coreMinimum = { 5, 4, 4, 10, 8, 8, 5, 1 }', 'result.Failed == 0',
                    'oracle == 12000 && chart == 3', 'PYR-C1..C8 PASS'):
            need(pin in source['runner'], 'runner gate: ' + pin)
        for pin in ('views != 12000', 'cleanBuckets < 10000', 'hiddenBuckets < 500',
                    'declared seam was bridged', 'Extremum/endpoint mismatch'):
            need(pin in source['oracle'], 'independent projection oracle: ' + pin)
        need('views != 1603712' in source['exhaustive'] and 'Exhaustive extrema/endpoint failure' in source['exhaustive'],
             'exhaustive small-viewport oracle must retain its count and value checks')
        for pin in ('../FileSeamRenderProbe/ChartChecks.generated.cs', 'GoldenCaptures'):
            need(pin in source['project'], 'probe wiring: ' + pin)
    except Exception as ex:
        problems.append('guard could not examine source: %r' % (ex,))
    return problems


def main():
    problems = check(read_sources())
    if problems:
        for problem in problems:
            print('FAIL:', problem)
        return 1
    print('PYRAMID CAPTURE CONTRACT PASS (structural; not WPF)')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
