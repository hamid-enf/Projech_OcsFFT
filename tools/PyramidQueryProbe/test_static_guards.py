#!/usr/bin/env python3
"""Exercise PYR-Q structural guards with selected in-memory mutations."""
from pathlib import Path
import sys
from check_contract import read_sources, check
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'CaptureGapProbe'))
from check_scope_stub import extract_method


def mutate(source, key, before, after, method=None, all_matches=False):
    data = dict(source); text = data[key]
    target = extract_method(text, method) if method else text
    count = target.count(before)
    if count < 1 or (not all_matches and count != 1):
        raise ValueError('mutation anchor missing/ambiguous: %s / %s (%d)' % (key, before, count))
    altered = target.replace(before, after) if all_matches else target.replace(before, after, 1)
    data[key] = text.replace(target, altered, 1) if method else altered
    return data


def main():
    source = read_sources(); faults = check(source)
    if faults: print('Baseline guard failed:', faults); return 1
    legacy = 'public int FillBuckets(int startIndex, int endExclusive, int maxBuckets, EnvelopeBucket[] buffer)'
    overload = 'public int FillBuckets(int startIndex, int endExclusive, int maxBuckets, EnvelopeBucket[] buffer,'
    buckets = 'internal int FillBucketsControlled('
    fill = 'internal int FillTraceControlled('
    lower = 'private int FirstSeamAtOrAfter('
    acquire = 'internal Lease Acquire()'
    cases = [
        ('legacy forwarding', 'tree', 'CancellationToken.None', 'new CancellationToken(true)', legacy, False),
        ('token overload', 'tree', 'cancellationToken, null', 'CancellationToken.None, null', overload, False),
        ('initial and empty cancellation', 'tree', 'cancellationToken.ThrowIfCancellationRequested()', 'NoCancel()', buckets, True),
        ('empty range', 'tree', 'startIndex == endExclusive', 'false', buckets, False),
        ('single checkpoint', 'tree', 'Aggregate(startIndex, endExclusive)', 'FakeAggregate()', buckets, False),
        ('single commit', 'tree', 'buffer[0] = single', 'NoWrite()', buckets, False),
        ('single observation', 'tree', 'bucketFilled(1)', 'Ignored(1)', buckets, False),
        ('multiple branch', 'tree', 'while (start < endExclusive)', 'while (false)', buckets, False),
        ('partial aggregation', 'tree', 'else item = Aggregate(start, end)', 'else item = default(EnvelopeBucket)', buckets, False),
        ('bucket commit', 'tree', 'buffer[count] = item', 'NoWrite()', buckets, False),
        ('bucket observation', 'tree', 'bucketFilled(count)', 'Ignored(count)', buckets, False),
        ('public projection token', 'capture', 'cancellationToken, null, null', 'CancellationToken.None, null, null', 'public int FillTrace(', False),
        ('projection initial counters', 'capture', 'hiddenBuckets = 0; edgeBreakBuckets = 0', 'hiddenBuckets = -1; edgeBreakBuckets = -1', fill, False),
        ('gather cancellation forwarding', 'capture', 'cancellationToken, bucketFilled', 'CancellationToken.None, bucketFilled', fill, False),
        ('projection cancellation', 'capture', 'cancellationToken.ThrowIfCancellationRequested()', 'NoCancel()', fill, True),
        ('edge seam', 'capture', 'edge = true; seamAt++', 'edge = false; seamAt++', fill, False),
        ('interior seam', 'capture', 'inside = true;', 'inside = false;', fill, False),
        ('binary skip handoff', 'capture', 'FirstSeamAtOrAfter(item.EndExclusive, seamAt)', 'seamAt + 1', fill, False),
        ('hidden result', 'capture', 'hidden++', 'edgeBreaks++', fill, False),
        ('edge result', 'capture', 'if (edge) edgeBreaks++', 'if (false) edgeBreaks++', fill, False),
        ('projection observation', 'capture', 'projected(b + 1)', 'Ignored(b + 1)', fill, False),
        ('counter commit', 'capture', 'hiddenBuckets = hidden; edgeBreakBuckets = edgeBreaks', 'hiddenBuckets = 0; edgeBreakBuckets = 0', fill, False),
        ('binary search', 'capture', 'while (low < high)', 'while (false)', lower, False),
        ('next edge', 'capture', '_seams[middle] < index', '_seams[middle] <= index', lower, False),
        ('lease allocation exception', 'slot', 'var lease = new Lease(this, _view, _source.Token);\n                    _leases++;',
         '_leases++;\n                    var lease = new Lease(this, _view, _source.Token);', acquire, False),
        ('lease token', 'slot', 'bucketBuffer, x, y, out hiddenBuckets, out edgeBreakBuckets, _token)',
         'bucketBuffer, x, y, out hiddenBuckets, out edgeBreakBuckets, CancellationToken.None)', 'public int FillTrace(', False),
        ('controlled lease token', 'slot', 'out hiddenBuckets, out edgeBreakBuckets, _token, bucketFilled, projected',
         'out hiddenBuckets, out edgeBreakBuckets, CancellationToken.None, bucketFilled, projected', 'internal int FillTraceControlled(', False),
        ('registration', 'registry', 'PyramidQueryTests.Run', 'AbsentTests.Run', None, False),
        ('Core group', 'tests', 'PYR-Q7:', 'REMOVED:', None, True),
        ('synthetic exception', 'tests', 'source.Dispose()', 'NoDispose()', None, False),
        ('runner group minimum', 'runner', 'minimum = { 4, 4, 2, 5, 2, 1, 3, 2 }', 'minimum = { 0, 0, 0, 0, 0, 0, 0, 0 }', None, False),
        ('runner failure gate', 'runner', 'result.Failed == 0', 'true', None, False),
        ('runner oracle gate', 'runner', 'oracle == 2000 && stress == 300', 'true', None, False),
        ('oracle count', 'oracle', 'regimes = 4, trials = 500', 'regimes = 1, trials = 1', None, False),
        ('oracle seam proof', 'oracle', 'prefix[current] > prefix[previousIndex]', 'false', None, False),
        ('oracle edge threshold', 'oracle', 'edgeTotal < 500', 'edgeTotal < 0', None, False),
        ('stress overlap', 'stress', 'overlappingBuilds != 0', 'false', None, False),
        ('probe stress link', 'project', '../PyramidZoomProbe/SlotStress.cs', '../Missing.cs', None, False),
    ]
    killed = invalid = 0
    for label, key, before, after, method, all_matches in cases:
        try:
            if check(mutate(source, key, before, after, method, all_matches)): killed += 1
            else: print('SURVIVED:', label)
        except Exception as ex:
            invalid += 1; print('INVALID:', label, repr(ex))
    total = len(cases); ok = killed == total and invalid == 0
    print('PYRAMID QUERY STATIC GUARD PROBES %s: %d/%d (%d invalid)' % ('PASS' if ok else 'FAIL', killed, total, invalid))
    return 0 if ok else 1


if __name__ == '__main__': raise SystemExit(main())
