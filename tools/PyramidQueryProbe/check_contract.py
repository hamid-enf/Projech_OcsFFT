#!/usr/bin/env python3
"""PYR-Q structural guard; it is not a behavior, WPF or board test."""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools' / 'CaptureGapProbe'))
from check_scope_stub import extract_method

FILES = {
    'tree': 'OcsFFT_Solution/src/OcsFFT.Core/Streams/EnvelopePyramid.cs',
    'capture': 'OcsFFT_Solution/src/OcsFFT.Core/Capture/CapturePyramidView.cs',
    'slot': 'OcsFFT_Solution/src/OcsFFT.Core/Capture/CapturePyramidSlot.cs',
    'tests': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PyramidQueryTests.cs',
    'registry': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs',
    'runner': 'tools/PyramidQueryProbe/Program.cs',
    'oracle': 'tools/PyramidQueryProbe/QueryOracle.cs',
    'stress': 'tools/PyramidZoomProbe/SlotStress.cs',
    'project': 'tools/PyramidQueryProbe/PyramidQueryProbe.csproj',
}


def read_sources():
    return {k: (ROOT / p).read_text(encoding='utf-8-sig') for k, p in FILES.items()}


def ordered(text, *parts):
    pos = 0
    for part in parts:
        pos = text.find(part, pos)
        if pos < 0: return False
        pos += len(part)
    return True


