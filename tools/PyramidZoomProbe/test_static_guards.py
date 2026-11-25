#!/usr/bin/env python3
"""Probe structural guard sensitivity via in-memory mutations; not behavioral tests."""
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
    source = read_sources()
    faults = check(source)
    if faults:
        print('Baseline guard failed:', faults); return 1
    request = 'public CapturePyramidSlotState Request('
    build = 'private void Build(BuildJob job)'
    retirement = 'private void RetireCurrent()'
    acquire = 'public bool TryAcquire('
    draw = 'private void DrawFileZoom('
    notify = 'private void QueuePyramidZoomRefresh()'
    preview = 'private bool TryDrawFileZoomPyramid('
    cases = [
        ('payload budget', 'slot', '48L * 1024 * 1024', '96L * 1024 * 1024', None, False),
        ('sample admission', 'slot', 'MaxSamples = 4000000', 'MaxSamples = 50000000', None, False),
        ('global not per-instance', 'slot', 'private static readonly ReservationPool SharedPool', 'private readonly ReservationPool SharedPool', None, False),
        ('atomic admission', 'slot', 'Interlocked.CompareExchange(ref _held, 1, 0) != 0', 'false', 'internal Claim TryTake()', False),
        ('last reference', 'slot', 'Interlocked.Decrement(ref _references) == 0', 'true', 'internal void Release()', False),
        ('owner supersession', 'slot', '!object.ReferenceEquals(_owner, owner)', 'false', request, False),
        ('retire old owner', 'slot', 'RetireCurrent()', 'KeepStale()', request, False),
        ('input cap', 'slot', 'samples.Length > MaxSamples', 'false', request, False),
        ('global claim', 'slot', '_pool.TryTake()', '_pool.NoBudget()', request, False),
        ('task scheduling', 'slot', 'Task.Run(delegate { Build(job); })', 'Build(job)', request, False),
        ('scheduling unwind', 'slot', 'claim.Release()', 'NoRelease()', request, False),
        ('owner-only lease', 'slot', '!object.ReferenceEquals(_owner, owner)', 'false', acquire, False),
        ('build budget', 'slot', '_build(job.Owner, MaxAdditionalPayloadBytes, job.Source.Token)', '_build(job.Owner, long.MaxValue, job.Source.Token)', build, False),
        ('build cancellation', 'slot', 'if (result == null) throw new InvalidOperationException("The index builder returned no view.");\n                job.Source.Token.ThrowIfCancellationRequested();', 'if (result == null) throw new InvalidOperationException("The index builder returned no view.");\n                CancellationIgnored();', build, False),
        ('publish owner', 'slot', 'object.ReferenceEquals(_owner, job.Owner)', 'true', build, False),
        ('publish cancellation', 'slot', '!job.Source.IsCancellationRequested', 'true', build, False),
        ('holder reservation', 'slot', 'job.Claim.Retain()', 'NoRetain()', build, False),
        ('failure retained', 'slot', 'if (current && failure != null)\n                        _failure =', 'if (current && failure != null)\n                        _error =', build, False),
        ('release before notify', 'slot', 'job.Claim.Release()', 'NoRelease()', build, False),
        ('retirement cancellation', 'slot', '_job.Source.Cancel()', 'IgnoreCancel()', retirement, False),
        ('retirement owner', 'slot', '_owner = null', '_owner = _owner', retirement, False),
        ('lease cancellation', 'slot', 'bucketBuffer, x, y, out hiddenBuckets, out edgeBreakBuckets, _token)',
         'bucketBuffer, x, y, out hiddenBuckets, out edgeBreakBuckets, CancellationToken.None)', 'public int FillTrace(', False),
        ('lease once', 'slot', 'Interlocked.Exchange(ref _holder, null)', '_holder', 'public void Dispose()', False),
        ('holder acquire gate', 'slot', 'lock (_holderGate)', 'lock (new object())', 'internal Lease Acquire()', False),
        ('holder retirement gate', 'slot', 'lock (_holderGate)', 'lock (new object())', 'internal void Retire()', False),
        ('holder release gate', 'slot', 'lock (_holderGate)', 'lock (new object())', 'internal void ReleaseLease()', False),
        ('public shared pool', 'slot', 'public CapturePyramidSlot() : this(CapturePyramidView.BuildOwned, SharedPool)', 'public CapturePyramidSlot() : this(CapturePyramidView.BuildOwned, new ReservationPool())', None, False),
        ('isolated self-test pool', 'tests', 'new CapturePyramidSlot.ReservationPool()', 'SharedPool', None, True),
        ('self-test registry', 'registry', 'PyramidSlotTests.Run', 'MissingTests.Run', None, False),
        ('self-test group', 'tests', 'PYR-L4:', 'REMOVED:', None, True),
        ('default off', 'xaml', 'IsChecked="False" Checked="OnPyramidZoomPreviewChanged"', 'IsChecked="True" Checked="OnPyramidZoomPreviewChanged"', None, False),
        ('off event', 'xaml', 'Unchecked="OnPyramidZoomPreviewChanged"', 'Unchecked="Other"', None, False),
        ('budget disclosure', 'xaml', 'not a total RAM cap', 'a total RAM cap', None, False),
        ('bucket import', 'scope', 'using Enf.OcsFFT.Core.Streams;', '', None, False),
        ('ledger before preview', 'scope', 'CaptureGapBoundaries.ForWindow(', 'UnverifiedLedger(', draw, False),
        ('fallback copy', 'scope', 'Array.Copy(data, start, _zoomScratch, 0, length)', 'NoCopy()', draw, False),
        ('fallback reason', 'scope', 'if (pyramidNote != null)', 'if (false)', draw, False),
        ('dispatcher gating', 'scope', '_fileZoomPyramidClosed', 'false', notify, False),
        ('loaded gate', 'scope', '!IsLoaded', 'false', notify, False),
        ('file gate', 'scope', '_loadedCapture == null', 'false', notify, False),
        ('disabled gate', 'scope', 'ZoomPyramidPreviewCheck.IsChecked != true', 'false', notify, False),
        ('not lazy', 'scope', 'IsLazyFileCapture', 'false', preview, False),
        ('owner range', 'scope', 'length > windowSource.LongLength - selectedFileStart', 'false', preview, False),
        ('point budget', 'scope', 'CapturePyramidView.LimitBucketsForPoints(', 'NoPointBudget(', preview, False),
        ('correct owner lease', 'scope', 'TryAcquire(owner, out lease)', 'TryAcquire(null, out lease)', preview, False),
        ('real transform', 'scope', 'PositionOf(0), VdivOf(0)', '0, 1', preview, False),
        ('stale lease', 'scope', 'lease.IsRetired', 'false', preview, False),
        ('stale owner', 'scope', '!object.ReferenceEquals(_loadedCapture, owner)', 'false', preview, True),
        ('bounded chart handoff', 'scope', 'ScopeZoomChart.SetCaptureSparseData(0, x, y)', 'OtherChart(x, y)', preview, False),
        ('interrupted disclosure', 'scope', 'lease.Interrupted', 'false', preview, False),
        ('error retirement', 'scope', '_fileZoomPyramid.Retire();\n                note = "Pyramid preview unavailable: "', 'NoRetire();\n                note = "Pyramid preview unavailable: "', preview, False),
        ('lease disposal', 'scope', 'lease.Dispose()', 'NoDispose()', preview, False),
        ('refusal retirement', 'scope', '_fileZoomPyramid.Retire()', 'NoRetire()', 'private void RefuseFileZoom(', False),
        ('owner retirement', 'scope', '_fileZoomPyramid.Retire()', 'NoRetire()', 'private void RetireFileViewJobs()', False),
        ('close gate', 'scope', '_fileZoomPyramidClosed = true', '_fileZoomPyramidClosed = false', 'private void OnWindowClosed(', False),
        ('close dispose', 'scope', '_fileZoomPyramid.Dispose()', 'NoDispose()', 'private void OnWindowClosed(', False),
        ('runner minima', 'runner', 'ui7 >= 13', 'ui7 >= 0', None, True),
        ('runner oracle', 'runner', 'oracle == 3000', 'true', None, False),
        ('runner stress', 'runner', 'stress == 300', 'true', None, False),
        ('oracle seam', 'viewport', 'Connected preview bridged a seam', 'unused message', None, False),
        ('stress overlapping', 'stress', 'overlappingBuilds != 0', 'false', None, False),
        ('fixture link', 'project', '../LazyCaptureProbe/ScopeChecks.generated.cs', '../Missing.cs', None, False),
    ]
    killed = invalid = 0
    for name, key, before, after, method, all_matches in cases:
        try:
            if check(mutate(source, key, before, after, method, all_matches)): killed += 1
            else: print('SURVIVED:', name)
        except Exception as ex:
            invalid += 1; print('INVALID:', name, repr(ex))
    total = len(cases)
    ok = killed == total and invalid == 0
    print('PYRAMID ZOOM STATIC GUARD PROBES %s: %d/%d (%d invalid)' % ('PASS' if ok else 'FAIL', killed, total, invalid))
    return 0 if ok else 1


if __name__ == '__main__': raise SystemExit(main())