def check(source):
    problems = []
    def need(ok, name):
        if not ok: problems.append(name)
    try:
        tree = source['tree']
        legacy = extract_method(tree, 'public int FillBuckets(int startIndex, int endExclusive, int maxBuckets, EnvelopeBucket[] buffer)')
        overload = extract_method(tree, 'public int FillBuckets(int startIndex, int endExclusive, int maxBuckets, EnvelopeBucket[] buffer,')
        buckets = extract_method(tree, 'internal int FillBucketsControlled(')
        need(ordered(legacy, 'return FillBuckets(', 'CancellationToken.None'), 'legacy bucket overload')
        need(ordered(overload, 'FillBucketsControlled(', 'cancellationToken, null'), 'token-forwarding bucket overload')
        need(ordered(buckets, 'buffer.Length < maxBuckets', 'cancellationToken.ThrowIfCancellationRequested()',
                     'startIndex == endExclusive', 'maxBuckets == 1', 'Aggregate(startIndex, endExclusive)',
                     'cancellationToken.ThrowIfCancellationRequested()', 'buffer[0] = single',
                     'bucketFilled(1)', 'cancellationToken.ThrowIfCancellationRequested()', 'return 1;',
                     'while (start < endExclusive)', 'cancellationToken.ThrowIfCancellationRequested()',
                     'else item = Aggregate(start, end)', 'cancellationToken.ThrowIfCancellationRequested()',
                     'buffer[count] = item', 'count++', 'bucketFilled(count)',
                     'cancellationToken.ThrowIfCancellationRequested()', 'return count;'),
             'bucket query must check empty/single/multiple work before successful publication')
        capture = source['capture']
        public = extract_method(capture, 'public int FillTrace(')
        fill = extract_method(capture, 'internal int FillTraceControlled(')
        need(ordered(public, 'FillTraceControlled(', 'out hiddenBuckets, out edgeBreakBuckets',
                     'cancellationToken, null, null'), 'public projection token forwarding')
        need(ordered(fill, 'hiddenBuckets = 0; edgeBreakBuckets = 0', 'cancellationToken.ThrowIfCancellationRequested()',
                     '_index.FillBucketsControlled(', 'cancellationToken, bucketFilled',
                     'FirstSeamAfter(startIndex)', 'for (int b = 0; b < buckets; b++)',
                     'cancellationToken.ThrowIfCancellationRequested()', '_seams[seamAt] == item.StartIndex',
                     'edge = true; seamAt++', '_seams[seamAt] < item.EndExclusive', 'inside = true',
                     'FirstSeamAtOrAfter(item.EndExclusive, seamAt)', 'inside || item.HasGap',
                     'hidden++', 'if (edge) edgeBreaks++', 'projected(b + 1)',
                     'cancellationToken.ThrowIfCancellationRequested()',
                     'hiddenBuckets = hidden; edgeBreakBuckets = edgeBreaks', 'return written;'),
             'projection must propagate cancellation, skip dense seams and commit counts last')
        need('hiddenBuckets++' not in fill and 'edgeBreakBuckets++' not in fill,
             'partial counts must not escape a failed query')
        skip = extract_method(capture, 'private int FirstSeamAtOrAfter(')
        need(ordered(skip, 'while (low < high)', 'int middle = low + (high - low) / 2',
                     '_seams[middle] < index', 'low = middle + 1', 'return low;'),
             'seam skip must be a lower-bound binary search preserving the next edge')
        slot = source['slot']; holder = slot[slot.index('internal sealed class Holder'):slot.index('public sealed class Lease')]
        acquire = extract_method(holder, 'internal Lease Acquire()')
        need(ordered(acquire, 'lock (_holderGate)', 'if (_retired) return null',
                     'new Lease(this, _view, _source.Token)', '_leases++', 'return lease;'),
             'failed lease construction must not increment the reservation count')
        lease = extract_method(slot, 'public int FillTrace(')
        controlled = extract_method(slot, 'internal int FillTraceControlled(')
        need('_token)' in lease and ordered(controlled, '_holder == null', '_view.FillTraceControlled(',
                                          'out hiddenBuckets, out edgeBreakBuckets, _token, bucketFilled, projected'),
             'lease must forward its own cancellation token to both query paths')
        tests = source['tests']
        need('PyramidQueryTests.Run' in source['registry'], 'Core tests registered')
        for i in range(1, 9): need('PYR-Q%d:' % i in tests, 'missing synthetic Core group Q%d' % i)
        for token in ('cts.Cancel()', 'FillBucketsControlled(', 'FillTraceControlled(', 'a.Retire()',
                      'CapturePyramidSlotState.Waiting', 'source.Dispose()', 'GetField("_source"',
                      'new CapturePyramidSlot.ReservationPool()', 'a failed lease construction leaves no phantom reservation'):
            need(token in tests, 'deterministic test: ' + token)
        runner = source['runner']
        for token in ('minimum = { 4, 4, 2, 5, 2, 1, 3, 2 }', 'result.Failed == 0',
                      'oracle == 2000 && stress == 300', 'PYR-Q1..Q8 PASS', 'finally',
                      'Environment.SetEnvironmentVariable("TMPDIR", oldTmpDir)'):
            need(token in runner, 'runner gate: ' + token)
        oracle = source['oracle']
        for token in ('regimes = 4, trials = 500', 'prefix[current] > prefix[previousIndex]',
                      'query bridged a declared seam', 'query extrema, order or transform',
                      'hiddenTotal < 3000', 'edgeTotal < 500', 'cleanTotal < 1000'):
            need(token in oracle, 'raw oracle: ' + token)
        for token in ('workers = 6, perWorker = 50', 'overlappingBuilds != 0', 'rejectedWhileLeased != workers * 17'):
            need(token in source['stress'], 'slot stress: ' + token)
        for token in ('../PyramidZoomProbe/SlotStress.cs', 'GoldenCaptures', 'OcsFFT.Core.csproj'):
            need(token in source['project'], 'probe wiring: ' + token)
    except Exception as ex:
        problems.append('guard could not examine source: %r' % (ex,))
    return problems


def main():
    problems = check(read_sources())
    if problems:
        for problem in problems: print('FAIL:', problem)
        return 1
    print('PYRAMID QUERY CONTRACT PASS (structural; not WPF)')
    return 0


if __name__ == '__main__': raise SystemExit(main())
